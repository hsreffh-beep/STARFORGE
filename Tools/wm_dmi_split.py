"""Split BYOND .dmi files into per-state, per-direction PNG strips (Unity-friendly).

Usage: python3 -I dmi_extract.py <src_root> <out_root>
"""
import json
import re
import sys
from pathlib import Path

from PIL import Image

DIRS = ["S", "N", "E", "W", "SE", "SW", "NE", "NW"]


def parse_desc(text):
    meta = {"width": 32, "height": 32, "states": []}
    cur = None
    for line in text.splitlines():
        line = line.strip()
        if not line or line.startswith("#"):
            continue
        m = re.match(r'(\w+)\s*=\s*(.*)', line)
        if not m:
            continue
        key, val = m.group(1), m.group(2).strip()
        if key == "state":
            cur = {"name": val.strip('"'), "dirs": 1, "frames": 1}
            meta["states"].append(cur)
        elif cur is None:
            if key in ("width", "height"):
                meta[key] = int(val)
        else:
            if key in ("dirs", "frames"):
                cur[key] = int(val)
            elif key == "delay":
                cur["delay"] = [float(x) for x in val.split(",")]
            elif key in ("loop", "rewind", "movement"):
                cur[key] = int(val)
    return meta


def safe(name):
    s = re.sub(r'[^\w\-\.]+', "_", name).strip("_")
    return s or "_blank"


def extract(dmi, out_dir):
    img = Image.open(dmi)
    desc = img.info.get("Description")
    if not desc:
        return 0, "no DMI metadata"
    meta = parse_desc(desc)
    img = img.convert("RGBA")
    w, h = meta["width"], meta["height"]
    cols = max(1, img.width // w)
    out_dir.mkdir(parents=True, exist_ok=True)
    img.save(out_dir / "_full_sheet.png")
    idx, count, used = 0, 0, {}
    manifest = []
    for st in meta["states"]:
        base = safe(st["name"])
        n = used.get(base, 0)
        used[base] = n + 1
        if n:
            base = f"{base}__{n}"
        dirs, frames = st["dirs"], st["frames"]
        for d in range(dirs):
            strip = Image.new("RGBA", (w * frames, h))
            for f in range(frames):
                i = idx + f * dirs + d
                x, y = (i % cols) * w, (i // cols) * h
                strip.paste(img.crop((x, y, x + w, y + h)), (f * w, 0))
            dname = DIRS[d] if dirs > 1 else ""
            fname = base + (f"_{dname}" if dname else "") + (f"_strip{frames}" if frames > 1 else "") + ".png"
            strip.save(out_dir / fname)
            count += 1
        manifest.append({**st, "file_base": base})
        idx += dirs * frames
    (out_dir / "_meta.json").write_text(
        json.dumps({"width": w, "height": h, "states": manifest}, ensure_ascii=False, indent=1),
        encoding="utf-8")
    return count, None


def main():
    src, out = Path(sys.argv[1]), Path(sys.argv[2])
    total = 0
    for dmi in sorted(src.rglob("*.dmi")):
        rel = dmi.relative_to(src).with_suffix("")
        n, err = extract(dmi, out / rel)
        total += n
        print(f"{rel}: {n} png" + (f" ({err})" if err else ""))
    print("TOTAL", total)


if __name__ == "__main__":
    main()
