"""DMI (BYOND icon) reader: lists states and extracts frames as PNG.

Usage:
  python -I dmi.py list <file.dmi> [filter]
  python -I dmi.py extract <file.dmi> <state> <out.png> [dir_index] [frame]
DMI = PNG + zTXt 'Description' chunk with a state table; frames are laid out
row-major in a grid; each state occupies dirs*frames consecutive cells
(frame-major: for each frame, all dirs).
"""
import sys, re
from PIL import Image


def read_meta(path):
    im = Image.open(path)
    desc = im.info.get("Description")
    if desc is None:
        raise ValueError("no DMI Description in " + path)
    w = h = 32
    states = []
    cur = None
    for line in desc.splitlines():
        line = line.strip()
        m = re.match(r'(\w+)\s*=\s*(.*)', line)
        if not m:
            continue
        k, v = m.group(1), m.group(2)
        if k == "width": w = int(v)
        elif k == "height": h = int(v)
        elif k == "state":
            cur = {"name": v.strip('"'), "dirs": 1, "frames": 1}
            states.append(cur)
        elif cur is not None and k in ("dirs", "frames"):
            cur[k] = int(v)
        elif cur is not None and k == "delay":
            cur["delays"] = [float(x) for x in v.split(",") if x.strip()]   # deciseconds per frame
    idx = 0
    for s in states:
        s["index"] = idx
        idx += s["dirs"] * s["frames"]
    return im, w, h, states


def frame(im, w, h, cell):
    cols = max(1, im.width // w)
    x, y = (cell % cols) * w, (cell // cols) * h
    return im.convert("RGBA").crop((x, y, x + w, y + h))


def find_state(states, name):
    for s in states:
        if s["name"] == name:
            return s
    raise KeyError(name)


if __name__ == "__main__":
    cmd, path = sys.argv[1], sys.argv[2]
    im, w, h, states = read_meta(path)
    if cmd == "list":
        flt = sys.argv[3] if len(sys.argv) > 3 else ""
        print("size %dx%d, %d states" % (w, h, len(states)))
        print(", ".join("%s[%dd%df]" % (s["name"], s["dirs"], s["frames"]) for s in states if flt in s["name"]))
    elif cmd == "extract":
        s = find_state(states, sys.argv[3])
        d = int(sys.argv[5]) if len(sys.argv) > 5 else 0
        f = int(sys.argv[6]) if len(sys.argv) > 6 else 0
        frame(im, w, h, s["index"] + f * s["dirs"] + d).save(sys.argv[4])
