# Grasscutter Tools
# SPDX-License-Identifier: AGPL-3.0-or-later

import copy
from pathlib import Path
import sys
import tempfile
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import build_quest_catalog as catalog


class FixtureSource:
    commit = "fixture"

    def __init__(self):
        self.files = {"BinOutput/Quest/70666845680362270.json": {
            "id": 42, "chapterId": 1706, "titleTextMapHash": 1,
            "subQuests": [{"subId": 4201, "mainId": 42, "descTextMapHash": 2},
                          {"subId": 4202, "mainId": 42, "descTextMapHash": 2}]}}
        self.blobs = self.files
        self.inputs = {}
        self.tables = {"Chapter": [{"id": 1706, "chapterTitleTextMapHash": 3}],
                       "MainQuest": [{"id": 44, "titleTextMapHash": 1}],
                       "Quest": [{"subId": 4401, "mainId": 44, "descTextMapHash": 2},
                                 {"subId": 4202, "mainId": 42, "stepDescTextMapHash": 99}]}

    def read(self, name):
        self.inputs[name] = {"git_blob": "fixture"}
        return self.files[name]

    def table(self, name):
        return self.tables[name]

    def texts(self, code):
        return {"1": "Title", "2": "Short objective - suffix", "3": "Chapter", "99": "Wrong long text"}


class QuestCatalogChecks(unittest.TestCase):
    def test_merge_covers_bin_only_excel_only_and_historical_ids(self):
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            original = b"\xef\xbb\xbf// Curated\r\n21:Historical\r\n4201:Custom title - ???\r\n"
            for language in catalog.LANGUAGES:
                (root / language).mkdir()
                (root / language / "Quest.txt").write_bytes(original)
            changes, report = catalog.build(FixtureSource(), root)
            self.assertEqual(report["source_subquests"], 3)
            for name, data in changes.items():
                text = data.decode("utf-8-sig")
                self.assertTrue(text.startswith("// Curated\r\n21:Historical\r\n"))
                self.assertIn("4201:Custom title - Short objective - suffix\r\n", text)
                self.assertIn("4202:Chapter · Title - Short objective - suffix\r\n", text)
                self.assertIn("4401:Title - Short objective - suffix\r\n", text)
                self.assertNotIn("Wrong long text", text)
                (root / name).write_bytes(data)
            self.assertEqual(catalog.build(FixtureSource(), root)[0], {})

    def test_conflicting_parent_and_duplicate_subquest_are_rejected(self):
        for bad in ({"subId": 4201, "mainId": 42}, {"subId": 4301, "mainId": 99}):
            source = FixtureSource()
            next(iter(source.files.values()))["subQuests"].append(bad)
            with self.assertRaises(ValueError):
                catalog.load_quests(source)

    def test_duplicate_parent_is_rejected(self):
        source = FixtureSource()
        source.files["BinOutput/Quest/alias.json"] = copy.deepcopy(next(iter(source.files.values())))
        with self.assertRaises(ValueError):
            catalog.load_quests(source)

    def test_excel_alone_cannot_claim_complete_coverage(self):
        source = FixtureSource()
        source.files.clear()
        with self.assertRaises(ValueError):
            catalog.load_quests(source)

    def test_fill_preserves_valid_fields_and_unknown_hashes(self):
        fill = catalog.fill_quest
        self.assertEqual(fill("[N/A] 9 - Objective - suffix", "Title", "Other"), "Title - Objective - suffix")
        self.assertEqual(fill("??? - [N/A] 7", "Title", "Short"), "Title - Short")
        self.assertEqual(fill("[N/A] 9 - [N/A] 8", "[N/A] 0", "???"), "[N/A] 9 - [N/A] 8")
        self.assertEqual(fill("[CHS] - 中文 - Old objective", "Title", "New", "中文"), "Title - Old objective")
        # Equal Chinese labels can have different hashes and translations.
        self.assertEqual(fill("Title - [CHS] - 隐藏", "Title", "[CHS] - 隐藏", "隐藏", "隐藏"),
                         "Title - [CHS] - 隐藏")
        self.assertEqual(fill("[CHS] - 隐藏 - Objective", "[CHS] - 隐藏", "Objective", "隐藏", "隐藏"),
                         "[CHS] - 隐藏 - Objective")


if __name__ == "__main__":
    unittest.main()
