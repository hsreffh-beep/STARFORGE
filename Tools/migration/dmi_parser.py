"""BYOND .dmi: a PNG with a zTXt "Description" chunk (# BEGIN DMI ... # END DMI) that lists the icon size and every
state: name, dirs, frames, delay (per frame, in ticks of 1/10 s), loop, rewind, movement, hotspot. The frames are laid
row-major in a grid of width x height cells; a state takes dirs * frames consecutive cells, frame-major (all dirs of
frame 0, then of frame 1...).

parse(path) -> the metadata; extract(...) -> one PNG per state (frames across, dirs down: S N E W, then the diagonals
SE SW NE NW for 8-dir states) and the intermediate STARFORGE sprite record (SFSprite 1):
  {format: "SFSprite", version: 1, source, sha256, width, height, sheet: [w, h], category, states: [
     {name, file, dirs, frames, delays: [...], loop, rewind, movement, hotspots: [[x, y, frame]...], cells: first cell}]}
States are never merged; an empty state name is kept as "" (file "_blank").
"""
import os, re
from PIL import Image

DIR_ORDER = ["S", "N", "E", "W", "SE", "SW", "NE", "NW"]


def parse(path):
    im = Image.open(path)
    desc = im.info.get("Description")
    if desc is None:
        # a plain PNG named .dmi: BYOND reads it as one icon state "" of the whole image
        if im.format != "PNG":
            raise ValueError("no DMI description and not a PNG")
        return {"width": im.width, "height": im.height, "sheet": [im.width, im.height], "cells": 1, "plain_png": True,
                "states": [{"name": "", "dirs": 1, "frames": 1, "delays": [], "loop": 0, "rewind": 0, "movement": 0, "hotspots": [], "cell": 0}], "image": im}
    w = h = 32
    states, cur = [], None
    for line in desc.splitlines():
        s = line.strip()
        m = re.match(r"(\w+)\s*=\s*(.*)$", s)
        if not m:
            continue
        k, v = m.group(1), m.group(2).strip()
        if k == "width" and cur is None:
            w = int(v)
        elif k == "height" and cur is None:
            h = int(v)
        elif k == "state":
            cur = {"name": v[1:-1] if v.startswith('"') else v, "dirs": 1, "frames": 1, "delays": [], "loop": 0, "rewind": 0, "movement": 0, "hotspots": []}
            states.append(cur)
        elif cur is not None:
            if k in ("dirs", "frames", "loop", "rewind", "movement"):
                cur[k] = int(float(v))
            elif k == "delay":
                cur["delays"] = [float(x) for x in v.split(",") if x.strip()]
            elif k == "hotspot":
                cur["hotspots"].append([int(float(x)) for x in v.split(",")])
    idx = 0
    for s in states:
        s["cell"] = idx
        idx += s["dirs"] * s["frames"]
    cols = max(1, im.width // max(1, w))
    rows = max(1, im.height // max(1, h))
    return {"width": w, "height": h, "sheet": [im.width, im.height], "cells": cols * rows, "states": states, "image": im}


def category(rel_path):
    p = rel_path.lower()
    if "/mob/clothing" in p or "/clothing/" in p or "/obj/clothing" in p or "inhands" in p or "/mob/inhands" in p:
        return "Clothing"
    if p.startswith("icons/mob") or "/mob/" in p:
        return "Mobs"
    if p.startswith("icons/turf") or "/turf/" in p:
        return "Turfs"
    if p.startswith("icons/effects") or "/effects/" in p or "/projectiles/" in p:
        return "Effects"
    if "/hud/" in p or "/ui_icons/" in p or "interface" in p or "/screen" in p:
        return "Interface"
    if p.startswith("icons/obj") or "/obj/" in p:
        return "Objects"
    return "Other"


def frame(im, w, h, cell):
    cols = max(1, im.width // w)
    x, y = (cell % cols) * w, (cell // cols) * h
    return im.crop((x, y, x + w, y + h))


def extract(path, rel_path, out_root, sha):
    """Writes the state PNGs under out_root/Sprites/<Category>/<dmi path>/ and returns the SFSprite record."""
    meta = parse(path)
    im = meta.pop("image").convert("RGBA")
    w, h = meta["width"], meta["height"]
    cat = category(rel_path)
    folder = os.path.join(out_root, "Sprites", cat, os.path.splitext(rel_path)[0])
    os.makedirs(folder, exist_ok=True)
    used = set()
    problems = ["plain PNG without DMI metadata: one state \"\" of the whole image"] if meta.pop("plain_png", False) else []
    for s in meta["states"]:
        base = re.sub(r"[^\w.-]+", "_", s["name"]) or "_blank"
        name, n = base, 1
        while name.lower() in used:          # two states of one name (BYOND allows it): kept apart
            n += 1
            name = "%s__%d" % (base, n)
        used.add(name.lower())
        need = s["cell"] + s["dirs"] * s["frames"]
        if need > meta["cells"]:
            problems.append("state '%s' runs past the sheet (%d > %d cells)" % (s["name"], need, meta["cells"]))
        sheet = Image.new("RGBA", (w * s["frames"], h * s["dirs"]))
        for f in range(s["frames"]):
            for d in range(s["dirs"]):
                c = s["cell"] + f * s["dirs"] + d
                if c < meta["cells"]:
                    sheet.paste(frame(im, w, h, c), (f * w, d * h))
        out = os.path.join(folder, name + ".png")
        sheet.save(out, format="PNG")   # explicit: a state named "." gives a file with no extension Python sees
        s["file"] = os.path.relpath(out, out_root).replace("\\", "/")
        s["dir_order"] = DIR_ORDER[:s["dirs"]] if s["dirs"] in (1, 4, 8) else DIR_ORDER[:s["dirs"]]
        if s["frames"] > 1 and len(s["delays"]) not in (0, s["frames"]):
            problems.append("state '%s': %d delays for %d frames" % (s["name"], len(s["delays"]), s["frames"]))
    return {"format": "SFSprite", "version": 1, "source": rel_path, "sha256": sha, "width": w, "height": h, "sheet": meta["sheet"],
            "category": cat, "states": meta["states"], "problems": problems}
