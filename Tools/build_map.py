"""Builds the game's station from a map made in the STARFORGE map editor.

Usage:
  python -E Tools/build_map.py <map.sfmap | map.dmm> [BlueMoon root]

The map goes .sfmap -> .dmm (Tools/sfmap.py, every object and variable kept) -> the station importer, then the steps
that read the station (animations, anchoring, deconstruction, airlocks): Resources/Stations/BoxStation is replaced
with the new map. Rebuild the game afterwards. `git checkout Assets/STARFORGE/Resources/Stations` brings Box back.
"""
import os, subprocess, sys

HERE = os.path.dirname(os.path.abspath(__file__))
DEFAULT_BM = os.path.join(os.path.expanduser("~"), "Documents", "GitHub", "BlueMoon-Station")


def main():
    if len(sys.argv) < 2:
        print(__doc__)
        return 1
    m = os.path.abspath(sys.argv[1])
    bm = sys.argv[2] if len(sys.argv) > 2 else DEFAULT_BM
    if not os.path.isfile(m):
        print("no such map:", m)
        return 1
    if not os.path.isfile(os.path.join(bm, "tgstation.dme")):
        print("BlueMoon checkout not found:", bm)
        return 1
    return subprocess.call([sys.executable, "-E", os.path.join(HERE, "import_all.py"), bm,
                            "--only", "station,anims,anchored,deconstruct,airlocks", "--map", m])


if __name__ == "__main__":
    sys.exit(main())
