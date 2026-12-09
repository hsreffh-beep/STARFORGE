"""The other facings of furniture (BM simple_rotation: Alt+click turns a chair, a sofa, a bed, a railing).

Usage: python -E Tools/import_rotations.py <BlueMoon root> [station dir]

The station converter only cuts the facings the map uses, so a sofa mapped facing south had no art for east, north or
west. This adds, for every chair, sofa, pew, bench, stool, bed and railing type on the map, the facings its BM icon has
and the map lacks (with the type's colour and alpha, and the armrest overlay drawn over whoever sits in it), packed into
a new atlas sheet (with the light fixture's construction stages and its empty look, and every console's look without power); station.json gets their sprites and a "rotations" table (type, dir, sprite, overlay) that
StationSim.RotateObj reads. Run it again after Tools/import_station.py (which rewrites station.json).
The art is BlueMoon's (CC BY-SA 3.0), converted from the user's own checkout.
"""
import json, os, re, sys
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from dm_types import DMTypes
import dmi as dmi_reader

ROOT = sys.argv[1]
OUT = sys.argv[2] if len(sys.argv) > 2 else os.path.join(os.path.dirname(HERE), "Assets", "STARFORGE", "Resources", "Stations", "BoxStation")
PREFIXES = ("/obj/structure/chair", "/obj/structure/bed", "/obj/structure/railing", "/obj/structure/pew")
DIR_INDEX = {2: 0, 1: 1, 4: 2, 8: 3, 6: 4, 10: 5, 5: 6, 9: 7}
SIZE = 2048

db = DMTypes.load(ROOT)
path = os.path.join(OUT, "station.json")
data = json.load(open(path, encoding="utf-8"))
_dmi = {}


def load_dmi(icon):
    if icon in _dmi:
        return _dmi[icon]
    p = os.path.join(ROOT, icon)
    res = None
    if os.path.isfile(p):
        try:
            im, w, h, states = dmi_reader.read_meta(p)
            res = (im.convert("RGBA"), w, h, {s["name"]: s for s in states})
        except Exception as e:
            print("bad dmi", icon, e)
    _dmi[icon] = res
    return res


def s_(raw):
    return db.string(raw) if raw is not None else None


