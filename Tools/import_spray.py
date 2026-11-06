"""Spray cans of BlueMoon (code/game/objects/items/crayons.dm, modular_splurt .../crayons.dm) and their stencils.

Usage: python -E Tools/import_spray.py <BlueMoon root> <Unity Resources dir>
Writes Resources/FX/graffiti.png (32x32 stencils of icons/effects/crayondecal.dmi, white, tinted in game) and
Resources/Data/graffiti.json, and adds the spray can and the bluespace spray can to Resources/Data/items.json
(their icons go into a free row of Resources/Items/atlas_1.png). Run after import_content.py.
"""
import json, os, sys
from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import dmi as dmi_reader

ROOT, RES = sys.argv[1], sys.argv[2]

# BM crayon lists (crayons.dm), without the lewd drawings and hate symbols; gang tags are left out too
GROUPS = [
    ("graffiti", "Граффити", ["amyjon", "face", "matt", "revolution", "engie", "guy", "end", "dwarf", "uboa", "body", "cyka", "star", "prolizard", "antilizard", "tile"]),
    ("symbols", "Знаки", ["danger", "firedanger", "electricdanger", "biohazard", "radiation", "safe", "evac", "space", "med", "trade", "shop", "food",
                          "peace", "like", "skull", "nay", "heart", "credit", "scp"]),
    ("drawings", "Рисунки", ["smallbrush", "brush", "largebrush", "splatter", "snake", "stickman", "carp", "ghost", "clown", "taser", "disk", "fireaxe",
                             "toolbox", "corgi", "cat", "toilet", "blueprint", "beepsky", "scroll", "bottle", "shotgun", "bdragon"]),
    ("oriented", "Стрелки и линии", ["arrow", "line", "thinline", "shortline", "body", "chevron", "footprint", "clawprint", "pawprint"]),
    ("runes", "Руны", ["rune1", "rune2", "rune3", "rune4", "rune5", "rune6"]),
    ("letters", "Буквы и цифры", list("abcdefghijklmnopqrstuvwxyz") + list("0123456789") + ["!", "?", "+", "-", "=", "#", "%", "&"]),
]
NAMES_RU = {"danger": "опасность", "firedanger": "огнеопасно", "electricdanger": "высокое напряжение", "biohazard": "биоугроза",
            "radiation": "радиация", "safe": "безопасно", "evac": "эвакуация", "space": "космос", "med": "медицина", "trade": "торговля",
            "shop": "магазин", "food": "еда", "peace": "мир", "like": "лайк", "skull": "череп", "nay": "нет", "heart": "сердце",
            "credit": "кредиты", "star": "звезда", "face": "лицо", "arrow": "стрелка", "line": "линия", "thinline": "тонкая линия",
            "shortline": "короткая линия", "chevron": "шеврон", "footprint": "след ноги", "clawprint": "след когтей", "pawprint": "след лапы",
            "smallbrush": "малая кисть", "brush": "кисть", "largebrush": "большая кисть", "splatter": "клякса", "snake": "змея",
            "stickman": "человечек", "carp": "карп", "ghost": "призрак", "clown": "клоун", "taser": "тазер", "disk": "диск",
            "fireaxe": "пожарный топор", "toolbox": "ящик с инструментами", "corgi": "корги", "cat": "кот", "toilet": "унитаз",
            "blueprint": "чертёж", "beepsky": "Бипски", "scroll": "свиток", "bottle": "бутылка", "shotgun": "дробовик", "bdragon": "дракон",
            "body": "силуэт тела", "tile": "плитка", "rune1": "руна 1", "rune2": "руна 2", "rune3": "руна 3", "rune4": "руна 4",
            "rune5": "руна 5", "rune6": "руна 6"}

