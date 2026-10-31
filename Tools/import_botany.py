"""BlueMoon botany for STARFORGE: seeds and their stats, growing sprites, tray lights, what reagents do to plants.

Usage: python -E Tools/import_botany.py <BlueMoon root> <Unity Resources dir>
Writes Resources/Data/botany.json:
  seeds:   type, plantname, product, lifespan, endurance, maturation, production, yield, potency, growthstages,
           instability, weed_rate, weed_chance, reagents (reagents_add: id -> potency multiplier), mutates (mutatelist),
           traits (plant_gene/trait names: repeated_harvest, fungal_metabolism, weed_hardy, carnivory...), sprite
  grown:   product type -> its seed type (grown.dm seed), for the seed extractor
  chems:   reagent id -> effects parsed from on_hydroponics_apply: {target, k (per unit), lo, hi (random), c (constant),
           round}; target is a tray stat (water, health, toxic, pests, weeds) or a seed stat (potency, yield, ...)
  weeds:   the seeds weedinvasion() picks from, with their weights
and Resources/Sprites/plant_<species>.png (frames: grow1..growN, harvest, dead from the seed's growing_icon) and
tray_<light>.png (over_lowwater3, over_lownutri3, over_lowhealth3, over_alert3, over_harvest3), added to sprites.json.
EXTRA_ITEMS(db) lists seeds, products and the botanist's tools for import_content.
"""
import json, os, re, sys
from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from dm_types import DMTypes
import dmi as dmi_reader

SEEDS = "/obj/item/seeds"
ADULT = re.compile(r"(lewd|arous|aphro|crocin|penis|breast|genital)", re.I)
TRAY_STAT = {"adjustWater": "water", "adjustHealth": "health", "adjustToxic": "toxic", "adjustPests": "pests", "adjustWeeds": "weeds"}
SEED_STAT = {"adjust_potency": "potency", "adjust_yield": "yield", "adjust_endurance": "endurance", "adjust_lifespan": "lifespan",
             "adjust_production": "production", "adjust_instability": "instability", "adjust_weed_rate": "weed_rate",
             "adjust_weed_chance": "weed_chance"}
# weedinvasion(): switch(rand(1,18))
WEEDS = [("/obj/item/seeds/reishi", 3), ("/obj/item/seeds/nettle", 2), ("/obj/item/seeds/harebell", 2), ("/obj/item/seeds/amanita", 2),
         ("/obj/item/seeds/chanter", 2), ("/obj/item/seeds/tower", 2), ("/obj/item/seeds/plump", 2), ("/obj/item/seeds/starthistle", 3)]
TOOLS = ["/obj/item/plant_analyzer", "/obj/item/cultivator", "/obj/item/shovel/spade", "/obj/item/reagent_containers/glass/bucket",
         "/obj/item/reagent_containers/glass/bottle/nutrient/ez", "/obj/item/reagent_containers/glass/bottle/nutrient/l4z",
         "/obj/item/reagent_containers/glass/bottle/nutrient/rh", "/obj/item/reagent_containers/spray/pestspray",
         "/obj/item/reagent_containers/spray/plantbgone", "/obj/item/storage/bag/plants"]


def num(db, t, v, d):
    return db.number(db.var(t, v), d)


def dmi_path(db, t, var, default):
    raw = (db.var(t, var) or "").strip()
    m = re.match(r"'([^']+)'", raw)
    return m.group(1) if m else default


def state(db, t, var):
    s = db.string(db.var(t, var))
    return s if s and s != "null" else None


