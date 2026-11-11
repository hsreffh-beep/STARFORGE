"""Keeps the HD renders (hd.json, Tools/doors_hd.py) after a station reimport.

hd.json names its frames by station sprite id. A reimport (new objects on the map, shuttles, another loot roll) can
renumber the station atlas, so each old sprite is found again in the new atlas by its pixels and its frame takes the
new id. Frames whose sprite is gone are dropped.

Usage: python -E Tools/remap_hd.py <old station dir> <new station dir> <hd.json to rewrite>
"""
import hashlib, json, os, sys
from PIL import Image

OLD, NEW, HD = sys.argv[1], sys.argv[2], sys.argv[3]


def load(d):
    st = json.load(open(os.path.join(d, "station.json"), encoding="utf-8-sig"))
    sheets = {}
    keys = []
    for s in st["sprites"]:
        if s["sheet"] not in sheets:
            sheets[s["sheet"]] = Image.open(os.path.join(d, "atlas_%d.png" % s["sheet"])).convert("RGBA")
        img = sheets[s["sheet"]]
        # station.json keeps Unity's bottom-up y
        top = img.height - s["y"] - s["h"]
        px = img.crop((s["x"], top, s["x"] + s["w"], top + s["h"])).tobytes()
        keys.append(hashlib.sha1(px + bytes([s["w"] & 255, s["h"] & 255])).hexdigest())
    return keys


old, new = load(OLD), load(NEW)
first = {}
for i, k in enumerate(new):
    first.setdefault(k, i)
hd = json.load(open(HD, encoding="utf-8-sig"))
kept, moved, dropped = [], 0, 0
for fr in hd["frames"]:
    sid = fr["id"]
    nid = first.get(old[sid]) if 0 <= sid < len(old) else None
    if nid is None:
        dropped += 1
        continue
    moved += nid != sid
    fr["id"] = nid
    kept.append(fr)
hd["frames"] = kept
with open(HD, "w", encoding="utf-8") as f:
    json.dump(hd, f)
print("hd frames", len(kept), "renumbered", moved, "dropped", dropped)
