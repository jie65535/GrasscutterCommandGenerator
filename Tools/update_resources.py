"""Refresh GcTools game resources. Preview changes unless --write is provided."""
# Grasscutter Tools
# SPDX-License-Identifier: AGPL-3.0-or-later

import argparse
from collections import Counter
from contextlib import contextmanager
import json
from pathlib import Path
import subprocess
import tempfile

import build_quest_catalog
import catalogs
from supplement_game_resources import LANGUAGES, PROJECT, Source, UPSTREAM


class Dump(Source):
    """Local exports need no Git metadata. Pinned imports use Source directly."""

    def __init__(self, root):
        self.path = root
        self.tables = {}
        self.commit = None
        self.inputs = {}
        self.blobs = {path.relative_to(root).as_posix() for folder in ("TextMap", "BinOutput/Quest")
                      for path in (root / folder).glob("*.json")}

    def read(self, name):
        data = json.loads((self.path / name).read_bytes())
        if not data:
            raise ValueError(f"Empty source file: {name}")
        return data


@contextmanager
def source_dir(options):
    if options.source:
        yield options.source
        return
    with tempfile.TemporaryDirectory(prefix="gct-dump-") as folder:
        root = Path(folder)
        subprocess.run(["git", "clone", "--depth=1", "--no-checkout", "--filter=blob:none",
                        "--branch", options.branch, "--", options.remote, folder], check=True)
        # Avoid downloading unrelated client tables and translations.
        tables = ["Achievement", "Avatar", "Chapter", "Cutscene", "Dungeon", "EquipAffix",
                  "Gadget", "Gather", "HomeWorldBgm", "HomeWorldFurniture", "MainQuest",
                  "Material", "Monster", "MonsterDescribe", "NewActivity", "Quest",
                  "Reliquary", "ReliquarySet", "Scene", "Weapon", "Weather"]
        paths = [f"/ExcelBinOutput/{name}ExcelConfigData.json" for name in tables]
        paths.extend(["/ExcelBinOutput/SceneTagConfigData.json", "/ExcelBinOutput/ManualTextMapConfigData.json",
                      "/BinOutput/Quest/*.json"])
        paths.extend(f"/TextMap/TextMap*{code}*.json" for code in LANGUAGES.values())
        subprocess.run(["git", "-C", folder, "sparse-checkout", "set", "--no-cone", *paths], check=True)
        subprocess.run(["git", "-C", folder, "checkout", "-q"], check=True)
        subprocess.run(["git", "-C", folder, "rev-parse", "HEAD"], check=True)
        yield root


def identities(data, filename):
    keys = Counter()
    for line in data.decode("utf-8-sig").splitlines():
        if not line.strip() or line.startswith("//"):
            continue
        key, sep, _ = line.partition(":")
        if not sep or not key:
            raise ValueError(f"Malformed line in {filename}: {line[:60]}")
        keys[key] += 1
    return keys


def validate(root, pending):
    """Compare the final combined view before touching any project files."""
    removed = []
    reference = {}
    for lang in LANGUAGES:
        for kind in (*catalogs.TABLES, "Quest"):
            name = f"{lang}/{kind}.txt"
            old = (root / name).read_bytes()
            data = pending.get(name, old)
            ids = identities(data, name)
            if not ids:
                raise ValueError(f"Empty catalog: {name}")
            if kind != "Activity" and len(ids) != sum(ids.values()):
                raise ValueError(f"Duplicate IDs in {name}")
            if ids.keys() != reference.setdefault(kind, ids.keys()):
                raise ValueError(f"Language ID mismatch: {name}")
            if name in pending:
                lost = identities(old, name).keys() - ids.keys()
                if lost:
                    removed.append(f"{name} (-{len(lost)})")
    return removed


def publish(root, pending):
    """Stage on the destination volume and restore earlier replacements on failure."""
    with tempfile.TemporaryDirectory(dir=root) as temp:
        scratch = Path(temp)
        staged = []
        for i, (name, content) in enumerate(pending.items()):
            destination = root / name
            old, new = scratch / f"{i}.old", scratch / f"{i}.new"
            old.write_bytes(destination.read_bytes())
            new.write_bytes(content)
            staged.append((destination, old, new))
        applied = []
        try:
            for destination, old, new in staged:
                new.replace(destination)
                applied.append((destination, old))
        except BaseException:
            for destination, old in reversed(applied):
                old.replace(destination)
            raise


def generate(source, root, only):
    pending = {}

    def save(name, lines):
        original = (root / name).read_bytes()
        newline = "\r\n" if b"\r\n" in original else "\n"
        encoding = "utf-8-sig" if original.startswith(b"\xef\xbb\xbf") else "utf-8"
        data = (newline.join(lines) + newline).encode(encoding)
        if data != original:
            pending[name] = data

    if only in ("all", "quests"):
        excel_only = not (source.path / "BinOutput/Quest").is_dir()
        if excel_only:
            print("No BinOutput/Quest. Keeping historical IDs and using Excel for new quests.")
        changes, report = build_quest_catalog.build(source, root, excel_only=excel_only)
        print("Quest IDs in dump:", report["source_subquests"])
        pending.update(changes)
    if only != "quests":
        catalogs.generate(source, root, save, only)
    return pending


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    inputs = parser.add_mutually_exclusive_group(required=True)
    inputs.add_argument("--source", type=Path, help="Dump containing ExcelBinOutput and TextMap")
    inputs.add_argument("--remote", nargs="?", const=UPSTREAM, help="Fetch a Git repository")
    inputs.add_argument("--check", action="store_true", help="Validate the existing catalogs offline")
    parser.add_argument("--branch", default="main")
    parser.add_argument("--resources", type=Path, default=PROJECT / "Resources")
    parser.add_argument("--only", choices=("all", "quests", "activities", "banners"), default="all")
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--write", action="store_true")
    mode.add_argument("--dry-run", action="store_true")
    parser.add_argument("--allow-removed", action="store_true", help="Permit removal of missing IDs")
    args = parser.parse_args()
    root = args.resources
    if args.check:
        validate(root, {})
        print("Catalog checks passed")
        return
    with source_dir(args) as folder:
        pending = generate(Dump(folder), root, args.only)
    removed = validate(root, pending)
    for name in sorted(pending):
        old = identities((root / name).read_bytes(), name)
        new = identities(pending[name], name)
        print(f"{name:<35} {len(old):>6} -> {len(new):>6}  +{len(new.keys()-old.keys())} -{len(old.keys()-new.keys())}")
    if removed and not args.allow_removed:
        print("IDs would be removed:", ", ".join(removed))
        if args.write:
            parser.error("Check the source version before using --allow-removed")
    if args.write:
        publish(root, pending)
    print("Updated" if args.write else "Would update", len(pending), "files")


if __name__ == "__main__":
    main()
