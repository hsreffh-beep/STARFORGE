"""Xenoarchaeology from BlueMoon's Splurt module (modular_splurt/code/modules/research/xenoarch) for STARFORGE.

Usage: python -E Tools/import_xenoarch.py <BlueMoon root> <Unity Resources dir>     (after import_content.py)

Adds to Resources/Data/items.json the strange rock, the mining hammers cm1..cm15 and the advanced one, the brushes,
the scanners, the measuring tape, the belt and the rock bag, and the nonfunctional artifact (their icons go into a free row
of Resources/Items/atlas_1.png). Writes Resources/Data/xenoarch.json: each tool's dig depth and speed (cleandepth,
cleanspeed, brushspeed, deciseconds) and the three artifact tables (GLOB.bas/adv/ult_artifact with their weights), of
which only items STARFORGE knows are kept.
"""
import json, os, re, sys
from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from dm_types import DMTypes
import dmi as dmi_reader

ROOT, RES = sys.argv[1], sys.argv[2]
db = DMTypes.load(ROOT)
XD = os.path.join(ROOT, "modular_splurt", "code", "modules", "research", "xenoarch")


def num(t, name, default=0.0):
    return db.number(db.var(t, name), default)


def sprite(icon, state):
    path = os.path.join(ROOT, icon)
    img, w, h, states = dmi_reader.read_meta(path)
    img = img.convert("RGBA")
    by = {s["name"]: s for s in states}
    if state not in by:
        state = states[0]["name"]
    return dmi_reader.frame(img, w, h, by[state]["index"]).convert("RGBA")


TOOLS = "modular_splurt/code/modules/research/xenoarch/tools.dmi"
FOSSIL = "modular_splurt/code/modules/research/xenoarch/fossil_and_artifact.dmi"
ITEMS = [
    # type, name (RU), desc (RU), icon, state, kind, slot, storage
    ("/obj/item/strangerock", "странный камень", "Камень с чем-то внутри. Кирка снимает сантиметры, кисть — по одному; перекопаете — раскрошится.", FOSSIL, "strange", "xenoarch", "", 0),
    ("/obj/item/xenoarch/clean/hammer/cm1", "кирка 1 см", "Снимает 1 см породы.", TOOLS, "pick1", "xenoarch", "belt", 0),
    ("/obj/item/xenoarch/clean/hammer/cm2", "кирка 2 см", "Снимает 2 см породы.", TOOLS, "pick2", "xenoarch", "belt", 0),
    ("/obj/item/xenoarch/clean/hammer/cm3", "кирка 3 см", "Снимает 3 см породы.", TOOLS, "pick3", "xenoarch", "belt", 0),
    ("/obj/item/xenoarch/clean/hammer/cm4", "кирка 4 см", "Снимает 4 см породы.", TOOLS, "pick4", "xenoarch", "belt", 0),
    ("/obj/item/xenoarch/clean/hammer/cm5", "кирка 5 см", "Снимает 5 см породы.", TOOLS, "pick5", "xenoarch", "belt", 0),
    ("/obj/item/xenoarch/clean/hammer/cm6", "кирка 6 см", "Снимает 6 см породы.", TOOLS, "pick6", "xenoarch", "belt", 0),
    ("/obj/item/xenoarch/clean/hammer/cm15", "кирка 15 см", "Тяжёлая кирка: снимает сразу 15 см.", TOOLS, "pick_hand", "xenoarch", "belt", 0),
    ("/obj/item/xenoarch/clean/hammer/advanced", "продвинутая кирка", "Снимает 30 см породы за раз.", TOOLS, "advpick", "xenoarch", "belt", 0),
    ("/obj/item/xenoarch/clean/brush", "кисть", "Смахивает по 1 см пыли. Когда дошли до находки — открывает её.", TOOLS, "pick_brush", "xenoarch", "belt", 0),
    ("/obj/item/xenoarch/clean/brush/basic", "кисть", "Смахивает по 1 см пыли. Когда дошли до находки — открывает её.", TOOLS, "pick_brush", "xenoarch", "belt", 0),
    ("/obj/item/xenoarch/clean/brush/adv", "продвинутая кисть", "Быстрая кисть: по 1 см за секунду.", TOOLS, "advbrush", "xenoarch", "belt", 0),
    ("/obj/item/xenoarch/help/scanner", "сканер породы", "Показывает базовую и безопасную глубину находки в странном камне.", TOOLS, "scanner", "xenoarch", "belt", 0),
    ("/obj/item/xenoarch/help/scanneradv", "продвинутый сканер породы", "Показывает и точную глубину находки.", TOOLS, "adv_scanner", "xenoarch", "belt", 0),
    ("/obj/item/xenoarch/help/measuring", "рулетка", "Сколько уже прокопано в камне.", TOOLS, "measuring", "xenoarch", "belt", 0),
    ("/obj/item/storage/belt/xenoarch", "пояс ксеноархеолога", "Пояс для кирок, кистей и сканеров.", TOOLS, "xenobelt", "item", "belt", 7),
    ("/obj/item/storage/bag/strangerock", "сумка для камней", "Носит странные камни.", TOOLS, "rockbag", "item", "belt", 20),
    ("/obj/item/ancientartifact/useless", "нерабочий артефакт", "Древний артефакт: не работает, но его можно изучить или продать.", FOSSIL, "urn", "xenoarch", "", 0),
]