im, w, h, states = dmi_reader.read_meta(os.path.join(ROOT, "icons/effects/crayondecal.dmi"))
im = im.convert("RGBA")
by = {s["name"]: s for s in states}
sheet = Image.new("RGBA", (1024, 1024))
stencils, n = [], 0
for gid, gname, names in GROUPS:
    for st in names:
        s = by.get(st)
        if s is None:
            continue
        fr = dmi_reader.frame(im, w, h, s["index"])
        x, y = (n % 32) * 32, (n // 32) * 32
        sheet.paste(fr, (x, y))
        stencils.append({"id": st, "name": NAMES_RU.get(st, st.upper() if len(st) == 1 else st), "group": gid, "groupName": gname,
                         "x": x, "y": 1024 - y - 32, "oriented": gid == "oriented"})
        n += 1
os.makedirs(os.path.join(RES, "FX"), exist_ok=True)
sheet.save(os.path.join(RES, "FX", "graffiti.png"))
with open(os.path.join(RES, "Data", "graffiti.json"), "w", encoding="utf-8") as f:
    json.dump({"stencils": stencils}, f, ensure_ascii=False, indent=0)
print("stencils:", len(stencils))

# the cans: capped icon with the colour band (spraycan_cap + spraycan_cap_colors)
ci, cw, chh, cst = dmi_reader.read_meta(os.path.join(ROOT, "icons/obj/crayons.dmi"))
ci = ci.convert("RGBA")
cby = {s["name"]: s for s in cst}


def can(color):
    base = dmi_reader.frame(ci, cw, chh, cby["spraycan_cap"]["index"]).convert("RGBA")
    band = dmi_reader.frame(ci, cw, chh, cby["spraycan_cap_colors"]["index"]).convert("RGBA")
    px = band.load()
    for yy in range(band.height):
        for xx in range(band.width):
            r, g, b, a = px[xx, yy]
            if a:
                px[xx, yy] = (r * color[0] // 255, g * color[1] // 255, b * color[2] // 255, a)
    base.alpha_composite(band)
    return base


items_path = os.path.join(RES, "Data", "items.json")
data = json.load(open(items_path, encoding="utf-8"))
items, sprites = data["items"], data["sprites"]
atlas_path = os.path.join(RES, "Items", "atlas_1.png")
atlas = Image.open(atlas_path).convert("RGBA")
# a free row below everything packed so far
used_bottom = max(2048 - s["y"] for s in sprites if s["sheet"] == 1)
row_y = used_bottom + 4
TEMPLATE = dict(items[0])
CANS = [("/obj/item/toy/crayon/spraycan", "баллончик с краской", "Металлический баллон с краской. Колпачок снимается в меню баллончика (в руке: Z).", (230, 60, 60)),
        ("/obj/item/toy/crayon/spraycan/bluespace", "блюспейс-баллончик",
         "Баллончик с блюспейс-технологией: кроме обычной краски умеет менять цвет света ламп и приборов.", (80, 160, 255))]
items[:] = [i for i in items if not i["type"].startswith("/obj/item/toy/crayon/spraycan")]
for k, (t, name, desc, col) in enumerate(CANS):
    x = 4 + k * 36
    atlas.paste(can(col), (x, row_y))
    sprites.append({"sheet": 1, "x": x, "y": 2048 - row_y - 32, "w": 32, "h": 32})
    d = {key: (list(v) if isinstance(v, list) else v) for key, v in TEMPLATE.items()}
    for key, v in d.items():
        if isinstance(v, list):
            d[key] = [0, 0, 0] if key == "armor" else []
        elif isinstance(v, bool):
            d[key] = False
        elif isinstance(v, (int, float)):
            d[key] = type(v)(0)
        elif isinstance(v, str):
            d[key] = ""
    d.update({"type": t, "name": name, "desc": desc, "s": len(sprites) - 1, "kind": "spraycan", "tool": "none", "wclass": 2, "force": 0,
              "throwforce": 2, "verb": "колотит"})
    items.append(d)
atlas.save(atlas_path)
with open(items_path, "w", encoding="utf-8") as f:
    json.dump(data, f, ensure_ascii=False, separators=(",", ":"))
print("cans added at row", row_y)
