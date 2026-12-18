"""Merge every subquest from BinOutput/Quest, preserving existing catalog labels.

ExcelBinOutput/QuestExcelConfigData alone is not a complete quest catalog.
Dry run by default; all source files are checked against their pinned Git blobs.
"""
# Grasscutter Tools
# SPDX-License-Identifier: AGPL-3.0-or-later

import argparse
from collections import Counter
import hashlib
import json
from pathlib import Path
import re

from supplement_game_resources import COMMIT, LANGUAGES, PROJECT, UPSTREAM, Resource, Source, label

MISSING_FIELD = r"(?:\[N/A\] \d+|\?\?\?)"


def fill_quest(existing, title, objective, chinese_title=None, chinese_objective=None):
    """Replace only missing fields; keep objectives containing the separator."""
    if existing == "???":
        return title + " - " + objective
    result = existing
    if not re.fullmatch(MISSING_FIELD, title):
        result = re.sub(r"^" + MISSING_FIELD + r"(?= - )", lambda _: title, result, count=1)
    if not re.fullmatch(MISSING_FIELD, objective):
        result = re.sub(r" - " + MISSING_FIELD + r"$", lambda _: " - " + objective, result)
    for translated, chinese, prefix, suffix in [
            (title, chinese_title, "^", r"(?= - |$)"),
            (objective, chinese_objective, r"(?<= - )", "$")]:
        if chinese and translated and not translated.startswith(("[N/A]", "[CHS]")):
            result = re.sub(prefix + re.escape("[CHS] - " + chinese) + suffix,
                            lambda _: translated, result)
    return result


def load_quests(source, *, excel_only=False):
    chapters = {r["id"]: r for r in source.table("Chapter")}
    main, sub = {}, {}
    paths = sorted(n for n in source.blobs if re.fullmatch(r"BinOutput/Quest/[^/]+\.json", n))
    if not paths and not excel_only:
        raise ValueError("BinOutput/Quest definitions are required for a complete catalog")
    for path in paths:
        row = source.read(path)
        id = row["id"]
        # Some upstream filenames are hashes; only the record contains the ID.
        if not isinstance(id, int) or id <= 0 or id in main:
            raise ValueError(f"Invalid or duplicate main quest: {path}")
        main[id] = row
        for quest in row.get("subQuests", []):
            id = quest["subId"]
            if id <= 0 or id in sub or quest.get("mainId", row["id"]) != row["id"]:
                raise ValueError(f"Invalid or duplicate subquest {id} in {path}")
            sub[id] = (row, quest)
    # Check both sources: BinOutput provides full records and correct short
    # objective hashes, while Excel can still contain historical-only records.
    excel_main = {r["id"]: r for r in source.table("MainQuest")}
    for quest in source.table("Quest"):
        if quest["subId"] not in sub:
            parent = excel_main.get(quest["mainId"])
            if not parent:
                raise ValueError(f"Missing main quest {quest['mainId']}")
            sub[quest["subId"]] = (parent, quest)
    return main, sub, chapters


