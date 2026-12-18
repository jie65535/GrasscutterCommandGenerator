"""Rebuild Viewpoints.tsv from two local snapshots. See Resources/Travel/Viewpoints.md."""
import argparse
from collections import Counter
from hashlib import sha256
import json
from math import isfinite
from pathlib import Path
import re

OUTPUT = (Path(__file__).resolve().parents[1] / "Source" / "GrasscutterTools") / "Resources" / "Travel" / "Viewpoints.tsv"
GADGET_ID = 70800028
# Use the same region names as Waypoints.tsv for maps outside Teyvat.
MAPS = {
    6: ("层岩巨渊", "層岩巨淵", "The Chasm", "Разлом"),
    101: ("远古圣山", "遠古聖山", "Ancient Sacred Mountain", "Древняя Священная гора"),
}
NUMBER = r"(-?\d+(?:\.\d+)?)"
# Read literal triples only. Never load or execute Lua.
POINT = re.compile(
    r"^\s*\{\s*config_id\s*=\s*(\d+)\s*,\s*gadget_id\s*=\s*(\d+)\s*,\s*pos\s*=\s*\{\s*"
    rf"x\s*=\s*{NUMBER}\s*,\s*y\s*=\s*{NUMBER}\s*,\s*z\s*=\s*{NUMBER}\s*\}}", re.MULTILINE)


def load(path):
    with path.open(encoding="utf-8-sig") as f:
        return json.load(f)


def position(scenes, entry):
    scene, group = entry["sceneId"], entry["groupId"]
    file = scenes / str(scene) / f"scene{scene}_group{group}.lua"
    if not file.exists():
        return None
    text = file.read_text(encoding="utf-8-sig")
    if re.findall(r"^\s*group_id\s*=\s*(\d+)\b", text, re.MULTILINE) != [str(group)]:
        raise ValueError(f"Wrong group in {file}")
    matches = [xyz for config, gadget, *xyz in POINT.findall(text)
               if int(config) == entry["configId"] and int(gadget) == entry["gadgetId"] == GADGET_ID]
    if not matches:
        return None
    if len(matches) != 1 or not all(isfinite(float(n)) for n in matches[0]):
        raise ValueError(f"Ambiguous or invalid position in {file}")
    return matches[0]


def labels(directory, keys, languages):
    result = {}
    for lang in languages:
        for prefix in ("TextMap", "TextMap_Medium"):
            table = load(directory / f"{prefix}{lang}.json")
            for key in keys:
                name = table.get(str(key))
                if name and result.setdefault(key, name) != name:
                    raise ValueError(f"Conflicting names for {key} in {lang}")
    return result


def build(game, resources):
    excel = game / "ExcelBinOutput"
    points = load(excel / "ViewCodexExcelConfigData.json")
    # City name hash field in the pinned snapshot.
    cities = {c["cityId"]: c["EADBOJNODHN"] for c in load(excel / "CityConfigData.json")}
    areas = {a["id"]: a for a in load(excel / "WorldAreaConfigData.json")}
    parents = {(a["sceneID"], a["areaID1"]): a["areaNameTextMapHash"]
               for a in areas.values() if a["areaType"] == "LEVEL_1"}
    keys = {p["nameTextMapHash"] for p in points} | set(cities.values())
    keys.update(a["areaNameTextMapHash"] for a in areas.values())
    names = [labels(game / "TextMap", keys, langs)
             for langs in (("CHS",), ("CHT",), ("EN",), ("RU_0", "RU_1"))]

    rows = []
    for point in sorted(points, key=lambda p: p["id"]):
        xyz = position(resources / "Scripts" / "Scene", point)
        if xyz is None:
            continue
        city, title = cities[point["cityId"]], point["nameTextMapHash"]
        display = [f"{language[city]} · {language[title]}" for language in names]
        area = areas[point["worldAreaId"]]
        hashes = (area["areaNameTextMapHash"], parents.get((area["sceneID"], area["areaID1"])))
        aliases = [str(point["id"])]
        aliases.extend(lang[h] for h in hashes for lang in names if h in lang)
        region = MAPS.get(point["sceneId"], [lang[city] for lang in names])
        rows.append([str(point["sceneId"]), f'v{point["id"]}', *xyz, *display, "viewpoint",
                     " ".join(dict.fromkeys(aliases)), *region])

    if len(points) != 279 or len(rows) != 159:
        raise ValueError(f"Unexpected snapshot coverage: {len(rows)} of {len(points)}")
    if any(any(not s or set(s) & set("\t\r\n") for s in row) or len(row) != 15 for row in rows):
        raise ValueError("Invalid viewpoint field")
    for column in (1, 5, 6, 7, 8):
        if len({row[column] for row in rows}) != len(rows):
            raise ValueError(f"Duplicate ID or display name in column {column + 1}")
    if len({(row[0], *map(float, row[2:5])) for row in rows}) != len(rows):
        raise ValueError("Duplicate viewpoint position")
    print(f"{len(rows)} of {len(points)} viewpoints", Counter(row[0] for row in rows))
    return "".join("\t".join(row) + "\n" for row in rows).encode("utf-8")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", type=Path, help="AnimeGameData root")
    parser.add_argument("resources", type=Path, help="AstaPS-Resource root")
    parser.add_argument("--check", action="store_true", help="Compare against the tracked TSV without writing")
    args = parser.parse_args()
    data = build(args.game, args.resources)
    print(sha256(data).hexdigest())
    if args.check:
        if data != OUTPUT.read_bytes().replace(b"\r\n", b"\n"):
            raise SystemExit(f"Generated data differs from {OUTPUT}")
    else:
        OUTPUT.write_bytes(data)
