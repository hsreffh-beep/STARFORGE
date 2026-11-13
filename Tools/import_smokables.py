"""Cigarettes, cigars and pipes of BlueMoon as data for StationSim.Smoking (code/game/objects/items/cigs_lighters.dm).

Usage: python -E Tools/import_smokables.py <BlueMoon root> <Unity Resources dir>      (after import_content.py)

Patches Resources/Data/items.json for every /obj/item/clothing/mask/cigarette type:
  volume, reagents   chem_volume (30) and list_reagents (nicotine 15 for a plain cigarette)
  smokeTime          smoketime: process ticks of SSobj (2 s each) it burns
  butt               type_butt: what is left when it burns out
  sOn                the lit picture (icon_on in its icon), drawn over its old one when re-run
"""
import json, os, re, sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from dm_types import DMTypes
import dmi as dmi_reader
from item_atlas import ItemAtlas

ROOT, RES = sys.argv[1], sys.argv[2]
db = DMTypes.load(ROOT)
S = lambda raw: db.string(raw) if raw else None
N = lambda t, k, d: db.number(db.var(t, k), d)
items_path = os.path.join(RES, "Data", "items.json")
data = json.load(open(items_path, encoding="utf-8-sig"))
atlas = ItemAtlas(RES, data["sprites"])
_dmi = {}


def state_img(icon, state):
    if not icon or not state:
        return None
    if icon not in _dmi:
        try:
            im, w, h, sts = dmi_reader.read_meta(os.path.join(ROOT, icon))
            _dmi[icon] = (im.convert("RGBA"), w, h, {s["name"]: s for s in sts})
        except Exception:
            _dmi[icon] = (None, 0, 0, {})
    im, w, h, sts = _dmi[icon]
    s = sts.get(state)
    return None if im is None or s is None else dmi_reader.frame(im, w, h, s["index"])


n = 0
for it in data["items"]:
    t = it["type"]
    if not t.startswith("/obj/item/clothing/mask/cigarette") or t not in db.types:
        continue
    raw = db.var(t, "list_reagents") or ""
    reag = [{"id": p, "amount": float(a)} for p, a in re.findall(r"(/datum/reagent[\w/]*)\s*=\s*([\d.]+)", raw)]
    it["reagents"] = reag
    it["volume"] = float(N(t, "chem_volume", 30) or 30)
    it["smokeTime"] = float(N(t, "smoketime", 300) or 300)
    butt = (db.var(t, "type_butt") or "").strip()
    it["butt"] = butt if butt.startswith("/obj/item") else ""
    img = state_img(S(db.var(t, "icon")), S(db.var(t, "icon_on")))
    if img is not None and img.getbbox():
        it["sOn"] = atlas.replace(it.get("sOn", -1), img)
    n += 1
atlas.save()
# the ash a trodden-out cigarette leaves (/obj/effect/decal/cleanable/ash): a floor mess sprite
ash = state_img("icons/obj/objects.dmi", "ash")
if ash is not None:
    ash.save(os.path.join(RES, "Sprites", "fx_bm_ash.png"))
    sp_path = os.path.join(RES, "Data", "sprites.json")
    man = json.load(open(sp_path, encoding="utf-8"))
    man["sprites"] = [e for e in man["sprites"] if e["name"] != "fx_bm_ash"] + [{"name": "fx_bm_ash", "frameWidth": ash.size[0], "frameHeight": ash.size[1], "frames": 1, "fps": 0.0, "source": "BlueMoon icons/obj/objects.dmi ash"}]
    with open(sp_path, "w", encoding="utf-8") as f:
        json.dump(man, f, ensure_ascii=False, indent=1)
with open(items_path, "w", encoding="utf-8") as f:
    json.dump(data, f, ensure_ascii=False, separators=(",", ":"))
print("smokables", n)
