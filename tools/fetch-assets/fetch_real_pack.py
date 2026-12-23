#!/usr/bin/env python3
"""
Fetch ALL real external Pokémon battle assets for PokeFight into external_assets/ and generate
a complete AssetManifest.cs-compatible external_assets/asset_manifest.json:

  1. All-gen Pokémon sprites (Gen 1-9 + Mega/Gmax/Regional/Alt forms, 1,416 entries):
     - Animated GIFs (gen5ani / gen5ani-back) -> RGBA PNG sprite sheets (columns <= 64, rows = 1)
     - Static pixel PNGs (gen5 / gen5-back / gen5-shiny / gen5-back-shiny)
  2. Type badges (18 types + Stellar + misc) & Move Category badges (Physical/Special/Status)
  3. All 581 held items sliced into individual 24x24 RGBA PNGs from itemicons-sheet.png
  4. All 20 Trainer Active Items (Full Restore, Potions, Status Heals, Revives, X-Items) from PokeAPI
  5. Battle Move VFX, Weather/Terrain overlays, Entry Hazards, Poké Balls & Arena Backgrounds (fx/)
  6. Substitute dolls (front/back), Battle Misc icons (Mega, Gender, etc.), & 40x30 Party Icons (1..1025)
  7. Classic Trainer pixel sprites (Red, Blue, Cynthia, Steven, Lance, Leon, Nemona, etc.)
  8. Real Pokémon cries (.ogg, all 1,416 Pokédex entries) & 19 classic Battle BGM tracks (.ogg)

Usage (from repo root):
  python tools/fetch-assets/fetch_real_pack.py [--workers 24] [--skip-audio] [--include-shiny-ani]
"""
import argparse
import concurrent.futures
import io
import json
import re
import sys
import time
import urllib.parse
import urllib.request
from pathlib import Path
from PIL import Image, ImageSequence

SHOWDOWN_SPRITES = "https://play.pokemonshowdown.com/sprites"
SHOWDOWN_FX = "https://play.pokemonshowdown.com/fx"
SHOWDOWN_AUDIO = "https://play.pokemonshowdown.com/audio"
POKEAPI_ITEMS = "https://raw.githubusercontent.com/PokeAPI/sprites/master/sprites/items"
POKEAPI_CRIES = "https://raw.githubusercontent.com/PokeAPI/cries/main/cries/pokemon/latest"
USER_AGENT = "PokeFightAssetFetcher/2.0"

TRAINER_ITEM_SLUGS = {
    "fullrestore": "full-restore",
    "maxpotion": "max-potion",
    "hyperpotion": "hyper-potion",
    "superpotion": "super-potion",
    "potion": "potion",
    "fullheal": "full-heal",
    "paralyzeheal": "paralyze-heal",
    "burnheal": "burn-heal",
    "iceheal": "ice-heal",
    "antidote": "antidote",
    "awakening": "awakening",
    "revive": "revive",
    "maxrevive": "max-revive",
    "xattack": "x-attack",
    "xdefense": "x-defense",
    "xspeed": "x-speed",
    "xspatk": "x-sp-atk",
    "xspdef": "x-sp-def",
    "xaccuracy": "x-accuracy",
    "direhit": "dire-hit",
}

CURATED_TRAINERS = [
    "red", "blue", "leaf", "ethan", "lyra", "silver", "brendan", "may",
    "lucas", "dawn", "barry", "hilbert", "hilda", "nate", "rosa", "n",
    "calem", "serena", "elio", "selene", "victor", "gloria", "florian-s", "juliana-s",
    "brock", "misty", "giovanni", "lance", "steven", "wallace", "cynthia",
    "alder", "iris", "diantha", "leon", "raihan", "marnie", "lillie",
    "lusamine", "guzma", "nemona", "arven", "penny", "kieran", "carmine",
    "volo", "akari", "rei", "caitlin", "acetrainer", "acetrainerf", "youngster", "lass",
]

