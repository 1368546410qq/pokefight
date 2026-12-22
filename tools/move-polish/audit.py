"""Check external pack completeness, sprite slicing and every move's FX binding."""
import argparse
import json
import math
import sys
from pathlib import Path
from PIL import Image

ROOT = Path(__file__).resolve().parents[2]
TRAINER = """antidote awakening burnheal direhit fullheal fullrestore hyperpotion iceheal
maxpotion maxrevive paralyzeheal potion revive superpotion xaccuracy xattack xdefense xspatk xspdef xspeed"""


def unique(pairs):
    result = {}
    for key, value in pairs:
        if key in result:
            raise ValueError(f"duplicate key {key}")
        result[key] = value
    return result


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"), object_pairs_hook=unique)


def grid(spec):
    cols, rows, fps = spec.get("columns", 1), spec.get("rows", 1), spec.get("fps", 8)
    files = spec.get("files")
    if (any(type(x) is not int or not 1 <= x <= 64 for x in (cols, rows))
            or type(fps) not in (int, float) or not 0 < fps <= 60 or not math.isfinite(fps)
            or not isinstance(files, list) or not files or len(files) * cols * rows > 128):
        raise ValueError("invalid frames, columns, rows or fps")
    return cols, rows, files


def local(root, name, extension):
    if not isinstance(name, str) or Path(name).anchor or Path(name).suffix.lower() != extension:
        raise ValueError(f"invalid relative {extension} path {name}")
    path = (root / name).resolve()
    if not path.is_relative_to(root) or not path.is_file() or not path.stat().st_size:
        raise ValueError(f"outside pack, missing or empty: {name}")
    return path


def inspect_file(path):
    if path.suffix.lower() == ".ogg":
        with path.open("rb") as stream:
            header = stream.read(64)
        if header[:4] != b"OggS" or b"\x01vorbis" not in header:
            raise ValueError("expected Ogg Vorbis")
        return None
    with Image.open(path, formats=["PNG"]) as image:
        image.verify()
    with Image.open(path, formats=["PNG"]) as image:
        image.load()
        return image.size


def audit(pack, data):
    manifest = read(pack / "asset_manifest.json")
    if manifest.get("meta", {}).get("version") != 2:
        raise ValueError("expected asset_manifest.json version 2")
    species = read(data / "generated/pokedex.json")
    moves = read(data / "generated/moves_base.json")
    items = read(data / "generated/items.json")
    errors, textures, cache, forms, numbers = [], set(), {}, set(), set()
    fields = set("id num name baseSpecies forme types baseStats weightKg prevo abilities learnset".split())
    for form in species:
        key = form.get("id")
        missing = fields - form.keys()
        if not key or key in forms or missing or any(form.get(k) is None for k in fields):
            errors.append(f"pokedex/{key}: duplicate or missing fields {sorted(missing)}")
            continue
        forms.add(key)
        numbers.add(form["num"])
        if (not form["types"] or not form["abilities"] or not form["name"] or not form["learnset"]
                or any(not 1 <= form["baseStats"].get(k, 0) <= 255 for k in "hp atk def spa spd spe".split())):
            errors.append(f"pokedex/{key}: invalid data")
    if not numbers or numbers != set(range(1, max(numbers, default=0) + 1)) or len(numbers) < 1025:
        errors.append("national dex numbers incomplete")
    for form in species:
        if form.get("baseSpecies") not in forms:
            errors.append(f"pokedex/{form.get('id')}: missing base form")
    for move in moves:
        key = move["id"]
        try:
            row = read(data / f"custom_moves/{key}.json")
            if row["id"] != key or not row["vfx"]["texture"]:
                raise ValueError("invalid id or texture")
            textures.add(row["vfx"]["texture"])
        except (OSError, KeyError, TypeError, ValueError) as exc:
            errors.append(f"move/{key}: {exc}")
    required = {
        "sprites": {f"{key}{variant}/{view}/idle" for key in forms
                    for variant in ("", ":shiny") for view in ("front", "back")},
        "icons": forms, "cries": forms, "fx": textures, "bgm": {"bw-trainer"},
        "items": {item["id"] for item in items}, "trainerItems": set(TRAINER.split()),
        "types": {move["type"].lower() for move in moves},
        "categories": {"physical", "special", "status"}
    }
    groups = {k: v for k, v in manifest.items() if k not in ("meta", "audio")}
    groups.update(manifest.get("audio", {}))
    summary = {}
    for group in sorted(groups.keys() | required.keys()):
        entries = groups.get(group, {})
        if not isinstance(entries, dict):
            errors.append(f"{group}: expected object")
            continue
        for key in sorted(required.get(group, set()) - entries.keys()):
            errors.append(f"{group}/{key}: missing key")
        paths = set()
        for key, spec in entries.items():
            try:
                cols, rows, names = grid(spec) if group == "sprites" else (1, 1, [spec])
                for name in names:
                    path = local(pack, name, ".ogg" if group in ("cries", "bgm") else ".png")
                    paths.add(path)
                    if path not in cache:
                        cache[path] = inspect_file(path)
                    size = cache[path]
                    if size and (size[0] % cols or size[1] % rows):
                        raise ValueError(f"cannot slice {size} into {cols} x {rows}")
            except (OSError, SyntaxError, TypeError, AttributeError, ValueError) as exc:
                errors.append(f"{group}/{key}: {exc}")
        summary[group] = {"entries": len(entries), "distinctPaths": len(paths)}
    return dict(species=len(numbers), forms=len(forms), moves=len(moves), textures=len(textures),
                files=len(cache), groups=summary, errors=errors)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--pack", type=Path, default=ROOT / "external_assets")
    parser.add_argument("--report", type=Path)
    args = parser.parse_args()
    try:
        result = audit(args.pack.resolve(), ROOT / "data")
    except (ValueError, OSError, KeyError, AttributeError, TypeError) as exc:
        result = {"errors": [str(exc)]}
    if args.report:
        args.report.write_text(json.dumps(result, indent=2), encoding="utf-8")
    print(json.dumps({**result, "errors": result["errors"][:10]}))
    print("FAIL" if result["errors"] else "PASS", len(result["errors"]), "asset errors")
    sys.exit(bool(result["errors"]))
