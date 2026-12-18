"""Rebuild the event-wish roster index from pinned public snapshots."""
import argparse
from collections import Counter
from hashlib import sha256
from html import unescape
import json
from pathlib import Path
import re
from urllib.request import urlopen

ROOT = (Path(__file__).resolve().parents[1] / "Source" / "GrasscutterTools")
RES = ROOT / "Resources"
RAW = "https://raw.githubusercontent.com/"
POINT = RAW + "GachaPoint/GachaPoint-Data/fccf04ebfb13336d4afcc2b5eca92cf270cda38b/"
ORDER = RAW + "Altermoe/dsh-gacha-hub/9184f7ed52dd1ea3baecbbc2ca0d8435053678cc/assets/banners/"
SOURCES = {
    "banners_schedule.json": (POINT, "de84ac7c03815a2d00f4541df82216c037fc4e0a44ec9b724d7ef1b8470347f8"),
    "weapon_banners.json": (POINT, "f9855466d812ec891cea1e264c095063cea448eae5c3f7ed5555343448da7ac9"),
    "genshin.json": (ORDER, "f8f139b134425e94297f336851bac782a0b2b1373c13d4ba24f8fff9141e7bad"),
}
YATTA = "https://gi.yatta.moe/assets/data/event.json"
# Explicit pairs from the four version-specific Grasscutter_Banners files,
# in 301, 400, 302 order. Never extrapolate a panel name from a phase number.
PANELS = {
    "4.7.1": [("A187", "A0187"), ("A188", "A0115"), ("A189", "A020")],
    "4.7.2": [("A190", "A0190"), ("A191", "A0157"), ("A192", "A020")],
    "4.8.1": [("A193", "A0163"), ("A194", "A0100"), ("A195", "A020")],
    "4.8.2": [("A196", "A0196"), ("A197", "A081"), ("A198", "A020")],
}
# Unique notice titles from Yatta. Multiple weapon titles share the same text.
TITLES = {4149: "A0253", 4147: "A0254", 4126: "A0243", 4130: "A0245"}
# Only the promoted items from the rolling 2026-12-15 feed. Keeping the IDs
# here allows the same output after the announcements leave the calendar.
NOTICES = {
    22037: ("7.3.1", 301, [4149], [4148, 1074, 1043]),
    22038: ("7.3.1", 400, [4147], [4148, 1074, 1043]),
    22043: ("7.3.1", 302, [15517, 12517], [15437, 11405, 12405, 13407, 14403]),
    21980: ("7.2.2", 301, [4126], [4127, 4121, 1027]),
    21981: ("7.2.2", 400, [4130], [4127, 4121, 1027]),
    21982: ("7.2.2", 302, [11519, 15516], [12427, 15427, 11403, 13407, 14409]),
}


def read(cache, file):
    base, expected = SOURCES[file]
    path = cache / file
    if not path.exists():
        with urlopen(base + file, timeout=40) as response:
            data = response.read()
    else:
        data = path.read_bytes()
    if sha256(data).hexdigest() != expected:
        raise ValueError("Unexpected source snapshot: " + file)
    if not path.exists():
        path.write_bytes(data)
    return json.loads(data)


def table(name):
    lines = (RES / (name + ".txt")).read_text("utf-8-sig").splitlines()
    return {int(line.partition(":")[0]): line.partition(":")[2] for line in lines if line}


def by_name(table, normalize):
    names = {}
    for item_id, value in table.items():
        key = normalize(value)
        names[key] = None if key in names else item_id
    return names


def extract_notices(source):
    if source == "live":
        with urlopen(YATTA, timeout=30) as response:
            events = json.load(response)
    else:
        events = json.loads(Path(source).read_bytes())
    found = {}
    for event in events.values():
        notice = event["id"]
        if notice not in NOTICES:
            continue
        phase, kind, _, _ = NOTICES[notice]
        category = "Weapon" if kind == 302 else "Avatar"
        lookup = by_name(table("zh-cn/" + category), str.strip)
        intro = unescape(re.sub("<[^>]*>", "", event["description"]["CHS"])).split("●", 1)[0]
        labels = re.findall(r"「[^「」·]+·([^「」]+)」", intro)
        items = [lookup[re.sub(r"\([^)]*\)$", "", name)] for name in labels]
        split = 2 if kind == 302 else 1
        found[notice] = (phase, kind, items[:split], items[split:])
        if found[notice] != NOTICES[notice]:
            raise ValueError(f"Yatta announcement {notice} changed: {found[notice]}")
    if not found:
        raise ValueError("This calendar no longer includes any of the pinned announcements")
    print("Checked Yatta notices:", sorted(found))
    return found


def periods(data, category):
    genshin = next(game for game in data["games"] if game["game_type"] == 0)
    result = {}
    for item in genshin["banners"]:
        if item["type"] != category:
            continue
        phase = item["version"] + "." + str(item["phase"])
        if "4.7.1" <= phase <= "7.3.1":
            if phase in result:
                raise ValueError("Duplicate phase: " + phase)
            result[phase] = item
    return result