FX_EXCLUDE_PREFIXES = ("mafia-", "hangman", "client-", "closebutton", "groupchat", "mute", "mail")


def norm(s: str) -> str:
    return re.sub(r"[^a-z0-9]", "", s.lower())


def fetch_bytes(url: str, retries: int = 3, timeout: int = 25) -> bytes:
    last_err = None
    for attempt in range(retries):
        try:
            req = urllib.request.Request(url, headers={"User-Agent": USER_AGENT})
            with urllib.request.urlopen(req, timeout=timeout) as resp:
                return resp.read()
        except Exception as e:
            last_err = e
            time.sleep(0.4 * (attempt + 1))
    raise RuntimeError(f"Failed to fetch {url}: {last_err}")


def list_remote_dir(base_url: str, ext_regex: str) -> list[str]:
    html = fetch_bytes(base_url, retries=3, timeout=25).decode("utf-8", "ignore")
    return re.findall(rf'href="\./([^"/]+\.(?:{ext_regex}))"', html, flags=re.IGNORECASE)


def index_remote_dir(base_url: str, ext: str) -> dict[str, str]:
    files = list_remote_dir(base_url, ext)
    mapping: dict[str, str] = {}
    for fn in files:
        stem = fn[: -(len(ext) + 1)]
        key = norm(stem)
        if key not in mapping or len(fn) < len(mapping[key]):
            mapping[key] = fn
    return mapping


def gif_bytes_to_png_sheet(gif_data: bytes, out_png: Path, max_cols: int = 64) -> tuple[int, float]:
    with Image.open(io.BytesIO(gif_data)) as im:
        frames: list[Image.Image] = []
        durations_ms: list[int] = []
        w, h = im.size
        for frame in ImageSequence.Iterator(im):
            rgba = frame.convert("RGBA")
            if rgba.size != (w, h):
                canvas = Image.new("RGBA", (w, h), (0, 0, 0, 0))
                canvas.paste(rgba, (0, 0))
                rgba = canvas
            frames.append(rgba)
            d = frame.info.get("duration", im.info.get("duration", 100))
            durations_ms.append(int(d) if d and int(d) > 0 else 100)

    if not frames:
        raise ValueError("Empty GIF")

    total_ms = sum(durations_ms)
    orig_count = len(frames)
    if orig_count > max_cols:
        indices = [min(orig_count - 1, int(round(i * (orig_count - 1) / (max_cols - 1)))) for i in range(max_cols)]
        frames = [frames[idx] for idx in indices]

    cols = len(frames)
    avg_sec = (total_ms / 1000.0) / cols if total_ms > 0 else 0.1
    fps = round(max(1.0, min(60.0, 1.0 / max(avg_sec, 1.0 / 60.0))), 2)

    sheet = Image.new("RGBA", (w * cols, h), (0, 0, 0, 0))
    for i, fr in enumerate(frames):
        sheet.paste(fr, (i * w, 0))

    out_png.parent.mkdir(parents=True, exist_ok=True)
    sheet.save(out_png, format="PNG", optimize=False)
    return cols, fps


def download_static_png(url: str, out_png: Path, fallback_base_species: bool = False) -> bool:
    if out_png.exists() and out_png.stat().st_size > 80:
        try:
            with Image.open(out_png) as im:
                im.load()
            return True
        except Exception:
            pass
    data = fetch_bytes(url)
    try:
        with Image.open(io.BytesIO(data)) as im:
            im.load()
    except Exception:
        if not fallback_base_species:
            raise
        base_stem = out_png.stem.split("-")[0]
        base_url = url.rsplit("/", 1)[0] + f"/{base_stem}.png"
        data = fetch_bytes(base_url)
        with Image.open(io.BytesIO(data)) as im:
            im.load()
    out_png.parent.mkdir(parents=True, exist_ok=True)
    out_png.write_bytes(data)
    return True


