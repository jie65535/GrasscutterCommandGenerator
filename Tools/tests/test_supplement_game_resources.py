# Grasscutter Tools
# SPDX-License-Identifier: AGPL-3.0-or-later

import importlib.util
from pathlib import Path
import tempfile
import unittest

spec = importlib.util.spec_from_file_location("supplement", Path(__file__).resolve().parents[1] / "supplement_game_resources.py")
supplement = importlib.util.module_from_spec(spec)
spec.loader.exec_module(supplement)


class SupplementChecks(unittest.TestCase):
    def setUp(self):
        self.text = {"1": "Title", "2": "Objective - keep this suffix", "3": "Localized name",
                     "4": "line1\nline2", "5": "a//b"}
        self.chinese = {"3": "中文"}

    def repair(self, text, hashes=(), linked=False):
        return supplement.repair_name(text, self.text, self.chinese, hashes, linked)

    def test_curated_and_unknown_names_survive(self):
        self.assertEqual(self.repair("Curated - objective", [1, 2], True), "Curated - objective")
        self.assertEqual(self.repair("[N/A] 9 - objective - keep", [1, 2]), "[N/A] 9 - objective - keep")

    def test_only_missing_quest_fields_change(self):
        self.assertEqual(self.repair("[N/A] 1 - [N/A] 2"), "Title - Objective - keep this suffix")
        self.assertEqual(self.repair("Old title - [N/A] 2"), "Old title - Objective - keep this suffix")

    def test_linked_name_retains_internal_variant_alias(self):
        self.assertEqual(self.repair("Variant_NoAI - [N/A] 9", [9, 3], True), "Variant_NoAI - Localized name")
        self.assertEqual(self.repair("[N/A] 9", [9, 3], True), "Localized name")

    def test_localized_fallback_keeps_objective(self):
        self.assertEqual(self.repair("[CHS] - 中文 - objective", [3]), "Localized name - objective")

    def test_names_cannot_break_table_structure(self):
        self.assertEqual(self.repair("[N/A] 4"), "line1 line2")
        self.assertEqual(self.repair("[N/A] 5"), "[N/A] 5")

    def test_resource_preserves_encoding_order_and_newlines(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "Fixture.txt"
            for bom in (b"", b"\xef\xbb\xbf"):
                for newline in (b"\n", b"\r\n"):
                    data = bom + newline.join([b"// Group", b"20:Curated", b"10:[N/A] 9", b""])
                    path.write_bytes(data)
                    resource = supplement.Resource(path)
                    self.assertEqual(resource.bytes(), data)
                    self.assertEqual([r[2] for r in resource.rows], [20, 10])
                    self.assertEqual(resource.rows[0][1], "Group")


if __name__ == "__main__":
    unittest.main()
