"""How filled containers look in BlueMoon, into Resources/Sprites/containers_atlas.png + Resources/Data/containers.json.

Usage: python -E Tools/import_containers.py <BlueMoon root> <Unity Resources dir>

  - Drinking glasses (food_and_drinks/drinks/drinks/drinkingglass.dm on_reagent_change): the master reagent's
    glass_icon_state from icons/obj/drinks.dmi becomes the glass's picture, with its glass_name; without one, the
    "glassoverlay" tinted with the mix colour over "glass_empty".
  - Beakers, bottles, syringes, droppers, blood and chem packs (glass.dm, bottle.dm, ... update_overlays): a filling
    from icons/obj/reagentfillings.dmi named after the container's icon_state and the fill level, tinted with
    mix_color_from_reagents. The level steps are each family's own (beaker: -10 10 25 50 75 80 100; bottle: -10 25 50 75 100).
Writes one atlas of 32x32 cells; containers.json maps glass states, filling states and item types to cells.
"""
import json, os, re, sys
from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import dmi
from dm_types import DMTypes

BM, RES = sys.argv[1], sys.argv[2]
db = DMTypes.load(BM)
ADULT = re.compile(r"(semen|\bcum\b|lewd|arous|aphro|genital|breast|penis|crocin|hexacrocin|camphor|nympho|fermi_?(breast|penis|ass))", re.I)


def S(v):
    if v is None:
        return None
    v = v.strip()
    if len(v) >= 2 and v[0] == '"' and v[-1] == '"':
        return v[1:-1]
    return v


cells, index = [], {}


def add(name, img):
    if name in index:
        return index[name]
    index[name] = len(cells)
    cells.append(img)
    return index[name]


# drinks.dmi
im, W, H, st = dmi.read_meta(os.path.join(BM, "icons/obj/drinks.dmi"))
im = im.convert("RGBA")
drinks = {s["name"]: s for s in st}
frame = lambda s: dmi.frame(im, W, H, drinks[s]["index"]).convert("RGBA")
add("drink:glass_empty", frame("glass_empty"))
if "glassoverlay" in drinks:
    add("drink:glassoverlay", frame("glassoverlay"))
glasses = []
for t in sorted(db.types):
    if not t.startswith("/datum/reagent/") or ADULT.search(t):
        continue
    gis = S(db.var(t, "glass_icon_state"))
    icon = S(db.var(t, "glass_icon")) or ""
    if icon == "null":
        icon = ""
    name = S(db.var(t, "glass_name")) or ""
    if not gis or (icon and "drinks.dmi" not in icon) or gis not in drinks or ADULT.search(name):
        continue
    add("drink:" + gis, frame(gis))
    glasses.append({"id": t, "state": gis, "name": name})

# reagentfillings.dmi
im2, W2, H2, st2 = dmi.read_meta(os.path.join(BM, "icons/obj/reagentfillings.dmi"))
im2 = im2.convert("RGBA")
for s in st2:
    add("fill:" + s["name"], dmi.frame(im2, W2, H2, s["index"]).convert("RGBA"))
fill_bases = sorted({re.sub(r"-?\d+$", "", s["name"]) for s in st2})

# which items fill which way: the type's icon_state names its filling
items = json.load(open(os.path.join(RES, "Data", "items.json"), encoding="utf-8"))["items"]
fills = []
for it in items:
    t = it["type"]
    if not t.startswith("/obj/item/reagent_containers/") or it.get("volume", 0) <= 0:
        continue
    state = S(db.var(t, "icon_state")) or ""
    if state in fill_bases:
        family = "bottle" if "/glass/bottle" in t or "/drinks/bottle" in t else "beaker"
        fills.append({"type": t, "base": state, "family": family})

cols = 24
rows = (len(cells) + cols - 1) // cols
atlas = Image.new("RGBA", (cols * 32, rows * 32), (0, 0, 0, 0))
for i, c in enumerate(cells):
    atlas.paste(c, ((i % cols) * 32, (i // cols) * 32))
atlas.save(os.path.join(RES, "Sprites", "containers_atlas.png"))
with open(os.path.join(RES, "Data", "containers.json"), "w", encoding="utf-8") as f:
    json.dump({"source": "BlueMoon drinkingglass.dm, glass.dm, bottle.dm; icons/obj/drinks.dmi, reagentfillings.dmi",
               "columns": cols, "cells": [{"name": k, "i": v} for k, v in sorted(index.items(), key=lambda kv: kv[1])],
               "glasses": glasses, "fills": fills}, f, ensure_ascii=False, indent=0)
print("cells", len(cells), "glasses", len(glasses), "filled container types", len(fills))
