# -*- coding: utf-8 -*-
"""Sleeper and cryo cell sprites for STARFORGE (BlueMoon sleeper.dmi, cryogenics.dmi).

Usage: python -E Tools/import_medmachines.py <BlueMoon root> <Unity Resources dir>
Writes Resources/Sprites/med_*.png and adds/updates their entries in
Resources/Data/sprites.json. A strip is dir-major: south, north, east, west, and
inside every facing the animation frames, so a view can pick
frames[dir * frameCount + animatedFrame].

The cryo cell (code/.../unary_devices/cryo.dm) is a static pod-* icon with a
cover-* overlay on top (the glass and its working shimmer), so those strips are
composited here: pod-off + cover-off, pod-open, pod-on + cover-on.
"""
import json, os, sys
from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import dmi

root, res = sys.argv[1], sys.argv[2]
out_dir = os.path.join(res, "Sprites")
json_path = os.path.join(res, "Data", "sprites.json")

# source file, base state, overlay state, strip name
WANT = [
    ("icons/obj/machines/sleeper.dmi", "sleeper", None, "med_sleeper"),
    ("icons/obj/machines/sleeper.dmi", "sleeper-open", None, "med_sleeper_open"),
    ("icons/obj/cryogenics.dmi", "pod-off", "cover-off", "med_cryo_off"),
    ("icons/obj/cryogenics.dmi", "pod-open", None, "med_cryo_open"),
    ("icons/obj/cryogenics.dmi", "pod-on", "cover-on", "med_cryo_on"),
]
STALE = ["med_cryo_occupied"]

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


for path, state, overlay, name in WANT:
    im, w, h, states = sheet(path)
    s = find(states, state)
    ov = find(states, overlay) if overlay else None
    if s is None or (overlay and ov is None):
        print("state not found:", path, state, overlay)
        continue
    dirs = s["dirs"]
    count = max(s["frames"], ov["frames"] if ov else 1)
    fps = 0.0
    anim = ov if ov is not None and ov["frames"] > 1 else s
    delays = anim.get("delays") or []
    if count > 1 and delays:
        fps = round(10.0 / max(0.1, delays[0]), 3)   # BYOND delay is deciseconds
    frames = []
    for d in range(dirs):
        for f in range(count):
            base = dmi.frame(im, w, h, s["index"] + (f % s["frames"]) * dirs + d)
            if ov is not None:
                od = min(d, ov["dirs"] - 1)
                over = dmi.frame(im, w, h, ov["index"] + (f % ov["frames"]) * ov["dirs"] + od)
                base = Image.alpha_composite(base, over)
            frames.append(base)
    img = Image.new("RGBA", (w * len(frames), h))
    for i, fr in enumerate(frames):
        img.paste(fr, (i * w, 0))
    img.save(os.path.join(out_dir, name + ".png"))
    entry = {"name": name, "frameWidth": w, "frameHeight": h, "frames": len(frames), "fps": fps,
             "source": "BlueMoon " + path + ":" + state + ("+" + overlay if overlay else "")}
    if name in by_name:
        by_name[name].update(entry)
    else:
        entries.append(entry)
        by_name[name] = entry
    print("wrote", name + ".png", w, "x", h, "frames", len(frames), "fps", fps)

for name in STALE:
    if name in by_name:
        entries.remove(by_name.pop(name))
        p = os.path.join(out_dir, name + ".png")
        if os.path.exists(p):
            os.remove(p)
            pm = p + ".meta"
            if os.path.exists(pm):
                os.remove(pm)
        print("removed stale", name)

with open(json_path, "w", encoding="utf-8") as f:
    json.dump(data, f, ensure_ascii=False, indent=1)
print("sprites.json entries:", len(entries))
