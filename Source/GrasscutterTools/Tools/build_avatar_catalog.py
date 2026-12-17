"""Import every avatar and authoritative weapon family from the pinned release data."""
# Grasscutter Tools
# SPDX-License-Identifier: AGPL-3.0-or-later

import argparse
import json
from pathlib import Path

from supplement_game_resources import COMMIT, LANGUAGES, PROJECT, UPSTREAM, Resource, Source, label

WEAPON_TYPES = {"WEAPON_SWORD_ONE_HAND": 11, "WEAPON_CLAYMORE": 12,
                "WEAPON_POLE": 13, "WEAPON_CATALYST": 14, "WEAPON_BOW": 15,
                "WEAPON_CROSSBOW": 16}

# The playable Manekin and Manekina have no MATERIAL_AVATAR acquisition item.
OFFICIAL_WITHOUT_REWARD = {10000117, 10000118}


def catalog_id(full):
    if 10000001 <= full <= 10000099:
        return full - 10000000 + 1000
    if 10000100 <= full <= 10000999:
        return full - 10000000 + 4000
    return full


def avatar_traits(avatars, materials):
    # A normal obtainable character has a MATERIAL_AVATAR reward. Test, trial,
    # TPS and other prototypes also say AVATAR_FORMAL, so useType alone is insufficient.
    rewards = {r["id"] for r in materials if r.get("materialType") == "MATERIAL_AVATAR"}
    return {str(catalog_id(row["id"])): {
        "FullId": row["id"], "Formal": catalog_id(row["id"]) in rewards or row["id"] in OFFICIAL_WITHOUT_REWARD,
        "WeaponType": WEAPON_TYPES[row["weaponType"]],
        "Stars": {"QUALITY_PURPLE": 4, "QUALITY_ORANGE": 5,
                  "QUALITY_ORANGE_SP": 5}[row["qualityType"]]
    } for row in avatars}


def build(source, resources):
    avatars = source.table("Avatar")
    weapons = source.table("Weapon")
    traits = avatar_traits(avatars, source.table("Material"))
    assert len(traits) == len(avatars), "Duplicate avatar IDs"
    pending = {}
    chinese = source.texts("CHS")
    for language, code in LANGUAGES.items():
        texts = chinese if code == "CHS" else source.texts(code)
        resource = Resource(resources / language / "Avatar.txt")
        existing = {id: (pos, name) for pos, _, id, name in resource.rows}
        for row in avatars:
            id = catalog_id(row["id"])
            key = str(row.get("nameTextMapHash", 0))
            name = label(texts.get(key)) or ("[CHS] " + label(chinese[key]) if label(chinese.get(key)) else f"[N/A] {key}")
            # The two active TPS avatars share the ordinary Traveler name.
            # Make their special family searchable while keeping curated labels.
            old_name = name
            if row["weaponType"] == "WEAPON_CROSSBOW" and "TPS" not in name.upper():
                name += " · TPS"
            if id in existing:
                pos, old = existing[id]
                if old == old_name and name != old:
                    resource.lines[pos] = f"{id}:{name}"
                continue
            resource.lines.append(f"{id}:{name}")
        data = resource.bytes()
        if data != resource.original:
            pending[f"{language}/Avatar.txt"] = data
    index = resources / "Icons/IconIndex.txt"
    original = index.read_bytes()
    entries = {line.split("=", 1)[0] for line in original.decode("ascii").splitlines()}
    extra = [f"Avatar/{catalog_id(r['id'])}={r['iconName']}" for r in avatars
             if f"Avatar/{catalog_id(r['id'])}" not in entries and r.get("iconName")]
    if extra:
        newline = b"\r\n" if b"\r\n" in original else b"\n"
        pending["Icons/IconIndex.txt"] = original.rstrip(b"\r\n") + newline + newline.join(s.encode("ascii") for s in extra) + newline
    metadata = {"Avatars": traits, "Weapons": {str(w["id"]): WEAPON_TYPES[w["weaponType"]] for w in weapons}}
    report = {"repository": UPSTREAM, "commit": source.commit, "inputs": dict(sorted(source.inputs.items())),
              "avatars": len(avatars), "formal": sum(t["Formal"] for t in traits.values()),
              "unofficial": sum(not t["Formal"] for t in traits.values()), "weapons": len(weapons),
              "weapon_types": WEAPON_TYPES}
    for name, obj in [("CatalogTraits.json", metadata), ("AvatarCatalogSupplement.json", report)]:
        data = (json.dumps(obj, ensure_ascii=False, indent=2) + "\n").encode("utf-8")
        if not (resources / name).exists() or (resources / name).read_bytes() != data:
            pending[name] = data
    return pending, report


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path)
    parser.add_argument("--resources", type=Path, default=PROJECT / "Resources")
    parser.add_argument("--expected-commit", default=COMMIT)
    parser.add_argument("--write", action="store_true")
    args = parser.parse_args()
    pending, report = build(Source(args.source, args.expected_commit), args.resources)
    if args.write:
        for name, data in pending.items():
            (args.resources / name).write_bytes(data)
    print(json.dumps({"files": len(pending), **{k: report[k] for k in ("avatars", "formal", "unofficial", "weapons")}}))


if __name__ == "__main__":
    main()
