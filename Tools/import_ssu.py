"""Suit storage unit overlays of BlueMoon (code/game/machinery/suit_storage_unit.dm update_overlays).

Usage: python -E Tools/import_ssu.py <BlueMoon root> <Unity Resources dir>
Writes Resources/FX/ssu/<base>_<state>.png for every state of icons/obj/machines/suit_storage.dmi and
Resources/Data/ssu.json: the base_icon_state ("classic" or "industrial") of every suit storage type.
"""
import json, os, sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from dm_types import DMTypes
import dmi as dmi_reader

ROOT, RES = sys.argv[1], sys.argv[2]
out = os.path.join(RES, "FX", "ssu")
os.makedirs(out, exist_ok=True)
im, w, h, states = dmi_reader.read_meta(os.path.join(ROOT, "icons/obj/machines/suit_storage.dmi"))
im = im.convert("RGBA")
for s in states:
    dmi_reader.frame(im, w, h, s["index"]).save(os.path.join(out, s["name"] + ".png"))
db = DMTypes.load(ROOT)
bases = []
for t in sorted(db.types):
    if t.startswith("/obj/machinery/suit_storage_unit"):
        b = db.string(db.var(t, "base_icon_state")) or db.string(db.var(t, "icon_state")) or "classic"
        bases.append({"type": t, "base": b})
with open(os.path.join(RES, "Data", "ssu.json"), "w", encoding="utf-8") as f:
    json.dump({"units": bases}, f, ensure_ascii=False, indent=0)
print("states", len(states), "types", len(bases))
