"""Prepares the STARFORGE map editor (MapEditor/): its object catalog and the maps it offers.

Usage:
  python -E Tools/mapeditor_setup.py [BlueMoon root] [--force]

1. BoxStation.dmm of the BM checkout -> MapEditor/maps/BoxStation.sfmap (when missing).
2. Every .sfmap in MapEditor/maps -> maps/maps.js, so the editor lists them when opened from disk.
3. The catalog (Tools/mapeditor_catalog.py): every BM type with its sprites, plus the variants the maps use. Built when
   missing, when a map is newer than it, or with --force. Everything here is generated from the user's own checkout.
"""
import glob, os, subprocess, sys

HERE = os.path.dirname(os.path.abspath(__file__))
ED = os.path.join(os.path.dirname(HERE), "MapEditor")
DEFAULT_BM = os.path.join(os.path.expanduser("~"), "Documents", "GitHub", "BlueMoon-Station")


def py(*args):
    return subprocess.call([sys.executable, "-E"] + list(args))


def main():
    a = [x for x in sys.argv[1:] if not x.startswith("--")]
    bm = a[0] if a else DEFAULT_BM
    if not os.path.isfile(os.path.join(bm, "tgstation.dme")):
        print("BlueMoon checkout not found:", bm)
        return 1
    maps = os.path.join(ED, "maps")
    os.makedirs(maps, exist_ok=True)
    box = os.path.join(maps, "BoxStation.sfmap")
    if not os.path.exists(box):
        py(os.path.join(HERE, "sfmap.py"), "dmm2sfmap", os.path.join(bm, "_maps", "map_files", "BoxStation", "BoxStation.dmm"), box, "BoxStation")
    all_maps = sorted(glob.glob(os.path.join(maps, "*.sfmap")))
    py(os.path.join(HERE, "sfmap.py"), "bundle", os.path.join(maps, "maps.js"), *all_maps)
    cat = os.path.join(ED, "catalog", "catalog.js")
    newest = max(os.path.getmtime(m) for m in all_maps)
    if "--force" in sys.argv or not os.path.exists(cat) or os.path.getmtime(cat) < newest:
        return py(os.path.join(HERE, "mapeditor_catalog.py"), bm, os.path.join(ED, "catalog"), *all_maps)
    print("catalog is up to date")
    return 0


if __name__ == "__main__":
    sys.exit(main())
