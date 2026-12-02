# -*- coding: utf-8 -*-
"""Securitron / firebot / cleanbot sprites for STARFORGE (BlueMoon icons/mob/aibots.dmi).

Usage: python -E Tools/import_bots.py <BlueMoon root> <Unity Resources dir>
Writes Resources/Sprites/bot_*.png and adds/updates their entries in
Resources/Data/sprites.json. A strip is dir-major: south, north, east, west, and
inside every facing the animation frames, exactly like the medibot strip.
"""
import json, os, sys
from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import dmi

root, res = sys.argv[1], sys.argv[2]
out_dir = os.path.join(res, "Sprites")
json_path = os.path.join(res, "Data", "sprites.json")

# source file, state, strip name
WANT = [
    ("icons/mob/aibots.dmi", "secbot", "secbot"),
    ("icons/mob/aibots.dmi", "secbot-c", "secbot_hunt"),
    ("icons/mob/aibots.dmi", "firebot0", "firebot_off"),
    ("icons/mob/aibots.dmi", "firebot1", "firebot_on"),
    ("icons/mob/aibots.dmi", "firebots1", "firebot_stationary"),
    ("icons/mob/aibots.dmi", "cleanbot0", "cleanbot_off"),
    ("icons/mob/aibots.dmi", "cleanbot1", "cleanbot_on"),
    ("icons/mob/aibots.dmi", "cleanbot-c", "cleanbot_clean"),
    # BM bot construction frames (construction.dm)
    ("icons/mob/aibots.dmi", "bucket_proxy", "botasm_cleanbot"),
    ("icons/mob/aibots.dmi", "firebot_arm", "botasm_firebot"),
    ("icons/mob/aibots.dmi", "firebot_helmet", "botasm_firebot_helmet"),
    ("icons/mob/aibots.dmi", "firstaid_arm", "botasm_medbot"),
    ("icons/mob/aibots.dmi", "helmet_signaler", "botasm_secbot"),
]

data = json.load(open(json_path, encoding="utf-8-sig"))
entries = data["sprites"]
by_name = {e["name"]: e for e in entries}

meta = {}


def sheet(path):
    if path not in meta:
        meta[path] = dmi.read_meta(os.path.join(root, path))
    return meta[path]


def find(states, state):
    return next((q for q in states if q["name"] == state), None)


for path, state, name in WANT:
    im, w, h, states = sheet(path)
    s = find(states, state)
    if s is None:
        print("state not found:", path, state)
        continue
    dirs = s["dirs"]
    count = s["frames"]
    delays = s.get("delays") or []
    fps = 0.0
    if count > 1 and delays:
        fps = round(10.0 / max(0.1, delays[0]), 3)   # BYOND delay is deciseconds
    frames = []
    for d in range(dirs):
        for f in range(count):
            frames.append(dmi.frame(im, w, h, s["index"] + f * dirs + d))
    img = Image.new("RGBA", (w * len(frames), h))
    for i, fr in enumerate(frames):
        img.paste(fr, (i * w, 0))
    img.save(os.path.join(out_dir, name + ".png"))
    entry = {"name": name, "frameWidth": w, "frameHeight": h, "frames": len(frames), "fps": fps,
             "source": "BlueMoon " + path + ":" + state}
    if name in by_name:
        by_name[name].update(entry)
    else:
        entries.append(entry)
        by_name[name] = entry
    print("wrote", name + ".png", w, "x", h, "frames", len(frames), "fps", fps)

with open(json_path, "w", encoding="utf-8") as f:
    json.dump(data, f, ensure_ascii=False, indent=1)
print("sprites.json entries:", len(entries))
