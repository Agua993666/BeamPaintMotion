"""Extract UV layout images from official BeamNG vehicle zips.

Reads content/vehicles/*.zip (read-only), copies UV reference images into this
folder, and writes manifest.json. Re-runnable.
"""
import io
import json
import os
import re
import zipfile
from datetime import datetime

from PIL import Image

GAME_VEHICLES = r"I:\SteamLibrary\steamapps\common\BeamNG.drive\content\vehicles"
OUT_DIR = os.path.dirname(os.path.abspath(__file__))

# File name must contain "uv" but not "suv" (e.g. limo_suv.jpg is a thumbnail).
UV_NAME_RE = re.compile(r"(?i)^(?!.*suv).*uv.*\.(png|jpe?g)$")

# Only drivable official vehicles; Trailers and the shared "common" zip are excluded.
DRIVABLE_TYPES = {"Car", "Truck", "Heavy Machinery"}


def parse_json_lenient(text: str):
    """BeamNG JSON may contain trailing commas / comments."""
    text = re.sub(r"//[^\n]*", "", text)
    text = re.sub(r"/\*.*?\*/", "", text, flags=re.S)
    text = re.sub(r",\s*([}\]])", r"\1", text)
    return json.loads(text)


def vehicle_types(zf, base: str):
    types = set()
    for n in zf.namelist():
        if not n.startswith(f"vehicles/{base}/"):
            continue
        if n.count("/") != 2:
            continue
        fn = os.path.basename(n)
        if not (fn == "info.json" or (fn.startswith("info_") and fn.endswith(".json"))):
            continue
        try:
            d = parse_json_lenient(zf.read(n).decode("utf-8", "replace"))
            t = d.get("Type")
            if t:
                types.add(t)
        except Exception:
            pass
    return types


def rel_out_path(zip_base: str, entry: str) -> str:
    prefix = f"vehicles/{zip_base}/"
    if entry.startswith(prefix):
        return entry[len(prefix):]
    prefix = "vehicles/"
    if entry.startswith(prefix):
        return entry[len(prefix):]
    return entry


def main():
    zips = sorted(f for f in os.listdir(GAME_VEHICLES) if f.lower().endswith(".zip"))
    items = []
    groups = []
    present_by_zip = {}

    for zname in zips:
        base = zname[:-4]
        zpath = os.path.join(GAME_VEHICLES, zname)
        try:
            zf = zipfile.ZipFile(zpath)
        except Exception as e:
            print("ERR open", zname, e)
            continue
        with zf:
            types = vehicle_types(zf, base)
            cat = sorted(types)[0] if len(types) == 1 else ("/".join(sorted(types)) if types else "common")
            if cat not in DRIVABLE_TYPES:
                continue
            entries = []
            for e in zf.infolist():
                if e.is_dir():
                    continue
                fn = os.path.basename(e.filename)
                if not UV_NAME_RE.match(fn):
                    continue
                data = zf.read(e)
                try:
                    with Image.open(io.BytesIO(data)) as im:
                        w, h = im.size
                except Exception:
                    w = h = None
                rel = rel_out_path(base, e.filename)
                dest = os.path.join(OUT_DIR, base, *rel.split("/"))
                os.makedirs(os.path.dirname(dest), exist_ok=True)
                with open(dest, "wb") as f:
                    f.write(data)
                item = {
                    "zip": base,
                    "category": cat,
                    "file": rel.replace("\\", "/"),
                    "source_entry": e.filename,
                    "width": w,
                    "height": h,
                    "aspect": (round(w / h, 4) if w and h else None),
                    "bytes": len(data),
                }
                entries.append(item)
                items.append(item)
            if entries:
                groups.append({"zip": base, "category": cat, "count": len(entries)})
                present_by_zip[base] = cat

    # drivable vehicle zips (Car / Truck / Heavy Machinery) with no UV reference image
    missing_vehicles = []
    for zname in zips:
        base = zname[:-4]
        try:
            with zipfile.ZipFile(os.path.join(GAME_VEHICLES, zname)) as zf:
                types = vehicle_types(zf, base)
        except Exception:
            continue
        if not types or base in present_by_zip:
            continue
        cat = sorted(types)[0]
        if cat in DRIVABLE_TYPES:
            missing_vehicles.append({"zip": base, "category": cat})

    manifest = {
        "generated": datetime.now().isoformat(timespec="seconds"),
        "game_vehicles": GAME_VEHICLES,
        "rule": "drivable vehicle zips only (Car / Truck / Heavy Machinery); image png/jpg whose file name contains 'uv' (excluding 'suv') under vehicles/",
        "total_files": len(items),
        "groups": groups,
        "missing_uv_vehicles": missing_vehicles,
        "items": items,
    }
    with open(os.path.join(OUT_DIR, "manifest.json"), "w", encoding="utf-8") as f:
        json.dump(manifest, f, ensure_ascii=False, indent=2)

    print("total files:", len(items))
    print("zips with uv:", len(groups))
    for g in groups:
        print(f"  {g['zip']:16} {g['category']:16} {g['count']}")
    print("missing vehicles:", [m["zip"] for m in missing_vehicles])


if __name__ == "__main__":
    main()