def seeds(db):
    out = []
    for t in sorted(db.types):
        if not t.startswith(SEEDS + "/") or t.startswith(SEEDS + "/sample"):
            continue
        product = (db.var(t, "product") or "").strip()
        name = db.string(db.var(t, "plantname")) or ""
        if not product.startswith("/obj/item") or not name or ADULT.search(t + " " + name):
            continue
        species = db.string(db.var(t, "species")) or t.rsplit("/", 1)[-1]
        grow = state(db, t, "icon_grow") or species + "-grow"
        out.append({
            "type": t, "plantname": name, "product": product,
            "lifespan": int(num(db, t, "lifespan", 25)), "endurance": int(num(db, t, "endurance", 15)),
            "maturation": int(num(db, t, "maturation", 6)), "production": int(num(db, t, "production", 6)),
            "yield": int(num(db, t, "yield", 3)), "potency": int(num(db, t, "potency", 10)),
            "growthstages": int(num(db, t, "growthstages", 6)), "instability": int(num(db, t, "instability", 5)),
            "weed_rate": int(num(db, t, "weed_rate", 1)), "weed_chance": int(num(db, t, "weed_chance", 5)),
            "reagents": [{"id": p, "amount": float(a)} for p, a in re.findall(r"(/datum/reagent[\w/]*)\s*=\s*([\d.]+)", db.var(t, "reagents_add") or "")],
            "mutates": re.findall(r"(/obj/item/seeds/[\w/]+)", db.var(t, "mutatelist") or ""),
            "traits": [g.rsplit("/", 1)[-1] for g in re.findall(r"/datum/plant_gene/trait[\w/]*", db.var(t, "genes") or "")],
            "_icon": dmi_path(db, t, "growing_icon", "icons/obj/hydroponics/growing.dmi"), "_grow": grow,
            "_harvest": state(db, t, "icon_harvest") or species + "-harvest", "_dead": state(db, t, "icon_dead") or species + "-dead",
            "sprite": "plant_" + re.sub(r"[^a-z0-9_]", "_", grow.lower().replace("-grow", "")),
        })
    return out


ARG = [
    (re.compile(r"^(-)?\s*round\(\s*chems\.get_reagent_amount\([\w.]+\)\s*\*\s*([\d.]+)\s*(?:,\s*[\d.]+)?\)$"), "k_round"),
    (re.compile(r"^(-)?\s*chems\.get_reagent_amount\([\w.]+\)\s*\*\s*([\d.]+)$"), "k"),
    (re.compile(r"^(-)?\s*round\(\s*chems\.get_reagent_amount\([\w.]+\)\s*\)$"), "one"),
    (re.compile(r"^(-)?\s*rand\(\s*([\d.]+)\s*,\s*([\d.]+)\s*\)$"), "rand"),
    (re.compile(r"^(-)?\s*([\d.]+)$"), "const"),
]


def chem_effects(root, db):
    """Every /datum/reagent/X/on_hydroponics_apply as plain effects; rand() and constants kept, odd formulas dropped."""
    out = {}
    for base in ("code", "modular_bluemoon", "modular_citadel", "modular_sand"):
        for dirpath, _, files in os.walk(os.path.join(root, base)):
            for f in files:
                if not f.endswith(".dm"):
                    continue
                src = open(os.path.join(dirpath, f), encoding="utf-8", errors="ignore").read()
                for m in re.finditer(r"^(/datum/reagent/[\w/]+)/on_hydroponics_apply\([^\n]*\)\n((?:[ \t]+[^\n]*\n|\n)+)", src, re.M):
                    rid, body = m.group(1), m.group(2)
                    fx = []
                    for who, call, arg in re.findall(r"\b(mytray|myseed)\.(\w+)\(([^()]*(?:\([^()]*(?:\([^()]*\)[^()]*)*\)[^()]*)*)\)", body):
                        if call in ("mutation_roll", "mutatespecie", "mutateweed", "mutatepest"):
                            fx.append({"target": call})
                            continue
                        target = TRAY_STAT.get(call) if who == "mytray" else SEED_STAT.get(call)
                        if not target:
                            continue
                        arg = arg.strip()
                        for rx, kind in ARG:
                            a = rx.match(arg)
                            if not a:
                                continue
                            sign = -1.0 if a.group(1) else 1.0
                            e = {"target": target}
                            if kind in ("k_round", "k"):
                                e["k"], e["round"] = sign * float(a.group(2)), kind == "k_round"
                            elif kind == "one":
                                e["k"], e["round"] = sign, True
                            elif kind == "rand":
                                e["lo"], e["hi"] = sign * float(a.group(2)), sign * float(a.group(3))
                            else:
                                e["c"] = sign * float(a.group(2))
                            fx.append(e)
                            break
                    if "remove_reagent(/datum/reagent/water" in body or "remove_reagent(src.type" in body:
                        fx.append({"target": "consume"})
                    if fx:
                        out[rid] = fx
    return out


