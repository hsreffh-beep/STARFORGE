"""Inflatable walls and doors (SierraBay12 code/game/objects/structures/inflatable.dm), for StationSim.Inflatables.

Usage: python -E Tools/import_inflatables.py <SierraBay12 root>

Items (Data/items.json, icons into the item atlas):
  /obj/item/inflatable/wall, /obj/item/inflatable/door          folded, deploy on an adjacent tile in a second
  /obj/item/inflatable/torn, /obj/item/inflatable/door/torn     punctured, useless
  /obj/item/storage/briefcase/inflatable                        the barrier box: 3 walls and 2 doors
Sprites (Resources/Sprites + sprites.json):
  fx_inflatable_wall, fx_inflatable_door_closed, fx_inflatable_door_open, fx_inflatable_door_opening (15 frames),
  fx_inflatable_door_closing (15 frames)
The art is SierraBay12's (Baystation 12, CC BY-SA 3.0), converted from the user's own checkout.
"""
import json, os, re, sys, uuid
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import dmi
from item_atlas import ItemAtlas

BAY = sys.argv[1]
RES = os.path.join(os.path.dirname(HERE), "Assets", "STARFORGE", "Resources")
icon = os.path.join(BAY, "icons", "obj", "structures", "inflatable.dmi")
box_icon = os.path.join(BAY, "icons", "obj", "tools", "inflatable_dispenser.dmi")
im, w, h, states = dmi.read_meta(icon)
by = {s["name"]: s for s in states}


def frame(name, k=0):
    s = by[name]
    return dmi.frame(im, w, h, s["index"] + k * s["dirs"]).convert("RGBA")


# ---- items
ipath = os.path.join(RES, "Data", "items.json")
data = json.load(open(ipath, encoding="utf-8-sig"))
items = data["items"]
atlas = ItemAtlas(RES, data["sprites"])
template = dict(next(x for x in items if x["type"] == "/obj/item/stack/sheet/metal"))


def item(t, name, desc, img, wclass=3, storage=0, storage_class=0, contents=None):
    old = next((x for x in items if x["type"] == t), None)
    it = dict(template) if old is None else old
    it.update({"type": t, "name": name, "desc": desc, "kind": "item", "tool": "none", "force": 0, "wclass": wclass, "slot": "",
               "material": "", "stack": 0, "throwforce": 0, "sharp": False, "verb": "", "storage": storage, "storageClass": storage_class,
               "contents": contents or []})
    it["s"] = atlas.replace(old["s"] if old else -1, img)
    if old is None:
        items.append(it)


item("/obj/item/inflatable/wall", "надувная стена", "Сложенная мембрана: раскрывается в большой куб. Держит воздух. Не протыкать.", frame("folded_wall"))
item("/obj/item/inflatable/door", "надувная дверь", "Сложенная мембрана: раскрывается в простую дверь. Держит воздух.", frame("folded_door"))
item("/obj/item/inflatable/torn", "порванная надувная стена", "Мембрана порвана: надуть её уже не выйдет.", frame("folded_wall_torn"))
item("/obj/item/inflatable/door/torn", "порванная надувная дверь", "Мембрана порвана: надуть её уже не выйдет.", frame("folded_door_torn"))
bim, bw, bh, bstates = dmi.read_meta(box_icon)
bs = next(s for s in bstates if s["name"] == "inf_box")
item("/obj/item/storage/briefcase/inflatable", "коробка надувных барьеров", "Надувные стены и двери: закрыть пробоину за секунды.",
     dmi.frame(bim, bw, bh, bs["index"]).convert("RGBA"), wclass=4, storage=7, storage_class=3,
     contents=["/obj/item/inflatable/wall"] * 3 + ["/obj/item/inflatable/door"] * 2)
atlas.save()
json.dump(data, open(ipath, "w", encoding="utf-8"), ensure_ascii=False, separators=(",", ":"))

# ---- the deployed structures' sprites
out = os.path.join(RES, "Sprites")
man_path = os.path.join(RES, "Data", "sprites.json")
man = json.load(open(man_path, encoding="utf-8"))
byname = {e["name"]: e for e in man["sprites"]}
tpl = open(os.path.join(out, "fx_fire.png.meta"), encoding="utf-8").read()


def strip(name, state):
    s = by[state]
    n = s["frames"]
    img = Image.new("RGBA", (w * n, h), (0, 0, 0, 0))
    for k in range(n):
        img.paste(frame(state, k), (k * w, 0))
    dst = os.path.join(out, name + ".png")
    img.save(dst)
    if not os.path.exists(dst + ".meta"):
        open(dst + ".meta", "w", encoding="utf-8", newline="").write(re.sub(r"guid: [0-9a-f]+", "guid: " + uuid.uuid4().hex, tpl))
    e = {"name": name, "frameWidth": w, "frameHeight": h, "frames": n, "fps": 15.0 if n > 1 else 0.0, "source": "sierra"}
    if name in byname:
        byname[name].update(e)
    else:
        man["sprites"].append(e)


strip("fx_inflatable_wall", "wall")
strip("fx_inflatable_door_closed", "door_closed")
strip("fx_inflatable_door_open", "door_open")
strip("fx_inflatable_door_opening", "door_opening")
strip("fx_inflatable_door_closing", "door_closing")
json.dump(man, open(man_path, "w", encoding="utf-8"), ensure_ascii=False, indent=1)
print("inflatables: 5 items, 5 sprites")