items_path = os.path.join(RES, "Data", "items.json")
data = json.load(open(items_path, encoding="utf-8"))
items, sprites = data["items"], data["sprites"]
known = {i["type"] for i in items}
atlas_path = os.path.join(RES, "Items", "atlas_1.png")
atlas = Image.open(atlas_path).convert("RGBA")
TEMPLATE = dict(items[0])
types = {t[0] for t in ITEMS}
items[:] = [i for i in items if i["type"] not in types]
used_bottom = max(2048 - s["y"] for s in sprites if s["sheet"] == 1)
row_y = used_bottom + 4
x = 4
for t, name, desc, icon, state, kind, slot, storage in ITEMS:
    img = sprite(icon, state)
    if x + img.width > 2044:
        x, row_y = 4, row_y + 36
    atlas.paste(img, (x, row_y))
    sprites.append({"sheet": 1, "x": x, "y": 2048 - row_y - img.height, "w": img.width, "h": img.height})
    x += img.width + 4
    d = {}
    for key, v in TEMPLATE.items():
        if isinstance(v, list):
            d[key] = [0, 0, 0] if key == "armor" else []
        elif isinstance(v, bool):
            d[key] = False
        elif isinstance(v, (int, float)):
            d[key] = type(v)(0)
        else:
            d[key] = ""
    d.update({"type": t, "name": name, "desc": desc, "s": len(sprites) - 1, "kind": kind, "tool": "none", "wclass": 2,
              "force": 3 if "hammer" in t else 0, "throwforce": 3, "verb": "стукает", "slot": slot, "storage": storage,
              "storageClass": 2 if storage else 0})
    items.append(d)
    known.add(t)
assert row_y < 2048 - 40, "items atlas_1 is full"
atlas.save(atlas_path)
with open(items_path, "w", encoding="utf-8") as f:
    json.dump(data, f, ensure_ascii=False, separators=(",", ":"))

# tool numbers (BM deciseconds) and the artifact tables
hammers = [{"type": t, "depth": int(num(t, "cleandepth", 15)), "speed": num(t, "cleanspeed", 15)}
           for t in sorted(db.types) if t.startswith("/obj/item/xenoarch/clean/hammer/")]
brushes = [{"type": t, "speed": num(t, "brushspeed", 100)} for t in sorted(db.types) if t.startswith("/obj/item/xenoarch/clean/brush")]
src = open(os.path.join(XD, "artifact_list.dm"), encoding="utf-8", errors="replace").read()
tables = {}
for name in ("bas_artifact", "adv_artifact", "ult_artifact"):
    m = re.search(r"GLOBAL_LIST_INIT\(" + name + r",\s*list\((.*?)\)\)", src, re.S)
    rows = []
    for t, w in re.findall(r"(/obj/[\w/]+)\s*=\s*(\d+)", m.group(1) if m else ""):
        if t in known:
            rows.append({"type": t, "weight": int(w)})
    if not any(r["type"] == "/obj/item/ancientartifact/useless" for r in rows):
        rows.append({"type": "/obj/item/ancientartifact/useless", "weight": 2})
    tables[name] = rows
out = {"hammers": hammers, "brushes": brushes, "scanner": "/obj/item/xenoarch/help/scanner", "scannerAdv": "/obj/item/xenoarch/help/scanneradv",
       "tape": "/obj/item/xenoarch/help/measuring", "rock": "/obj/item/strangerock",
       "basic": tables["bas_artifact"], "advanced": tables["adv_artifact"], "ultimate": tables["ult_artifact"]}
with open(os.path.join(RES, "Data", "xenoarch.json"), "w", encoding="utf-8") as f:
    json.dump(out, f, ensure_ascii=False, indent=1)
print("xenoarch items", len(ITEMS), "hammers", len(hammers), "brushes", len(brushes),
      "artifacts", {k: len(v) for k, v in tables.items()})
