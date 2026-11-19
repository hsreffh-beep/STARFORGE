"""Everything from a BlueMoon checkout into STARFORGE in one go.

Usage:
  python -E Tools/import_all.py <BlueMoon root> [--only a,b] [--skip a,b] [--no-station] [--hud <BlueMoon_HUD_PNG dir>]
                                [--library <dir>] [--library-only] [--map <map.dmm | map.sfmap>]

1. Runs every converter in dependency order (content first: items.json and the item atlas; then what builds on it:
   stacks, crafting, xenoarch, robotics composites...; the station last: the map, its atlas, the HD remap of hd.json,
   then the animated and anchored objects that read the new atlas). Each step is timed and logged; a failed step is
   reported and the rest go on (--strict stops at the first failure).
2. Writes the .meta files Unity needs for new sprites (point filtering, no compression: the same import settings as the
   existing BM sprites), so a fresh import does not blur them.
3. --library <dir>: the whole of BlueMoon's art and sound, outside the Unity project (gigabytes: every .dmi state as a
   PNG strip, every sound, and an index of which BM types use which icon state), to pick from when porting the next
   thing. It is kept out of Resources on purpose: Unity puts everything under Resources into the build.

--map: the station is built from this map instead of BoxStation.dmm (a .dmm, or a .sfmap made in the map editor,
MapEditor/index.html); Tools/build_map.py runs just the station steps with it.

The art and sound are BlueMoon's (CC BY-SA 3.0), converted from the user's own checkout; nothing is downloaded.
"""
import json, os, re, shutil, subprocess, sys, time, uuid

HERE = os.path.dirname(os.path.abspath(__file__))
PROJECT = os.path.dirname(HERE)
RES = os.path.join(PROJECT, "Assets", "STARFORGE", "Resources")
STATION_DIR = os.path.join(RES, "Stations", "BoxStation")
STATION_MAP = "_maps/map_files/BoxStation/BoxStation.dmm"
STATION_NAME = "NTSS Box Station - Erida"

# name, script, needs (a step runs after the steps it needs)
STEPS = [
    ("content", "import_content.py", []),
    ("stacks", "import_stacks.py", ["content"]),
    ("crafting", "import_crafting.py", ["content"]),
    ("xenoarch", "import_xenoarch.py", ["content"]),
    ("reagents", "import_reagents.py", []),
    ("cooking", "import_cooking.py", ["content"]),
    ("botany", "import_botany.py", ["content"]),
    ("surgery", "import_surgery.py", ["content"]),
    ("construction", "import_construction.py", ["content"]),
    ("containers", "import_containers.py", ["content"]),
    ("chargers", "import_chargers.py", ["content"]),
    ("inhands", "import_inhands.py", ["content"]),
    ("characters", "import_characters.py", []),
    ("appearance", "import_appearance.py", []),
    ("languages", "import_languages.py", []),
    ("antag", "import_antag.py", ["content"]),
    ("bloodsucker", "import_bloodsucker.py", ["content"]),
    ("mail", "import_mail.py", ["content"]),
    ("mining", "import_mining.py", ["content"]),
    ("mod", "import_mod.py", ["content"]),
    ("paperwork", "import_paperwork.py", ["content"]),
    ("pipes", "import_pipes.py", []),
    ("power_art", "import_power_art.py", []),
    ("slimes", "import_slimes.py", []),
    ("spray", "import_spray.py", []),
    ("uses", "import_uses.py", ["content"]),   # BM attack_self as data: toggles, squeaks, figures, dice, boxes, chairs
    ("telecomms", "import_telecomms.py", []),   # BM telecomms machines: ids, autolinkers, frequencies
    ("medical", "import_medical.py", ["content"]),   # BM get_safe_blood, IV drip numbers, filled blood packs
    ("gear", "import_gear.py", ["content"]),   # BM door remotes (region access), GPS tags
    ("item_anims", "import_item_anims.py", ["content", "uses"]),   # BM animated item icons: every frame into the atlas
    ("smokables", "import_smokables.py", ["content"]),   # BM cigarettes: reagents, smoketime, butts, lit sprites
    ("canister", "import_canister.py", []),   # BM canister overlays: can-connector, pressure lights
    ("projectiles", "import_projectiles.py", []),   # BM bullet / laser / kinetic sprites, muzzle flashes, impacts
    ("ssu", "import_ssu.py", ["content"]),
    ("arcade", "import_arcade.py", ["content"]),
    ("diseases", "import_diseases.py", []),
    ("exports", "import_exports.py", []),
    ("bounties", "import_bounties.py", []),
    ("supply", "import_supply.py", []),
    ("books", "import_books.py", ["content"]),
    ("biogen", "import_biogen.py", []),
    ("dye", "import_dye.py", ["content"]),
    ("mutations", "import_mutations.py", []),
    ("radarmor", "import_radarmor.py", ["content"]),
    ("distill", "import_distill.py", ["content"]),
    ("dreams", "import_dreams.py", []),
    ("materials", "import_materials.py", ["content"]),
    ("loot", "import_loot.py", ["content"]),   # BM maintenance trash pile loot   # BM custom_materials of items (the recycler)   # BM washing machine dye registry   # BM biogenerator designs: biomass prices, reagents and things   # BM book and manual texts into items.json   # BM supply packs: the cargo catalogue, crates and their access   # BM cargo bounties: what CentCom asks for and pays   # BM cargo exports: prices and elasticity of everything CentCom buys   # BM diseases: stages, cures, spread, the stage_act symptoms   # BM battle arcade: worlds, gear, enemy names, prize pool
    ("vehicles", "import_vehicles.py", ["content"]),
    ("fx", "import_fx.py", []),
    ("sounds", "import_sounds.py", []),
    ("fauna", "import_fauna.py", []),
    ("station", None, ["content", "mining", "xenoarch"]),
    ("anims", "import_anims.py", ["station"]),
    ("anchored", "import_anchored.py", ["station"]),
    ("deconstruct", "import_deconstruct.py", ["station"]),
    ("airlocks", "import_airlocks.py", ["station"]),
]


