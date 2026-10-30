"""Builds STARFORGE sprite strips from SS13 (BlueMoon/tgstation) .dmi files
plus a few original procedurally drawn sprites.

Usage: python -E tools/build_sprites.py <icons_dir> <unity_project_dir>
Output: Assets/STARFORGE/Resources/Sprites/<name>.png (horizontal frame strips)
        Assets/STARFORGE/Resources/Data/sprites.json (frame size / count / fps)
        Assets/STARFORGE/ART_CREDITS.md
"""
import json, os, sys, math, random
from PIL import Image, ImageDraw

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import dmi

ICONS, PROJECT = sys.argv[1], sys.argv[2]
OUT = os.path.join(PROJECT, "Assets", "STARFORGE", "Resources", "Sprites")
DATA = os.path.join(PROJECT, "Assets", "STARFORGE", "Resources", "Data")
os.makedirs(OUT, exist_ok=True)
os.makedirs(DATA, exist_ok=True)

# BYOND direction order inside a state: S, N, E, W (then diagonals).
DIR = {"S": 0, "N": 1, "E": 2, "W": 3}

# name: (dmi file, state, dir, frames (None=all), fps)
SS13 = {
    # terrain
    "space_0": ("turf/space.dmi", "0", "S", 1, 0),
    "space_1": ("turf/space.dmi", "1", "S", 1, 0),
    "space_2": ("turf/space.dmi", "2", "S", 1, 0),
    "space_3": ("turf/space.dmi", "3", "S", 1, 0),
    "space_4": ("turf/space.dmi", "4", "S", 1, 0),
    "asteroid": ("turf/floors.dmi", "asteroid", "S", 1, 0),
    "asteroid_dug": ("turf/floors.dmi", "asteroid_dug", "S", 1, 0),
    "deposit_iron": ("turf/mining.dmi", "rock_Iron", "S", 1, 0),
    "deposit_plasma": ("turf/mining.dmi", "icerock_plasma", "S", 1, 0),
    "rock": ("turf/mining.dmi", "rock", "S", 1, 0),
    # floors / hull
    "lattice": ("obj/smooth_structures/lattice.dmi", "lattice", "S", 1, 0),
    "plating": ("turf/floors.dmi", "plating", "S", 1, 0),
    "deck": ("turf/floors.dmi", "floor", "S", 1, 0),
    "deck_dark": ("turf/floors.dmi", "darkfull", "S", 1, 0),
    "deck_white": ("turf/floors.dmi", "white", "S", 1, 0),
    "wall": ("turf/walls/wall.dmi", "wall", "S", 1, 0),
    "wall_reinforced": ("turf/walls/reinforced_wall.dmi", "r_wall", "S", 1, 0),
    "door_closed": ("obj/doors/airlocks/station/engineering.dmi", "closed", "S", 1, 0),
    "door_open": ("obj/doors/airlocks/station/engineering.dmi", "open", "S", 1, 0),
    "airlock_closed": ("obj/doors/airlocks/external/external.dmi", "closed", "S", 1, 0),
    "airlock_open": ("obj/doors/airlocks/external/external.dmi", "open", "S", 1, 0),
    # logistics
    "conveyor_E": ("obj/recycling.dmi", "conveyor1", "E", None, 8),
    "conveyor_N": ("obj/recycling.dmi", "conveyor1", "N", None, 8),
    "conveyor_W": ("obj/recycling.dmi", "conveyor1", "W", None, 8),
    "conveyor_S": ("obj/recycling.dmi", "conveyor1", "S", None, 8),
    "crate": ("obj/crates.dmi", "engi_crate", "S", 1, 0),
    # production
    "smelter": ("obj/machines/mining_machines.dmi", "furnace", "S", None, 6),
    "assembler": ("obj/machines/heavy_lathe.dmi", "h_lathe", "S", 1, 0),
    "assembler_work": ("obj/machines/heavy_lathe.dmi", "h_lathe_wloop", "S", None, 8),
    "protolathe": ("obj/machines/research.dmi", "protolathe", "S", 1, 0),
    "protolathe_work": ("obj/machines/research.dmi", "protolathe_n", "S", None, 10),
    "lab": ("obj/machines/research.dmi", "RD-server-off", "S", 1, 0),
    "lab_work": ("obj/machines/research.dmi", "RD-server-on", "S", None, 6),
    # power
    "rtg": ("obj/power.dmi", "rtg", "S", 1, 0),
    "generator": ("obj/power.dmi", "portgen0_0", "S", 1, 0),
    "generator_work": ("obj/power.dmi", "portgen0_1", "S", None, 12),
    "battery": ("obj/machines/smes.dmi", "smes", "S", 1, 0),
    "battery_charge": ("obj/machines/smes.dmi", "charge5", "S", 1, 0),
    "battery_output": ("obj/machines/smes.dmi", "output1", "S", None, 6),
    "cable_N": ("obj/power_cond/cables.dmi", "0-1", "S", 1, 0),
    "cable_S": ("obj/power_cond/cables.dmi", "0-2", "S", 1, 0),
    "cable_E": ("obj/power_cond/cables.dmi", "0-4", "S", 1, 0),
    "cable_W": ("obj/power_cond/cables.dmi", "0-8", "S", 1, 0),
    # items
    "item_iron_ore": ("obj/mining.dmi", "Iron ore", "S", 1, 0),
    "item_plasma_ore": ("obj/mining.dmi", "Plasma ore", "S", 1, 0),
    "item_iron_plate": ("obj/stack_objects.dmi", "sheet-metal", "S", 1, 0),
    "item_plasma_sheet": ("obj/stack_objects.dmi", "sheet-plasma", "S", 1, 0),
    "item_gear": ("obj/stock_parts.dmi", "micro_mani", "S", 1, 0),
    "item_capacitor": ("obj/stock_parts.dmi", "capacitor", "S", 1, 0),
    "item_circuit": ("obj/stock_parts.dmi", "scan_module", "S", 1, 0),
    # effects
    "fx_fire": ("effects/fire.dmi", "1", "S", None, 10),
    "fx_blood_1": ("effects/blood.dmi", "floor1", "S", 1, 0),
    "fx_blood_2": ("effects/blood.dmi", "floor3", "S", 1, 0),
    "fx_blood_3": ("effects/blood.dmi", "splatter3", "S", 1, 0),
    "fx_dirt": ("effects/effects.dmi", "dirt", "S", 1, 0),
    "fx_smoke": ("effects/effects.dmi", "smoke", "S", None, 6),
    "fx_graffiti_1": ("effects/crayondecal.dmi", "rune1", "S", 1, 0),
    "fx_graffiti_2": ("effects/crayondecal.dmi", "rune3", "S", 1, 0),
    "fx_graffiti_3": ("effects/crayondecal.dmi", "face", "S", 1, 0),
    "fx_graffiti_4": ("effects/crayondecal.dmi", "guy", "S", 1, 0),
}

