"""WhiteMoon emote overlays (icons/mob/human/emote_visuals.dmi: blush, tears, sigh): one strip per direction for
SpriteLibrary (Resources/Sprites/emote_<state>_<dir>.png, dir in the DMI's order S, N, E, W) + sprites.json.

Usage: python -E Tools/import_emote_visuals.py [WhiteMoon root]
"""
import json, os, re, sys, uuid
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import dmi  # noqa: E402

WM = sys.argv[1] if len(sys.argv) > 1 else "D:/WhiteMoon-Station-master"
RES = os.path.join(os.path.dirname(HERE), "Assets", "STARFORGE", "Resources")


def main():
    im, w, h, states = dmi.read_meta(os.path.join(WM, "icons/mob/human/emote_visuals.dmi"))
    man_path = os.path.join(RES, "Data", "sprites.json")
    man = json.load(open(man_path, encoding="utf-8-sig"))
    have = {e["name"]: e for e in man["sprites"]}
    meta = open(os.path.join(RES, "Sprites", "fx_inflatable_wall.png.meta"), encoding="utf-8").read()
    for st in ("blush", "tears", "sigh"):
        s = dmi.find_state(states, st)
        dirs, n = s["dirs"], s["frames"]
        delays = s.get("delays") or [1.0]
        fps = round(10.0 / (sum(delays) / len(delays)), 2) if n > 1 else 0
        for d in range(dirs):
            strip = Image.new("RGBA", (w * n, h), (0, 0, 0, 0))
            for f in range(n):
                strip.paste(dmi.frame(im, w, h, s["index"] + f * dirs + d), (w * f, 0))
            name = "emote_%s_%d" % (st, d)
            out = os.path.join(RES, "Sprites", name + ".png")
            strip.save(out)
            if not os.path.isfile(out + ".meta"):
                open(out + ".meta", "w", encoding="utf-8", newline="").write(re.sub(r"guid: [0-9a-f]+", "guid: " + uuid.uuid4().hex, meta, count=1))
            e = {"name": name, "frameWidth": w, "frameHeight": h, "frames": n, "fps": fps, "source": "whitemoon"}
            if name in have: have[name].update(e)
            else: man["sprites"].append(e)
        print(st, dirs, "dirs", n, "frames")
    json.dump(man, open(man_path, "w", encoding="utf-8"), ensure_ascii=False, indent=1)


if __name__ == "__main__":
    main()