def run(args, log):
    t = time.time()
    p = subprocess.run([sys.executable, "-E"] + args, cwd=PROJECT, capture_output=True, text=True, encoding="utf-8", errors="replace")
    log.write("$ " + " ".join(args) + "\n" + p.stdout + p.stderr + "\n")
    tail = (p.stdout.strip().splitlines() or [""])[-1]
    return p.returncode == 0, time.time() - t, tail if p.returncode == 0 else (p.stderr.strip().splitlines() or ["?"])[-1]


def station(bm, log, map_path=None):
    """The map: import into a scratch folder, keep hd.json's frame ids by sprite pixels (remap_hd), install it."""
    out = os.path.join(PROJECT, "..", "_station_import")
    os.makedirs(out, exist_ok=True)
    dmm = map_path or os.path.join(bm, STATION_MAP)
    if dmm.lower().endswith(".sfmap"):                     # a map from the editor: to .dmm, object for object
        sys.path.insert(0, HERE)
        import sfmap
        dmm = os.path.join(PROJECT, "..", "_station_map.dmm")
        with open(dmm, "w", encoding="utf-8", newline="\n") as f:
            f.write(sfmap.sfmap_to_dmm_text(sfmap.load_sfmap(map_path)))
    ok, dt, tail = run([os.path.join(HERE, "import_station.py"), bm, os.path.abspath(dmm), out, STATION_NAME], log)
    if not ok:
        return ok, dt, tail
    hd = os.path.join(STATION_DIR, "hd.json")
    if os.path.exists(hd):
        ok2, dt2, tail2 = run([os.path.join(HERE, "remap_hd.py"), STATION_DIR, out, hd], log)
        dt += dt2
        if not ok2:
            return ok2, dt, tail2
    for name in os.listdir(out):
        if name == "station.json" or re.match(r"(atlas_\d+|hotel_\w+)\.png$", name):   # the map, its atlas, the hotel room previews
            shutil.copy2(os.path.join(out, name), os.path.join(STATION_DIR, name))
    # BM smoothrocks for mineral rock: two smoothing sets on their own atlas sheet (Tools/rock_smoothing.py)
    ok3, dt3, tail3 = run([os.path.join(HERE, "rock_smoothing.py"), bm, os.path.basename(STATION_DIR)], log)
    dt += dt3
    if not ok3:
        return ok3, dt, tail3
    return True, dt, tail


def metas():
    """New PNGs under Resources get the import settings of the BM sprites already there (point filter, uncompressed)."""
    tpl_path = os.path.join(RES, "Sprites", "monkey.png.meta")
    if not os.path.exists(tpl_path):
        return 0
    tpl = open(tpl_path, encoding="utf-8").read()
    n = 0
    for root, _, files in os.walk(RES):
        for f in files:
            if f.endswith(".png") and not os.path.exists(os.path.join(root, f + ".meta")):
                open(os.path.join(root, f + ".meta"), "w", encoding="utf-8", newline="").write(
                    re.sub(r"guid: [0-9a-f]{32}", "guid: " + uuid.uuid4().hex, tpl, count=1))
                n += 1
    return n


