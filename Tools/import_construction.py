"""Construction of BlueMoon: girders, machine and computer frames, reinforced wall stages, circuit boards.

Usage: python -E Tools/import_construction.py <BlueMoon root> <Unity Resources dir>
Sprites (Resources/Sprites/fx_*.png + Data/sprites.json):
  fx_girder, fx_girder_displaced, fx_girder_reinforced      icons/obj/structures.dmi
  fx_mframe_0..2                                             machine frame box_0..2 (icons/obj/stock_parts.dmi)
  fx_cframe_<state>_<S|N|E|W>, state 0..4                    computer frame (stock_parts.dmi "0".."4", 4 dirs)
  fx_rwall_1..6                                              reinforced wall deconstruction stages
Data/construction.json:
  boards: circuit boards whose machine is on the map — build path, frame kind, req_components
  machines: map machine types and their board (the "circuit" var), for taking them apart
"""
import json, os, re, sys
from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from dm_types import DMTypes
import dmi as dmi_reader

ROOT, RES = sys.argv[1], sys.argv[2]
db = DMTypes.load(ROOT)
man_path = os.path.join(RES, "Data", "sprites.json")
man = json.load(open(man_path, encoding="utf-8"))
sp = man["sprites"]
_icons = {}


def icon(path):
    if path not in _icons:
        im, w, h, st = dmi_reader.read_meta(os.path.join(ROOT, path))
        _icons[path] = (im.convert("RGBA"), w, h, {s["name"]: s for s in st})
    return _icons[path]


def put(name, path, state, d=0):
    im, w, h, st = icon(path)
    s = st[state]
    img = dmi_reader.frame(im, w, h, s["index"] + min(d, s["dirs"] - 1))
    img.save(os.path.join(RES, "Sprites", name + ".png"))
    entry = {"name": name, "frameWidth": w, "frameHeight": h, "frames": 1, "fps": 0, "source": "bluemoon"}
    at = [i for i, e in enumerate(sp) if e["name"] == name]   # updated where it stands, so the manifest keeps its order
    if at:
        sp[at[0]] = entry
        sp[:] = [e for i, e in enumerate(sp) if e["name"] != name or i == at[0]]
    else:
        sp.append(entry)
    return name


made = []
made += [put("fx_girder", "icons/obj/structures.dmi", "girder"), put("fx_girder_displaced", "icons/obj/structures.dmi", "displaced"),
         put("fx_girder_reinforced", "icons/obj/structures.dmi", "reinforced")]
for i in range(3):
    made.append(put("fx_mframe_%d" % i, "icons/obj/stock_parts.dmi", "box_%d" % i))
for st in range(5):
    for d, letter in enumerate("SNEW"):
        made.append(put("fx_cframe_%d_%s" % (st, letter), "icons/obj/stock_parts.dmi", str(st), d))
for i in range(1, 7):
    made.append(put("fx_rwall_%d" % i, "icons/turf/walls/reinforced_wall.dmi", "r_wall-%d" % i))
with open(man_path, "w", encoding="utf-8") as f:
    json.dump(man, f, ensure_ascii=False, indent=1)
print("sprites", len(made))

station = json.load(open(os.path.join(RES, "Stations", "BoxStation", "station.json"), encoding="utf-8"))
items = {i["type"] for i in json.load(open(os.path.join(RES, "Data", "items.json"), encoding="utf-8"))["items"]}
on_map = {m["type"] for m in station["machines"]} | {o["type"] for o in station["objects"] if o["kind"] in ("machine", "computer")}
on_map |= {t["type"] for t in station.get("templates", []) if t.get("kind") in ("machine", "computer") and t.get("cls")}   # placeable ones with a class (sat_control...)


def parts_of(t):
    raw = db.var(t, "req_components") or ""
    out = []
    for path, n in re.findall(r'(/obj/item/[\w/]+)\s*=\s*(\d+)', raw):
        out.append({"type": path, "count": int(n)})
    return out


boards = []
for t in sorted(db.types):
    if not t.startswith("/obj/item/circuitboard/"):
        continue
    kind = "computer" if t.startswith("/obj/item/circuitboard/computer") else "machine" if t.startswith("/obj/item/circuitboard/machine") else None
    if kind is None or t not in items:
        continue
    build = (db.var(t, "build_path") or "").strip()
    if not build.startswith("/obj/machinery") or build not in on_map:
        continue
    parts = parts_of(t) if kind == "machine" else []
    if any(p["type"] not in items and not p["type"].startswith("/obj/item/stack") for p in parts):
        parts = [p for p in parts if p["type"] in items or p["type"].startswith("/obj/item/stack")]
    boards.append({"type": t, "build": build, "frame": kind, "parts": parts, "name": db.string(db.var(t, "name")) or t.split("/")[-1]})
machines = []
for t in sorted(on_map):
    circ = (db.var(t, "circuit") or "").strip()
    if circ.startswith("/obj/item/circuitboard") and circ in items:
        machines.append({"type": t, "board": circ})
with open(os.path.join(RES, "Data", "construction.json"), "w", encoding="utf-8") as f:
    json.dump({"boards": boards, "machines": machines}, f, ensure_ascii=False, indent=0)
print("boards", len(boards), "machines with boards", len(machines))
