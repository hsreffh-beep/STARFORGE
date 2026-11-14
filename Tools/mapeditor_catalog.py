"""Builds the object catalog of the STARFORGE map editor from the user's BlueMoon checkout.

Usage:
  python -E Tools/mapeditor_catalog.py <BlueMoon root> <out dir> [map.sfmap ...]

Every /obj, /turf, /mob and /area type of BM goes in, with its name, layer, density, default pixel offsets and
its sprite in every direction its icon state has; walls and other corner-smoothed icons get their 20 corner pieces
so the editor joins them like the game does. The maps given get their own variants rendered too (an icon_state,
dir, icon or color set on the instance), so a map opens looking as it does in BM.
Out: catalog.js (window.SF_CATALOG) and catalog_N.png sheets. Generated from the user's own checkout: code
AGPL v3, art CC BY-SA 3.0; never committed.
"""
import hashlib, json, os, re, sys
from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from dm_types import DMTypes
import dmi as dmi_reader

ADULT = re.compile(r"(lewd|arous|aphro|crocin|succubus|incubus|lust|dildo|buttplug|bdsm|vore|/obj/belly|horny|genital|breast|penis|"
                   r"vibrator|fleshlight|chastity|condom|kink|bondage|fetish|nsfw|semen|\bcum\b)", re.I)
DIR_ORDER = [2, 1, 4, 8, 6, 10, 5, 9]          # DMI direction order: S N E W SE SW NE NW
DIR_INDEX = {d: i for i, d in enumerate(DIR_ORDER)}
DIR_NAMES = {"NORTH": 1, "SOUTH": 2, "EAST": 4, "WEST": 8, "NORTHEAST": 5, "NORTHWEST": 9, "SOUTHEAST": 6, "SOUTHWEST": 10}
LINK_DEFAULTS = ("id", "id_tag", "network", "shuttle_id", "electrochromatic_id", "exterior_door_tag", "interior_door_tag",
                 "airpump_tag", "sensor_tag", "master_tag")
CORNERS = (("1", "n", "w", "nw"), ("2", "n", "e", "ne"), ("3", "s", "w", "sw"), ("4", "s", "e", "se"))


class Sheets:
    SIZE = 2048

    def __init__(self):
        self.sheets, self.sprites, self.hashes = [], [], {}
        self.cur = None

    def add(self, img):
        if img is None or img.getbbox() is None:
            return -1
        h = hashlib.md5(img.tobytes() + bytes(str(img.size), "ascii")).hexdigest()
        if h in self.hashes:
            return self.hashes[h]
        w, hh = img.size
        if not self.sheets:
            self._new()
        x, y, shelf = self.cur
        if x + w > self.SIZE:
            x, y, shelf = 0, y + shelf, 0
        if y + hh > self.SIZE:
            self._new()
            x, y, shelf = 0, 0, 0
        self.sheets[-1].paste(img, (x, y))
        sid = len(self.sprites)
        self.sprites.append([len(self.sheets) - 1, x, y, w, hh])
        self.cur = [x + w, y, max(shelf, hh)]
        self.hashes[h] = sid
        return sid

    def _new(self):
        self.sheets.append(Image.new("RGBA", (self.SIZE, self.SIZE)))
        self.cur = [0, 0, 0]


class Icons:
    """DMI files, a few kept open at a time."""

    def __init__(self, root):
        self.root, self.cache, self.order = root, {}, []

    def get(self, icon):
        if icon in self.cache:
            return self.cache[icon]
        res = None
        path = os.path.join(self.root, icon)
        if icon and os.path.isfile(path):
            try:
                im, w, h, states = dmi_reader.read_meta(path)
                res = (im.convert("RGBA"), w, h, {s["name"]: s for s in states})
            except Exception:
                res = None
        self.cache[icon] = res
        self.order.append(icon)
        if len(self.order) > 48:
            self.cache.pop(self.order.pop(0), None)
        return res

    def state(self, icon, state):
        d = self.get(icon)
        return None if d is None else d[3].get(state)

    def frame(self, icon, state, direction):
        d = self.get(icon)
        if d is None:
            return None
        im, w, h, states = d
        s = states.get(state)
        if s is None:
            return None
        di = DIR_INDEX.get(direction, 0)
        if di >= s["dirs"]:
            di = 0
        return dmi_reader.frame(im, w, h, s["index"] + di)


