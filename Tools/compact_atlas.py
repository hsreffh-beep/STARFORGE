"""Numbers the station's atlas sheets without gaps: the sheets station.json uses keep their order and become 0..n-1;
sheets nothing uses (left by earlier imports) go. StationAtlas loads atlas_0, atlas_1, ... until one is missing, so a
gap or a stale sheet is loaded for nothing. A sheet's .meta moves with it (its guid is kept).

Usage: python -E Tools/compact_atlas.py [station dir]   (run after import_rotations.py and import_planets.py)
"""
import json, os, re, sys

HERE = os.path.dirname(os.path.abspath(__file__))
SDIR = sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(HERE), "Assets", "STARFORGE", "Resources", "Stations", "BoxStation")
path = os.path.join(SDIR, "station.json")
data = json.load(open(path, encoding="utf-8"))
used = sorted(set(s["sheet"] for s in data["sprites"]))
remap = {old: new for new, old in enumerate(used)}
on_disk = sorted(int(m.group(1)) for m in (re.match(r"atlas_(\d+)\.png$", n) for n in os.listdir(SDIR)) if m)
if all(remap.get(k) == k for k in used) and on_disk == used:
    print("atlas already compact:", used)
    sys.exit(0)
for s in data["sprites"]:
    s["sheet"] = remap[s["sheet"]]
if data.get("planets"):
    data["planets"]["sheets"] = [remap.get(k, k) for k in data["planets"].get("sheets", [])]
# move the used sheets to temporary names first (old and new numbers overlap), then drop the rest, then settle them
for old in used:
    for ext in (".png", ".png.meta"):
        os.replace(os.path.join(SDIR, "atlas_%d%s" % (old, ext)), os.path.join(SDIR, "atlas_tmp%d%s" % (remap[old], ext)))
for k in on_disk:
    if k in used:
        continue
    for ext in (".png", ".png.meta"):
        p = os.path.join(SDIR, "atlas_%d%s" % (k, ext))
        if os.path.exists(p):
            os.remove(p)
for new in range(len(used)):
    for ext in (".png", ".png.meta"):
        os.replace(os.path.join(SDIR, "atlas_tmp%d%s" % (new, ext)), os.path.join(SDIR, "atlas_%d%s" % (new, ext)))
with open(path, "w", encoding="utf-8") as f:
    json.dump(data, f, ensure_ascii=False, separators=(",", ":"))
print("sheets", used, "->", list(range(len(used))), "removed", [k for k in on_disk if k not in used])