SOURCES = {}


def ss13(name, spec):
    path, state, d, frames, fps = spec
    im, w, h, states = dmi.read_meta(os.path.join(ICONS, path))
    s = dmi.find_state(states, state)
    n = s["frames"] if frames is None else frames
    di = min(DIR[d], s["dirs"] - 1)
    strip = Image.new("RGBA", (w * n, h))
    for f in range(n):
        strip.paste(dmi.frame(im, w, h, s["index"] + f * s["dirs"] + di), (f * w, 0))
    SOURCES.setdefault(path, set()).add(state)
    return strip, w, h, n, fps


# ---------- original sprites (drawn here, not taken from any game) ----------
TEAL = (38, 200, 210, 255)
AMBER = (240, 160, 40, 255)
STEEL = (88, 102, 118, 255)
STEEL_D = (52, 62, 76, 255)
STEEL_L = (130, 146, 162, 255)
DARK = (22, 28, 38, 255)


def panel(dr, x0, y0, x1, y1, fill=STEEL, light=STEEL_L, dark=STEEL_D):
    dr.rectangle([x0, y0, x1, y1], fill=fill)
    dr.line([x0, y0, x1, y0], fill=light)
    dr.line([x0, y0, x0, y1], fill=light)
    dr.line([x0, y1, x1, y1], fill=dark)
    dr.line([x1, y0, x1, y1], fill=dark)


