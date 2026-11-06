"""Charger and stun baton states of BlueMoon.

Usage: python -E Tools/import_chargers.py <BlueMoon root> <Unity Resources dir>
- cell charger (code/game/machinery/cell_charger.dm update_overlays): "ccharger-o0".."ccharger-o4" charge lamps;
  weapon recharger (recharger.dm): "recharger-empty", "-charging", "-full", "-fail", "-open". Written as
  Resources/Sprites/fx_<state>.png frame strips and added to Resources/Data/sprites.json.
- stun batons (stunbaton.dm update_icon_state): "<icon_state>_active" while on — added to the item atlas
  (Resources/Items/atlas_1.png, a free row) with the index in items.json "sOn".
"""
import json, os, re, sys
from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from dm_types import DMTypes
import dmi as dmi_reader

ROOT, RES = sys.argv[1], sys.argv[2]
db = DMTypes.load(ROOT)


def read(path):
    im, w, h, states = dmi_reader.read_meta(os.path.join(ROOT, path))
    text = Image.open(os.path.join(ROOT, path)).info.get("Description", "")
    delays = {}
    cur = None
    for line in text.splitlines():
        line = line.strip()
        if line.startswith("state ="):
            cur = line.split("=", 1)[1].strip().strip('"')
        elif line.startswith("delay =") and cur is not None:
            delays[cur] = [float(x) for x in line.split("=", 1)[1].split(",") if x.strip()]
    return im.convert("RGBA"), w, h, {s["name"]: s for s in states}, delays


def strip(path, state, name, sprites):
    im, w, h, st, delays = read(path)
    s = st[state]
    n = s["frames"]
    img = Image.new("RGBA", (w * n, h))
    for f in range(n):
        img.paste(dmi_reader.frame(im, w, h, s["index"] + f * s["dirs"]), (f * w, 0))
    img.save(os.path.join(RES, "Sprites", name + ".png"))
    d = delays.get(state) or [1.0]
    fps = round(10.0 / (sum(d) / len(d)), 2) if n > 1 else 0
    sprites[:] = [e for e in sprites if e["name"] != name]
    sprites.append({"name": name, "frameWidth": w, "frameHeight": h, "frames": n, "fps": fps, "source": "bluemoon"})
    return name


man_path = os.path.join(RES, "Data", "sprites.json")
man = json.load(open(man_path, encoding="utf-8"))
sp = man["sprites"]
made = []
for lvl in range(5):
    made.append(strip("icons/obj/power.dmi", "ccharger-o%d" % lvl, "fx_ccharger_o%d" % lvl, sp))
for st in ("empty", "charging", "full", "fail", "open"):
    made.append(strip("icons/obj/stationobjs.dmi", "recharger-" + st, "fx_recharger_" + st, sp))
with open(man_path, "w", encoding="utf-8") as f:
    json.dump(man, f, ensure_ascii=False, indent=1)
print("fx:", made)

# stun batons: the active icon into the item atlas
items_path = os.path.join(RES, "Data", "items.json")
data = json.load(open(items_path, encoding="utf-8"))
items, sprites = data["items"], data["sprites"]
atlas_path = os.path.join(RES, "Items", "atlas_1.png")
atlas = Image.open(atlas_path).convert("RGBA")
row_y = max(2048 - s["y"] for s in sprites if s["sheet"] == 1) + 4
x = 4
for it in items:
    if not it["type"].startswith("/obj/item/melee/baton") or it["type"] not in db.types:
        continue
    icon = db.string(db.var(it["type"], "icon"))
    state = db.string(db.var(it["type"], "icon_state"))
    if not icon or not state:
        continue
    try:
        im, w, h, st, _ = read(icon)
    except Exception:
        continue
    s = st.get(state + "_active")
    if s is None or w != 32 or h != 32:
        continue
    atlas.paste(dmi_reader.frame(im, w, h, s["index"]), (x, row_y))
    sprites.append({"sheet": 1, "x": x, "y": 2048 - row_y - 32, "w": 32, "h": 32})
    it["sOn"] = len(sprites) - 1
    x += 36
    print("baton on:", it["type"], state + "_active")
atlas.save(atlas_path)
with open(items_path, "w", encoding="utf-8") as f:
    json.dump(data, f, ensure_ascii=False, separators=(",", ":"))
