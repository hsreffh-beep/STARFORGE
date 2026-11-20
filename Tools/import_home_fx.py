"""BlueMoon art for home fixtures (StationSim.Hearth): the fireplace's fire and glow, as sprite strips in
Resources/Sprites + sprites.json.

Usage: python -E Tools/import_home_fx.py <BlueMoon root>

  fx_hearth_low_<d>   icons/obj/fireplace.dmi "fireplace_fire1", a low fire, 64x64, 3 frames, per facing S N E W
  fx_hearth_fire_<d>  "fireplace_fire4", a roaring fire
  fx_hearth_glow_<d>  "fireplace_glow", the warm glow over the hearth, 2 frames
The art is BlueMoon's (CC BY-SA 3.0), converted from the user's own checkout.
"""
import json, os, re, sys, uuid
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import dmi

BM = sys.argv[1]
RES = os.path.join(os.path.dirname(HERE), "Assets", "STARFORGE", "Resources")
OUT = os.path.join(RES, "Sprites")
MAN = os.path.join(RES, "Data", "sprites.json")
man = json.load(open(MAN, encoding="utf-8"))
byname = {e["name"]: e for e in man["sprites"]}
META_TPL = open(os.path.join(OUT, "fx_fire.png.meta"), encoding="utf-8").read()


def strip(path, state, name, d=0):
    im, w, h, states = dmi.read_meta(os.path.join(BM, path))
    s = dmi.find_state(states, state)
    cells = [s["index"] + f * s["dirs"] + min(d, s["dirs"] - 1) for f in range(s["frames"])]
    out = Image.new("RGBA", (w * len(cells), h), (0, 0, 0, 0))
    for k, c in enumerate(cells):
        out.paste(dmi.frame(im, w, h, c), (k * w, 0))
    dst = os.path.join(OUT, name + ".png")
    out.save(dst)
    if not os.path.exists(dst + ".meta"):
        open(dst + ".meta", "w", encoding="utf-8", newline="").write(re.sub(r"guid: [0-9a-f]+", "guid: " + uuid.uuid4().hex, META_TPL))
    delays = s.get("delays") or [1.0]
    fps = round(10.0 / max(0.5, sum(delays) / len(delays)), 2)
    e = {"name": name, "frameWidth": w, "frameHeight": h, "frames": len(cells), "fps": fps, "source": "bluemoon"}
    if name in byname:
        byname[name].update(e)
    else:
        man["sprites"].append(e)
        byname[name] = e
    print(name, w, "x", h, len(cells), "frames", fps, "fps")


for d in range(4):
    strip("icons/obj/fireplace.dmi", "fireplace_fire1", "fx_hearth_low_%d" % d, d)
    strip("icons/obj/fireplace.dmi", "fireplace_fire4", "fx_hearth_fire_%d" % d, d)
    strip("icons/obj/fireplace.dmi", "fireplace_glow", "fx_hearth_glow_%d" % d, d)
json.dump(man, open(MAN, "w", encoding="utf-8"), ensure_ascii=False, indent=1)
print("ok")
