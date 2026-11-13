"""Animated item icons of BlueMoon: every item whose BM icon_state has more than one frame (Hilbert's Hotel sphere,
anomaly cores, bluespace crystals, flares, glowsticks, beacons, toys...) gets its frames in the item atlas.

Usage: python -E Tools/import_item_anims.py <BlueMoon root> <Unity Resources dir>      (after import_content.py)

For each item in Data/items.json: its BM icon and icon_state; when the state has frames > 1 and the item's picture in
the atlas is that state's first frame as BM draws it (no colouring applied at import), the frames of the first direction
are appended to the atlas (Tools/item_atlas.py; re-running draws over the frames it added before) and the item gets
  anim   [sprite index of frame 0, frame 1, ...]   (frame 0 is the item's own picture)
  delays [deciseconds of each frame]               (DMI delay; 1 when missing)
"""
import json, os, sys
from PIL import Image, ImageChops

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from dm_types import DMTypes
import dmi as dmi_reader
from item_atlas import ItemAtlas

ROOT, RES = sys.argv[1], sys.argv[2]
db = DMTypes.load(ROOT)
S = lambda raw: db.string(raw) if raw else None
items_path = os.path.join(RES, "Data", "items.json")
data = json.load(open(items_path, encoding="utf-8-sig"))
items, sprites = data["items"], data["sprites"]
atlas = ItemAtlas(RES, sprites)
_dmi = {}
_sheets = {}


def meta(icon):
    if icon not in _dmi:
        try:
            im, w, h, sts = dmi_reader.read_meta(os.path.join(ROOT, icon))
            _dmi[icon] = (im.convert("RGBA"), w, h, {s["name"]: s for s in sts})
        except Exception:
            _dmi[icon] = (None, 0, 0, {})
    return _dmi[icon]


def atlas_img(idx):
    r = sprites[idx]
    n = r["sheet"]
    if n not in _sheets:
        _sheets[n] = Image.open(os.path.join(RES, "Items", "atlas_%d.png" % n)).convert("RGBA")
    sh = _sheets[n]
    top = sh.height - r["y"] - r["h"]
    return sh.crop((r["x"], top, r["x"] + r["w"], top + r["h"]))


done = {}
count = 0
for it in items:
    t = it["type"]
    if t not in db.types or it.get("s", -1) < 0:
        continue
    icon, state = S(db.var(t, "icon")), S(db.var(t, "icon_state")) or ""
    if not icon:
        continue
    im, w, h, sts = meta(icon)
    s = sts.get(state)
    if im is None or s is None or s["frames"] < 2:
        it.pop("anim", None); it.pop("delays", None)
        continue
    frames = [dmi_reader.frame(im, w, h, s["index"] + f * s["dirs"]) for f in range(s["frames"])]
    own = atlas_img(it["s"])
    if own.size != frames[0].size or ImageChops.difference(own, frames[0]).getbbox() is not None:
        continue   # recoloured or composed at import: the plain frames would not match
    key = (icon, state)
    if key not in done:
        old = it.get("anim") or []
        idx = [it["s"]]
        for f in range(1, len(frames)):
            idx.append(atlas.replace(old[f] if f < len(old) else -1, frames[f]))
        done[key] = idx
    idx = done[key]
    if idx[0] != it["s"]:
        idx = [it["s"]] + idx[1:]
    it["anim"] = idx
    d = s.get("delays") or []
    it["delays"] = [float(d[f]) if f < len(d) else 1.0 for f in range(len(frames))]
    count += 1
atlas.save()
with open(items_path, "w", encoding="utf-8") as f:
    json.dump(data, f, ensure_ascii=False, separators=(",", ":"))
print("animated items", count, "distinct animations", len(done))
