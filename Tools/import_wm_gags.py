"""WhiteMoon GAGS clothing (greyscale_config + greyscale_colors) into STARFORGE: each item drawn from its greyscale
config's layers (icon states coloured with the item's default colours), icon and worn strip, then a ported_items entry.

Usage: python -E Tools/import_wm_gags.py <WhiteMoon root> [limit]
Runs after Tools/import_wm_clothing.py (shares its skip list and its wmc_ numbering continues as wmg_).
"""
import json, os, re, sys, uuid
from PIL import Image, ImageChops

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import dmi  # noqa: E402

# English GAGS name -> Russian display name (Tools/wm_gags_names_ru.json). Kept beside the importer so a
# re-import does not lose the translation.
RU_NAMES = {}
_ru_path = os.path.join(HERE, "wm_gags_names_ru.json")
if os.path.exists(_ru_path):
    RU_NAMES = json.load(open(_ru_path, encoding="utf-8"))

WM = sys.argv[1]
LIMIT = int(sys.argv[2]) if len(sys.argv) > 2 else 300
RES = os.path.join(os.path.dirname(HERE), "Assets", "STARFORGE", "Resources")
SKIP = re.compile(r"lewd|erp|kink|bdsm|bondage|sex|genital|lust|fetish|latex|shibari|rope|harness|collar|leash|ballgag|gag|vibrat|chastity|corset|armbinder|straitjacket|thong|lingerie|bikini|panties|bra\b|stripper|bunny", re.I)
SLOTS = [("/under/", "uniform"), ("/suit/", "suit"), ("/head/", "head"), ("/glasses/", "eyes"), ("/mask/", "mask"),
         ("/shoes/", "feet"), ("/gloves/", "gloves"), ("/neck/", "neck"), ("/ears/", "ears")]


def scan(dirs, pattern):
    out = {}
    for base in dirs:
        for root, _, files in os.walk(os.path.join(WM, base)):
            if SKIP.search(root):
                continue
            for f in files:
                if not f.endswith(".dm"):
                    continue
                cur = None
                for line in open(os.path.join(root, f), encoding="utf-8", errors="replace").read().splitlines():
                    m = re.match(pattern, line)
                    if m:
                        cur = out.setdefault(m.group(1), {})
                        continue
                    if cur is None:
                        continue
                    if line and not line[0].isspace():
                        cur = None
                        continue
                    m = re.match(r"^\t(\w+)\s*=\s*(.+?)\s*$", re.sub(r"\s+//.*$", "", line))
                    if m:
                        cur.setdefault(m.group(1), m.group(2))
    return out


items = scan(("code", "modular_skyrat", "modular_zubbers"), r"^(/obj/item/clothing/[\w/]+)\s*$")
configs = scan(("code", "modular_skyrat", "modular_zubbers"), r"^(/datum/greyscale_config/[\w/]+)\s*$")


def var(defs, path, k, root):
    p = path
    while p.startswith(root):
        v = defs.get(p, {}).get(k)
        if v is not None:
            return v
        p = p.rsplit("/", 1)[0]
    return None


def unq(v):
    if v is None:
        return None
    v = v.strip()
    return v[1:-1] if len(v) >= 2 and v[0] in "'\"" and v[-1] in "'\"" else None


dmi_cache = {}


def dmi_of(path):
    if path not in dmi_cache:
        p = os.path.join(WM, path)
        try:
            dmi_cache[path] = dmi.read_meta(p) if os.path.exists(p) else None
        except Exception:
            dmi_cache[path] = None
    return dmi_cache[path]


def tint(img, hexcol):
    r, g, b = int(hexcol[1:3], 16), int(hexcol[3:5], 16), int(hexcol[5:7], 16)
    col = Image.new("RGBA", img.size, (r, g, b, 255))
    out = ImageChops.multiply(img, col)
    out.putalpha(img.split()[3])
    return out