def library(bm, out):
    """All of BM's icons and sounds, outside the project: <out>/icons/<dmi path>/<state>.png (frames across, dirs
    down), <out>/sound/..., <out>/index.json (every type: name, icon, icon_state; every dmi: its states)."""
    sys.path.insert(0, HERE)
    import dmi as dmi_reader
    from PIL import Image
    from dm_types import DMTypes
    icons, sounds, bad = 0, 0, 0
    index = {"icons": {}, "types": {}}
    for root, _, files in os.walk(bm):
        if os.sep + ".git" in root:
            continue
        for f in files:
            src = os.path.join(root, f)
            rel = os.path.relpath(src, bm).replace("\\", "/")
            if f.endswith(".dmi"):
                try:
                    im, w, h, states = dmi_reader.read_meta(src)
                except Exception:
                    bad += 1
                    continue
                folder = os.path.join(out, "icons", rel[:-4])
                os.makedirs(folder, exist_ok=True)
                names = []
                for s in states:
                    sheet = Image.new("RGBA", (w * s["frames"], h * s["dirs"]))
                    for fr in range(s["frames"]):
                        for d in range(s["dirs"]):
                            sheet.paste(dmi_reader.frame(im, w, h, s["index"] + fr * s["dirs"] + d), (fr * w, d * h))
                    safe = re.sub(r"[^\w.-]+", "_", s["name"]) or "_blank"
                    sheet.save(os.path.join(folder, safe + ".png"))
                    names.append({"state": s["name"], "file": safe + ".png", "dirs": s["dirs"], "frames": s["frames"]})
                index["icons"][rel] = {"w": w, "h": h, "states": names}
                icons += 1
            elif f.endswith((".ogg", ".wav")):
                dst = os.path.join(out, "sound", rel)
                os.makedirs(os.path.dirname(dst), exist_ok=True)
                if not os.path.exists(dst):
                    shutil.copy2(src, dst)
                sounds += 1
    db = DMTypes.load(bm)
    for t in db.types:
        if not t.startswith(("/obj", "/mob", "/turf", "/area")):
            continue
        ic, st = db.var(t, "icon"), db.var(t, "icon_state")
        index["types"][t] = {"name": db.string(db.var(t, "name")), "icon": (ic or "").strip().strip("'"), "state": db.string(st)}
    with open(os.path.join(out, "index.json"), "w", encoding="utf-8") as fh:
        json.dump(index, fh, ensure_ascii=False)
    return icons, sounds, bad, len(index["types"])


def main():
    try:
        sys.stdout.reconfigure(encoding="utf-8", errors="replace")   # Russian and BM symbols on a cp1251 console
    except Exception:
        pass
    a = sys.argv[1:]
    if not a:
        print(__doc__)
        return 1
    bm = a[0]
    opt = lambda k: a[a.index(k) + 1] if k in a and a.index(k) + 1 < len(a) else None
    only = set((opt("--only") or "").split(",")) - {""}
    skip = set((opt("--skip") or "").split(",")) - {""}
    if "--no-station" in a:
        skip |= {"station", "anims", "anchored"}
    lib = opt("--library")
    log_path = os.path.join(PROJECT, "..", "import_all.log")
    done, failed = set(), []
    with open(log_path, "w", encoding="utf-8") as log:
        if "--library-only" not in a:
            hud = opt("--hud")
            steps = list(STEPS)
            if hud:
                steps.insert(1, ("hud", "import_hud.py", []))
            for name, script, needs in steps:
                if (only and name not in only) or name in skip:
                    continue
                missing = [n for n in needs if n not in done and (not only or n in only) and n not in skip]
                if missing:
                    print("%-13s skipped: needs %s" % (name, ", ".join(missing)))
                    failed.append(name)
                    continue
                if name == "station":
                    ok, dt, tail = station(bm, log, opt("--map"))
                elif name == "hud":
                    ok, dt, tail = run([os.path.join(HERE, script), bm, hud, RES], log)
                else:
                    ok, dt, tail = run([os.path.join(HERE, script), bm, RES], log)
                print("%-13s %s %5.1f s  %s" % (name, "ok  " if ok else "FAIL", dt, tail[:100]))
                if ok:
                    done.add(name)
                else:
                    failed.append(name)
                    if "--strict" in a:
                        break
            print("new .meta files:", metas())
        if lib:
            t = time.time()
            icons, sounds, bad, types = library(bm, lib)
            print("library: %d icon files, %d sounds, %d types indexed (%d unreadable) in %.0f s -> %s" % (icons, sounds, types, bad, time.time() - t, lib))
    print("log:", os.path.abspath(log_path), "| failed:", ", ".join(failed) if failed else "none")
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
