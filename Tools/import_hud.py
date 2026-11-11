"""HUD pictures into Resources/UI/hud.

Usage: python -E Tools/import_hud.py <BlueMoon root> <folder with the unpacked BlueMoon_HUD_PNG concept pack> <Unity Resources dir>

  - Empty-slot silhouettes from BlueMoon's own HUD (icons/mob/screen_midnight.dmi and the modular extra inventory
    modular_sand/icons/hud/screen_midnight/base.dmi): each slot icon minus its "template" background, so only the
    figure is left (head, mask, glasses, uniform, suit, gloves, shoes, ears, neck, belt, back, id, pocket,
    suit storage, hands; underwear, socks, shirt, second ear, wrists). The game draws them pixel-sharp, 2x.
  - Small pictograms cut at their own size from the concept pack (no scaling, no repainting): the hanger, the
    planet, heart, fork, drop, thermometer, the chat bubble, smiley and send arrow. The panels themselves are drawn by
    the game (UIKit), crisp at any size.
"""
import os, sys
from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import dmi

BM, PACK, RES = sys.argv[1], sys.argv[2], sys.argv[3]
OUT = os.path.join(RES, "UI", "hud")
os.makedirs(OUT, exist_ok=True)


def states(path):
    im, W, H, st = dmi.read_meta(path)
    im = im.convert("RGBA")
    by = {s["name"]: s for s in st}
    return lambda name: dmi.frame(im, W, H, by[name]["index"]).convert("RGBA")


def silhouette(icon, template):
    """Pixels that differ from the empty slot: the figure, kept with its own shade, brightened a little."""
    out = Image.new("RGBA", icon.size, (0, 0, 0, 0))
    a, t, o = icon.load(), template.load(), out.load()
    for y in range(icon.height):
        for x in range(icon.width):
            p, q = a[x, y], t[x, y]
            differs = abs(p[0] - q[0]) + abs(p[1] - q[1]) + abs(p[2] - q[2]) > 24 or q[3] == 0
            bluish = p[2] - p[0] > 15 and p[0] + p[1] + p[2] > 150   # the figures are light blue; frames and stripes are grey
            if p[3] > 0 and differs and bluish:
                o[x, y] = (min(255, p[0] + 40), min(255, p[1] + 50), min(255, p[2] + 60), 255)
    return out


main = states(os.path.join(BM, "icons/mob/screen_midnight.dmi"))
extra = states(os.path.join(BM, "modular_sand/icons/hud/screen_midnight/base.dmi"))
tpl = main("template")
for name in ("head", "mask", "glasses", "uniform", "suit", "gloves", "shoes", "ears", "neck", "belt", "back", "id", "pocket", "suit_storage", "hand_l", "hand_r"):
    silhouette(main(name), tpl).save(os.path.join(OUT, "slot_" + name + ".png"))
tpl2 = extra("template")
for name in ("underwear", "socks", "shirt", "ears_extra", "wrists"):
    silhouette(extra(name), tpl2).save(os.path.join(OUT, "slot_" + name + ".png"))

# pictograms from the concept pack, cut at their own pixel size
cuts = {
    "icon_hanger": ("01_odezhda_panel.png", (36, 30, 104, 82)),
    "icon_planet": ("04_status_panel.png", (16, 30, 92, 100)),
    "icon_heart": ("04_status_panel.png", (288, 18, 322, 50)),
    "icon_food": ("04_status_panel.png", (290, 50, 320, 80)),
    "icon_water": ("04_status_panel.png", (292, 80, 318, 108)),
    "icon_temp": ("04_status_panel.png", (292, 108, 318, 140)),
    "icon_chat": ("12_chat_tab_ic.png", (14, 12, 52, 44)),
    "icon_smile": ("02_chat_panel.png", (420, 244, 462, 286)),
    "icon_send": ("02_chat_panel.png", (474, 246, 524, 284)),
}
def key_out(im):
    """The concept art has the panel behind each pictogram: take the corner colour as background and fade it out."""
    px = im.load()
    w, h = im.size
    corners = [px[0, 0], px[w - 1, 0], px[0, h - 1], px[w - 1, h - 1]]
    bg = tuple(sorted(c[i] for c in corners)[1] for i in range(3))
    for y in range(h):
        for x in range(w):
            r, g, b, a = px[x, y]
            d = (abs(r - bg[0]) + abs(g - bg[1]) + abs(b - bg[2])) / 3.0
            k = max(0.0, min(1.0, (d - 18.0) / 50.0))
            px[x, y] = (r, g, b, int(a * k))
    return im


for name, (src, box) in cuts.items():
    key_out(Image.open(os.path.join(PACK, src)).convert("RGBA").crop(box)).save(os.path.join(OUT, name + ".png"))
print("slots and pictograms written to", OUT)
