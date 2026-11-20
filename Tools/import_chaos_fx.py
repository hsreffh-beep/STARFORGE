"""BlueMoon art for explosions and burning (StationSim.Chaos), as sprite strips in Resources/Sprites + sprites.json.

Usage: python -E Tools/import_chaos_fx.py <BlueMoon root>

  fx_boom          icons/effects/96x96.dmi "explosion"   the fireball, 96 px, 7 frames
  fx_boom_smoke    icons/effects/96x96.dmi "smoke"       the cloud after it, 96 px
  fx_debris_<d>    icons/effects/effects.dmi "explosion_particle", 8 directions, flying debris
  fx_onfire_<d>    icons/mob/OnFire.dmi "Standing", a burning person, S N E W
  fx_scorch        icons/effects/effects.dmi "scorch", the burnt mark left on the floor (its 4 variants as frames)
  fx_tilefire_<s>  icons/effects/turf_fire.dmi red_small / red_medium / red_big, flames on a tile
The art is BlueMoon's (CC BY-SA 3.0), converted from the user's own checkout.
"""
import json, os, sys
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


def strip(path, state, name, dir_index=0, all_dirs_as_frames=False, fps=None):
    im, w, h, states = dmi.read_meta(os.path.join(BM, path))
    s = dmi.find_state(states, state)
    cells = []
    if all_dirs_as_frames:
        cells = [s["index"] + d for d in range(s["dirs"])]
    else:
        cells = [s["index"] + f * s["dirs"] + dir_index for f in range(s["frames"])]
    out = Image.new("RGBA", (w * len(cells), h), (0, 0, 0, 0))
    for k, c in enumerate(cells):
        out.paste(dmi.frame(im, w, h, c), (k * w, 0))
    dst = os.path.join(OUT, name + ".png")
    out.save(dst)
    if not os.path.exists(dst + ".meta"):
        import re, uuid
        open(dst + ".meta", "w", encoding="utf-8", newline="").write(re.sub(r"guid: [0-9a-f]+", "guid: " + uuid.uuid4().hex, META_TPL))
    delays = s.get("delays") or [1.0]
    if fps is None:
        fps = round(10.0 / max(0.5, sum(delays) / len(delays)), 2)
    e = {"name": name, "frameWidth": w, "frameHeight": h, "frames": len(cells), "fps": fps, "source": "bluemoon"}
    if name in byname:
        byname[name].update(e)
    else:
        man["sprites"].append(e)
        byname[name] = e
    print(name, w, "x", h, len(cells), "frames", fps, "fps")


strip("icons/effects/96x96.dmi", "explosion", "fx_boom")
strip("icons/effects/96x96.dmi", "smoke", "fx_boom_smoke")
for d in range(8):
    strip("icons/effects/effects.dmi", "explosion_particle", "fx_debris_%d" % d, d)
for d in range(4):
    strip("icons/mob/OnFire.dmi", "Standing", "fx_onfire_%d" % d, d)
strip("icons/effects/effects.dmi", "scorch", "fx_scorch", all_dirs_as_frames=True, fps=0)
for sz in ("small", "medium", "big"):
    strip("icons/effects/turf_fire.dmi", "red_" + sz, "fx_tilefire_" + sz)
json.dump(man, open(MAN, "w", encoding="utf-8"), ensure_ascii=False, indent=1)
print("ok")