def download_binary(url: str, out_path: Path) -> bool:
    if out_path.exists() and out_path.stat().st_size > 200:
        return True
    data = fetch_bytes(url)
    if len(data) < 200:
        raise ValueError(f"Suspiciously small file ({len(data)}B) from {url}")
    out_path.parent.mkdir(parents=True, exist_ok=True)
    out_path.write_bytes(data)
    return True


def download_and_convert_gif(url: str, out_png: Path, meta_cache: Path) -> tuple[int, float]:
    if out_png.exists() and out_png.stat().st_size > 100 and meta_cache.exists():
        m = json.loads(meta_cache.read_text(encoding="utf-8"))
        return int(m["columns"]), float(m["fps"])
    gif_data = fetch_bytes(url)
    cols, fps = gif_bytes_to_png_sheet(gif_data, out_png, max_cols=64)
    meta_cache.parent.mkdir(parents=True, exist_ok=True)
    meta_cache.write_text(json.dumps({"columns": cols, "fps": fps}), encoding="utf-8")
    return cols, fps


def resolve_remote(dmap: dict[str, str], entry: dict) -> tuple[str | None, bool]:
    eid = entry["id"]
    if eid in dmap:
        return dmap[eid], False
    nname = norm(entry.get("name", ""))
    if nname in dmap:
        return dmap[nname], False
    base = norm(entry.get("baseSpecies", ""))
    forme = norm(entry.get("forme", ""))
    if base and forme:
        combo = base + forme
        if combo in dmap:
            return dmap[combo], False
        if "totem" in forme:
            trimmed = combo.replace("totem", "")
            if trimmed in dmap:
                return dmap[trimmed], True
    if base and base in dmap:
        return dmap[base], True
    return None, False


def slice_item_icons(sheet_path: Path, spritenums_path: Path, out_dir: Path) -> dict[str, str]:
    """Slice 24x24 RGBA PNGs for all 581 items from Showdown's itemicons-sheet.png (16 cols)."""
    out_dir.mkdir(parents=True, exist_ok=True)
    spritenums = json.loads(spritenums_path.read_text(encoding="utf-8"))
    manifest: dict[str, str] = {}
    with Image.open(sheet_path) as im:
        rgba = im.convert("RGBA")
        w, h = rgba.size
        cols = w // 24
        rows = h // 24
        for item_id, sn in sorted(spritenums.items()):
            col = sn % cols
            row = sn // cols
            if row >= rows:
                continue
            dest = out_dir / f"{item_id}.png"
            if not dest.exists():
                crop = rgba.crop((col * 24, row * 24, (col + 1) * 24, (row + 1) * 24))
                crop.save(dest, format="PNG")
            manifest[item_id] = f"sprites/items/{item_id}.png"
    return manifest


