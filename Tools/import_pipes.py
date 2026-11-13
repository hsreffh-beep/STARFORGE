"""BlueMoon pipe sprites for STARFORGE: every state and direction of the atmospherics pipe icons, grey as in the DMI
(the renderer tints them with the pipe colour, like BM's add_atom_colour).

Usage: python -E Tools/import_pipes.py <BlueMoon root> <Unity Resources dir>
Writes Resources/Sprites/pipe_<icon>_<state>_<dir>.png and their entries in Data/sprites.json:
  icon  simple | he (he-simple) | manifold | hemanifold (he-manifold) | dev (components/binary_devices: the pipe
        stubs a device draws under itself toward its nodes, pipe_intact / pipe_exposed)
  state as in the DMI: pipe11-2 (both nodes connected, layer 2), pipe10-1 (second node open, a cap), manifold_center,
        manifold4w_center, pipe-3 (a manifold's arm on layer 3), manifoldlayer ...
  dir   the DM direction: 2 S, 1 N, 4 E, 8 W, 6 SE, 10 SW, 5 NE, 9 NW (the DMI order of a state's frames)
"""
import json, os, re, sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import dmi as dmi_reader

ICONS = {"simple": "simple.dmi", "he": "he-simple.dmi", "manifold": "manifold.dmi", "hemanifold": "he-manifold.dmi",
         "dev": "../components/binary_devices.dmi"}   # components_base.dm get_pipe_underlay: pipe_intact / pipe_exposed
DMI_DIRS = [2, 1, 4, 8, 6, 10, 5, 9]
WANTED = re.compile(r"^(pipe\d\d-\d|manifold(4w)?(_center)?(-\d)?|manifoldlayer(_center)?|pipe(-\d)?|pipe_intact|pipe_exposed)$")

if __name__ == "__main__":
    ROOT, RES = sys.argv[1], sys.argv[2]
    entries = []
    for key, fn in ICONS.items():
        im, W, H, st = dmi_reader.read_meta(os.path.join(ROOT, "icons/obj/atmospherics/pipes", fn))
        for s in st:
            if not WANTED.match(s["name"]):
                continue
            dirs = s.get("dirs", 1)
            for k in range(dirs):
                name = "pipe_%s_%s_%d" % (key, s["name"], DMI_DIRS[k] if dirs > 1 else 2)
                dmi_reader.frame(im, W, H, s["index"] + k * max(1, s.get("frames", 1))).save(os.path.join(RES, "Sprites", name + ".png"))
                entries.append({"name": name, "frameWidth": W, "frameHeight": H, "frames": 1, "fps": 0.0,
                                "source": "BlueMoon icons/obj/atmospherics/pipes/" + fn})
    path = os.path.join(RES, "Data", "sprites.json")
    man = json.load(open(path, encoding="utf-8"))
    names = {e["name"] for e in entries}
    man["sprites"] = [e for e in man["sprites"] if e["name"] not in names and not e["name"].startswith("pipe_")] + entries
    with open(path, "w", encoding="utf-8") as f:
        json.dump(man, f, ensure_ascii=False, indent=1)
    print("pipe sprites", len(entries))
