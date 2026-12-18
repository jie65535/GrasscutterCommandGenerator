# Grasscutter Tools
# SPDX-License-Identifier: AGPL-3.0-or-later

import json
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import catalogs
import update_resources as update


class ResourceUpdates(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.output = self.root / "Resources"
        for lang, code in update.LANGUAGES.items():
            directory = self.output / lang
            directory.mkdir(parents=True)
            for kind in (*catalogs.TABLES, "Quest"):
                (directory / (kind + ".txt")).write_bytes(b"1:Curated\r\n")
            self.dump("TextMap/TextMap" + code + "_0", {"1": "Title"})
            self.dump("TextMap/TextMap_Medium" + code, {"2": code})
        self.dump("ExcelBinOutput/ChapterExcelConfigData", [{"id": 7}])
        self.dump("ExcelBinOutput/MainQuestExcelConfigData", [{"id": 42, "titleTextMapHash": 1}])
        self.dump("ExcelBinOutput/QuestExcelConfigData",
                  [{"mainId": 42, "subId": 4201, "stepDescTextMapHash": 2}])

    def dump(self, name, obj):
        path = self.root / (name + ".json")
        path.parent.mkdir(exist_ok=True, parents=True)
        path.write_text(json.dumps(obj), encoding="utf-8")

    def test_excel_only_dump_preserves_curated_ids_and_reads_split_maps(self):
        pending = update.generate(update.Dump(self.root), self.output, "quests")
        self.assertEqual(update.validate(self.output, pending), [])
        for lang, code in update.LANGUAGES.items():
            self.assertEqual(pending[lang + "/Quest.txt"], f"1:Curated\r\n4201:Title - {code}\r\n".encode())
        update.publish(self.output, pending)
        self.assertFalse(update.generate(update.Dump(self.root), self.output, "quests"))

    def test_git_input_and_dry_run(self):
        def git(*args):
            subprocess.run(["git", "-C", str(self.root), *args], check=True, capture_output=True)
        git("init", "-b", "sample")
        git("add", "ExcelBinOutput", "TextMap")
        git("-c", "user.name=Test", "-c", "user.email=test@example.invalid",
            "-c", "commit.gpgSign=false", "commit", "-m", "Fixture")
        subprocess.run([sys.executable, update.__file__, "--remote", str(self.root), "--branch", "sample",
                        "--resources", str(self.output), "--only", "quests"], check=True, capture_output=True)
        self.assertEqual((self.output / "zh-cn/Quest.txt").read_bytes(), b"1:Curated\r\n")

    def test_malformed_bin_does_not_fall_back_to_excel(self):
        self.dump("BinOutput/Quest/hashed", {"id": 42, "subQuests": [{"subId": 1, "mainId": 43}]})
        with self.assertRaises(ValueError):
            update.generate(update.Dump(self.root), self.output, "quests")

    def test_changed_language_and_duplicate_ids_rejected(self):
        for data in (b"1:a\n1:b\n", b"2:other\n", b""):
            with self.assertRaises(ValueError):
                update.validate(self.output, {"ru-ru/Avatar.txt": data})

    def test_removed_ids_reported_even_when_languages_match(self):
        removed = update.validate(self.output, {k + "/Item.txt": b"2:Other\n" for k in update.LANGUAGES})
        self.assertEqual(len(removed), 4)

    def test_rollback_after_second_replace_fails(self):
        replace = Path.replace
        paths = ["zh-cn/Avatar.txt", "en-us/Avatar.txt"]

        def fail_second(path, destination):
            if path.name == "1.new":
                raise PermissionError
            return replace(path, destination)

        with patch.object(Path, "replace", fail_second), self.assertRaises(PermissionError):
            update.publish(self.output, dict.fromkeys(paths, b"2:changed\n"))
        for name in paths:
            self.assertEqual((self.output / name).read_bytes(), b"1:Curated\r\n")

    def test_activity_groups_and_custom_names(self):
        activity = self.output / "zh-cn/Activity.txt"
        activity.write_text("// Story\n1:Custom\n// New\n3:Old\n", encoding="utf-8")
        self.assertEqual(list(catalogs.activities(activity, {1: "New", 2: "Added"}, True)),
                         ["// Story", "1:Custom", "// New", "2:Added", "3:Old"])

    def test_weather_and_banner_titles(self):
        rows = [{"sceneID": 3, "areaID": i, "profileName": "folder/ESP_A"} for i in (1, 2)]
        self.assertEqual(list(catalogs.weather(rows, ["// 3", "1:Curated"])), ["// 3", "1:Curated", "2:A"])
        manual = [{"textMapContentTextMapHash": 3, "textMapId": "UI_GACHA_SHOW_PANEL_7_TITLE"}]
        self.assertEqual(list(catalogs.banners(manual, {"3": "<color>Banner</color>"})), ["7:Banner"])
