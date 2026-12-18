"""Generate game tables from a dump and the project's curated names."""
# Grasscutter Tools
# SPDX-License-Identifier: AGPL-3.0-or-later

import json
import re
from collections import defaultdict
from pathlib import Path

from supplement_game_resources import ILLEGAL_MATERIALS, ILLEGAL_WEAPONS, LANGUAGES, label

CATEGORIES = json.loads(Path(__file__).with_name("categories.json").read_bytes())
TABLES = ("Achievement", "Artifact", "ArtifactCat", "Avatar", "Dungeon", "Gadget",
          "Item", "Monsters", "Scene", "Cutscene", "Weapon", "Activity", "GachaBannerTitle")


def grouped(rows, key):
    result = defaultdict(list)
    for row in rows:
        result[row.get(key)].append(row)
    return result


def existing(path):
    """Keep the first colon only as the delimiter. Activity IDs can repeat across groups."""
    result = {}
    for line in path.read_text(encoding="utf-8-sig").splitlines():
        key, sep, name = line.partition(":")
        if sep and key.isdigit() and name != "???":
            result[int(key)] = name
    return result


def weather(rows, previous=()):
    groups = defaultdict(dict)
    scene = None
    for line in previous:
        if line.startswith("//"):
            scene = int(line[2:])
            groups[scene] = {}
        elif line.strip():
            key, name = line.split(":", 1)
            groups[scene][int(key)] = name
    by_scene = grouped(rows, "sceneID")
    for scene in (by_scene if groups else sorted(by_scene)):
        for row in by_scene[scene]:
            area = row["areaID"]
            name = row.get("profileName", "").split("/")[-1].replace("ESP_", "")
            groups[scene].setdefault(area, name if name.strip() else str(area))
    for scene, areas in groups.items():
        yield f"// {scene}"
        for key, name in areas.items():
            yield f"{key}:{name}"


def activities(path, names, chinese):
    old = existing(path)
    used = set()
    new = False
    for line in path.read_text(encoding="utf-8-sig").splitlines():
        if line.startswith("//"):
            new = line[2:].strip() == "New"
            if not new:
                yield line
        elif line.strip() and not new:
            key, original = line.split(":", 1)
            used.add(int(key))
            translated = names.get(int(key))
            if chinese or not translated or translated.startswith("[N/A]"):
                translated = original
            yield f"{key}:{translated}"
    pending = sorted((old.keys() | names.keys()) - used)
    if pending:
        yield "// New"
        for key in pending:
            name = names.get(key)
            if not name or name.startswith("[N/A]"):
                name = old.get(key, name)
            yield f"{key}:{name}"


def banners(rows, texts):
    manual = {str(row.get("textMapContentTextMapHash", 0)): row["textMapId"] for row in rows}
    for key, tag in manual.items():
        match = re.search(r"UI_GACHA_SHOW_PANEL_([^_]+?)_TITLE", tag)
        if match:
            title = re.sub(r"<[^>]+>", "", texts[key])
            yield f"{match[1]}:{title}"


def items(materials, furniture, music, name, category):
    for kind, group in grouped(materials, "itemType").items():
        yield "// " + category("ItemType", kind)
        if kind == "ITEM_MATERIAL":
            groups = grouped(group, "materialType")
            groups.pop("MATERIAL_NONE", None)
            groups = sorted(groups.items(), key=lambda pair: sum(r["id"] for r in pair[1]) / len(pair[1]))
        else:
            groups = [(None, group)]
        for subtype, rows in groups:
            if kind == "ITEM_MATERIAL":
                yield "// " + category("MaterialType", subtype)
            for row in rows:
                title = name(row)
                if subtype == "MATERIAL_BGM":
                    key = int(row["itemUse"][0]["useParam"][0])
                    title += " - " + music.get(key, "")
                yield f"{row['id']}:{title}"
            yield ""
    yield "// " + category("ItemType", "ITEM_FURNITURE")
    for row in furniture:
        yield f"{row['id']}:{name(row)}"