def drill_frames():
    n = 4
    strip = Image.new("RGBA", (64 * n, 64))
    for f in range(n):
        im = Image.new("RGBA", (64, 64))
        dr = ImageDraw.Draw(im)
        panel(dr, 2, 2, 61, 61)
        dr.rectangle([5, 5, 58, 58], outline=STEEL_D)
        for (cx, cy) in ((8, 8), (55, 8), (8, 55), (55, 55)):
            dr.rectangle([cx - 2, cy - 2, cx + 2, cy + 2], fill=STEEL_D)
            dr.point((cx, cy), fill=STEEL_L)
        for i in range(0, 60, 6):  # hazard stripes on the bottom edge
            dr.polygon([(4 + i, 58), (7 + i, 58), (10 + i, 52), (7 + i, 52)], fill=AMBER)
        dr.ellipse([14, 12, 49, 47], fill=DARK, outline=STEEL_D)
        cx, cy, r = 31.5, 29.5, 15
        a0 = f * math.pi / 8
        for k in range(3):
            a = a0 + k * 2 * math.pi / 3
            p1 = (cx + math.cos(a) * r, cy + math.sin(a) * r)
            p2 = (cx + math.cos(a + 0.9) * r * 0.45, cy + math.sin(a + 0.9) * r * 0.45)
            dr.polygon([(cx, cy), p1, p2], fill=STEEL_L, outline=STEEL)
        dr.ellipse([27, 25, 36, 34], fill=TEAL, outline=STEEL_D)
        dr.ellipse([30, 28, 33, 31], fill=(200, 255, 255, 255))
        strip.paste(im, (64 * f, 0))
    return strip, 64, 64, n, 8


def core_frames():
    n = 4
    strip = Image.new("RGBA", (96 * n, 96))
    for f in range(n):
        im = Image.new("RGBA", (96, 96))
        dr = ImageDraw.Draw(im)
        panel(dr, 2, 2, 93, 93)
        dr.rectangle([6, 6, 89, 89], outline=STEEL_D)
        for (x, y) in ((10, 10), (78, 10), (10, 78), (78, 78)):
            panel(dr, x, y, x + 8, y + 8, STEEL_D, STEEL, DARK)
        dr.rectangle([24, 24, 71, 71], fill=DARK, outline=STEEL_L)
        glow = [TEAL, (60, 220, 230, 255), (90, 235, 240, 255), (60, 220, 230, 255)][f]
        dr.rectangle([30, 30, 65, 65], outline=glow)
        dr.rectangle([38, 38, 57, 57], fill=glow)
        dr.rectangle([43, 43, 52, 52], fill=(220, 255, 255, 255))
        for i in range(4):  # cargo hatches
            panel(dr, 30 + i * 9, 76, 36 + i * 9, 86, STEEL_D, STEEL, DARK)
        for i in range(0, 84, 8):
            dr.polygon([(6 + i, 19), (10 + i, 19), (14 + i, 13), (10 + i, 13)], fill=AMBER)
        strip.paste(im, (96 * f, 0))
    return strip, 96, 96, n, 4


def arrow():
    im = Image.new("RGBA", (32, 32))
    dr = ImageDraw.Draw(im)
    dr.polygon([(8, 10), (20, 10), (20, 5), (29, 16), (20, 27), (20, 22), (8, 22)], fill=(255, 255, 255, 230), outline=(0, 0, 0, 160))
    return im, 32, 32, 1, 0


def cell_marker():
    im = Image.new("RGBA", (32, 32))
    dr = ImageDraw.Draw(im)
    dr.rectangle([0, 0, 31, 31], outline=(255, 255, 255, 255))
    dr.rectangle([1, 1, 30, 30], outline=(255, 255, 255, 120))
    dr.rectangle([2, 2, 29, 29], fill=(255, 255, 255, 50))
    return im, 32, 32, 1, 0


def white():
    return Image.new("RGBA", (4, 4), (255, 255, 255, 255)), 4, 4, 1, 0


def status_icons():
    """Small warning glyphs drawn on top of stopped machines."""
    out = {}
    for name, col, glyph in (("status_nopower", AMBER, "bolt"), ("status_noinput", AMBER, "box"), ("status_full", (230, 80, 70, 255), "bar")):
        im = Image.new("RGBA", (16, 16))
        dr = ImageDraw.Draw(im)
        dr.rectangle([0, 0, 15, 15], fill=(10, 14, 20, 220), outline=col)
        if glyph == "bolt":
            dr.polygon([(9, 2), (4, 9), (8, 9), (6, 14), (12, 6), (8, 6)], fill=col)
        elif glyph == "box":
            dr.rectangle([4, 5, 11, 11], outline=col)
            dr.line([4, 5, 7, 3, 11, 3, 11, 5], fill=col)
        else:
            for i in range(3):
                dr.rectangle([4, 3 + i * 4, 11, 4 + i * 4], fill=col)
        out[name] = (im, 16, 16, 1, 0)
    return out


