"""Fill missing catalog names and icon mappings from a pinned AnimeGameData checkout.

Dry run by default. Existing IDs, categories, curated names and icon overrides survive.
This imports metadata only; it does not download images or contact a game server.
"""
# Grasscutter Tools
# SPDX-License-Identifier: AGPL-3.0-or-later

import argparse
from collections import Counter, defaultdict
import hashlib
import json
from pathlib import Path
import re
import subprocess

PROJECT = (Path(__file__).resolve().parents[1] / "Source" / "GrasscutterTools")
UPSTREAM = "https://gitlab.com/Dimbreath/animegamedata2.git"
COMMIT = "663f2f3ea151be236d223b7fc3860df101edfac4"
LANGUAGES = {"zh-cn": "CHS", "zh-tw": "CHT", "en-us": "EN", "ru-ru": "RU"}
MISSING = re.compile(r"\[N/A\] (\d+)")
ICON = re.compile(r"UI_\w+", re.ASCII)


def label(text):
    """A resource name occupies one physical line; // is the group delimiter."""
    if not isinstance(text, str) or not text.strip() or "//" in text:
        return None
    return text.strip().replace("\r", " ").replace("\n", " ")


class Source:
    def __init__(self, path, expected_commit):
        self.path = path.resolve()
        self.commit = self.git("rev-parse", "HEAD").strip()
        if self.commit != expected_commit:
            raise ValueError(f"Expected upstream commit {expected_commit}, got {self.commit}")
        self.blobs = {}
        for line in self.git("ls-tree", "-r", "HEAD", "--", "ExcelBinOutput", "TextMap", "BinOutput/Quest").splitlines():
            meta, name = line.split("\t", 1)
            self.blobs[name] = meta.split()[2]
        self.inputs = {}
        self.tables = {}

    def git(self, *args):
        return subprocess.check_output(["git", "-C", str(self.path), *args], encoding="utf-8")

    def read(self, name):
        data = (self.path / name).read_bytes()
        # Git for Windows may check out LF files as CRLF. Verify either form
        # against the pinned Git object, rather than trusting a branch name.
        for normalized in (data, data.replace(b"\r\n", b"\n")):
            blob = hashlib.sha1(b"blob " + str(len(normalized)).encode("ascii") + b"\0" + normalized).hexdigest()
            if blob == self.blobs[name]:
                break
        else:
            raise ValueError(f"Modified or invalid upstream input: {name}")
        self.inputs[name] = {"git_blob": blob, "sha256_lf": hashlib.sha256(normalized).hexdigest()}
        return json.loads(data)

    def table(self, name):
        if name not in self.tables:
            filename = name if name.endswith("ConfigData") else name + "ExcelConfigData"
            self.tables[name] = self.read(f"ExcelBinOutput/{filename}.json")
        return self.tables[name]

    def texts(self, code):
        result = {}
        paths = [name for name in self.blobs if re.fullmatch(rf"TextMap/TextMap(?:_Medium)?{code}(?:_\d+)?\.json", name)]
        if not paths:
            raise ValueError(f"No TextMap files for {code}")
        # Load all shards. Medium supplements the ordinary TextMap.
        for name in sorted(paths, key=lambda n: ("_Medium" in n, n)):
            result.update(self.read(name))
        return result


class Resource:
    def __init__(self, path):
        self.path = path
        self.original = path.read_bytes()
        self.bom = self.original.startswith(b"\xef\xbb\xbf")
        self.newline = "\r\n" if b"\r\n" in self.original else "\n"
        self.lines = self.original.decode("utf-8-sig").splitlines()
        self.rows = []
        group = None
        for pos, line in enumerate(self.lines):
            if line.startswith("//"):
                group = line[2:].strip()
            key, sep, value = line.partition(":")
            if sep and key.isdigit():
                self.rows.append((pos, group, int(key), value))

    @property
    def ids(self):
        return {row[2] for row in self.rows}

    def bytes(self):
        result = (self.newline.join(self.lines) + self.newline).encode("utf-8")
        return (b"\xef\xbb\xbf" if self.bom else b"") + result