def render(config_path, state_name, colors, dirs):
    """The config's layers for one state: a list of 4 (or 1) images, or None."""
    icon, jpath = unq(var(configs, config_path, "icon_file", "/datum/greyscale_config")), unq(var(configs, config_path, "json_config", "/datum/greyscale_config"))
    if not icon or not jpath or not os.path.exists(os.path.join(WM, jpath)):
        return None
    meta = dmi_of(icon)
    if meta is None:
        return None
    try:
        layers = json.load(open(os.path.join(WM, jpath), encoding="utf-8")).get(state_name)
    except Exception:
        return None
    if not layers:
        return None
    frames = [Image.new("RGBA", (32, 32)) for _ in range(dirs)]
    for layer in layers:
        if not isinstance(layer, dict) or layer.get("type") != "icon_state":
            continue
        try:
            st = dmi.find_state(meta[3], layer["icon_state"])
        except KeyError:
            continue
        for d in range(dirs):
            fr = dmi.frame(meta[0], 32, 32, st["index"] + (d if st["dirs"] >= dirs else 0))
            ids = layer.get("color_ids") or []
            if ids and ids[0] - 1 < len(colors):
                fr = tint(fr, colors[ids[0] - 1])
            frames[d].alpha_composite(fr)
    return frames


sprites_path = os.path.join(RES, "Data", "sprites.json")
items_path = os.path.join(RES, "Data", "ported_items.json")
sprites = json.load(open(sprites_path, encoding="utf-8"))
ported = json.load(open(items_path, encoding="utf-8"))
have = {i["type"] for i in ported["items"]}
meta_tpl = open(os.path.join(RES, "Sprites", "monkey.png.meta"), encoding="utf-8").read()


def write_png(img, path):
    img.save(path)
    if not os.path.exists(path + ".meta"):
        open(path + ".meta", "w", encoding="utf-8", newline="").write(re.sub(r"guid: [0-9a-f]+", "guid: " + uuid.uuid4().hex, meta_tpl))


n = added = 0
for path in sorted(items):
    if added >= LIMIT or path in have or SKIP.search(path):
        continue
    slot = next((s for k, s in SLOTS if k in path + "/"), None)
    cfg, cfgw = var(items, path, "greyscale_config", "/obj/item/clothing"), var(items, path, "greyscale_config_worn", "/obj/item/clothing")
    cols = unq(var(items, path, "greyscale_colors", "/obj/item/clothing"))
    state = unq(var(items, path, "post_init_icon_state", "/obj/item/clothing")) or unq(var(items, path, "icon_state", "/obj/item/clothing"))   # GAGS: icon_state is a type path placeholder
    name = unq(var(items, path, "name", "/obj/item/clothing"))
    if not (slot and cfg and cfgw and cols and state and name):
        continue
    colors = re.findall(r"#[0-9a-fA-F]{6}", cols)
    worn_state = unq(var(items, path, "worn_icon_state", "/obj/item/clothing")) or state
    obj = render(cfg.strip(), state, colors, 1)
    worn = render(cfgw.strip(), worn_state, colors, 4)
    if not obj or not worn or obj[0].getbbox() is None or worn[0].getbbox() is None:
        continue
    key = "wmg_%d" % n
    n += 1
    strip = Image.new("RGBA", (128, 32))
    for d in range(4):
        strip.paste(worn[d], (d * 32, 0))
    write_png(obj[0], os.path.join(RES, "Sprites", key + ".png"))
    write_png(strip, os.path.join(RES, "Characters", key + ".png"))
    sprites["sprites"].append({"name": key, "frameWidth": 32, "frameHeight": 32, "frames": 1, "fps": 0, "source": "whitemoon"})
    desc = unq(var(items, path, "desc", "/obj/item/clothing")) or ""
    shown = RU_NAMES.get(name, name).replace("\\improper ", "").replace("\\proper ", "")
    ported["items"].append({"type": path, "name": shown, "desc": desc + " (WhiteMoon)", "icon": key,
                            "kind": "clothing", "slot": slot, "worn": key, "tool": "none", "wclass": 3, "stack": 1, "armor": [0, 0, 0], "force": 0})
    added += 1

json.dump(sprites, open(sprites_path, "w", encoding="utf-8"), ensure_ascii=False, indent=1)
json.dump(ported, open(items_path, "w", encoding="utf-8"), ensure_ascii=False, indent=1)
print("items", len(items), "configs", len(configs), "added", added)
