"""BlueMoon art for the dead: wound overlays on a body and the observer's buttons, as sprites in Resources/Sprites +
sprites.json.

Usage: python -E Tools/import_ghost.py <BlueMoon root>

  fx_dam_<zone>_<bb><bu>   icons/mob/dam_mob.dmi "human_<zone>_<brute><burn>": the wounds drawn over a body part,
                           4 frames, one per facing (S N E W). zone is head, chest, l_arm, r_arm, l_leg, r_leg; brute
                           and burn 0-3 as BM's damage_overlays (only one of them non-zero, as BM cuts them).
  ui_ghost_<name>          icons/mob/screen_ghost.dmi: jumptomob, orbit, teleport, reenter_corpse, spawners.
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


def save(name, img, w, h, frames, fps):
    dst = os.path.join(OUT, name + ".png")
    img.save(dst)
    if not os.path.exists(dst + ".meta"):
        open(dst + ".meta", "w", encoding="utf-8", newline="").write(re.sub(r"guid: [0-9a-f]+", "guid: " + uuid.uuid4().hex, META_TPL))
    e = {"name": name, "frameWidth": w, "frameHeight": h, "frames": frames, "fps": fps, "source": "bluemoon"}
    if name in byname:
        byname[name].update(e)
    else:
        man["sprites"].append(e)
        byname[name] = e


im, w, h, states = dmi.read_meta(os.path.join(BM, "icons/mob/dam_mob.dmi"))
n = 0
for zone in ("head", "chest", "l_arm", "r_arm", "l_leg", "r_leg"):
    for lvl in ("10", "20", "30", "01", "02", "03"):
        s = dmi.find_state(states, "human_%s_%s" % (zone, lvl))
        if s is None:
            continue
        out = Image.new("RGBA", (w * 4, h), (0, 0, 0, 0))
        for d in range(4):
            out.paste(dmi.frame(im, w, h, s["index"] + min(d, s["dirs"] - 1)), (d * w, 0))
        save("fx_dam_%s_%s" % (zone, lvl), out, w, h, 4, 0.0)
        n += 1
print("wound overlays", n)

im, w, h, states = dmi.read_meta(os.path.join(BM, "icons/mob/screen_ghost.dmi"))
for name in ("jumptomob", "orbit", "teleport", "reenter_corpse", "spawners"):
    s = dmi.find_state(states, name)
    save("ui_ghost_" + name, dmi.frame(im, w, h, s["index"]), w, h, 1, 0.0)
    print("ui_ghost_" + name, w, "x", h)
json.dump(man, open(MAN, "w", encoding="utf-8"), ensure_ascii=False, indent=1)
print("ok")