def glow():
    im = Image.new("RGBA", (64, 64))
    px = im.load()
    for y in range(64):
        for x in range(64):
            d = math.hypot(x - 31.5, y - 31.5) / 32.0
            a = max(0.0, 1.0 - d) ** 2
            px[x, y] = (255, 255, 255, int(a * 255))
    return im, 64, 64, 1, 0


def soft_circle(size, inner):
    im = Image.new("RGBA", (size, size))
    px = im.load()
    c = (size - 1) / 2.0
    for y in range(size):
        for x in range(size):
            d = math.hypot(x - c, y - c) / c
            a = 1.0 if d < inner else max(0.0, 1.0 - (d - inner) / (1.0 - inner))
            px[x, y] = (255, 255, 255, int(a * 255))
    return im, size, size, 1, 0


ORIGINAL = {"glow": glow(), "disc": soft_circle(64, 0.9), "drill": drill_frames(), "core": core_frames(), "arrow": arrow(), "cell": cell_marker(), "white": white()}
ORIGINAL.update(status_icons())

manifest = {"sprites": []}
def tint(img, color, amount):
    """Blend opaque pixels towards a colour (used to make iron ore read as rusty rock)."""
    out = img.copy()
    px = out.load()
    for y in range(out.height):
        for x in range(out.width):
            r, g, b, a = px[x, y]
            if a:
                px[x, y] = (int(r + (color[0] - r) * amount), int(g + (color[1] - g) * amount), int(b + (color[2] - b) * amount), a)
    return out


TINTS = {"deposit_iron": ((196, 112, 64), 0.38)}

for name, spec in SS13.items():
    strip, w, h, n, fps = ss13(name, spec)
    if name in TINTS:
        strip = tint(strip, TINTS[name][0], TINTS[name][1])
    strip.save(os.path.join(OUT, name + ".png"))
    manifest["sprites"].append({"name": name, "frameWidth": w, "frameHeight": h, "frames": n, "fps": fps, "source": "ss13"})
for name, (strip, w, h, n, fps) in ORIGINAL.items():
    strip.save(os.path.join(OUT, name + ".png"))
    manifest["sprites"].append({"name": name, "frameWidth": w, "frameHeight": h, "frames": n, "fps": fps, "source": "original"})

with open(os.path.join(DATA, "sprites.json"), "w", encoding="utf-8") as fp:
    json.dump(manifest, fp, ensure_ascii=False, indent=1)

lines = [
    "# Art credits",
    "",
    "## Space Station 13 sprites",
    "",
    "Sprites in `Resources/Sprites` marked `\"source\": \"ss13\"` in `Resources/Data/sprites.json` were cut from",
    "the BlueMoon Station SS13 codebase (a /tg/station derivative). /tg/station-derived icons are distributed",
    "under **Creative Commons Attribution-ShareAlike 3.0** (https://creativecommons.org/licenses/by-sa/3.0/).",
    "Attribution: the /tg/station 13 and BlueMoon Station contributors. Modified: cut into single states and",
    "frame strips; deposit_iron is colour-tinted. Any redistribution of these files (and derivatives of them) must keep this notice and",
    "the same licence.",
    "",
    "Licence confirmed from BlueMoon-Station LICENSE/README.md (2026-10-30): code AGPL v3; icons, images and sounds",
    "CC BY-SA 3.0 unless stated otherwise. Only the icon files below are used; no BlueMoon code is included.",
    "",
    "| Source file | States used |",
    "|---|---|",
]
for path in sorted(SOURCES):
    lines.append("| icons/%s | %s |" % (path, ", ".join(sorted(SOURCES[path]))))
lines += ["", "## Original sprites", "", "`drill`, `core`, `arrow`, `cell`, `white`, `status_*` were drawn for STARFORGE by",
          "`tools/build_sprites.py` and belong to the project.", ""]
with open(os.path.join(PROJECT, "Assets", "STARFORGE", "ART_CREDITS.md"), "w", encoding="utf-8") as fp:
    fp.write("\n".join(lines))
print("wrote %d sprites" % len(manifest["sprites"]))