def references(source):
    """Use real Excel links; never infer a name or icon from a similar ID."""
    refs = defaultdict(lambda: defaultdict(list))
    coverage = defaultdict(set)

    def add(table, id, *hashes):
        coverage[table].add(id)
        refs[table][id].extend(h for h in hashes if h)

    for row in source.table("Achievement"):
        if not row.get("isDisuse", False):
            add("Achievement", row["id"], row.get("titleTextMapHash"), row.get("descTextMapHash"))
    for row in source.table("NewActivity"):
        add("Activity", row["activityId"], row.get("nameTextMapHash"))
    for row in source.table("Activity"):
        add("Activity", row["ActivityId"], row.get("NameTextMapHash"))
    for kind, table in [("Reliquary", "Artifact"), ("Weapon", "Weapon"), ("Dungeon", "Dungeon")]:
        for row in source.table(kind):
            id = row["id"]
            if table == "Artifact" and (id in (20002, 20004) or 23300 <= id <= 24825):
                continue
            if table == "Weapon" and id in ILLEGAL_WEAPONS:
                continue
            add(table, id, row.get("nameTextMapHash"), row.get("displayNameTextMapHash"))
    affixes = {r["id"]: r.get("nameTextMapHash") for r in source.table("EquipAffix") if not r.get("level", 0)}
    for row in source.table("ReliquarySet"):
        if row.get("containsList"):
            add("ArtifactCat", row["containsList"][0] // 1000, affixes.get(row.get("equipAffixId")))
    music = {r["bgmID"]: r.get("bgmNameTextMapHash") for r in source.table("HomeWorldBgm")}
    for row in source.table("Material"):
        id = row["id"]
        if id in ILLEGAL_MATERIALS:
            continue
        if row.get("materialType") == "MATERIAL_AVATAR":
            add("Avatar", id, row.get("nameTextMapHash"))
        if row.get("materialType") != "MATERIAL_NONE":
            add("Item", id, row.get("nameTextMapHash"))
            if row.get("materialType") == "MATERIAL_BGM":
                params = row.get("itemUse", [{}])[0].get("useParam", [])
                if params and str(params[0]).isdigit():
                    refs["Item"][id].append(music.get(int(params[0])))
    furniture = source.table("HomeWorldFurniture")
    gadget_furniture = {}
    for row in furniture:
        add("Item", row["id"], row.get("nameTextMapHash"))
        for id in row.get("furnitureGadgetID", []):
            if id:
                gadget_furniture.setdefault(id, row.get("nameTextMapHash"))
    materials = {r["id"]: r for r in source.table("Material")}
    gathered = {}
    for row in source.table("Gather"):
        gathered.setdefault(row.get("gadgetId"), materials.get(row.get("itemId"), {}).get("nameTextMapHash"))
    for row in source.table("Gadget"):
        id = row["id"]
        add("Gadget", id, row.get("nameTextMapHash"), row.get("interactNameTextMapHash"),
            gathered.get(id), gadget_furniture.get(id))
    descriptions = {r["id"]: r for r in source.table("MonsterDescribe")}
    for row in source.table("Monster"):
        add("Monsters", row["id"], row.get("nameTextMapHash"),
            descriptions.get(row.get("describeId"), {}).get("nameTextMapHash"))
    main_quests = {r["id"]: r for r in source.table("MainQuest")}
    for row in source.table("Quest"):
        add("Quest", row["subId"], main_quests.get(row.get("mainId"), {}).get("titleTextMapHash"),
            row.get("descTextMapHash"), row.get("stepDescTextMapHash"))
    for row in source.table("Scene"):
        add("Scene", row["id"], row.get("nameTextMapHash"))
    for row in source.table("Dungeon"):
        if row.get("sceneId"):
            refs["Scene"][row["sceneId"]].extend([row.get("nameTextMapHash"), row.get("displayNameTextMapHash")])
    for row in source.table("Cutscene"):
        coverage["Cutscene"].add(row["id"])
    return refs, coverage


ILLEGAL_WEAPONS = (set(range(10000, 10009)) | set(range(11506, 11509)) |
                   set(range(15504, 15507)) | {11411, 12505, 12506, 12508, 12509,
                   13503, 13506, 14411, 14503, 14508, 20001})
ILLEGAL_MATERIALS = set(range(3004, 3009)) | set(range(3018, 3023))


def repair_name(old, texts, chinese, hashes, linked_name=False):
    # Exact hash replacement also works for a missing quest title or objective
    # without splitting an existing objective that contains " - ".
    new = MISSING.sub(lambda m: label(texts.get(m[1])) or m[0], old)
    for hash in hashes:
        key = str(hash)
        translated, original = label(texts.get(key)), label(chinese.get(key))
        if not translated or not original:
            continue
        marker = "[CHS] - " + original
        new = re.sub(r"(?<!\S)" + re.escape(marker) + r"(?= - |$)", lambda _: translated, new)
    if linked_name and MISSING.search(new):
        # Variants can name themselves through describeId, a gathered material
        # or furniture. Keep the internal variant name for precise searching.
        translated = next((label(texts.get(str(h))) for h in hashes if label(texts.get(str(h)))), None)
        if translated:
            new = MISSING.sub(lambda _: translated, new)
    return new


def supplement(source, resources):
    refs, coverage = references(source)
    chinese = source.texts("CHS")
    pending, changes, missing_ids, audit = {}, {}, {}, {}
    catalogs = {}
    for language, code in LANGUAGES.items():
        texts = chinese if code == "CHS" else source.texts(code)
        for table in sorted(coverage):
            resource = Resource(resources / language / (table + ".txt"))
            catalogs.setdefault(table, set()).update(resource.ids)
            absent = sorted(coverage[table] - resource.ids)
            if absent:
                missing_ids[f"{language}/{table}"] = absent
            repaired = []
            for pos, group, id, old in resource.rows:
                new = repair_name(old, texts, chinese, refs[table][id], table in ("Monsters", "Gadget"))
                if new != old:
                    resource.lines[pos] = f"{id}:{new}"
                    repaired.append({"id": id, "before": old, "after": new})
            audit[f"{language}/{table}"] = {"ids": len(resource.ids), "upstream_ids": len(coverage[table]),
                "unresolved_before": sum(bool(MISSING.search(row[3])) for row in resource.rows),
                "unresolved_after": sum(bool(MISSING.search(resource.lines[row[0]])) for row in resource.rows)}
            if repaired:
                path = f"{language}/{table}.txt"
                pending[path] = resource.bytes()
                changes[path] = {"filled_names": len(repaired), "examples": repaired[:5]}

    for table, key in [("SceneTagConfigData", "id"), ("Weather", "areaID")]:
        rows = source.table(table)
        resource = Resource(resources / ("SceneTag.txt" if table == "SceneTagConfigData" else "Weather.txt"))
        absent = sorted({r[key] for r in rows if r.get(key)} - resource.ids)
        audit[resource.path.name] = {"ids": len(resource.ids), "upstream_ids": len({r[key] for r in rows if r.get(key)})}
        if absent:
            missing_ids[resource.path.name] = absent

    path = resources / "Icons/IconIndex.txt"
    original = path.read_bytes()
    index = dict(line.split("=", 1) for line in original.decode("ascii").splitlines())
    additions = {}

    def icon(kind, id, name, catalog):
        key = f"{kind}/{id}"
        if id in catalogs[catalog] and key not in index and name and ICON.fullmatch(name):
            if kind != "Item" or name != f"UI_ItemIcon_{id}":
                additions.setdefault(key, name)

    for row in source.table("Avatar"):
        raw = row["id"]
        if 10000002 <= raw < 11000000:
            code = raw % 1000
            icon("Avatar", (1000 if code < 100 else 4000) + code, row.get("iconName"), "Avatar")
    for row in source.table("Weapon"):
        icon("Weapon", row["id"], row.get("icon"), "Weapon")
    for row in source.table("ReliquarySet"):
        name = row.get("setIcon", "")
        if row.get("containsList") and re.fullmatch(r"UI_RelicIcon_\d+_[1-5]", name):
            icon("Artifact", row["containsList"][0] // 1000, name.rsplit("_", 1)[0], "ArtifactCat")
    for row in source.table("Material"):
        icon("Item", row["id"], row.get("icon"), "Item")
    for row in source.table("HomeWorldFurniture"):
        icon("Item", row["id"], row.get("itemIcon") or row.get("icon"), "Item")
    descriptions = {r["id"]: r for r in source.table("MonsterDescribe")}
    for row in source.table("Monster"):
        icon("Monster", row["id"], descriptions.get(row.get("describeId"), {}).get("icon"), "Monsters")
    if additions:
        newline = b"\r\n" if b"\r\n" in original else b"\n"
        extra = [f"{k}={v}" for k, v in sorted(additions.items(), key=lambda kv: (kv[0].split('/')[0], int(kv[0].split('/')[1])))]
        pending["Icons/IconIndex.txt"] = original.rstrip(b"\r\n") + newline + newline.join(line.encode("ascii") for line in extra) + newline
        changes["Icons/IconIndex.txt"] = {"added_icons": len(additions),
            "by_kind": dict(sorted(Counter(k.split('/')[0] for k in additions).items()))}
    return pending, {"repository": UPSTREAM, "commit": source.commit, "inputs": dict(sorted(source.inputs.items())),
                     "changes": changes, "catalog_audit": audit, "missing_catalog_ids": missing_ids,
                     "filled_names": sum(v.get("filled_names", 0) for v in changes.values()),
                     "added_icons": len(additions)}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path, help="Git checkout containing ExcelBinOutput and all four TextMap languages")
    parser.add_argument("--resources", type=Path, default=PROJECT / "Resources")
    parser.add_argument("--expected-commit", default=COMMIT)
    parser.add_argument("--write", action="store_true", help="apply the reviewed supplements (default: dry run)")
    parser.add_argument("--report", type=Path, help="write the source hashes, counts and examples as JSON")
    args = parser.parse_args()
    pending, report = supplement(Source(args.source, args.expected_commit), args.resources)
    # Missing IDs require the normal Excel converter, which also assigns groups.
    # Refuse a partial update when running this supplement against another version.
    if report["missing_catalog_ids"]:
        raise ValueError("Catalog IDs are missing; import the Excel tables first: " + json.dumps(report["missing_catalog_ids"]))
    if args.write:
        for name, data in pending.items():
            (args.resources / name).write_bytes(data)
    if args.report:
        args.report.write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({"mode": "write" if args.write else "dry-run", "filled_names": report["filled_names"],
                      "added_icons": report["added_icons"], "files": len(pending)}, ensure_ascii=False))
    for name, change in report["changes"].items():
        print(name + ": " + str(change.get("filled_names", change.get("added_icons"))))


if __name__ == "__main__":
    main()
