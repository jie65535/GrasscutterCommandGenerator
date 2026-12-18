"""Create a reproducible PNG thumbnail pack from the current local catalogs.
Requires Pillow and requests. Pass --fetch to refresh only missing source images.
"""
from concurrent.futures import ThreadPoolExecutor
from io import BytesIO
from pathlib import Path
import sys
from threading import local
import time
import zipfile

from PIL import Image
from build_icon_index import ICONS, PROJECT, local as resources

INDEX = dict(line.split("=") for line in (ICONS / "IconIndex.txt").read_text(encoding="ascii").splitlines())
CACHE = PROJECT / "obj/ThumbnailSources"
SESSION = local()


def select():
    for key, name in INDEX.items():
        if key.startswith(("Avatar/", "Weapon/")):
            yield name
    for code, title in resources("Artifact"):
        prefix = INDEX.get("Artifact/" + str(int(code) // 1000))
        if prefix:
            yield prefix + "_" + code[-2]
    for code in ["201", "202", "203", "223", "224", "106", "107", "104003", "104013",
                 "101", "102", "105", "104001", "104002", "104011", "104012",
                 "221", "222", "204", "107009", "107012", "220007", "104319", "104201",
                 "105002", "105003", "113021", "101101", "101102", "101103", "101104", "101105"] + [x for x, _ in resources("Item")][:64]:
        yield INDEX.get("Item/" + code, "UI_ItemIcon_" + code)
    for code, name in list(resources("Monsters"))[:64]:
        if "Monster/" + code in INDEX:
            yield INDEX["Monster/" + code]


def fetch(name):
    import requests
    path = CACHE / (name + ".png")
    if path.exists():
        return
    if not hasattr(SESSION, "http"):
        SESSION.http = requests.Session()
    prefix = "monster/" if name.startswith("UI_MonsterIcon_") else "reliquary/" if name.startswith("UI_RelicIcon_") else ""
    for root in ["https://gi.yatta.moe/assets/UI/" + prefix, "https://enka.network/ui/"]:
        try:
            response = SESSION.http.get(root + path.name, timeout=10)
            if response.status_code == 429:
                time.sleep(10)
                break
            response.raise_for_status()
            image = Image.open(BytesIO(response.content))
            if image.format == "PNG" and max(image.size) <= 2048:
                image.verify()
                path.write_bytes(response.content)
                return
        except (requests.RequestException, OSError, ValueError):
            pass
    print("Missing", name, flush=True)


def thumbnail(path):
    image = Image.open(path).convert("RGBA")
    image.thumbnail((112, 112), Image.Resampling.LANCZOS)
    output = BytesIO()
    image.quantize(colors=224, method=Image.Quantize.FASTOCTREE).save(output, format="PNG", optimize=True)
    return output.getvalue()


if __name__ == "__main__":
    CACHE.mkdir(exist_ok=True, parents=True)
    names = sorted(set(select()))
    print("Requested", len(names), flush=True)
    if "--fetch" in sys.argv:
        with ThreadPoolExecutor(max_workers=5) as pool:
            for n, _ in enumerate(pool.map(fetch, names)):
                if n % 50 == 0:
                    print(n, flush=True)
    target = ICONS / "Thumbnails.zip"
    sources = [CACHE / (name + ".png") for name in names if (CACHE / (name + ".png")).exists()]
    if len(sources) < len(names) * 0.85:
        raise ValueError("Missing source PNGs. Run with --fetch.")
    with zipfile.ZipFile(target, "w") as package:
        for path in sources:
            package.writestr(zipfile.ZipInfo(path.name), thumbnail(path))
    print("Packed", len(sources), target.stat().st_size, flush=True)