def tint(img, color, alpha):
    r = g = b = 255
    if color and re.match(r'^#[0-9a-fA-F]{6}', color):
        r, g, b = int(color[1:3], 16), int(color[3:5], 16), int(color[5:7], 16)
    if (r, g, b) == (255, 255, 255) and alpha >= 255:
        return img
    px = img.load()
    out = img.copy()
    po = out.load()
    for y in range(img.size[1]):
        for x in range(img.size[0]):
            pr, pg, pb, pa = px[x, y]
            if pa:
                po[x, y] = (pr * r // 255, pg * g // 255, pb * b // 255, pa * alpha // 255)
    return out


def frame(t, state, d):
    icon = s_(db.var(t, "icon"))
    if not icon:
        return None
    dm = load_dmi(icon)
    if dm is None:
        return None
    im, w, h, states = dm
    st = states.get(state)
    if st is None or st["dirs"] < 4:
        return None
    img = dmi_reader.frame(im, w, h, st["index"] + DIR_INDEX[d])
    color = s_(db.var(t, "color"))
    alpha = db.number(db.var(t, "alpha"), 255)
    return tint(img, color, int(alpha))


def armrest(t, d):
    base = s_(db.var(t, "icon_state")) or ""
    names = []
    behind = s_(db.var(t, "behind"))
    if behind:
        names.append(behind)
    names.append(base + "_armrest")
    if t.startswith("/obj/structure/chair/comfy/plywood"):
        names.append("plywood_chair_armrest")
    elif t.startswith("/obj/structure/chair/comfy/shuttle"):
        names.append("shuttle_chair_armrest")
    elif t.startswith("/obj/structure/chair/comfy"):
        names.append("comfychair_armrest")
    for n in names:
        f = frame(t, n, d)
        if f is not None and f.getbbox() is not None:
            return f
    return None


have = {}
for o in data["objects"]:
    t = o.get("type") or ""
    if t.startswith(PREFIXES) and o.get("s", -1) >= 0:
        have.setdefault(t, set()).add(o.get("dir", 2))

sheet_no = max(s["sheet"] for s in data["sprites"]) + 1
existing = [r for r in data.get("rotations", [])]
if existing:
    # a second run: drop the old sheet's sprites from the table, keep the station's own
    sheet_no = min(s["sheet"] for s in (data["sprites"][r["s"]] for r in existing))
    keep = [i for i, s in enumerate(data["sprites"]) if s["sheet"] < sheet_no]
    data["sprites"] = data["sprites"][:len(keep)]
sheet = Image.new("RGBA", (SIZE, SIZE))
cursor = [0, 0, 0]
rotations = []


def pack(img):
    x, y, shelf = cursor
    w, h = img.size
    if x + w > SIZE:
        x, y, shelf = 0, y + shelf, 0
    if y + h > SIZE:
        raise SystemExit("rotation sheet full")
    sheet.paste(img, (x, y))
    cursor[:] = [x + w, y, max(shelf, h)]
    data["sprites"].append({"sheet": sheet_no, "x": x, "y": SIZE - y - h, "w": w, "h": h})
    return len(data["sprites"]) - 1


for t, dirs in sorted(have.items()):
    state = s_(db.var(t, "icon_state")) or ""
    for d in (1, 2, 4, 8):
        if d in dirs:
            continue
        img = frame(t, state, d)
        if img is None or img.getbbox() is None:
            continue
        s = pack(img)
        ov = armrest(t, d) if t.startswith(("/obj/structure/chair", "/obj/structure/pew")) else None
        o = pack(ov) if ov is not None else -1
        rotations.append({"type": t, "dir": d, "s": s, "over": o})

# light fixtures under construction and without a tube (BM light_construct stage 1 / 2, "tube-empty"): looked up the
# same way under pseudo types (StationSim.LightBuild)
EXTRAS = [("/obj/structure/light_construct|1", "icons/obj/lighting.dmi", "tube-construct-stage1"),
          ("/obj/structure/light_construct|2", "icons/obj/lighting.dmi", "tube-construct-stage2"),
          ("/obj/machinery/light|empty", "icons/obj/lighting.dmi", "tube-empty")]
for pseudo, icon, state in EXTRAS:
    dm = load_dmi(icon)
    if dm is None:
        continue
    im, w, h, states = dm
    st = states.get(state)
    if st is None:
        continue
    for d in (1, 2, 4, 8):
        img = dmi_reader.frame(im, w, h, st["index"] + (DIR_INDEX[d] if st["dirs"] >= 4 else 0))
        if img.getbbox() is None:
            continue
        rotations.append({"type": pseudo, "dir": d, "s": pack(img), "over": -1})

# computers without power (BM computer update_overlays with NOPOWER): the case and the "_off" keyboard, no screen
def console_frame(im, w, h, state, direction):
    di = DIR_INDEX.get(direction, 0)
    return dmi_reader.frame(im, w, h, state["index"] + (di if di < state["dirs"] else 0))


done_off = set()
for o in data["objects"]:
    t = o.get("type") or ""
    d = o.get("dir", 2)
    if not t.startswith("/obj/machinery/computer") or (t, d) in done_off:
        continue
    done_off.add((t, d))
    icon = s_(db.var(t, "icon"))
    dm = load_dmi(icon) if icon else None
    if dm is None:
        continue
    im, w, h, states = dm
    base = s_(db.var(t, "icon_state")) or ""
    st = states.get(base) or states.get("")
    if st is None:
        continue
    img = console_frame(im, w, h, st, d)
    key = s_(db.var(t, "icon_keyboard"))
    ks = states.get((key or "") + "_off") if key else None
    if ks is not None:
        kimg = console_frame(im, w, h, ks, d)
        if kimg.size == img.size:
            img = Image.alpha_composite(img.copy(), kimg)
    if img.getbbox() is None:
        continue
    rotations.append({"type": t + "|off", "dir": d, "s": pack(img), "over": -1})

# BM mineral doors (wood, paper frame, rustic, glass): the open look and the opening frames ("<state>open",
# "<state>opening"), with the type's colour and alpha; StationSim gives them to the doors it makes of these objects
done_doors = set()
for o in data["objects"]:
    t = o.get("type") or ""
    d = o.get("dir", 2)
    if not t.startswith("/obj/structure/mineral_door") or (t, d) in done_doors or d not in DIR_INDEX:
        continue
    done_doors.add((t, d))
    icon = s_(db.var(t, "icon"))
    dm = load_dmi(icon) if icon else None
    if dm is None:
        continue
    im, w, h, states = dm
    base = s_(db.var(t, "icon_state")) or ""
    color = s_(db.var(t, "color"))
    alpha = int(db.number(db.var(t, "alpha"), 255))
    so = states.get(base + "open")
    if so is not None:
        img = tint(dmi_reader.frame(im, w, h, so["index"] + (DIR_INDEX[d] if so["dirs"] >= 4 else 0)), color, alpha)
        rotations.append({"type": t + "|open", "dir": d, "s": pack(img) if img.getbbox() is not None else -1, "over": -1})
    sa = states.get(base + "opening")
    if sa is not None:
        for f in range(sa["frames"]):
            img = tint(dmi_reader.frame(im, w, h, sa["index"] + f * sa["dirs"] + (DIR_INDEX[d] if sa["dirs"] >= 4 else 0)), color, alpha)
            if img.getbbox() is None:
                continue
            rotations.append({"type": t + "|opening|%d" % f, "dir": d, "s": pack(img), "over": -1})

sheet.save(os.path.join(OUT, "atlas_%d.png" % sheet_no))
meta = os.path.join(OUT, "atlas_%d.png.meta" % sheet_no)
if not os.path.exists(meta):
    import uuid
    tpl = open(os.path.join(OUT, "atlas_0.png.meta"), encoding="utf-8").read()
    open(meta, "w", encoding="utf-8", newline="").write(re.sub(r"guid: [0-9a-f]+", "guid: " + uuid.uuid4().hex, tpl))
data["rotations"] = rotations
with open(path, "w", encoding="utf-8") as f:
    json.dump(data, f, ensure_ascii=False, separators=(",", ":"))
print("types", len(have), "facings added", len(rotations), "sheet", sheet_no)
