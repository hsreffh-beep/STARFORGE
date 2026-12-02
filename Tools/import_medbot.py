# -*- coding: utf-8 -*-
"""Medibot sprites for STARFORGE: the bot bodies of BlueMoon's aibots.dmi.

Usage: python -E Tools/import_medbot.py <BlueMoon root> <Unity Resources dir>
Writes Resources/Sprites/medibot.png (4 facings S N E W, one frame each) and adds
the strip's entry to Resources/Data/sprites.json (same layout import_fauna.py uses).
"""
import json, os, sys
from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import dmi

root, res = sys.argv[1], sys.argv[2]
src = os.path.join(root, "icons", "mob", "aibots.dmi")
out_dir = os.path.join(res, "Sprites")
json_path = os.path.join(res, "Data", "sprites.json")

# state name -> strip name: the medibot's two kit skins, static pose
WANT = [("medibot0", "medibot"), ("medibot1", "medibot_deluxe")]

im, w, h, states = dmi.read_meta(src)
data = json.load(open(json_path, encoding="utf-8-sig"))
entries = data["sprites"]
known = {e["name"] for e in entries}

for state, name in WANT:
    s = next((q for q in states if q["name"] == state), None)
    if s is None:
        print("state not found:", state)
        continue
    n = min(4, s["dirs"])
    frames = [dmi.frame(im, w, h, s["index"] + d) for d in range(n)]
    img = Image.new("RGBA", (w * len(frames), h))
    for i, f in enumerate(frames):
        img.paste(f, (i * w, 0))
    img.save(os.path.join(out_dir, name + ".png"))
    if name not in known:
        entries.append({"name": name, "frameWidth": w, "frameHeight": h, "frames": len(frames), "fps": 0.0, "source": "BlueMoon icons/mob/aibots.dmi:" + state})
    print("wrote", name + ".png", w, "x", h, "frames", len(frames))

with open(json_path, "w", encoding="utf-8") as f:
    json.dump(data, f, ensure_ascii=False, indent=1)
print("sprites.json entries:", len(entries))
