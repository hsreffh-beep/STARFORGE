"""The bluespace miner's art (BM modular_sand/icons/obj/machines/mining_machines.dmi): the machine idle and working, the
bluespace core in it idle and working, as sprite strips for SpriteLibrary (Resources/Sprites/bsminer*.png + sprites.json).

Usage: python -E Tools/import_bsminer.py [BlueMoon root]
"""
import json, os, re, sys, uuid
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import dmi  # noqa: E402

BM = sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.expanduser("~"), "Documents", "GitHub", "BlueMoon-Station")
RES = os.path.join(os.path.dirname(HERE), "Assets", "STARFORGE", "Resources")
ICON = "modular_sand/icons/obj/machines/mining_machines.dmi"
STATES = {"bsminer": "bsminer", "bsminer_work": "bsminer-work", "bsminer_core": "overlay-core", "bsminer_core_work": "overlay-core-work"}


def main():
    im, w, h, states = dmi.read_meta(os.path.join(BM, ICON))
    man_path = os.path.join(RES, "Data", "sprites.json")
    man = json.load(open(man_path, encoding="utf-8-sig"))
    have = {e["name"]: e for e in man["sprites"]}
    meta = open(os.path.join(RES, "Sprites", "fx_inflatable_wall.png.meta"), encoding="utf-8").read()
    for name, st in STATES.items():
        s = dmi.find_state(states, st)
        n = s["frames"]
        strip = Image.new("RGBA", (w * n, h), (0, 0, 0, 0))
        for f in range(n):
            strip.paste(dmi.frame(im, w, h, s["index"] + f * s["dirs"]), (w * f, 0))
        out = os.path.join(RES, "Sprites", name + ".png")
        strip.save(out)
        if not os.path.isfile(out + ".meta"):
            open(out + ".meta", "w", encoding="utf-8", newline="").write(re.sub(r"guid: [0-9a-f]+", "guid: " + uuid.uuid4().hex, meta, count=1))
        delays = s.get("delays") or [1.0]
        fps = round(10.0 / (sum(delays) / len(delays)), 2) if n > 1 else 0
        e = {"name": name, "frameWidth": w, "frameHeight": h, "frames": n, "fps": fps, "source": "bluemoon"}
        if name in have:
            have[name].update(e)
        else:
            man["sprites"].append(e)
        print(name, n, "frames", fps, "fps")
    json.dump(man, open(man_path, "w", encoding="utf-8"), ensure_ascii=False, indent=1)


if __name__ == "__main__":
    main()
