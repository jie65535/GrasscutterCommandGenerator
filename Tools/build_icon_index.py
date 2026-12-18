"""Rebuild the small ID-to-filename table, without fetching any images."""
from pathlib import Path
from urllib.request import Request, urlopen
import json
import re
import sys

PROJECT = (Path(__file__).resolve().parents[1] / "Source" / "GrasscutterTools")
ICONS = PROJECT / "Resources" / "Icons"


def catalog(name):
    if len(sys.argv) > 1:
        source = (Path(sys.argv[1]) / (name + ".json")).read_bytes()
    else:
        url = "https://gi.yatta.moe/api/v2/chs/" + name
        with urlopen(Request(url, headers={"User-Agent": "GrasscutterTools/index"}), timeout=25) as response:
            source = response.read()
    return json.loads(source)["data"]["items"]


def local(name):
    for line in (PROJECT / "Resources" / "zh-cn" / (name + ".txt")).read_text(encoding="utf-8-sig").splitlines():
        key, _, title = line.partition(":")
        if key.isdigit():
            yield key, title


def generate():
    avatars = catalog("avatar")
    weapons = catalog("weapon")
    sets = {item["name"]: item["icon"] for item in catalog("reliquary").values()}
    for code, title in local("Avatar"):
        avatar_id = str(10000000 + int(code) % 1000)
        if avatar_id in ("10000005", "10000007"):
            avatar_id += "-anemo"
        item = avatars.get(avatar_id)
        if item and (item["name"] == title or code in ("1005", "1007")):
            yield "Avatar/" + code, item["icon"]
    for code, title in local("Weapon"):
        if code in weapons:
            yield "Weapon/" + code, weapons[code]["icon"]
    for code, title in local("ArtifactCat"):
        if title in sets:
            yield "Artifact/" + code, sets[title].rsplit("_", 1)[0]
    for code, item in catalog("material").items():
        if item["icon"] != "UI_ItemIcon_" + code:
            yield "Item/" + code, item["icon"]
    for code, item in catalog("monster").items():
        if code.isdigit() and item.get("icon"):
            yield "Monster/" + code, item["icon"]


if __name__ == "__main__":
    lines = []
    for key, value in generate():
        if not re.fullmatch(r"[A-Za-z]+/\d+", key) or not re.fullmatch(r"UI_\w+", value, re.ASCII):
            raise ValueError((key, value))
        lines.append(f"{key}={value}\n")
    ICONS.mkdir(parents=True, exist_ok=True)
    (ICONS / "IconIndex.txt").write_bytes("".join(lines).encode("ascii"))
