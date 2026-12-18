"""Build Resources/Travel/Waypoints.tsv. See Waypoints.md for sources and format."""
import argparse
from collections import Counter, defaultdict
from hashlib import sha256
import json
from math import atan2, isfinite, pi
from pathlib import Path
from urllib.request import urlopen

PROJECT = (Path(__file__).resolve().parents[1] / "Source" / "GrasscutterTools")
TRAVEL = PROJECT / "Resources" / "Travel"
BETTER = "https://raw.githubusercontent.com/babalae/better-genshin-impact/0e0e48111c1fdc0ba6b9b77b8d3edd5507d97578/BetterGenshinImpact/GameTask/AutoTrackPath/Assets/tp.json"
GAME = "https://raw.githubusercontent.com/DimbreathBot/AnimeGameData/ea9e30934a772cd8c63c4dd7ddb5620e2f63ab72/"
TP_HASH = "47c50e0dd170937093b610e4eedbc967661317af052b1307b60c9192e013c6c3"
KINDS = {
    "TeleportWaypoint": "waypoint", "Goddess": "statue",
    "BlessDomain": "domain", "MasteryDomain": "domain", "ForgeryDomain": "domain",
    "TrounceDomain": "domain", "OneTimeDomain": "domain",
    "Other": "special", "NodKraiMeetingPoint": "special",
    "NatlanObsidianTotemPole": "special", "Novokitezhgrad": "special",
}
COMPASS = [
    "北 东北 东 东南 南 西南 西 西北".split(),
    "北 東北 東 東南 南 西南 西 西北".split(),
    "N NE E SE S SW W NW".split(),
    "С СВ В ЮВ Ю ЮЗ З СЗ".split(),
]

# Short community labels which have no standalone entry in the game text map.
EXTRA = {
    "提瓦特大陆": ("提瓦特大陸", "Teyvat", "Тейват"),
    "旧窟暗道": ("舊窟暗道", "Old cave passage", "Старый подземный проход"),
    "赤王陵东部": ("赤王陵東部", "East of the Mausoleum", "Восток гробницы"),
    "赤王陵西北": ("赤王陵西北", "Northwest of the Mausoleum", "Северо-запад гробницы"),
    "赤王陵西南": ("赤王陵西南", "Southwest of the Mausoleum", "Юго-запад гробницы"),
    "居尔城墟神殿": ("居爾城墟神殿", "Temple of Gurabad", "Храм Гюрабада"),
    "圣途试炼遗迹": ("聖途試煉遺跡", "Sacred trial ruins", "Руины священного испытания"),
    "火榴树根系": ("火榴樹根系", "Flamegranate roots", "Корни огненного граната"),
    "水下城墟": ("水下城墟", "Underwater ruins", "Подводные руины"),
    "曜石图腾柱": ("曜石圖騰柱", "Obsidian Totem Pole", "Обсидиановый тотем"),
    "岩窟区域": ("岩窟區域", "Caves", "Пещеры"),
    "岩窟下层": ("岩窟下層", "Lower cave", "Нижняя пещера"),
    "岩窟中层": ("岩窟中層", "Middle cave", "Средняя пещера"),
    "入口长廊": ("入口長廊", "Entrance corridor", "Входной коридор"),
    "分道誓约之地": ("分道誓約之地", "Oath of parting", "Место клятвы прощания"),
    "地下区域": ("地下區域", "Underground", "Подземелье"),
    "中心区域": ("中心區域", "Center", "Центр"),
    "温热洞窟": ("溫熱洞窟", "Warm cave", "Тёплая пещера"),
    "上层": ("上層", "Upper level", "Верхний ярус"),
    "中层": ("中層", "Middle level", "Средний ярус"),
    "下层": ("下層", "Lower level", "Нижний ярус"),
}


def load(cache, name, path=None):
    file = cache / name
    if not file.exists():
        with urlopen(GAME + path if path else BETTER, timeout=120) as response:
            data = response.read()
        json.loads(data)
        file.write_bytes(data)
    data = file.read_bytes()
    if name == "tp.json" and sha256(data).hexdigest() != TP_HASH:
        raise ValueError("Unexpected BetterGI snapshot")
    return json.loads(data)


def translations(cache, names):
    def text(code):
        return load(cache, f"medium{code}.json", f"TextMap/TextMap_Medium{code}.json")

    chs = text("CHS")
    tables = [text("CHT"), text("EN"), text("RU_0") | text("RU_1")]
    lookup = {k: (k, *v) for k, v in EXTRA.items()}
    parts = names | {part for name in names for part in name.split("·")}
    for key, value in chs.items():
        if value not in parts or value in EXTRA:
            continue
        words = (value, *(table[key] for table in tables))
        # Select singular waypoint/statue labels and the short area name.
        if value not in lookup or len(words[2]) < len(lookup[value][2]):
            lookup[value] = words
    for name in sorted(names - lookup.keys()):
        words = [lookup[part] for part in name.split("·")]
        lookup[name] = tuple(("·" if i < 2 else " · ").join(parts) for i, parts in enumerate(zip(*words)))
    lookup["蒙德城"] = ("蒙德城", "蒙德城", "City of Mondstadt", "Город Мондштадт")
    return lookup


