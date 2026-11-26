"""WhiteMoon (Skyrat/Bubber) clothing into STARFORGE: item icon + worn strip + ported_items.json entry.

Usage: python -E Tools/import_wm_clothing.py <WhiteMoon root> [limit]

Scans modular_skyrat and modular_zubbers .dm files for /obj/item/clothing types, resolves icon / worn_icon /
icon_state / worn_icon_state / name / desc through the type tree, and keeps the ones whose worn state has the four
directions. Lewd, ERP and restraint-fetish modules are skipped. Writes:
  Resources/Sprites/wmc_<n>.png      the item icon (32x32, south)
  Resources/Characters/wmc_<n>.png   the worn strip (128x32: south, north, east, west)
  Data/sprites.json                   the icon entries
  Data/ported_items.json              kind clothing, the slot from the type path, worn = the strip
"""
import json, os, re, sys, uuid
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import dmi  # noqa: E402

WM = sys.argv[1]
LIMIT = int(sys.argv[2]) if len(sys.argv) > 2 else 400
RES = os.path.join(os.path.dirname(HERE), "Assets", "STARFORGE", "Resources")
SKIP = re.compile(r"lewd|erp|kink|bdsm|bondage|sex|genital|lust|fetish|latex|shibari|rope|harness|collar|leash|ballgag|gag|vibrat|chastity|maid_corset|armbinder|straitjacket", re.I)
SLOTS = [("/under/", "uniform"), ("/suit/", "suit"), ("/head/", "head"), ("/glasses/", "eyes"), ("/mask/", "mask"),
         ("/shoes/", "feet"), ("/gloves/", "gloves"), ("/neck/", "neck"), ("/ears/", "ears")]

defs = {}
for base in ("modular_skyrat", "modular_zubbers"):
    for root, _, files in os.walk(os.path.join(WM, base)):
        if SKIP.search(root):
            continue
        for f in files:
            if not f.endswith(".dm"):
                continue
            try:
                text = open(os.path.join(root, f), encoding="utf-8", errors="replace").read()
            except OSError:
                continue
            cur = None
            for line in text.splitlines():
                m = re.match(r"^(/obj/item/clothing/[\w/]+)\s*$", line)
                if m:
                    cur = defs.setdefault(m.group(1), {})
                    continue
                if cur is None:
                    continue
                if line and not line[0].isspace():
                    cur = None
                    continue
                m = re.match(r"^\t(name|desc|icon|worn_icon|icon_state|worn_icon_state|greyscale_config)\s*=\s*(.+?)\s*$", line)
                if m:
                    cur.setdefault(m.group(1), m.group(2))


def var(path, k):
    p = path
    while p.startswith("/obj/item/clothing"):
        v = defs.get(p, {}).get(k)
        if v is not None:
            return v
        p = p.rsplit("/", 1)[0]
    return None


def unq(v):
    if v is None:
        return None
    v = v.strip()
    if v.startswith(("'", '"')) and v.endswith(("'", '"')) and len(v) >= 2:
        return v[1:-1]
    return None


sprites_path = os.path.join(RES, "Data", "sprites.json")
items_path = os.path.join(RES, "Data", "ported_items.json")
sprites = json.load(open(sprites_path, encoding="utf-8"))
items = json.load(open(items_path, encoding="utf-8"))
have_items = {i["type"] for i in items["items"]}
have_sprites = {s["name"] for s in sprites["sprites"]}
meta_tpl = open(os.path.join(RES, "Sprites", "monkey.png.meta"), encoding="utf-8").read()
cache = {}


def load(icon):
    if icon not in cache:
        p = os.path.join(WM, icon)
        try:
            cache[icon] = dmi.read_meta(p) if os.path.exists(p) else None
        except Exception:
            cache[icon] = None
    return cache[icon]


def write_png(img, path):
    img.save(path)
    if not os.path.exists(path + ".meta"):
        open(path + ".meta", "w", encoding="utf-8", newline="").write(re.sub(r"guid: [0-9a-f]+", "guid: " + uuid.uuid4().hex, meta_tpl))


n = 0
added = 0
for path in sorted(defs):
    if added >= LIMIT or path in have_items or SKIP.search(path):
        continue
    slot = next((s for k, s in SLOTS if k in path + "/"), None)
    if slot is None or var(path, "greyscale_config"):
        continue
    icon, worn_icon = unq(var(path, "icon")), unq(var(path, "worn_icon"))
    state = unq(var(path, "icon_state"))
    worn_state = unq(var(path, "worn_icon_state")) or state
    name = unq(var(path, "name"))
    if not (icon and worn_icon and state and name) or not icon.endswith(".dmi") or not worn_icon.endswith(".dmi"):
        continue
    oi, wi = load(icon), load(worn_icon)
    if oi is None or wi is None:
        continue
    try:
        os_, ws_ = dmi.find_state(oi[3], state), dmi.find_state(wi[3], worn_state)
    except KeyError:
        continue
    if ws_["dirs"] < 4 or wi[1] != 32 or wi[2] != 32 or oi[1] != 32 or oi[2] != 32:
        continue
    key = "wmc_%d" % n
    n += 1
    obj = dmi.frame(oi[0], 32, 32, os_["index"])
    strip = Image.new("RGBA", (128, 32))
    for d in range(4):
        strip.paste(dmi.frame(wi[0], 32, 32, ws_["index"] + d), (d * 32, 0))
    if strip.getbbox() is None or obj.getbbox() is None:
        continue
    write_png(obj, os.path.join(RES, "Sprites", key + ".png"))
    write_png(strip, os.path.join(RES, "Characters", key + ".png"))
    if key not in have_sprites:
        sprites["sprites"].append({"name": key, "frameWidth": 32, "frameHeight": 32, "frames": 1, "fps": 0, "source": "whitemoon"})
    desc = unq(var(path, "desc")) or ""
    items["items"].append({"type": path, "name": name, "desc": desc + " (WhiteMoon)", "icon": key, "kind": "clothing", "slot": slot,
                           "worn": key, "tool": "none", "wclass": 3, "stack": 1, "armor": [0, 0, 0], "force": 0})
    added += 1

json.dump(sprites, open(sprites_path, "w", encoding="utf-8"), ensure_ascii=False, indent=1)
json.dump(items, open(items_path, "w", encoding="utf-8"), ensure_ascii=False, indent=1)
print("types", len(defs), "added", added)