def tint(img, color, alpha):
    r = g = b = 255
    if color and re.match(r'^#[0-9a-fA-F]{6}', color):
        r, g, b = int(color[1:3], 16), int(color[3:5], 16), int(color[5:7], 16)
    out = img.copy()
    px = out.load()
    for yy in range(out.height):
        for xx in range(out.width):
            pr, pg, pb, pa = px[xx, yy]
            if pa:
                px[xx, yy] = (pr * r // 255, pg * g // 255, pb * b // 255, int(pa * alpha / 255))
    return out


PIPE_BASES = (("/obj/machinery/atmospherics/pipe/simple", "pipe11"), ("/obj/machinery/atmospherics/pipe/manifold", "manifold"),
              ("/obj/machinery/atmospherics/pipe/manifold4w", "manifold4w"), ("/obj/machinery/atmospherics/components/binary/pump/off", "pump_map"),
              ("/obj/machinery/atmospherics/components/binary/pump/on", "pump_on_map"), ("/obj/machinery/atmospherics/pipe/simple/multiz", "adapter"))


def pipe_helpers(db, root):
    """The coloured pipes BM makes with the HELPER macros of pipes/mapping.dm (/pipe/simple/supply/hidden/layer1...)."""
    path = os.path.join(root, "code", "modules", "atmospherics", "machinery", "pipes", "mapping.dm")
    if not os.path.isfile(path):
        return
    n = 0
    for m in re.finditer(r'^HELPER(?:_NAMED)?\((\w+),\s*(?:"([^"]*)",\s*)?(null|rgb\((\d+),\s*(\d+),\s*(\d+)\))\)', open(path, encoding="utf-8", errors="replace").read(), re.M):
        kind, name = m.group(1), m.group(2)
        color = "#%02x%02x%02x" % tuple(int(m.group(i)) for i in (4, 5, 6)) if m.group(4) else None
        for base, iconbase in PIPE_BASES:
            full = base + "/" + kind
            top = db.types.setdefault(full, {})
            if color:
                top.setdefault("color", '"%s"' % color)
                top.setdefault("pipe_color", '"%s"' % color)
            if name:
                top.setdefault("name", '"%s"' % name)
            db.types.setdefault(full + "/visible", {}).setdefault("layer", "GAS_PIPE_VISIBLE_LAYER")
            db.types.setdefault(full + "/hidden", {})
            for vis in ("visible", "hidden"):
                for layer in ("1", "3"):
                    db.types.setdefault("%s/%s/layer%s" % (full, vis, layer), {}).setdefault("icon_state", '"%s-%s"' % (iconbase, layer))
            n += 1
    print("pipe helper types:", n)


def main():
    root, out = sys.argv[1], sys.argv[2]
    maps = sys.argv[3:]
    os.makedirs(out, exist_ok=True)
    db = DMTypes.load(root)
    print("types:", len(db.types))
    pipe_helpers(db, root)
    icons, sheets = Icons(root), Sheets()

    def s_(raw):
        return db.string(raw) if raw is not None else None

    def var(t, name, ov=None):
        if ov and name in ov:
            return ov[name]
        return db.var(t, name)

    def num(t, name, ov=None, default=0.0):
        v = db.number(var(t, name, ov), default)
        return default if v is None else v

    def dm_dir(raw):
        raw = (raw or "2").strip()
        return int(raw) if raw.isdigit() else DIR_NAMES.get(raw, 2)

    def render(t, ov, direction):
        icon = s_(var(t, "icon", ov))
        st = var(t, "icon_state", ov)
        state = s_(st) if st is not None else ""
        if not icon:
            return -1
        img = icons.frame(icon, state, direction)
        if img is None and state:
            img = icons.frame(icon, "", direction)
        if img is None:
            return -1
        color = s_(var(t, "color", ov))
        alpha = num(t, "alpha", ov, 255)
        if (color and re.match(r'^#[0-9a-fA-F]{6}', color)) or alpha < 255:
            img = tint(img, color, alpha)
        if t.startswith("/obj/machinery/computer"):
            for v in ("icon_keyboard", "icon_screen"):
                o_state = s_(var(t, v, ov))
                if o_state:
                    o = icons.frame(icon, o_state, direction)
                    if o is not None and o.size == img.size:
                        img = Image.alpha_composite(img.copy(), o)
        return sheets.add(img)

    def smooth_pieces(icon):
        if icons.state(icon, "1-i") is None or icons.state(icon, "4-f") is None:
            return None
        ids = []
        for c, v, h, d in CORNERS:
            for suf in ("i", v, h, d, "f"):
                ids.append(sheets.add(icons.frame(icon, c + "-" + suf, 2)))
        return ids

    # ---- the types, grouped by icon so each DMI is read once
    roots = ("/obj", "/turf", "/mob", "/area")
    paths = sorted(t for t in db.types if t.startswith(roots) and t.split("/")[1] in ("obj", "turf", "mob", "area") and not ADULT.search(t))
    # types a map uses that BM defines only through procs (/turf/open/space/basic/New()) or macros (pipe colours):
    # they take everything from their nearest defined parent, as in DM
    known = set(paths)
    for mp in maps:
        for p in json.load(open(mp, encoding="utf-8-sig"))["prefabs"]:
            if p["type"] not in known and p["type"].startswith(roots) and not ADULT.search(p["type"]):
                known.add(p["type"])
                paths.append(p["type"])
    paths.sort(key=lambda t: (s_(db.var(t, "icon")) or "", t))
    types, smooth, smooth_ids = {}, {}, {}
    areas = {}
    for n, t in enumerate(paths):
        if n % 5000 == 0:
            print(" ", n, "/", len(paths), "sprites", len(sheets.sprites))
        name = s_(db.var(t, "name")) or t.rsplit("/", 1)[-1].replace("_", " ")
        if t.startswith("/area"):
            areas[t] = {"n": name}
            continue
        e = {"n": name, "l": round(num(t, "layer", None, 3.0), 3)}
        if t.startswith("/turf"):
            e["k"] = "wall" if t.startswith("/turf/closed") else "space" if t.startswith("/turf/open/space") else "floor"
        if (db.var(t, "density") or "").strip() in ("1", "TRUE"):
            e["d"] = 1
        px, py = int(num(t, "pixel_x", None, 0)), int(num(t, "pixel_y", None, 0))
        if px or py:
            e["o"] = [px, py]
        icon = s_(db.var(t, "icon"))
        st = db.var(t, "icon_state")
        state = s_(st) if st is not None else ""
        info = icons.state(icon, state) if icon else None
        ndir = 1 if info is None else (8 if info["dirs"] >= 8 else 4 if info["dirs"] >= 4 else 1)
        spr = [render(t, None, DIR_ORDER[i]) for i in range(ndir)]
        e["s"] = spr if ndir > 1 else spr[0]
        if icon and (t.startswith("/turf/closed/wall") or t.startswith("/obj/structure/falsewall") or
                     t.startswith("/obj/structure/window") or t.startswith("/turf") or t.startswith("/obj/structure/table") or
                     t.startswith("/obj/structure/lattice") or t.startswith("/obj/structure/grille") or "carpet" in t):
            if icon not in smooth:
                pcs = smooth_pieces(icon)
                smooth[icon] = None
                if pcs:
                    smooth_ids[icon] = len(smooth_ids)
                    smooth[icon] = pcs
            if smooth.get(icon):
                e["sm"] = smooth_ids[icon]
                e["g"] = "wall" if (t.startswith("/turf/closed/wall") or t.startswith("/obj/structure/falsewall")) else \
                    "window" if (t.startswith("/obj/structure/window") and "fulltile" in t) else icon
        lv = {k: db.var(t, k) for k in LINK_DEFAULTS}
        lv = {k: v for k, v in lv.items() if v is not None and v.strip() not in ("null", '""', "0", "")}
        if lv:
            e["lv"] = lv
        types[t] = e

    # ---- every instance variant the given maps use
    variants = {}
    VKEYS = ("icon", "icon_state", "dir", "color", "alpha")
    for mp in maps:
        m = json.load(open(mp, encoding="utf-8-sig"))
        for p in m["prefabs"]:
            t, ov = p["type"], p.get("vars") or {}
            if t not in types or not any(k in ov for k in VKEYS):
                continue
            key = "|".join([t] + [ov.get(k, "") for k in VKEYS])
            if key not in variants:
                variants[key] = render(t, ov, dm_dir(ov.get("dir")))
        print("variants after", os.path.basename(mp), len(variants))

    # area colours: a hue per department-ish prefix, lightness from the rest of the path
    for t, a in areas.items():
        parts = t.split("/")
        h1 = int(hashlib.md5("/".join(parts[:3]).encode()).hexdigest()[:4], 16) % 360
        h2 = int(hashlib.md5(t.encode()).hexdigest()[:4], 16)
        a["c"] = "hsl(%d,%d%%,%d%%)" % ((h1 + (h2 % 40) - 20) % 360, 55 + h2 % 30, 45 + (h2 >> 5) % 20)

    for i, im in enumerate(sheets.sheets):
        im.save(os.path.join(out, "catalog_%d.png" % i), optimize=True)
    data = {"sheets": ["catalog_%d.png" % i for i in range(len(sheets.sheets))], "sprites": sheets.sprites,
            "types": types, "areas": areas, "smooth": [smooth[k] for k in sorted(smooth_ids, key=smooth_ids.get)],
            "variants": variants, "dirOrder": DIR_ORDER}
    with open(os.path.join(out, "catalog.js"), "w", encoding="utf-8") as f:
        f.write("window.SF_CATALOG = ")
        json.dump(data, f, ensure_ascii=False, separators=(",", ":"))
        f.write(";\n")
    print("catalog: %d types, %d areas, %d sprites on %d sheets, %d smoothing sets, %d variants" % (
        len(types), len(areas), len(sheets.sprites), len(sheets.sheets), len(smooth_ids), len(variants)))


main()