def EXTRA_ITEMS(db):
    need = set(TOOLS)
    for s in seeds(db):
        need.update((s["type"], s["product"]))
    return {t for t in need if t in db.types}


if __name__ == "__main__":
    ROOT, RES = sys.argv[1], sys.argv[2]
    db = DMTypes.load(ROOT)
    OUT = os.path.join(RES, "Sprites")
    have = {i["type"] for i in json.load(open(os.path.join(RES, "Data", "items.json"), encoding="utf-8"))["items"]}
    entries, cache, done = [], {}, set()

    def sheet(path):
        if path not in cache:
            p = os.path.join(ROOT, path)
            cache[path] = dmi_reader.read_meta(p) if os.path.exists(p) else None
        return cache[path]

    def save(name, frames, W, H, src):
        img = Image.new("RGBA", (W * len(frames), H))
        for i, f in enumerate(frames):
            img.paste(f, (i * W, 0))
        img.save(os.path.join(OUT, name + ".png"))
        entries.append({"name": name, "frameWidth": W, "frameHeight": H, "frames": len(frames), "fps": 0.0, "source": "BlueMoon " + src})

    plants = []
    for s in seeds(db):
        if s["type"] not in have or s["product"] not in have:
            continue
        meta = sheet(s["_icon"])
        if meta is None:
            continue
        im, W, H, states = meta
        by = {st["name"]: st for st in states}
        stages = [by.get("%s%d" % (s["_grow"], i)) for i in range(1, s["growthstages"] + 1)]
        if not stages or any(x is None for x in stages):
            continue
        if s["sprite"] not in done:
            last = stages[-1]
            frames = [dmi_reader.frame(im, W, H, st["index"]).convert("RGBA") for st in stages]
            frames.append(dmi_reader.frame(im, W, H, by[s["_harvest"]]["index"] if s["_harvest"] in by else last["index"]).convert("RGBA"))
            frames.append(dmi_reader.frame(im, W, H, by[s["_dead"]]["index"] if s["_dead"] in by else last["index"]).convert("RGBA"))
            save(s["sprite"], frames, W, H, s["_icon"])
            done.add(s["sprite"])
        plants.append({k: v for k, v in s.items() if not k.startswith("_")})
    eq = sheet("icons/obj/hydroponics/equipment.dmi")
    im, W, H, states = eq
    by = {st["name"]: st for st in states}
    for light in ("lowwater", "lownutri", "lowhealth", "alert", "harvest"):
        save("tray_" + light, [dmi_reader.frame(im, W, H, by["over_%s3" % light]["index"]).convert("RGBA")], W, H, "icons/obj/hydroponics/equipment.dmi")
    path = os.path.join(RES, "Data", "sprites.json")
    man = json.load(open(path, encoding="utf-8"))
    names = {e["name"] for e in entries}
    man["sprites"] = [e for e in man["sprites"] if e["name"] not in names] + entries
    with open(path, "w", encoding="utf-8") as f:
        json.dump(man, f, ensure_ascii=False, indent=1)
    grown = []
    for t in sorted(db.types):
        sd = (db.var(t, "seed") or "").strip()
        if t in have and sd.startswith(SEEDS) and sd in have and (t.startswith("/obj/item/reagent_containers/food/snacks/grown") or t.startswith("/obj/item/grown")):
            grown.append({"product": t, "seed": sd})
    weeds = [{"seed": w, "weight": n} for w, n in WEEDS if any(p["type"] == w for p in plants)]
    data = {"seeds": plants, "grown": grown, "chems": [{"id": k, "effects": v} for k, v in sorted(chem_effects(ROOT, db).items())], "weeds": weeds}
    with open(os.path.join(RES, "Data", "botany.json"), "w", encoding="utf-8") as f:
        json.dump(data, f, ensure_ascii=False, indent=1)
    print("seeds", len(plants), "sprites", len(done), "grown", len(grown), "chems", len(data["chems"]), "weeds", len(weeds))
