"""BlueMoon HUD art (BlueMoon_HUD_PNG.zip, concept PNGs) into Resources/UI/hud.

Usage: python -E Tools/import_hud.py <folder with the unpacked PNGs> <Unity Resources dir>

The pack is concept art with sample text, numbers and a body silhouette painted in. The frames, slots, icons and glow are
kept; everything the game draws live is wiped by filling each row of the area between the colours just left and right
of it (the panels are smooth gradients, so the seam does not show):
  - clothing panel: the silhouette (the player's own sprite goes there), the 9th slot's label and icon (suit storage);
  - chat panel: the tab row (separate tab pictures are used), the sample messages and the gear, the input placeholder;
  - status panel: the round, time, shuttle, station name and the four values;
  - chat tabs: their labels (ours are drawn on them);
  - one hotbar slot without its icon, as the frame for pockets and other slots that have no picture of their own.
"""
import os, sys
from PIL import Image

SRC, RES = sys.argv[1], sys.argv[2]
OUT = os.path.join(RES, "UI", "hud")
os.makedirs(OUT, exist_ok=True)


def load(name):
    return Image.open(os.path.join(SRC, name)).convert("RGBA")


def wipe(im, x0, y0, x1, y1):
    """Fill [x0, x1) x [y0, y1) row by row, blending from the pixel left of it to the pixel right of it."""
    px = im.load()
    w = x1 - x0
    for y in range(y0, y1):
        a = px[max(0, x0 - 1), y]
        b = px[min(im.width - 1, x1), y]
        for x in range(x0, x1):
            t = (x - x0 + 0.5) / w
            px[x, y] = tuple(int(round(a[i] + (b[i] - a[i]) * t)) for i in range(4))


def save(im, name):
    im.save(os.path.join(OUT, name + ".png"))
    print(name, im.size)


# clothing panel 435 x 615: silhouette between the slot columns, the 9th slot (right, third) emptied
p = load("01_odezhda_panel.png")
wipe(p, 140, 132, 302, 528)
wipe(p, 316, 314, 388, 386)
save(p, "hud_wardrobe")

# chat panel 555 x 305: the tab row goes (its own pictures), then the messages, gear and placeholder
c = load("02_chat_panel.png")
wipe(c, 30, 66, 532, 214)
wipe(c, 92, 248, 300, 280)
c = c.crop((0, 56, c.width, c.height))
save(c, "hud_chat")

# chat tabs: labels wiped (the IC tab keeps its speech-bubble icon)
for src, name, box in (("12_chat_tab_ic.png", "hud_tab_a", (58, 12, 84, 44)), ("13_chat_tab_ooc.png", "hud_tab_b", (14, 14, 72, 42)),
                       ("14_chat_tab_admin.png", "hud_tab_c", (10, 14, 66, 42)), ("16_chat_tab_whisper.png", "hud_tab_d", (12, 14, 90, 42))):
    t = load(src)
    wipe(t, *box)
    save(t, name)

# status panel 430 x 175
s = load("04_status_panel.png")
wipe(s, 112, 24, 268, 110)
wipe(s, 24, 112, 176, 138)
wipe(s, 322, 18, 396, 144)
save(s, "hud_status")

# hotbar slots: the pictured ones as they are, and an empty frame from the belt slot
for src, name in (("05_hotbar_slot_backpack.png", "hud_slot_back"), ("06_hotbar_slot_belt.png", "hud_slot_belt"),
                  ("07_hotbar_slot_mask.png", "hud_slot_mask"), ("08_hotbar_slot_uniform.png", "hud_slot_uniform"),
                  ("09_hotbar_slot_left_hand.png", "hud_slot_hand0"), ("10_hotbar_slot_right_hand.png", "hud_slot_hand1"),
                  ("11_hotbar_slot_id_card.png", "hud_slot_id")):
    save(load(src), name)
e = load("06_hotbar_slot_belt.png")
wipe(e, 14, 16, e.width - 14, e.height - 16)
save(e, "hud_slot_empty")

# the bar behind the hotbar slots: the panel with its slots wiped, stretched in the middle by the game
h = load("03_hotbar_panel.png")
wipe(h, 14, 30, h.width - 14, h.height - 12)
save(h, "hud_hotbar")
