"""Build vehicle_catalog.json: official drivable vehicles and their UV variants.

Reads manifest.json + BeamNG vehicle zips (read-only) and writes the two-level
selection data used by the app: vehicle (level 1) -> UV variant (level 2).
"""
import json
import os
import re
import sys
import zipfile

sys.stdout.reconfigure(encoding="utf-8")

HERE = os.path.dirname(os.path.abspath(__file__))
GAME = r"I:\SteamLibrary\steamapps\common\BeamNG.drive"
VEHICLES = os.path.join(GAME, "content", "vehicles")
TRANSLATIONS = os.path.join(GAME, "locales", "translations", "en-US")

# Multi-UV vehicles: which UV belongs to which body variant, and which variant is
# the default (matches the vehicle's default_pc body part, verified manually).
# label_suffix is appended to the vehicle's display name.
MULTI = {
    "autobello": [
        ("base", "", "autobello_skin_UVs.png", True, "body"),
        ("buggy", " Buggy", "autobuggy/autobuggy_skin_uvs.png", False, "body"),
    ],
    "etk800": [
        ("wagon", " Wagon", "etk800_skin_UVs.png", True, "body"),
        ("sedan", " Sedan", "etk800_skin_UVs_sedan.png", False, "body"),
    ],
    "fullsize": [
        ("base", "", "fullsize_skin_UVs.png", True, "body"),
        ("limo", " Limo", "limo/fullsize_limo_skin_UVs.png", False, "body"),
    ],
    "md_series": [
        ("base", "", "md_series_skin_UVs.png", True, "body"),
        ("schoolbus", " School Bus", "schoolbus/schoolbus_skin_UV.png", False, "body"),
        ("armored", " Armored", "armored/md_series_armored_UV_layout.png", False, "body"),
    ],
    "midtruck": [
        ("base", "", "midtruck_main_skin_uv.png", True, "body"),
        ("shelter", " Shelter", "midtruck_shelter_skin_uvs.png", False, "body"),
    ],
    "miramar": [
        ("base", "", "miramar_skin_UVs.png", True, "body"),
        ("ute", " Ute", "miramar_skin_ute_UVs.png", False, "body"),
    ],
    "us_semi": [
        ("conventional", " Conventional", "conventional_skin_UV.png", True, "body"),
        ("cabover", " Cabover", "cabover_skin_UV.png", False, "body"),
    ],
    "van": [
        ("base", "", "van_skin_UVs.png", True, "body"),
        ("cargobox", " Cargo Box", "van_cargobox_skin_UVs.png", False, "attachment"),
    ],
    "vivace": [
        ("base", "", "skin_uvs.png", True, "body"),
        ("ardente", " Ardente", "ardente/ardente_skin_uv_wire.png", False, "body"),
    ],
}


def parse_json_lenient(text: str):
    text = re.sub(r"//[^\n]*", "", text)
    text = re.sub(r"/\*.*?\*/", "", text, flags=re.S)
    text = re.sub(r",\s*([}\]])", r"\1", text)
    return json.loads(text)


def load_translations():
    text = ""
    for fn in ("main.translation.json", "vehiclesGenerated.translation.json"):
        p = os.path.join(TRANSLATIONS, fn)
        if os.path.exists(p):
            text += open(p, encoding="utf-8", errors="replace").read() + "\n"
    return text


def name_from_key(trans_text: str, key: str):
    if not key:
        return None
    m = re.search(r'"' + re.escape(key) + r'"\s*:\s*"((?:[^"\\]|\\.)*)"', trans_text)
    return m.group(1) if m else None


def main():
    manifest = json.load(open(os.path.join(HERE, "manifest.json"), encoding="utf-8"))
    trans = load_translations()
    by_zip = {}
    for item in manifest["items"]:
        by_zip.setdefault(item["zip"], []).append(item)

    vehicles = []
    for g in manifest["groups"]:
        vid = g["zip"]
        cat = g["category"]
        info = {}
        with zipfile.ZipFile(os.path.join(VEHICLES, vid + ".zip")) as zf:
            raw = zf.read(f"vehicles/{vid}/info.json").decode("utf-8", "replace")
            info = parse_json_lenient(raw)
        name = name_from_key(trans, info.get("Name", "")) or vid
        default_pc = info.get("default_pc")
        uvs = [i["file"] for i in by_zip[vid]]
        multi = vid in MULTI
        variants = []
        if multi:
            for v_id, suffix, uv, is_default, kind in MULTI[vid]:
                variants.append({
                    "id": v_id,
                    "label": name + suffix,
                    "uv": uv,
                    "default": is_default,
                    "kind": kind,
                })
            missing = sorted(set(uvs) - {v["uv"] for v in variants})
            extra = sorted({v["uv"] for v in variants} - set(uvs))
            if missing or extra:
                print("WARN", vid, "manifest-vs-spec mismatch", missing, extra)
        else:
            for uv in uvs:
                variants.append({
                    "id": "base",
                    "label": name,
                    "uv": uv,
                    "default": True,
                    "kind": "body",
                })
        vehicles.append({
            "id": vid,
            "name": name,
            "category": cat,
            "default_pc": default_pc,
            "multi_uv": multi,
            "variants": variants,
        })

    catalog = {
        "generated": manifest.get("generated"),
        "game": "BeamNG.drive 0.41.0.0 (build 332972)",
        "note": "UV images are not bundled; each variant.uv is an entry path inside content/vehicles/<id>.zip",
        "two_level_selection": "level 1 = vehicle; level 2 appears only when multi_uv is true",
        "vehicles": vehicles,
    }
    out = os.path.join(HERE, "vehicle_catalog.json")
    with open(out, "w", encoding="utf-8") as f:
        json.dump(catalog, f, ensure_ascii=False, indent=2)
    print("vehicles:", len(vehicles), "multi_uv:", sum(1 for v in vehicles if v["multi_uv"]))
    for v in vehicles:
        if v["multi_uv"]:
            print(" ", v["id"], "->", " | ".join(f"{x['label']} [{x['uv']}]" for x in v["variants"]))


if __name__ == "__main__":
    main()
