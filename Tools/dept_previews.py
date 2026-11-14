"""Pictures of each department for the class selection cards, drawn from the real station (like the hotel previews).

Usage: python -E Tools/dept_previews.py <Unity Resources dir>      (after the station import)

For every department of Stations/BoxStation/station.json the largest of its areas is found; a window of 22 × 11 tiles
centred on it is drawn tile by tile from the station atlas (turfs, then the objects by layer, as the game draws them)
and written to Resources/UI/dept_<department>.png at half size (352 × 176), slightly darkened at the bottom for text.
"""
import json, os, sys
from collections import defaultdict
from PIL import Image, ImageDraw

RES = sys.argv[1]
ST = os.path.join(RES, "Stations", "BoxStation")
d = json.load(open(os.path.join(ST, "station.json"), encoding="utf-8-sig"))
W, H = d["width"], d["height"]
sheets = {}


def sprite(i):
    s = d["sprites"][i]
    if s["sheet"] not in sheets:
        sheets[s["sheet"]] = Image.open(os.path.join(ST, "atlas_%d.png" % s["sheet"])).convert("RGBA")
    sh = sheets[s["sheet"]]
    top = sh.height - s["y"] - s["h"]
    return sh.crop((s["x"], top, s["x"] + s["w"], top + s["h"]))


objs_at = defaultdict(list)
for o in d["objects"]:
    if o.get("s", -1) is not None and o.get("s", -1) >= 0:
        objs_at[(o["x"], o["y"])].append(o)

tiles = defaultdict(list)
for i, a in enumerate(d["area"]):
    tiles[a].append(i)
best = {}
for ai, area in enumerate(d["areas"]):
    dep = area.get("department") or ""
    if dep in ("", "space", "other", "shuttle", "maintenance", "hallway"):
        continue
    n = len(tiles.get(ai, []))
    if n > best.get(dep, (0, -1))[0]:
        best[dep] = (n, ai)

TW, TH = 22, 11
out_dir = os.path.join(RES, "UI")
os.makedirs(out_dir, exist_ok=True)
for dep, (n, ai) in sorted(best.items()):
    pts = tiles[ai]
    cx = sum(i % W for i in pts) // len(pts)
    cy = sum(i // W for i in pts) // len(pts)
    x0, y0 = cx - TW // 2, cy - TH // 2
    img = Image.new("RGBA", (TW * 32, TH * 32), (8, 10, 16, 255))
    for y in range(TH):
        for x in range(TW):
            mx, my = x0 + x, y0 + y
            if not (0 <= mx < W and 0 <= my < H):
                continue
            left, bottom = x * 32, (TH - y) * 32
            ts = d["turfSprite"][mx + my * W]
            if ts >= 0:
                im = sprite(ts)
                img.paste(im, (left, bottom - im.height), im)
            for o in sorted(objs_at.get((mx, my), []), key=lambda o: o.get("layer", 2.0)):
                for key in ("s", "over"):
                    sid = o.get(key, -1)
                    if sid is not None and sid >= 0:
                        im = sprite(sid)
                        img.paste(im, (left + int(o.get("px", 0)), bottom - im.height - int(o.get("py", 0))), im)
    img = img.resize((TW * 16, TH * 16), Image.NEAREST)
    shade = Image.new("RGBA", img.size, (0, 0, 0, 0))
    dr = ImageDraw.Draw(shade)
    for yy in range(img.height):
        a = int(150 * max(0.0, (yy / img.height - 0.35) / 0.65))   # darker toward the bottom, where the card's text sits
        dr.line([(0, yy), (img.width, yy)], fill=(4, 8, 16, a))
    img = Image.alpha_composite(img, shade)
    img.convert("RGB").save(os.path.join(out_dir, "dept_%s.png" % dep))
    print(dep, d["areas"][ai]["name"], n, "tiles")
