"""BlueMoon mining for STARFORGE: ores, the mineral spawn table, digging tools, the mining vendor, the cave.

Usage: python -E Tools/import_mining.py <BlueMoon root> <Unity Resources dir>
Writes Resources/Data/mining.json:
  ores:    type, name, points (ore redemption), refined (sheet type), material (silo id), scan (scan_state), spread
           (spreadChance of the vein into neighbouring rock)
  spawn:   /turf/closed/mineral/random mineralSpawnChanceList as {ore, weight} (gibtonite, an explosive rock, is left out
           for now) and mineralChance
  picks:   digging tools (/obj/item/pickaxe*): toolspeed and digrange; a dig takes 40 ds × toolspeed
  prizes:  the mining equipment vendor (/obj/machinery/mineral/equipment_vendor prize_list): name, item, cost in points
and Resources/Sprites/ore_<Ore>.png: the mining scanner's ore marks (icons/effects/ore_visuals.dmi, the 32 px centre of
the 480 px overlay).
Also used by import_station.py: generate_cave() carves the mining asteroid with BM's CaveGenerator rules (45 % closed,
20 smoothing passes, birth over 4, death under 3); EXTRA_ITEMS(db) lists what import_content must export.
"""
import json, os, random, re, sys
from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from dm_types import DMTypes
import dmi as dmi_reader

SHEET_MATERIAL = {"/obj/item/stack/sheet/metal": "iron", "/obj/item/stack/sheet/glass": "glass", "/obj/item/stack/sheet/mineral/silver": "silver",
                  "/obj/item/stack/sheet/mineral/gold": "gold", "/obj/item/stack/sheet/mineral/diamond": "diamond",
                  "/obj/item/stack/sheet/mineral/uranium": "uranium", "/obj/item/stack/sheet/mineral/plasma": "plasma",
                  "/obj/item/stack/sheet/mineral/titanium": "titanium", "/obj/item/stack/sheet/bluespace_crystal": "bluespace",
                  "/obj/item/stack/sheet/mineral/bananium": "bananium"}
TOOLS = ["/obj/item/mining_scanner", "/obj/item/t_scanner/adv_mining_scanner", "/obj/item/storage/bag/ore", "/obj/item/card/mining_point_card"]


def collect(db, root):
    S = db.string
    ores = []
    for t in sorted(db.types):
        if not t.startswith("/obj/item/stack/ore/") or t.count("/") > 5:
            continue
        refined = (db.var(t, "refined_type") or "").strip()
        if not refined.startswith("/obj/item"):
            continue
        ores.append({"type": t, "name": S(db.var(t, "name")) or t.rsplit("/", 1)[-1], "points": float(db.number(db.var(t, "points"), 0) or 0),
                     "refined": refined, "material": SHEET_MATERIAL.get(refined, ""), "scan": S(db.var(t, "scan_state")) or "",
                     "spread": float(db.number(db.var(t, "spreadChance"), 0) or 0)})
    raw = db.var("/turf/closed/mineral/random", "mineralSpawnChanceList") or ""
    spawn = [{"ore": p, "weight": int(w)} for p, w in re.findall(r"(/obj/item/stack/ore/[\w/]+)\s*=\s*(\d+)", raw)]
    picks = []
    for t in sorted(db.types):
        if t.startswith("/obj/item/pickaxe") and "TOOL_MINING" in (db.var(t, "tool_behaviour") or ""):
            picks.append({"type": t, "speed": float(db.number(db.var(t, "toolspeed"), 1) or 0), "range": int(db.number(db.var(t, "digrange"), 1) or 1)})
    prizes = []
    src = open(os.path.join(root, "code/modules/mining/machine_vending.dm"), encoding="utf-8", errors="ignore").read()
    head = src.split("/obj/machinery/mineral/equipment_vendor/ui_interact")[0]
    for name, path, cost in re.findall(r'new /datum/data/mining_equipment\("([^"]+)",\s*(/obj/[\w/]+),\s*(\d+)', head):
        prizes.append({"name": name, "item": path, "cost": int(cost)})
    return {"ores": ores, "spawn": spawn, "chance": int(db.number(db.var("/turf/closed/mineral/random", "mineralChance"), 13) or 13),
            "picks": picks, "prizes": prizes}