def generate(source, resources, save, only):
    table = source.table
    chinese = source.texts("CHS")
    if only == "all":
        materials = {r["id"]: r for r in table("Material") if r["id"] not in ILLEGAL_MATERIALS}
        avatars = [r for r in materials.values() if r.get("materialType") == "MATERIAL_AVATAR"]
        weapons = [r for r in table("Weapon") if r["id"] not in ILLEGAL_WEAPONS]
        relics = sorted((r for r in table("Reliquary") if r["id"] not in (20002, 20004)
                         and not 23300 <= r["id"] <= 24825), key=lambda r: r["id"])
        affixes = {r["id"]: r for r in table("EquipAffix") if not r.get("level") and r.get("nameTextMapHash")}
        furniture = table("HomeWorldFurniture")
        linked = {}
        for row in table("Gather"):
            if row.get("itemId") in materials:
                linked.setdefault(row.get("gadgetId"), materials[row["itemId"]])
        for row in furniture:
            for key in row.get("furnitureGadgetID", []):
                if key:
                    linked.setdefault(key, row)
        descriptions = {r["id"]: r for r in table("MonsterDescribe")}
        monsters = grouped(sorted(table("Monster"), key=lambda r: r["id"]), "type")
        gadgets = grouped(sorted(table("Gadget"), key=lambda r: r["id"]), "type")
        dungeons = {r.get("sceneId"): r for r in table("Dungeon")}
        quality = {"QUALITY_PURPLE": 4, "QUALITY_ORANGE": 5, "QUALITY_ORANGE_SP": 5}
        stars = {r["id"]: r["qualityType"] for r in table("Avatar") if 10000002 <= r["id"] < 11000000}
        colors = []
        for row in avatars:
            key = row["id"]
            colors.append(f"{key}:{quality[stars[10000000 + key % 1000]]}")
        save("AvatarColor.txt", colors)
        save("WeaponColor.txt", (f"{r['id']}:" + ("yellow" if r["rankLevel"] >= 5 else
                                "purple" if r["rankLevel"] >= 4 else "blue") for r in weapons))
        tags = []
        for scene, group in grouped(table("SceneTagConfigData"), "sceneId").items():
            tags.append(f"// {scene}")
            for row in group:
                tags.append(f"{row['id']}:{row['sceneTagName']}" + (" (Default)" if row.get("isDefaultValid") else ""))
        save("SceneTag.txt", tags)
        save("Weather.txt", weather(table("Weather")))

    for lang, code in LANGUAGES.items():
        print("Generating", lang, flush=True)
        texts = chinese if code == "CHS" else source.texts(code)
        directory = resources / lang
        zh = lang.startswith("zh")

        def lookup(key):
            key = str(key or 0)
            return label(texts.get(key)) or ("[CHS] - " + label(chinese[key]) if label(chinese.get(key)) else None)

        def text(key):
            return lookup(key) or f"[N/A] {key or 0}"

        def name(row):
            return text(row.get("nameTextMapHash"))

        def category(group, key):
            if key is None:
                key = "Deprecated" if group == "GadgetType" else "Unknown"
            titles = CATEGORIES.get(group + ("CHS" if zh else "EN"), {})
            return titles.get(key, key[9:].replace("_", " ").title() if key.startswith("MATERIAL_") else key)

        def write(kind, lines):
            save(f"{lang}/{kind}.txt", lines)

        if only in ("all", "activities"):
            values = {r["activityId"]: name(r) for r in table("NewActivity")}
            write("Activity", activities(directory / "Activity.txt", values, lang == "zh-cn"))
        if only in ("all", "banners"):
            write("GachaBannerTitle", banners(table("ManualTextMapConfigData"), texts))
        if only != "all":
            continue
        if lang in ("zh-cn", "en-us"):
            previous = (directory / "Weather.txt").read_text(encoding="utf-8-sig").splitlines()
            write("Weather", weather(table("Weather"), previous))

        write("Achievement", (f"{r['id']}:{text(r.get('titleTextMapHash'))} - {text(r.get('descTextMapHash'))}"
                              for r in table("Achievement") if not r.get("isDisuse")))
        for kind, rows in (("Artifact", relics), ("Avatar", avatars), ("Weapon", weapons)):
            write(kind, (f"{r['id']}:{name(r)}" for r in rows))

        old = existing(directory / "ArtifactCat.txt")
        sets = []
        for row in table("ReliquarySet"):
            if row.get("containsList"):
                key = row["containsList"][0] // 1000
                title = lookup(affixes.get(row.get("equipAffixId"), {}).get("nameTextMapHash")) or old.get(key)
                if title:
                    sets.append(f"{key}:{title}")
        write("ArtifactCat", sets)

        old = existing(directory / "Dungeon.txt")
        write("Dungeon", (f"{r['id']}:" + (lookup(r.get("nameTextMapHash")) or old.get(r["id"]) or name(r))
                          for r in table("Dungeon")))
        old = existing(directory / "Scene.txt")
        scenes = []
        for row in sorted(table("Scene"), key=lambda r: r["id"]):
            key = row["id"]
            title = lookup(dungeons.get(key, row).get("nameTextMapHash")) or old.get(key) or row.get("scriptData")
            scenes.append(f"{key}:" + (title or f"{row['type']} {key}"))
        write("Scene", scenes)
        old = existing(directory / "Cutscene.txt")
        write("Cutscene", (f"{r['id']}:" + (old.get(r["id"]) or r["path"].split("/", 1)[-1])
                           for r in table("Cutscene")))

        old = existing(directory / "Gadget.txt")
        lines = []
        for kind, rows in gadgets.items():
            lines.append("// " + category("GadgetType", kind))
            for row in rows:
                key = row["id"]
                title = old.get(key) if zh else None
                if not title or title.startswith("[N/A]"):
                    title = (lookup(row.get("nameTextMapHash")) or lookup(row.get("interactNameTextMapHash"))
                             or lookup(linked.get(key, {}).get("nameTextMapHash")) or row.get("jsonName")
                             or old.get(key) or text(row.get("interactNameTextMapHash")))
                lines.append(f"{key}:{title}")
            lines.append("")
        write("Gadget", lines)
        music = {r["bgmID"]: text(r.get("bgmNameTextMapHash")) for r in table("HomeWorldBgm")}
        write("Item", items(list(materials.values()), furniture, music, name, category))

        old = existing(directory / "Monsters.txt")
        lines = []
        order = list(CATEGORIES["MonsterTypeEN"])
        for kind in sorted(monsters, key=lambda k: order.index(k) if k in order else len(order)):
            lines.append("// " + category("MonsterType", kind))
            for row in monsters[kind]:
                key = row["id"]
                title = lookup(row.get("nameTextMapHash")) or old.get(key)
                if not title or "[N/A]" in title:
                    desc = descriptions.get(row.get("describeId"), {})
                    linked_name = lookup(desc.get("nameTextMapHash"))
                    if not title or linked_name:
                        title = row.get("monsterName", "") + " - " + (linked_name or name(row))
                lines.append(f"{key}:{title}")
            lines.append("")
        write("Monsters", lines)
