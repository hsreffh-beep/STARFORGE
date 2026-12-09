"""Smoothed rock for STARFORGE (BM icons/turf/smoothrocks.dmi, the smooth_icon of /turf/closed/mineral).

BM draws mineral rock with corner smoothing like walls: each tile is four corner pieces chosen by which of its eight
neighbours are closed ("1-i" .. "4-f"). The importer took the static mining.dmi icon instead, so Lavaland, the
asteroid and the xenoarch cave were flat squares. This adds two smoothing sets to a station's data:
  - "icons/turf/smoothrocks.dmi": the rock as BM draws it (asteroid, xenoarch cave);
  - "icons/turf/smoothrocks.dmi#volcanic": the same, darker and warmer (Lavaland basalt rock).
Each set holds the sprite for all 256 neighbour combinations, as import_station.py's smooth_set does for walls. The
40 × 40 frames overhang their tile by 4 px; our tiles do not overhang, so each frame is squeezed to 32 × 32
(nearest neighbour) and the rough edges stay visible. The sprites go to a new atlas sheet
(atlas_N.png beside the others) and the sets are appended to station.json. StationSim assigns them to rock at runtime.

Usage: python Tools/rock_smoothing.py <BlueMoon root> [station id]
"""
import json, os, re, sys, uuid, shutil
from PIL import Image

N8 = ((-1, 1), (0, 1), (1, 1), (-1, 0), (1, 0), (-1, -1), (0, -1), (1, -1))
CORNERS = ((1, (0, 1), (-1, 0), (-1, 1), "n", "w", "nw"), (2, (0, 1), (1, 0), (1, 1), "n", "e", "ne"),
           (3, (0, -1), (-1, 0), (-1, -1), "s", "w", "sw"), (4, (0, -1), (1, 0), (1, -1), "s", "e", "se"))


def load_dmi(path):
    im = Image.open(path)
    desc = im.info.get("Description", "")
    w = int(re.search(r"width = (\d+)", desc).group(1))
    h = int(re.search(r"height = (\d+)", desc).group(1))
    states, i = {}, 0
    cols = im.width // w
    rgba = im.convert("RGBA")
    for m in re.finditer(r'state = "([^"]*)"\s*\n\s*dirs = (\d+)\s*\n\s*frames = (\d+)', desc):
        name, dirs, frames = m.group(1), int(m.group(2)), int(m.group(3))
        x, y = (i % cols) * w, (i // cols) * h
        states[name] = rgba.crop((x, y, x + w, y + h))
        i += dirs * frames
    return states, w, h


def smooth(states, conn):
    out = None
    for corner, v, hh, d, vn, hn, dn in CORNERS:
        cv, ch, cd = conn(*v), conn(*hh), conn(*d)
        suffix = ("f" if cd else dn) if cv and ch else vn if cv else hn if ch else "i"
        img = states.get("%d-%s" % (corner, suffix))
        if img is None: return None
        out = img.copy() if out is None else Image.alpha_composite(out, img)
    return out


def tinted(img, mul, add=(0, 0, 0)):
    px = img.load()
    out = img.copy(); po = out.load()
    for y in range(img.height):
        for x in range(img.width):
            r, g, b, a = px[x, y]
            po[x, y] = (min(255, int(r * mul[0] + add[0])), min(255, int(g * mul[1] + add[1])), min(255, int(b * mul[2] + add[2])), a)
    return out


def main():
    bm = sys.argv[1]
    sid = sys.argv[2] if len(sys.argv) > 2 else "BoxStation"
    here = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
    sdir = os.path.join(here, "Assets", "STARFORGE", "Resources", "Stations", sid)
    jpath = os.path.join(sdir, "station.json")
    data = json.load(open(jpath, encoding="utf-8-sig"))
    sets = data["smoothSets"]
    names = ["icons/turf/smoothrocks.dmi", "icons/turf/smoothrocks.dmi#volcanic"]
    if any(s["icon"] in names for s in sets):
        print("already there"); return
    states, w, h = load_dmi(os.path.join(bm, "icons", "turf", "smoothrocks.dmi"))
    ox, oy = (w - 32) // 2, (h - 32) // 2
    # the new sheet
    n = max(sp["sheet"] for sp in data["sprites"]) + 1   # after the station's own sheets (not after stale files on disk)
    sheet = Image.new("RGBA", (2048, 2048), (0, 0, 0, 0))
    cells, cache = 0, {}
    sprites = data["sprites"]
    def add(img):
        nonlocal cells
        key = img.tobytes()
        if key in cache: return cache[key]
        x, y = (cells % 64) * 32, (cells // 64) * 32
        sheet.paste(img, (x, y))
        cells += 1
        sprites.append({"sheet": n, "x": x, "y": 2048 - y - 32, "w": 32, "h": 32})   # rows counted from the bottom (Unity)
        cache[key] = len(sprites) - 1
        return cache[key]
    for name in names:
        out = []
        for mask in range(256):
            conn = {N8[k]: bool(mask >> k & 1) for k in range(8)}
            conn[(0, 0)] = True
            for dx, dy in ((-1, 1), (1, 1), (-1, -1), (1, -1)):
                conn[(dx, dy)] = conn[(dx, dy)] and conn[(dx, 0)] and conn[(0, dy)]
            img = smooth(states, lambda dx, dy: conn[(dx, dy)])
            # towards another rock the tile ends at the 32 × 32 middle (no seam); towards open ground it keeps the 4 px
            # overhang with BM's rough edge, squeezed back into the tile
            x0 = ox if conn[(-1, 0)] else 0
            x1 = ox + 32 if conn[(1, 0)] else w
            y0 = oy if conn[(0, 1)] else 0
            y1 = oy + 32 if conn[(0, -1)] else h
            img = img.crop((x0, y0, x1, y1)).resize((32, 32), Image.NEAREST)
            if name.endswith("#volcanic"): img = tinted(img, (0.78, 0.66, 0.64), (6, 2, 2))
            out.append(add(img))
        sets.append({"icon": name, "sprites": out})
    sheet.save(os.path.join(sdir, "atlas_%d.png" % n))
    meta_src = os.path.join(sdir, "atlas_0.png.meta")
    meta_dst = os.path.join(sdir, "atlas_%d.png.meta" % n)
    if os.path.exists(meta_src) and not os.path.exists(meta_dst):
        m = open(meta_src, encoding="utf-8").read()
        open(meta_dst, "w", encoding="utf-8", newline="").write(re.sub(r"guid: \w+", "guid: " + uuid.uuid4().hex, m))
    json.dump(data, open(jpath, "w", encoding="utf-8"), ensure_ascii=False, separators=(",", ":"))
    print("rock sets", len(sets) - 2, len(sets) - 1, "sprites", cells, "on atlas_%d" % n)


if __name__ == "__main__":
    main()