def distinguish(rows, column):
    # On Teyvat, +X is north and +Z is west. Compare only like-named pins
    # on the same floor. Do not assume that interior scenes have the same axes.
    groups = defaultdict(list)
    for row in rows:
        groups[row[column]].append(row)
    for group in groups.values():
        if len(group) < 2:
            continue
        if all(row[0] == "3" for row in group):
            x, z = (sum(float(row[i]) for row in group) / len(group) for i in (2, 4))
            for row in group:
                angle = atan2(z - float(row[4]), float(row[2]) - x)
                row[column] += " · " + COMPASS[column - 5][round(angle * 4 / pi) % 8]
        counts = Counter(row[column] for row in group)
        for row in group:
            if counts[row[column]] > 1:
                row[column] += " #" + row[1]
    if len({row[column] for row in rows}) != len(rows):
        raise ValueError("Ambiguous display names")


def build(cache):
    maps = load(cache, "tp.json")["data"]
    names = {area["description"] for area in maps}
    for area in maps:
        for point in area["points"]:
            names.update([point["name"], point["country"], *point["areas"]])
    labels = translations(cache, names)

    def index(table, key):
        rows = load(cache, table + ".json", f"ExcelBinOutput/{table}.json")
        return {row["id"]: row[key] for row in rows if key in row}

    # These three field names apply to the pinned 7.3 snapshot only.
    layers = index("MapLayerExcelConfigData", "BPLPDAFBPCN")
    floors = index("MapLayerFloorExcelConfigData", "PNGNFMNDEEO")
    rows = []
    for area in maps:
        scene = area["sceneId"]
        data = load(cache, f"point{scene}.json", f"BinOutput/Scene/Point/scene{scene}_point.json")["points"]
        for point in area["points"]:
            pid = point["id"]
            record = data[str(pid)]
            pos = point["tranPosition"]
            if not all(map(isfinite, pos)) or pos != [record["tranPos"].get(axis, 0) for axis in "xyz"]:
                raise ValueError(f"Unexpected landing at {scene}/{pid}")
            kind = KINDS[point["type"]]
            layer = record.get("FPCEKHEBKCO")
            floor = floors[layers[layer]] if layer is not None else 0
            suffix = f" B{-floor}" if floor < 0 else f" {floor}F" if floor else ""
            location = point["areas"][-1]
            region = point["country"] if scene == 3 else area["description"]
            title = location if kind == "waypoint" else point["name"]
            prefix = region if kind != "statue" or region == location else location
            display = [(" · ".join(dict.fromkeys((left, right))) + suffix)
                       for left, right in zip(labels[prefix], labels[title])]
            aliases = [point["name"], point["type"], area["mapName"]]
            for name in [area["description"], point["country"], *point["areas"], point["name"]]:
                aliases.extend(labels[name])
            if floor < 0 or scene == 6:
                aliases.extend(("地下", "地下層", "underground", "подземный"))
            # Match the short region name used in Landmarks.tsv for the underground mines.
            regions = ("层岩巨渊", "層岩巨淵", "The Chasm", "Разлом") if scene == 6 else labels[region]
            rows.append([str(scene), str(pid), *map(str, pos), *display, kind, " ".join(dict.fromkeys(aliases)), *regions])

    for column in range(5, 9):
        distinguish(rows, column)
    regions_by_id = {tuple(row[:2]): row[11:] for row in rows}
    if len(rows) != 980 or len(regions_by_id) != len(rows) or any(len({r[i] for r in rows}) != 14 for i in range(11, 15)):
        raise ValueError("Unexpected waypoint or region count")
    for line in (TRAVEL / "Landmarks.tsv").read_text("utf-8").splitlines():
        entry = line.split("\t")
        if regions_by_id.get(tuple(entry[:2])) != [name.partition(" · ")[0] for name in entry[5:9]]:
            raise ValueError("Missing featured location or inconsistent region: " + entry[5])
    if any(len(row) != 15 or any(not s or set(s) & set("\t\r\n") for s in row) for row in rows):
        raise ValueError("Invalid waypoint field")
    print(len(rows), Counter(row[9] for row in rows))
    return "".join("\t".join(row) + "\n" for row in rows).encode("utf-8")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("cache", nargs="?", type=Path, default=PROJECT / "obj" / "Waypoints")
    args = parser.parse_args()
    args.cache.mkdir(parents=True, exist_ok=True)
    (TRAVEL / "Waypoints.tsv").write_bytes(build(args.cache))