def build(source, resources, *, excel_only=False):
    main, sub, chapters = load_quests(source, excel_only=excel_only)
    chinese = source.texts("CHS")
    pending, audit = {}, {}

    def text(texts, hash):
        key = str(hash or 0)
        return label(texts.get(key)) or ("[CHS] - " + label(chinese[key])
                if label(chinese.get(key)) else "[N/A] " + key)

    for language, code in LANGUAGES.items():
        texts = chinese if code == "CHS" else source.texts(code)
        resource = Resource(resources / language / "Quest.txt")
        before = resource.ids
        if len(before) != len(resource.rows):
            raise ValueError(f"Duplicate existing quest IDs: {language}")
        repaired, additions, chapter_counts = [], [], Counter()
        by_id = {row[2]: row for row in resource.rows}
        for id, (parent, quest) in sorted(sub.items(), key=lambda pair:
                (pair[1][0]["id"], pair[1][1].get("order", 0), pair[0])):
            title_hash = parent.get("titleTextMapHash", 0)
            objective_hash = quest.get("descTextMapHash") or quest.get("stepDescTextMapHash", 0)
            title, objective = text(texts, title_hash), text(texts, objective_hash)
            chapter_hash = chapters.get(parent.get("chapterId"), {}).get("chapterTitleTextMapHash")
            if parent.get("chapterId"):
                chapter_counts[parent["chapterId"]] += 1
            if id in by_id:
                pos, _, _, old = by_id[id]
                new = fill_quest(old, title, objective, label(chinese.get(str(title_hash))),
                                 label(chinese.get(str(objective_hash))))
                if new != old:
                    resource.lines[pos] = f"{id}:{new}"
                    repaired.append({"id": id, "before": old, "after": new})
            else:
                # Chapter titles make full acts searchable in both interfaces.
                # The command ID remains the actual subId, never a chapter ID.
                if chapter_hash and (label(texts.get(str(chapter_hash))) or label(chinese.get(str(chapter_hash)))):
                    title = text(texts, chapter_hash) + " · " + title
                value = title + " - " + objective
                resource.lines.append(f"{id}:{value}")
                additions.append({"id": id, "name": value})
        after = {int(line.partition(":")[0]) for line in resource.lines if line.partition(":")[0].isdigit()}
        if set(sub) - after or before - after:
            raise ValueError(f"Incomplete catalog or lost historical IDs: {language}")
        if additions or repaired:
            pending[f"{language}/Quest.txt"] = resource.bytes()
        audit[language] = {"before": len(before), "after": len(after), "added": len(additions),
                          "filled_names": len(repaired), "missing_source_ids": [],
                          "chapter_1706_subquests": chapter_counts[1706],
                          "added_examples": additions[:3], "filled_examples": repaired[:3]}
    # Include a compact fingerprint of every checked BinOutput file instead of
    # copying thousands of hashes into a user-facing report.
    definitions = {name: meta for name, meta in sorted(source.inputs.items()) if name.startswith("BinOutput/Quest/")}
    fingerprint = hashlib.sha256("".join(f"{name}\0{meta['git_blob']}\n" for name, meta in definitions.items()).encode()).hexdigest()
    id_hash = hashlib.sha256("".join(f"{id}\n" for id in sorted(sub)).encode("ascii")).hexdigest()
    return pending, {"repository": UPSTREAM, "commit": source.commit, "main_quest_files": len(main),
        "source_subquests": len(sub), "bin_input_manifest_sha256": fingerprint,
        "source_subquest_ids_sha256": id_hash,
        "inputs": {name: meta for name, meta in sorted(source.inputs.items()) if not name.startswith("BinOutput/")},
        "languages": audit, "added_localized_rows": sum(r["added"] for r in audit.values()),
        "filled_localized_names": sum(r["filled_names"] for r in audit.values()),
        "chapter_1706": {"main_ids": sorted(id for id, row in main.items() if row.get("chapterId") == 1706),
            "sub_ids": sorted(id for id, (parent, _) in sub.items() if parent.get("chapterId") == 1706)}}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path)
    parser.add_argument("--resources", type=Path, default=PROJECT / "Resources")
    parser.add_argument("--expected-commit", default=COMMIT)
    parser.add_argument("--write", action="store_true")
    parser.add_argument("--report", type=Path)
    args = parser.parse_args()
    pending, report = build(Source(args.source, args.expected_commit), args.resources)
    if args.write:
        for name, data in pending.items():
            (args.resources / name).write_bytes(data)
    if args.report:
        args.report.write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({"mode": "write" if args.write else "dry-run", "files": len(pending),
        "source_subquests": report["source_subquests"], "added_localized_rows": report["added_localized_rows"],
        "filled_localized_names": report["filled_localized_names"], "languages": report["languages"]}, ensure_ascii=False))


if __name__ == "__main__":
    main()
