# Grasscutter Tools
# SPDX-License-Identifier: AGPL-3.0-or-later

import importlib.util
import json
from pathlib import Path
import sys
import tempfile
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
spec = importlib.util.spec_from_file_location("avatar_catalog", Path(__file__).resolve().parents[1] / "build_avatar_catalog.py")
catalog = importlib.util.module_from_spec(spec)
spec.loader.exec_module(catalog)


class AvatarCatalogChecks(unittest.TestCase):
    def test_full_prototype_ids_cannot_alias_normal_characters(self):
        self.assertEqual([catalog.catalog_id(id) for id in [10000001, 10000002, 10000134, 11000134, 11000999]],
                         [1001, 1002, 4134, 11000134, 11000999])

    def test_formal_requires_material_reward_and_weapon_type_is_authoritative(self):
        rows = [{"id": id, "useType": "AVATAR_FORMAL", "weaponType": type, "qualityType": "QUALITY_ORANGE"}
                for id, type in [(10000002, "WEAPON_SWORD_ONE_HAND"), (10000134, "WEAPON_CROSSBOW"),
                                 (11000048, "WEAPON_BOW")]]
        traits = catalog.avatar_traits(rows, [{"id": 1002, "materialType": "MATERIAL_AVATAR"}])
        self.assertTrue(traits["1002"]["Formal"])
        self.assertFalse(traits["4134"]["Formal"])
        self.assertEqual(traits["4134"]["WeaponType"], 16)
        self.assertEqual(traits["11000048"]["WeaponType"], 15)

    def test_playable_manekins_are_formal_without_material_rewards(self):
        rows = [{"id": id, "weaponType": "WEAPON_SWORD_ONE_HAND", "qualityType": "QUALITY_ORANGE_SP"}
                for id in [10000117, 10000118, 11000117, 11000118]]
        traits = catalog.avatar_traits(rows, [])
        self.assertTrue(traits["4117"]["Formal"])
        self.assertTrue(traits["4118"]["Formal"])
        self.assertFalse(traits["11000117"]["Formal"])
        self.assertFalse(traits["11000118"]["Formal"])

    def test_import_preserves_names_and_order_and_is_repeatable(self):
        class Source:
            commit = "fixture"
            inputs = {}

            def table(self, name):
                return {"Avatar": [
                    {"id": 10000002, "nameTextMapHash": 1, "iconName": "UI_AvatarIcon_Ayaka", "weaponType": "WEAPON_SWORD_ONE_HAND", "qualityType": "QUALITY_PURPLE"},
                    {"id": 10000134, "nameTextMapHash": 2, "iconName": "UI_AvatarIcon_PlayerBoy", "weaponType": "WEAPON_CROSSBOW", "qualityType": "QUALITY_ORANGE"},
                    {"id": 11000134, "nameTextMapHash": 3, "iconName": "UI_AvatarIcon_PlayerBoy", "weaponType": "WEAPON_CROSSBOW", "qualityType": "QUALITY_ORANGE"}],
                        "Material": [{"id": 1002, "materialType": "MATERIAL_AVATAR"}],
                        "Weapon": [{"id": 10011, "weaponType": "WEAPON_CROSSBOW"}]}[name]

            def texts(self, code):
                return {"1": "Source name", "2": "Traveler", "3": "TPS prototype"}

        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            for language in catalog.LANGUAGES:
                (root / language).mkdir()
                (root / language / "Avatar.txt").write_bytes(b"\xef\xbb\xbf1002:Curated\r\n")
            (root / "Icons").mkdir()
            (root / "Icons/IconIndex.txt").write_bytes(b"Avatar/1002=UI_Curated\r\n")
            pending, report = catalog.build(Source(), root)
            for name, data in pending.items():
                (root / name).write_bytes(data)
            self.assertEqual((report["formal"], report["unofficial"]), (1, 2))
            self.assertEqual((root / "zh-cn/Avatar.txt").read_text("utf-8-sig").splitlines(),
                             ["1002:Curated", "4134:Traveler · TPS", "11000134:TPS prototype"])
            self.assertIn(b"Avatar/1002=UI_Curated\r\n", (root / "Icons/IconIndex.txt").read_bytes())
            self.assertEqual(catalog.build(Source(), root)[0], {})


if __name__ == "__main__":
    unittest.main()
