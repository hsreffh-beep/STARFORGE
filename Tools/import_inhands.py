"""In-hand sprites of BlueMoon items (lefthand_file / righthand_file, item_state or icon_state).

Usage: python -E Tools/import_inhands.py <BlueMoon root> <Unity Resources dir>
Needs Resources/Data/items.json (import_content.py). Writes Resources/Characters/inhands_<n>.png
(4-direction 128x32 strips in S,N,E,W order, packed into 2048 sheets) and Resources/Data/inhands.json.
BM draws these over the whole body, so the item sits in the hand and turns with the person.
"""
import json, os, sys
from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from dm_types import DMTypes
import dmi as dmi_reader
import toggle_states

ROOT, RES = sys.argv[1], sys.argv[2]
db = DMTypes.load(ROOT)
items = json.load(open(os.path.join(RES, "Data", "items.json"), encoding="utf-8"))["items"]

_dmi = {}


def frame(icon, state, d):
    if icon not in _dmi:
        path = os.path.join(ROOT, icon)
        try:
            im, w, h, states = dmi_reader.read_meta(path) if os.path.isfile(path) else (None, 0, 0, [])
            _dmi[icon] = (im.convert("RGBA") if im else None, w, h, {s["name"]: s for s in states})
        except Exception:
            _dmi[icon] = (None, 0, 0, {})
    im, w, h, states = _dmi[icon]
    s = states.get(state)
    if im is None or s is None or w != 32 or h != 32:
        return None
    return dmi_reader.frame(im, w, h, s["index"] + min(d, s["dirs"] - 1))


SIZE = 2048
sheets, strips, done = [], [], {}
cur = [SIZE, 0]   # x, y of the next free slot


def add(img):
    global cur
    if cur[0] + 128 > SIZE:
        cur = [0, cur[1] + 32]
    if not sheets or cur[1] + 32 > SIZE:
        sheets.append(Image.new("RGBA", (SIZE, SIZE)))
        cur = [0, 0]
    sheets[-1].paste(img, tuple(cur))
    strips.append([len(sheets) - 1, cur[0], SIZE - cur[1] - 32])
    cur[0] += 128
    return len(strips) - 1


def strip(icon, state):
    key = (icon, state)
    if key in done:
        return done[key]
    fr = [frame(icon, state, d) for d in range(4)]
    res = -1
    if all(f is not None for f in fr):
        img = Image.new("RGBA", (128, 32))
        for d, f in enumerate(fr):
            img.paste(f, (d * 32, 0))
        if img.getbbox() is not None:
            res = add(img)
    done[key] = res
    return res


def S(v):
    return db.string(v) if v else None


out = []
for it in items:
    t = it["type"]
    if t not in db.types:
        continue
    lf = S(db.var(t, "lefthand_file")) or "icons/mob/inhands/items_lefthand.dmi"
    rf = S(db.var(t, "righthand_file")) or "icons/mob/inhands/items_righthand.dmi"
    for st in (S(db.var(t, "item_state")), S(db.var(t, "icon_state"))):
        if not st:
            continue
        l, r = strip(lf, st), strip(rf, st)
        if l >= 0 and r >= 0:
            e = {"type": t, "l": l, "r": r, "lOn": -1, "rOn": -1}
            for on in toggle_states.inhand_on_candidates(db, t, S(db.var(t, "icon_state")) or ""):
                lo, ro = strip(lf, on), strip(rf, on)
                if lo >= 0 and ro >= 0:
                    e["lOn"], e["rOn"] = lo, ro
                    break
            out.append(e)
            break

for i, sh in enumerate(sheets):
    sh.save(os.path.join(RES, "Characters", "inhands_%d.png" % i))
with open(os.path.join(RES, "Data", "inhands.json"), "w", encoding="utf-8") as f:
    json.dump({"sheets": len(sheets), "strips": [{"sheet": s[0], "x": s[1], "y": s[2]} for s in strips], "items": out}, f, ensure_ascii=False)
print("items with inhands:", len(out), "of", len(items), "strips:", len(strips), "sheets:", len(sheets))