def build(cache, events):
    characters = periods(read(cache, "banners_schedule.json"), "CHARACTER")
    weapons = periods(read(cache, "weapon_banners.json"), "WEAPON")
    order, seen = {}, Counter()
    for item in sorted(read(cache, "genshin.json"), key=lambda entry: entry["start"]):
        version = item["version"]
        if "301" in item["pools"] and "4.7" <= version <= "7.3":
            seen[version] += 1
            order[f"{version}.{seen[version]}"] = item["pools"]
    if len(order) != 45 or characters.keys() != order.keys() or weapons.keys() != order.keys():
        raise ValueError("Inconsistent banner history")

    def normalize(s):
        return re.sub("[^a-z0-9]", "", s.lower())

    avatar = by_name(table("en-us/Avatar"), normalize)
    weapon = by_name(table("en-us/Weapon"), normalize)
    ranks = table("AvatarColor") | table("WeaponColor")
    catalogs = {kind: [table(lang + "/" + kind) for lang in ("zh-cn", "zh-tw", "en-us", "ru-ru")]
                for kind in ("Avatar", "Weapon")}
    notices = NOTICES | (extract_notices(events) if events else {})
    results = []
    for phase in reversed(order):
        pools = order[phase]
        five = [avatar[normalize(s)] for s in characters[phase]["featured_five_stars_en"]]
        four = [avatar[normalize(s)] for s in characters[phase]["featured_four_stars_en"]]
        # Two GachaPoint legacy entries disagree with the 4.8 announcements.
        # KeyPJ, Samsara and Grasscutter_Banners agree on Ningguang and Razor.
        four = {"4.8.1": [1061, 1081, 1027], "4.8.2": [1048, 1023, 1020]}.get(phase, four)
        gold = [weapon[normalize(s)] for s in weapons[phase]["featured_five_stars_en"]]
        purple = [weapon[normalize(s)] for s in weapons[phase]["featured_four_stars_en"]]
        if list(map(int, pools["302"])) != gold:
            raise ValueError("Weapon banner mismatch: " + phase)
        # The game uses 10000xxx character IDs. Only match suffixes within the
        # already identified pair to keep the server's 1xxx/4xxx card IDs.
        pair = {10_000_000 + i % 1000: i for i in five}
        if len(pair) != 2 or set(pair) != {int(pools[k][0]) for k in ("301", "400")}:
            raise ValueError("Character banner mismatch: " + phase)
        for kind in (301, 400, 302):
            is_weapon = kind == 302
            stars5, stars4 = (gold, purple) if is_weapon else ([pair[int(pools[str(kind)][0])]], four)
            for notice, (period, group, top, other) in notices.items():
                if (period, group) == (phase, kind):
                    if top != stars5 or set(other) != set(stars4):
                        raise ValueError(f"Announcement {notice} disagrees with the historical data")
                    stars5, stars4 = top, other
            catalog = catalogs["Weapon" if is_weapon else "Avatar"]
            if (len(stars5), len(stars4)) != ((2, 5) if is_weapon else (1, 3)):
                raise ValueError("Incomplete rate-up list: " + phase)
            if len(set(stars5 + stars4)) != len(stars5 + stars4):
                raise ValueError("Duplicate rate-up item: " + phase)
            for items, rank in ((stars5, "yellow" if is_weapon else "5"), (stars4, "purple" if is_weapon else "4")):
                for item in items:
                    if ranks.get(item) != rank or not all(lang.get(item) for lang in catalog):
                        raise ValueError(f"{phase}: missing localized name or wrong rank for {item}")
            row = dict(phase=phase, gachaType=kind, rateUpItems5=stars5, rateUpItems4=stars4)
            title = TITLES.get(stars5[0]) if (phase, kind) in [(v[0], v[1]) for v in NOTICES.values()] else None
            if phase in PANELS:
                panel, title = PANELS[phase][(301, 400, 302).index(kind)]
                row["prefabPath"] = "GachaShowPanel_" + panel
            if title:
                row["titlePath"] = "UI_GACHA_SHOW_PANEL_" + title + "_TITLE"
            results.append(row)
    return results


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--cache", type=Path, default=ROOT / "obj" / "WishHistory")
    parser.add_argument("--events", help="Verify pinned notices using a Yatta event.json file or 'live'")
    parser.add_argument("--check", action="store_true", help="Compare output without writing")
    args = parser.parse_args()
    args.cache.mkdir(parents=True, exist_ok=True)
    banners = build(args.cache, args.events)
    for language in ("zh-cn", "zh-tw", "en-us", "ru-ru"):
        path = RES / language / "GachaBannerPrefab.txt"
        raw = path.read_bytes()
        names = table(language + "/Avatar") | table(language + "/Weapon")
        lines = []
        for row in reversed(banners):
            if "prefabPath" in row:
                key = row["prefabPath"].removeprefix("GachaShowPanel_")
                lines.append(key + ":" + "/".join(names[item] for item in row["rateUpItems5"]))
        old = [line for line in raw.splitlines() if not re.match(rb"A(18[789]|19[0-8]):", line)]
        updated = old + [line.encode("utf-8") for line in sorted(lines)]
        if args.check and updated != raw.splitlines():
            raise SystemExit("Prefab catalog is out of date: " + str(path))
        if not args.check and updated != raw.splitlines():
            sep = b"\r\n" if b"\r\n" in raw else b"\n"
            path.write_bytes(sep.join(updated) + sep)
    target = RES / "Gacha" / "WishHistory.json"
    result = "[\n" + ",\n".join(json.dumps(row, separators=(",", ":")) for row in banners) + "\n]\n"
    if args.check:
        if result != target.read_text("utf-8"):
            raise SystemExit("WishHistory.json does not match the source data")
    else:
        target.write_bytes(result.encode("utf-8"))
    print(len(banners), "event wishes")
