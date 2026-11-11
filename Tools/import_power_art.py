"""Power equipment status overlays into Resources/Sprites/power_atlas.png + Resources/Data/power_art.json.

Usage: python -E Tools/import_power_art.py <BlueMoon root> <Unity Resources dir>

From BlueMoon (code/modules/power): the APC's lock light "apcox-0/1", charging "apco3-0/1/2" (blinking, running),
channel lights "apco0/1/2-0..3" (equipment, lighting, environment: off, auto-off, on, auto-on) from icons/obj/power.dmi;
the SMES "charge1..5", "input-off/0/1/2", "output0/1/2", "panel" from icons/obj/machines/smes.dmi; the power cell
charge bars "cell-o1", "cell-o2", "cell-o1_blink". Every frame of an animated state is kept, with its delay.
"""
import json, os, sys
from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import dmi

BM, RES = sys.argv[1], sys.argv[2]
cells, states = [], []


def take(path, names, prefix):
    im, W, H, st = dmi.read_meta(os.path.join(BM, path))
    im = im.convert("RGBA")
    by = {s["name"]: s for s in st}
    for n in names:
        s = by.get(n)
        if s is None:
            continue
        frames = []
        for f in range(max(1, s["frames"])):
            frames.append(len(cells))
            cells.append(dmi.frame(im, W, H, s["index"] + f * s["dirs"]).convert("RGBA"))
        delays = s.get("delays") or [1] * len(frames)
        states.append({"name": prefix + n, "frames": frames, "delay": round(float(delays[0]) / 10.0, 3) if delays else 0.1})


apc = ["apcox-0", "apcox-1", "apco3-0", "apco3-1", "apco3-2"] + ["apco%d-%d" % (c, v) for c in range(3) for v in range(4)]
take("icons/obj/power.dmi", apc + ["cell-o1", "cell-o2", "cell-o1_blink"], "")
take("icons/obj/machines/smes.dmi", ["charge1", "charge2", "charge3", "charge4", "charge5", "input-off", "input-0", "input-1", "input-2", "output0", "output1", "output2", "panel"], "smes:")

cols = 16
rows = (len(cells) + cols - 1) // cols
atlas = Image.new("RGBA", (cols * 32, rows * 32), (0, 0, 0, 0))
for i, c in enumerate(cells):
    atlas.paste(c, ((i % cols) * 32, (i // cols) * 32))
atlas.save(os.path.join(RES, "Sprites", "power_atlas.png"))
with open(os.path.join(RES, "Data", "power_art.json"), "w", encoding="utf-8") as f:
    json.dump({"source": "BlueMoon icons/obj/power.dmi, icons/obj/machines/smes.dmi", "columns": cols, "states": states}, f, indent=0)
print("frames", len(cells), "states", len(states))
