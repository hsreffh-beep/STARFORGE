"""Renders station.json + atlases to a PNG, to check the converter without Unity.
Usage: python -E Tools/preview_station.py <station dir> <out.png> [scale] [x0 y0 x1 y1]"""
import json, os, sys
from PIL import Image

d, out = sys.argv[1], sys.argv[2]
scale = float(sys.argv[3]) if len(sys.argv) > 3 else 0.25
data = json.load(open(os.path.join(d, "station.json"), encoding="utf-8"))
W, H = data["width"], data["height"]
x0, y0, x1, y1 = (int(v) for v in sys.argv[4:8]) if len(sys.argv) > 7 else (0, 0, W - 1, H - 1)
sheets = []
n = 0
while os.path.exists(os.path.join(d, "atlas_%d.png" % n)):
    sheets.append(Image.open(os.path.join(d, "atlas_%d.png" % n)).convert("RGBA"))
    n += 1
cache = {}


def sprite(i):
    if i not in cache:
        s = data["sprites"][i]
        sh = sheets[s["sheet"]]
        top = sh.height - s["y"] - s["h"]
        cache[i] = sh.crop((s["x"], top, s["x"] + s["w"], top + s["h"]))
    return cache[i]


cw, ch = (x1 - x0 + 1) * 32, (y1 - y0 + 1) * 32
img = Image.new("RGBA", (cw, ch), (8, 10, 18, 255))


def put(spr, x, y, px=0, py=0):
    sx = (x - x0) * 32 + int(px)
    sy = (y1 - y) * 32 - (spr.height - 32) - int(py)
    img.alpha_composite(spr, (sx, sy)) if 0 <= sx < cw and 0 <= sy < ch and sx + spr.width <= cw and sy + spr.height <= ch else None


for y in range(y0, y1 + 1):
    for x in range(x0, x1 + 1):
        s = data["turfSprite"][x + y * W]
        if s >= 0:
            put(sprite(s), x, y)
objs = sorted((o for o in data["objects"] if x0 <= o["x"] <= x1 and y0 <= o["y"] <= y1), key=lambda o: o["layer"])
for o in objs:
    put(sprite(o["s"]), o["x"], o["y"], o["px"], o["py"])
for dr in data["doors"]:
    if x0 <= dr["x"] <= x1 and y0 <= dr["y"] <= y1 and dr["closed"] >= 0:
        put(sprite(dr["closed"]), dr["x"], dr["y"])
if scale != 1:
    img = img.resize((int(cw * scale), int(ch * scale)), Image.LANCZOS)
img.save(out)
print("saved", out, img.size)