def slice_pokemon_icons(sheet_path: Path, pokedex: list[dict], out_dir: Path) -> dict[str, str]:
    """Slice 40x30 RGBA party/HUD pixel icons from Showdown's pokemonicons-sheet.png (12 cols)."""
    out_dir.mkdir(parents=True, exist_ok=True)
    manifest: dict[str, str] = {}
    unique_nums = sorted({int(p["num"]) for p in pokedex if int(p["num"]) > 0})
    saved_nums: set[int] = set()
    with Image.open(sheet_path) as im:
        rgba = im.convert("RGBA")
        w, h = rgba.size
        cols = w // 40
        rows = h // 30
        for num in unique_nums:
            col = num % cols
            row = num // cols
            if row >= rows:
                continue
            dest = out_dir / f"{num:04d}.png"
            if not dest.exists():
                crop = rgba.crop((col * 40, row * 30, (col + 1) * 40, (row + 1) * 30))
                crop.save(dest, format="PNG")
            saved_nums.add(num)
    for p in pokedex:
        num = int(p["num"])
        if num in saved_nums:
            manifest[p["id"]] = f"sprites/icons/{num:04d}.png"
    return manifest


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--workers", type=int, default=24)
    parser.add_argument("--include-shiny-ani", action="store_true")
    parser.add_argument("--skip-audio", action="store_true")
    args = parser.parse_args()

    t0 = time.time()
    repo_root = Path(__file__).resolve().parents[2]
    pokedex_path = repo_root / "data" / "generated" / "pokedex.json"
    spritenums_path = Path(__file__).resolve().parent / "item_spritenums.json"
    out_root = repo_root / "external_assets"
    sprites_root = out_root / "sprites"
    audio_root = out_root / "audio"
    meta_root = out_root / ".sheet_meta"

    pokedex = json.loads(pokedex_path.read_text(encoding="utf-8"))
    print(f"[1/7] Loaded {len(pokedex)} Pokédex entries")

    # -------------------------------------------------------------------------
    # STEP 2: Pokémon Sprites (Gen 1-9 + Mega/Gmax/Regional/Alt)
    # -------------------------------------------------------------------------
    print("[2/7] Indexing Showdown Pokémon sprite directories...")
    dirs = {
        "gen5": index_remote_dir(f"{SHOWDOWN_SPRITES}/gen5/", "png"),
        "gen5-back": index_remote_dir(f"{SHOWDOWN_SPRITES}/gen5-back/", "png"),
        "gen5-shiny": index_remote_dir(f"{SHOWDOWN_SPRITES}/gen5-shiny/", "png"),
        "gen5-back-shiny": index_remote_dir(f"{SHOWDOWN_SPRITES}/gen5-back-shiny/", "png"),
        "gen5ani": index_remote_dir(f"{SHOWDOWN_SPRITES}/gen5ani/", "gif"),
        "gen5ani-back": index_remote_dir(f"{SHOWDOWN_SPRITES}/gen5ani-back/", "gif"),
    }
    if args.include_shiny_ani:
        dirs["gen5ani-shiny"] = index_remote_dir(f"{SHOWDOWN_SPRITES}/gen5ani-shiny/", "gif")

    tasks_gif: dict[tuple[str, str], tuple[str, Path, Path]] = {}
    tasks_png: dict[tuple[str, str], tuple[str, Path, bool]] = {}
    slot_plan: list[tuple[str, str, str, str]] = []
    exact_hits = 0
    base_fallbacks = 0

    for entry in pokedex:
        eid = entry["id"]
        fn, is_fb = resolve_remote(dirs["gen5ani"], entry)
        if fn and not is_fb:
            slot_plan.append((f"{eid}/front/idle", "gif", "gen5ani", fn))
            tasks_gif[("gen5ani", fn)] = (
                f"{SHOWDOWN_SPRITES}/gen5ani/{fn}",
                sprites_root / "gen5ani" / (Path(fn).stem + ".png"),
                meta_root / "gen5ani" / (Path(fn).stem + ".json"),
            )
            exact_hits += 1
        else:
            fn_s, is_fb_s = resolve_remote(dirs["gen5"], entry)
            if fn_s:
                slot_plan.append((f"{eid}/front/idle", "png", "gen5", fn_s))
                tasks_png[("gen5", fn_s)] = (f"{SHOWDOWN_SPRITES}/gen5/{fn_s}", sprites_root / "gen5" / fn_s, True)
                base_fallbacks += 1 if is_fb_s else 0
                exact_hits += 0 if is_fb_s else 1
            elif fn:
                slot_plan.append((f"{eid}/front/idle", "gif", "gen5ani", fn))
                tasks_gif[("gen5ani", fn)] = (
                    f"{SHOWDOWN_SPRITES}/gen5ani/{fn}",
                    sprites_root / "gen5ani" / (Path(fn).stem + ".png"),
                    meta_root / "gen5ani" / (Path(fn).stem + ".json"),
                )
                base_fallbacks += 1

        fn_b, is_fb_b = resolve_remote(dirs["gen5ani-back"], entry)
        if fn_b and not is_fb_b:
            slot_plan.append((f"{eid}/back/idle", "gif", "gen5ani-back", fn_b))
            tasks_gif[("gen5ani-back", fn_b)] = (
                f"{SHOWDOWN_SPRITES}/gen5ani-back/{fn_b}",
                sprites_root / "gen5ani-back" / (Path(fn_b).stem + ".png"),
                meta_root / "gen5ani-back" / (Path(fn_b).stem + ".json"),
            )
        else:
            fn_bs, _ = resolve_remote(dirs["gen5-back"], entry)
            if fn_bs:
                slot_plan.append((f"{eid}/back/idle", "png", "gen5-back", fn_bs))
                tasks_png[("gen5-back", fn_bs)] = (f"{SHOWDOWN_SPRITES}/gen5-back/{fn_bs}", sprites_root / "gen5-back" / fn_bs, True)

        if args.include_shiny_ani:
            fn_sf, is_fb_sf = resolve_remote(dirs["gen5ani-shiny"], entry)
            if fn_sf and not is_fb_sf:
                slot_plan.append((f"{eid}:shiny/front/idle", "gif", "gen5ani-shiny", fn_sf))
                tasks_gif[("gen5ani-shiny", fn_sf)] = (
                    f"{SHOWDOWN_SPRITES}/gen5ani-shiny/{fn_sf}",
                    sprites_root / "gen5ani-shiny" / (Path(fn_sf).stem + ".png"),
                    meta_root / "gen5ani-shiny" / (Path(fn_sf).stem + ".json"),
                )
            else:
                fn_sfs, _ = resolve_remote(dirs["gen5-shiny"], entry)
                if fn_sfs:
                    slot_plan.append((f"{eid}:shiny/front/idle", "png", "gen5-shiny", fn_sfs))
                    tasks_png[("gen5-shiny", fn_sfs)] = (f"{SHOWDOWN_SPRITES}/gen5-shiny/{fn_sfs}", sprites_root / "gen5-shiny" / fn_sfs, True)
        else:
            fn_sfs, _ = resolve_remote(dirs["gen5-shiny"], entry)
            if fn_sfs:
                slot_plan.append((f"{eid}:shiny/front/idle", "png", "gen5-shiny", fn_sfs))
                tasks_png[("gen5-shiny", fn_sfs)] = (f"{SHOWDOWN_SPRITES}/gen5-shiny/{fn_sfs}", sprites_root / "gen5-shiny" / fn_sfs, True)

        fn_sbs, _ = resolve_remote(dirs["gen5-back-shiny"], entry)
        if fn_sbs:
            slot_plan.append((f"{eid}:shiny/back/idle", "png", "gen5-back-shiny", fn_sbs))
            tasks_png[("gen5-back-shiny", fn_sbs)] = (f"{SHOWDOWN_SPRITES}/gen5-back-shiny/{fn_sbs}", sprites_root / "gen5-back-shiny" / fn_sbs, True)

    # -------------------------------------------------------------------------
    # STEP 3: Types, Categories, FX, Arena BGs, Misc, Substitutes, Trainer Items, Trainers
    # -------------------------------------------------------------------------
    print("[3/7] Indexing Types, Categories, FX, Misc, Trainer Items & Trainers...")
    type_files = list_remote_dir(f"{SHOWDOWN_SPRITES}/types/", "png")
    cat_files = [f for f in list_remote_dir(f"{SHOWDOWN_SPRITES}/categories/", "png") if f.lower() != "undefined.png"]
    misc_files = list_remote_dir(f"{SHOWDOWN_SPRITES}/misc/", "png")
    fx_all = list_remote_dir(f"{SHOWDOWN_FX}/", "png")

    extra_png_jobs: list[tuple[str, str, str, Path]] = []  # (bucket, key, url, dest)
    for fn in type_files:
        decoded = urllib.parse.unquote(fn)
        safe_fn = "unknown.png" if "?" in decoded else decoded
        k = "unknown" if "?" in decoded else norm(Path(decoded).stem)
        extra_png_jobs.append(("types", k, f"{SHOWDOWN_SPRITES}/types/{fn}", sprites_root / "types" / safe_fn))

    for fn in cat_files:
        k = norm(Path(fn).stem)
        extra_png_jobs.append(("categories", k, f"{SHOWDOWN_SPRITES}/categories/{fn}", sprites_root / "categories" / fn))

    for fn in misc_files:
        k = Path(fn).stem.lower()
        extra_png_jobs.append(("misc", k, f"{SHOWDOWN_SPRITES}/misc/{fn}", sprites_root / "misc" / fn))

    for fn in fx_all:
        low = fn.lower()
        if any(low.startswith(p) for p in FX_EXCLUDE_PREFIXES):
            continue
        k = Path(fn).stem.lower()
        if low.startswith("bg-") or low == "bg.png":
            extra_png_jobs.append(("arenaBgs", k, f"{SHOWDOWN_FX}/{fn}", sprites_root / "arenas_bg" / fn))
        else:
            extra_png_jobs.append(("fx", k, f"{SHOWDOWN_FX}/{fn}", sprites_root / "fx" / fn))

    extra_png_jobs.append(("substitutes", "front", f"{SHOWDOWN_SPRITES}/substitutes/gen5/substitute.png", sprites_root / "substitutes" / "substitute-front.png"))
    extra_png_jobs.append(("substitutes", "back", f"{SHOWDOWN_SPRITES}/substitutes/gen5-back/substitute.png", sprites_root / "substitutes" / "substitute-back.png"))

    for tid, slug in TRAINER_ITEM_SLUGS.items():
        extra_png_jobs.append(("trainerItems", tid, f"{POKEAPI_ITEMS}/{slug}.png", sprites_root / "trainer_items" / f"{tid}.png"))

    for tr in CURATED_TRAINERS:
        extra_png_jobs.append(("trainers", tr, f"{SHOWDOWN_SPRITES}/trainers/{tr}.png", sprites_root / "trainers" / f"{tr}.png"))

    # UI master sheets (used for lossless slicing)
    item_sheet = sprites_root / "ui" / "itemicons-sheet.png"
    icon_sheet = sprites_root / "ui" / "pokemonicons-sheet.png"
    download_static_png(f"{SHOWDOWN_SPRITES}/itemicons-sheet.png", item_sheet)
    download_static_png(f"{SHOWDOWN_SPRITES}/pokemonicons-sheet.png", icon_sheet)

    # -------------------------------------------------------------------------
    # STEP 4: Audio (All-Gen Cries .ogg + Battle BGM .ogg)
    # -------------------------------------------------------------------------
    audio_jobs: list[tuple[str, str, str, Path]] = []  # (bucket('cries'|'bgm'), key, url, dest)
    cry_species_map: list[tuple[str, str]] = []  # (species_id, cry_filename)
    if not args.skip_audio:
        print("[4/7] Indexing Showdown Cries (.ogg) & Battle BGM (.ogg)...")
        cry_index = index_remote_dir(f"{SHOWDOWN_AUDIO}/cries/", "ogg")
        bgm_files = list_remote_dir(f"{SHOWDOWN_AUDIO}/", "ogg")
        seen_cries: set[str] = set()
        for entry in pokedex:
            fn_c, _ = resolve_remote(cry_index, entry)
            if fn_c:
                cry_species_map.append((entry["id"], fn_c))
                if fn_c not in seen_cries:
                    seen_cries.add(fn_c)
                    audio_jobs.append(("cries", fn_c, f"{SHOWDOWN_AUDIO}/cries/{fn_c}", audio_root / "cries" / fn_c))
            elif int(entry.get("num", 0)) > 0:
                num = int(entry["num"])
                fn_fb = f"dex-{num:04d}.ogg"
                cry_species_map.append((entry["id"], fn_fb))
                if fn_fb not in seen_cries:
                    seen_cries.add(fn_fb)
                    audio_jobs.append(("cries", fn_fb, f"{POKEAPI_CRIES}/{num}.ogg", audio_root / "cries" / fn_fb))
        for fn_bgm in sorted(bgm_files):
            k = Path(fn_bgm).stem.lower()
            audio_jobs.append(("bgm", k, f"{SHOWDOWN_AUDIO}/{fn_bgm}", audio_root / "bgm" / fn_bgm))
        print(f"      Planned {len(seen_cries)} unique cry .ogg files (covering {len(cry_species_map)}/{len(pokedex)} entries) + {len(bgm_files)} BGM .ogg tracks")
    else:
        print("[4/7] Skipping audio (--skip-audio)")

    # -------------------------------------------------------------------------
    # STEP 5: Run all downloads concurrently (existing valid files are skipped fast!)
    # -------------------------------------------------------------------------
    print(f"[5/7] Executing download & conversion queue ({len(tasks_gif)} gif, {len(tasks_png)} poke-png, {len(extra_png_jobs)} extra-png, {len(audio_jobs)} audio) with {args.workers} workers...")
    gif_results: dict[tuple[str, str], tuple[int, float]] = {}
    png_ok: set[tuple[str, str]] = set()
    extra_results: dict[str, dict[str, str]] = {
        "types": {}, "categories": {}, "misc": {}, "fx": {}, "arenaBgs": {},
        "substitutes": {}, "trainerItems": {}, "trainers": {},
    }
    audio_cries_ok: set[str] = set()
    audio_bgm_manifest: dict[str, str] = {}
    failures: list[str] = []

    with concurrent.futures.ThreadPoolExecutor(max_workers=args.workers) as pool:
        futs = {}
        for k, (url, out_p, meta_p) in tasks_gif.items():
            futs[pool.submit(download_and_convert_gif, url, out_p, meta_p)] = ("gif", k)
        for k, (url, out_p, fb) in tasks_png.items():
            futs[pool.submit(download_static_png, url, out_p, fb)] = ("png", k)
        for bucket, k, url, dest in extra_png_jobs:
            futs[pool.submit(download_static_png, url, dest, False)] = ("extra", (bucket, k, dest))
        for bucket, k, url, dest in audio_jobs:
            futs[pool.submit(download_binary, url, dest)] = ("audio", (bucket, k, dest))

        total = len(futs)
        done = 0
        for fut in concurrent.futures.as_completed(futs):
            done += 1
            kind, payload = futs[fut]
            try:
                res = fut.result()
                if kind == "gif":
                    gif_results[payload] = res
                elif kind == "png" and res:
                    png_ok.add(payload)
                elif kind == "extra" and res:
                    bucket, k, dest = payload
                    rel = dest.relative_to(out_root).as_posix()
                    extra_results[bucket][k] = rel
                elif kind == "audio" and res:
                    bucket, k, dest = payload
                    rel = dest.relative_to(out_root).as_posix()
                    if bucket == "cries":
                        audio_cries_ok.add(k)
                    else:
                        audio_bgm_manifest[k] = rel
            except Exception as e:
                # Optional curated trainer missing is non-fatal
                if kind == "extra" and payload[0] == "trainers":
                    pass
                else:
                    failures.append(f"{kind} {payload}: {e}")
            if done % 1000 == 0 or done == total:
                print(f"      Progress: {done}/{total} ({time.time() - t0:.1f}s, failures={len(failures)})", flush=True)

    # -------------------------------------------------------------------------
    # STEP 6: Losslessly slice 581 individual item PNGs & 1,025+ Pokémon HUD icons
    # -------------------------------------------------------------------------
    print("[6/7] Slicing 581 individual held item PNGs & 1,416 party HUD pixel icons...")
    items_manifest = slice_item_icons(item_sheet, spritenums_path, sprites_root / "items") if spritenums_path.exists() else {}
    icons_manifest = slice_pokemon_icons(icon_sheet, pokedex, sprites_root / "icons")
    print(f"      Sliced {len(items_manifest)} held items + {len(icons_manifest)} party icons")

    # -------------------------------------------------------------------------
    # STEP 7: Assemble unified external_assets/asset_manifest.json
    # -------------------------------------------------------------------------
    sprites_manifest: dict[str, dict] = {}
    for mkey, kind, subdir, fn in slot_plan:
        if kind == "gif" and (subdir, fn) in gif_results:
            cols, fps = gif_results[(subdir, fn)]
            rel = f"sprites/{subdir}/{Path(fn).stem}.png"
            sprites_manifest[mkey] = {"files": [rel], "columns": cols, "rows": 1, "fps": fps}
        elif kind == "png" and (subdir, fn) in png_ok:
            rel = f"sprites/{subdir}/{fn}"
            sprites_manifest[mkey] = {"files": [rel]}

    cries_manifest: dict[str, str] = {}
    for sid, fn_c in cry_species_map:
        if fn_c in audio_cries_ok:
            cries_manifest[sid] = f"audio/cries/{fn_c}"

    manifest_obj = {
        "meta": {
            "version": 2,
            "source": "Pokemon Showdown (Gen 1-9 sprites/types/categories/fx/items/icons/trainers/cries/bgm) + PokeAPI (trainer items)",
            "generatedAt": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
            "counts": {
                "pokemonSpriteSlots": len(sprites_manifest),
                "animatedSheets": len(gif_results),
                "staticPokemonPngs": len(png_ok),
                "types": len(extra_results["types"]),
                "categories": len(extra_results["categories"]),
                "heldItems": len(items_manifest),
                "trainerItems": len(extra_results["trainerItems"]),
                "fx": len(extra_results["fx"]),
                "arenaBgs": len(extra_results["arenaBgs"]),
                "misc": len(extra_results["misc"]),
                "substitutes": len(extra_results["substitutes"]),
                "partyIcons": len(icons_manifest),
                "trainers": len(extra_results["trainers"]),
                "audioCries": len(cries_manifest),
                "audioBgm": len(audio_bgm_manifest),
            },
        },
        "sprites": sprites_manifest,
        "types": dict(sorted(extra_results["types"].items())),
        "categories": dict(sorted(extra_results["categories"].items())),
        "items": dict(sorted(items_manifest.items())),
        "trainerItems": dict(sorted(extra_results["trainerItems"].items())),
        "fx": dict(sorted(extra_results["fx"].items())),
        "arenaBgs": dict(sorted(extra_results["arenaBgs"].items())),
        "misc": dict(sorted(extra_results["misc"].items())),
        "substitutes": dict(sorted(extra_results["substitutes"].items())),
        "icons": dict(sorted(icons_manifest.items())),
        "trainers": dict(sorted(extra_results["trainers"].items())),
        "audio": {
            "cries": dict(sorted(cries_manifest.items())),
            "bgm": dict(sorted(audio_bgm_manifest.items())),
        },
    }

    manifest_path = out_root / "asset_manifest.json"
    manifest_path.write_text(json.dumps(manifest_obj, ensure_ascii=False, indent=2), encoding="utf-8")
    print(f"[7/7] Wrote {manifest_path} in {time.time() - t0:.1f}s!")
    print("      Summary counts:", json.dumps(manifest_obj["meta"]["counts"], ensure_ascii=False))
    if failures:
        print(f"      Non-trainer failures ({len(failures)}): {failures[:10]}")
        sys.exit(1 if len(failures) > 25 else 0)


if __name__ == "__main__":
    main()