def EXTRA_ITEMS(db, root):
    c = collect(db, root)
    need = set(TOOLS)
    for o in c["ores"]:
        need.update((o["type"], o["refined"]))
    need.update(p["type"] for p in c["picks"])
    need.update(p["item"] for p in c["prizes"])
    return {t for t in need if t in db.types}


def generate_cave(w, h, seed=1337):
    """BM CaveGenerator (rust-g cnoise): True = rock. Edges stay rock; a landing pad is cleared; the other pockets stay
    sealed in the rock for the miners to dig into; returns (rock grid, pad cell)."""
    rnd = random.Random(seed)
    g = [[rnd.random() < 0.45 or x in (0, w - 1) or y in (0, h - 1) for y in range(h)] for x in range(w)]
    for _ in range(20):
        n = [[False] * h for _ in range(w)]
        for x in range(w):
            for y in range(h):
                if x in (0, w - 1) or y in (0, h - 1):
                    n[x][y] = True
                    continue
                k = sum(1 for dx in (-1, 0, 1) for dy in (-1, 0, 1) if (dx or dy) and g[x + dx][y + dy])
                n[x][y] = (k >= 3) if g[x][y] else (k > 4)   # death under 3 (dies if fewer), birth over 4
        g = n
    px, py = 6, h // 2
    for x in range(px - 3, px + 4):
        for y in range(py - 3, py + 4):
            g[x][y] = False
    return g, (px, py)


def cave_sprites(root, atlas):
    """The rock and the asteroid floor (with BM's 20 % floor variance states) in the station atlas."""
    im, W, H, st = dmi_reader.read_meta(os.path.join(root, "icons/turf/mining.dmi"))
    by = {s["name"]: s for s in st}
    rock = atlas.add(("mining", "rock"), dmi_reader.frame(im, W, H, by["rock"]["index"]).convert("RGBA"))
    im, W, H, st = dmi_reader.read_meta(os.path.join(root, "icons/turf/floors.dmi"))
    by = {s["name"]: s for s in st}
    floors = [atlas.add(("mining", n), dmi_reader.frame(im, W, H, by[n]["index"]).convert("RGBA")) for n in ["asteroid"] + ["asteroid%d" % i for i in range(13)] if n in by]
    return rock, floors


if __name__ == "__main__":
    ROOT, RES = sys.argv[1], sys.argv[2]
    db = DMTypes.load(ROOT)
    c = collect(db, ROOT)
    have = {i["type"] for i in json.load(open(os.path.join(RES, "Data", "items.json"), encoding="utf-8"))["items"]}
    c["ores"] = [o for o in c["ores"] if o["type"] in have]
    c["spawn"] = [s for s in c["spawn"] if s["ore"] in have]
    c["picks"] = [p for p in c["picks"] if p["type"] in have]
    c["prizes"] = [p for p in c["prizes"] if p["item"] in have]
    with open(os.path.join(RES, "Data", "mining.json"), "w", encoding="utf-8") as f:
        json.dump(c, f, ensure_ascii=False, indent=1)
    # scanner marks
    im, W, H, st = dmi_reader.read_meta(os.path.join(ROOT, "icons/effects/ore_visuals.dmi"))
    entries = []
    for s in st:
        if not s["name"].startswith("rock_"):
            continue
        big = dmi_reader.frame(im, W, H, s["index"]).convert("RGBA")
        cx, cy = W // 2 - 16, H // 2 - 16
        name = "ore_" + s["name"][5:]
        big.crop((cx, cy, cx + 32, cy + 32)).save(os.path.join(RES, "Sprites", name + ".png"))
        entries.append({"name": name, "frameWidth": 32, "frameHeight": 32, "frames": 1, "fps": 0.0, "source": "BlueMoon icons/effects/ore_visuals.dmi"})
    path = os.path.join(RES, "Data", "sprites.json")
    man = json.load(open(path, encoding="utf-8"))
    names = {e["name"] for e in entries}
    man["sprites"] = [e for e in man["sprites"] if e["name"] not in names] + entries
    with open(path, "w", encoding="utf-8") as f:
        json.dump(man, f, ensure_ascii=False, indent=1)
    print("ores", len(c["ores"]), "spawn", [(s["ore"].rsplit("/", 1)[-1], s["weight"]) for s in c["spawn"]], "picks", len(c["picks"]), "prizes", len(c["prizes"]), "marks", len(entries))
