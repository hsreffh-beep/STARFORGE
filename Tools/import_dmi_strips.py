"""Any .dmi states as SpriteLibrary strips (Resources/Sprites/<name>.png + Data/sprites.json), for art ported from the
other source trees (WhiteMoon, SierraBay12, Celadon).

Usage: python -E Tools/import_dmi_strips.py <file.dmi> <name_prefix> [state[:dir] ...]
  no states: every state; dir (0 S, 1 N, 2 E, 3 W) defaults to 0. Each strip is <prefix><state> (dashes -> _).
"""
import json, os, re, sys, uuid
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import dmi  # noqa: E402

RES = os.path.join(os.path.dirname(HERE), "Assets", "STARFORGE", "Resources")


def main():
    path, prefix, wanted = sys.argv[1], sys.argv[2], sys.argv[3:]
    im, w, h, states = dmi.read_meta(path)
    man_path = os.path.join(RES, "Data", "sprites.json")
    man = json.load(open(man_path, encoding="utf-8-sig"))
    have = {e["name"]: e for e in man["sprites"]}
    meta = open(os.path.join(RES, "Sprites", "fx_inflatable_wall.png.meta"), encoding="utf-8").read()
    picks = []
    if not wanted:
        picks = [(s["name"], 0) for s in states]
    for wnt in wanted:
        st, _, d = wnt.partition(":")
        picks.append((st, -1 if d == "dirs" else int(d) if d else 0))
    for st, d in picks:
        s = dmi.find_state(states, st)
        dirs, n = s["dirs"], s["frames"]
        if d < 0:
            # state:dirs -> one strip of its directions (frame 0 of each, S N E W): SpriteLibrary frames by facing
            strip = Image.new("RGBA", (w * dirs, h), (0, 0, 0, 0))
            for k in range(dirs):
                strip.paste(dmi.frame(im, w, h, s["index"] + k), (w * k, 0))
            n, d = dirs, 0
            name = prefix + re.sub(r"[^A-Za-z0-9_]", "_", st)
            out = os.path.join(RES, "Sprites", name + ".png")
            strip.save(out)
            if not os.path.isfile(out + ".meta"):
                open(out + ".meta", "w", encoding="utf-8", newline="").write(re.sub(r"guid: [0-9a-f]+", "guid: " + uuid.uuid4().hex, meta, count=1))
            e = {"name": name, "frameWidth": w, "frameHeight": h, "frames": n, "fps": 0, "source": os.path.basename(os.path.dirname(path))}
            if name in have: have[name].update(e)
            else: man["sprites"].append(e)
            print(name, n)
            continue
        d = min(d, dirs - 1)
        strip = Image.new("RGBA", (w * n, h), (0, 0, 0, 0))
        for f in range(n):
            strip.paste(dmi.frame(im, w, h, s["index"] + f * dirs + d), (w * f, 0))
        name = prefix + re.sub(r"[^A-Za-z0-9_]", "_", st) + ("_%d" % d if d else "")
        out = os.path.join(RES, "Sprites", name + ".png")
        strip.save(out)
        if not os.path.isfile(out + ".meta"):
            open(out + ".meta", "w", encoding="utf-8", newline="").write(re.sub(r"guid: [0-9a-f]+", "guid: " + uuid.uuid4().hex, meta, count=1))
        delays = s.get("delays") or [1.0]
        fps = round(10.0 / (sum(delays) / len(delays)), 2) if n > 1 else 0
        e = {"name": name, "frameWidth": w, "frameHeight": h, "frames": n, "fps": fps, "source": os.path.basename(os.path.dirname(path))}
        if name in have: have[name].update(e)
        else: man["sprites"].append(e)
        print(name, n)
    json.dump(man, open(man_path, "w", encoding="utf-8"), ensure_ascii=False, indent=1)


if __name__ == "__main__":
    main()
