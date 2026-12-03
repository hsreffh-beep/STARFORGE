"""Object animations from BlueMoon icons for the objects and machines on the STARFORGE station.

Usage: python -E Tools/import_anims.py <BlueMoon root> <Unity Resources dir>

Writes Resources/Sprites/anim_*.png strips (+ sprites.json entries) and Resources/Data/anims.json:
  closet   door swing frames rendered with BM's closet transform (closets.dm get_door_transform: hinge at -6.5 px,
           cos(angle) on x, -sin(angle) * door_anim_squish shear on y, "<state>_door" up to 90 deg, "<state>_back" after)
  extcab   extinguisher cabinet: closed, open with extinguisher, open empty, closed empty, and a door swing
  idle     any map object or machine whose icon state has more than one frame (screens, lights, servers, vents...)
  screen   computer screens (icon_screen) that animate
  work     fabricators while printing (protolathe_n, circuit_imprinter_ani, autolathe_n, fab-active)
The art is BlueMoon's (CC BY-SA 3.0), converted from the user's own checkout.
"""
import json, math, os, re, sys, collections
from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from dm_types import DMTypes

ROOT, RES = sys.argv[1], sys.argv[2]
OUT = os.path.join(RES, "Sprites")
db = DMTypes.load(ROOT)
S = db.string
# Every shipped map: a machine type that only MetaStation places (its cola vendor, the air mixer) still needs its frames.
station = {"machines": [], "objects": []}
for mapname in ("BoxStation", "MetaStation"):
    map_path = os.path.join(RES, "Stations", mapname, "station.json")
    if not os.path.isfile(map_path):
        continue
    map_data = json.load(open(map_path, encoding="utf-8"))
    station["machines"] += map_data.get("machines", [])
    station["objects"] += map_data.get("objects", [])
DIRS = {2: 0, 1: 1, 4: 2, 8: 3, 6: 4, 10: 5, 5: 6, 9: 7}
entries, anims = [], []
icons = {}


def load_icon(path):
    if path in icons:
        return icons[path]
    full = os.path.join(ROOT, path)
    if not os.path.isfile(full):
        icons[path] = None
        return None
    im = Image.open(full)
    desc = im.info.get("Description") or ""
    w = h = 32
    states, cur = {}, None
    for line in desc.splitlines():
        m = re.match(r'\s*(\w+)\s*=\s*(.*)', line)
        if not m:
            continue
        k, v = m.group(1), m.group(2).strip()
        if k == "width": w = int(v)
        elif k == "height": h = int(v)
        elif k == "state":
            cur = {"name": v.strip('"'), "dirs": 1, "frames": 1, "delay": []}
            states.setdefault(cur["name"], cur)
        elif cur is not None and k in ("dirs", "frames"):
            cur[k] = int(v)
        elif cur is not None and k == "delay":
            cur["delay"] = [float(x) for x in v.split(",") if x.strip()]
    idx = 0
    order = [s for s in re.findall(r'state\s*=\s*"([^"]*)"', desc)]
    seen = set()
    for name in order:
        s = states[name]
        if id(s) in seen:
            idx += s["dirs"] * s["frames"]   # duplicate state names still take their cells
            continue
        seen.add(id(s))
        s["index"] = idx
        idx += s["dirs"] * s["frames"]
    icons[path] = (im.convert("RGBA"), w, h, states)
    return icons[path]


def cell(icon, cellno):
    im, w, h, _ = icon
    cols = max(1, im.width // w)
    x, y = (cellno % cols) * w, (cellno // cols) * h
    return im.crop((x, y, x + w, y + h))


def frames_of(icon, state, dirn):
    s = icon[3].get(state)
    if s is None:
        return None, 0
    di = min(DIRS.get(dirn, 0), s["dirs"] - 1)
    fr = [cell(icon, s["index"] + f * s["dirs"] + di) for f in range(s["frames"])]
    d = s["delay"] or [1.0]
    fps = 10.0 / max(0.5, sum(d) / len(d))
    return fr, fps


def best_offset(base, frame, reach=8):
    """The (dx, dy) in image pixels that lays the frame over the base sprite best: the most exactly matching opaque
    pixels. BM bakes each device's piping-layer shift into its map state differently, so it is measured, not guessed."""
    b, f = base.convert("RGBA").load(), frame.convert("RGBA")
    w, h = f.size
    fp = [(x, y, f.getpixel((x, y))) for y in range(h) for x in range(w) if f.getpixel((x, y))[3] > 128]
    best, bd = 0, (0, 0)
    for dy in range(-reach, reach + 1):
        for dx in range(-reach, reach + 1):
            n = 0
            for x, y, c in fp:
                X, Y = x + dx, y + dy
                if 0 <= X < w and 0 <= Y < h and b[X, Y] == c:
                    n += 1
            if n > best:
                best, bd = n, (dx, dy)
    return bd


def save(name, frames, fps, src):
    w, h = frames[0].size
    strip = Image.new("RGBA", (w * len(frames), h))
    for i, f in enumerate(frames):
        strip.paste(f, (i * w, 0))
    strip.save(os.path.join(OUT, name + ".png"))
    entries.append({"name": name, "frameWidth": w, "frameHeight": h, "frames": len(frames), "fps": round(fps, 2), "source": "BlueMoon " + src})


def icon_of(t):
    v = db.var(t, "icon") or ""
    return v.strip("'\"")


def safe(s):
    return re.sub(r"[^A-Za-z0-9_]+", "_", s).strip("_")


def door_frames(icon, state, door, squish, hinge, steps=9, angle_max=136.0):
    """BM closet door swing, pixel for pixel: forward-mapped so the door is never torn."""
    _, w, h, _ = icon
    fd, _ = frames_of(icon, door + "_door", 2)
    fb, _ = frames_of(icon, state + "_back", 2)
    if not fd:
        return None
    CW, CH = w * 2, h + 32          # canvas: the swung door reaches left and up/down
    ox, oy = (CW - w) // 2, (CH - h) // 2
    out = []
    for step in range(steps):
        a = angle_max * step / (steps - 1)
        src = (fb[0] if (a >= 90 and fb) else fd[0]).load()
        img = Image.new("RGBA", (CW, CH))
        px = img.load()
        ca, sa = math.cos(math.radians(a)), math.sin(math.radians(a)) * squish
        for y in range(h):
            for x in range(w):
                c = src[x, y]
                if c[3] == 0:
                    continue
                dx = (x + 0.5 - w / 2.0) - hinge          # relative to the hinge, DM x grows to the right
                nx = hinge + ca * dx + w / 2.0
                ny = y + sa * dx                          # image y grows down: DM -sin shear becomes +
                X, Y = int(math.floor(nx)) + ox, int(math.floor(ny)) + oy
                if 0 <= X < CW and 0 <= Y < CH:
                    px[X, Y] = c
        out.append(img)
    return out


# ------------------------------------------------------------ closets
done = set()
for m in station["machines"]:
    if m["cls"] != "closet" or m["type"] in done:
        continue
    done.add(m["type"])
    t = m["type"]
    path = icon_of(t)
    icon = load_icon(path) if path else None
    if not icon:
        continue
    state = S(db.var(t, "icon_state")) or ""
    door = S(db.var(t, "icon_door")) or state
    squish = db.number(db.var(t, "door_anim_squish"), 0.12)
    hinge = db.number(db.var(t, "door_hinge_x"), -6.5)
    if (db.var(t, "door_anim_time") or "1").strip() in ("0", "null"):
        continue
    fr = door_frames(icon, state, door, squish, hinge)
    if not fr:
        continue
    name = "anim_closet_" + safe(path.rsplit("/", 1)[-1][:-4] + "_" + state)
    if name not in {e["name"] for e in entries}:
        save(name, fr, 0.0, path)
    anims.append({"type": t, "dir": 0, "sprite": name, "kind": "closet", "w": icon[1], "h": icon[2]})

# ------------------------------------------------------------ extinguisher cabinets
ext = load_icon("icons/obj/wallmounts.dmi")
for dirn in sorted({m.get("dir", 2) for m in station["machines"] if m["cls"] == "ext_cabinet"}):
    variants = {}
    for key, st in (("closed", "extinguisher_closed"), ("open", "extinguisher_standard_open"),
                    ("empty_open", "extinguisher_empty_open"), ("empty_closed", "extinguisher_empty_closed")):
        f, _ = frames_of(ext, st, dirn)
        if f:
            variants[key] = f[0]
    if len(variants) < 4:
        continue
    for key, img in variants.items():
        save("anim_extcab_%s_%d" % (key, dirn), [img], 0.0, "icons/obj/wallmounts.dmi")
    # Door swing: the pixels that differ between closed and open are the glass door; squeeze them toward the hinge.
    c, o = variants["closed"].load(), variants["open"].load()
    W, H = variants["closed"].size
    door = [(x, y) for y in range(H) for x in range(W) if c[x, y] != o[x, y] and c[x, y][3] > 0]
    xs = [x for x, _ in door] or [0]
    x0, x1 = min(xs), max(xs) + 1
    swing = []
    for k in (0.75, 0.5, 0.25):
        img = variants["open"].copy()
        px = img.load()
        for x, y in door:
            nx = int(x0 + (x - x0) * k)
            if 0 <= nx < W:
                px[nx, y] = c[x, y]
        # the hinge edge gets a little shade, like an opening door turning away from the light
        for y in range(H):
            if (x0, y) in door:
                px[x0, y] = tuple(max(0, v - 40) for v in c[x0, y][:3]) + (c[x0, y][3],)
        swing.append(img)
    save("anim_extcab_swing_%d" % dirn, [variants["closed"]] + swing + [variants["open"]], 0.0, "icons/obj/wallmounts.dmi")
    anims.append({"type": "/obj/structure/extinguisher_cabinet", "dir": dirn, "sprite": "anim_extcab_%d" % dirn, "kind": "extcab", "w": W, "h": H})

# ------------------------------------------------------------ telephones (BM phone.dm update_icon: "<state>", "_ring", "_ear")
# The phone is drawn whole by the overlay (the map sprite is skipped), so the handset can leave the hook.
done = set()
for o in station["objects"]:
    t, dirn = o["type"], o.get("dir", 2)
    if not t.startswith("/obj/structure/transmitter") or (t, dirn) in done:
        continue
    done.add((t, dirn))
    path = icon_of(t)
    icon = load_icon(path) if path else None
    st = (db.var(t, "icon_state") or "").strip('"')
    if not icon or st not in icon[3]:
        continue
    name = "anim_phone_%s_%d" % (safe(st), dirn)
    if name not in {e["name"] for e in entries}:
        for suffix in ("", "_ring", "_ear"):
            fr, fps = frames_of(icon, st + suffix, dirn)
            if fr:
                save(name + suffix, fr, fps if len(fr) > 1 else 0.0, path)
    anims.append({"type": t, "dir": dirn, "sprite": name, "kind": "phone", "w": icon[1], "h": icon[2]})

# ------------------------------------------------------------ fabricators while working
WORK = {"protolathe": ["protolathe_n"], "imprinter": ["circuit_imprinter_ani"], "autolathe": ["autolathe_n"], "mechfab": ["fab-active"]}
done = set()
for m in station["machines"]:
    if m["cls"] not in WORK or m["type"] in done:
        continue
    done.add(m["type"])
    path = icon_of(m["type"])
    icon = load_icon(path) if path else None
    if not icon:
        continue
    for st in WORK[m["cls"]]:
        fr, fps = frames_of(icon, st, m.get("dir", 2))
        if fr and len(fr) > 1:
            name = "anim_work_" + safe(st)
            if name not in {e["name"] for e in entries}:
                save(name, fr, fps, path)
            anims.append({"type": m["type"], "dir": 0, "sprite": name, "kind": "work", "w": icon[1], "h": icon[2]})
            break

# ------------------------------------------------------------ atmospherics devices while on
# BM update_icon_nopipes: icon_state = "<base>_on" (+ "_f" when flipped) while on and powered — pump_on, volpump_on,
# filter_on, mixer_on are animated; the map state ("pump_map-2") is only the editor preview.
for m in station["machines"]:
    t = m["type"]
    if not t.startswith("/obj/machinery/atmospherics/components/") or (t, m.get("dir", 2)) in done:
        continue
    if "/components/unary/" in t:
        continue   # vents and scrubbers: the map state is grate and pipe, scrub_on only the fan — no exact overlay exists
    done.add((t, m.get("dir", 2)))
    path = icon_of(t)
    icon = load_icon(path) if path else None
    if not icon:
        continue
    base = (S(db.var(t, "icon_state")) or "").split("_")[0]
    if not base:
        continue
    st = base + "_on" + ("_f" if "/flipped" in t else "")
    fr, fps = frames_of(icon, st, m.get("dir", 2))
    if not fr or len(fr) < 2:
        continue
    name = "anim_on_%s_%d" % (safe(path.rsplit("/", 1)[-1][:-4] + "_" + st), m.get("dir", 2))
    if name not in {e["name"] for e in entries}:
        save(name, fr, fps, path)
    base, _ = frames_of(icon, S(db.var(t, "icon_state")) or "", m.get("dir", 2))
    dx, dy = best_offset(base[0], fr[0]) if base else (0, 0)
    # ox / oy in BYOND pixels (y up), added to where the map sprite is drawn
    anims.append({"type": t, "dir": m.get("dir", 2), "sprite": name, "kind": "on", "w": icon[1], "h": icon[2], "ox": dx, "oy": -dy})

# ------------------------------------------------------------ thermomachines and P.A.C.M.A.N.s while running
# thermomachine update_icon: icon_state_on ("freezer_1", "heater_1"); port_gen: "<base_icon>_1" — same canvas, no shift
RUNNING = {"thermo": lambda t: "freezer_1" if "/freezer" in t else "heater_1",
           "generator": lambda t: (S(db.var(t, "base_icon")) or "portgen0") + "_1"}
seen_run = set()
for m in station["machines"]:
    t, dirn = m["type"], m.get("dir", 2)
    if m["cls"] not in RUNNING or (t, dirn) in seen_run:
        continue
    seen_run.add((t, dirn))
    path = icon_of(t)
    icon = load_icon(path) if path else None
    if not icon:
        continue
    st = RUNNING[m["cls"]](t)
    fr, fps = frames_of(icon, st, dirn)
    if not fr or len(fr) < 2:
        continue
    name = "anim_on_%s_%d" % (safe(path.rsplit("/", 1)[-1][:-4] + "_" + st), dirn)
    if name not in {e["name"] for e in entries}:
        save(name, fr, fps, path)
    anims.append({"type": t, "dir": dirn, "sprite": name, "kind": "on", "w": icon[1], "h": icon[2], "ox": 0, "oy": 0})

# ------------------------------------------------------------ idle animations and computer screens
seen = set()
counts = collections.Counter()
things = [(m["type"], m.get("dir", 2)) for m in station["machines"] if m["cls"] not in ("closet", "ext_cabinet")]
things += [(o["type"], o.get("dir", 2)) for o in station["objects"] if o["kind"] not in ("decal", "lattice", "closet", "window", "grille", "table", "seat")]
for t, dirn in things:
    if (t, dirn) in seen:
        continue
    seen.add((t, dirn))
    path = icon_of(t)
    icon = load_icon(path) if path else None
    if not icon:
        continue
    screen = S(db.var(t, "icon_screen")) if t.startswith("/obj/machinery/computer") else None
    state = screen or S(db.var(t, "icon_state")) or ""
    fr, fps = frames_of(icon, state, dirn)
    if screen and (not fr or len(fr) < 2):
        # a console whose screen is still but whose case animates (cryopod and pod consoles: "cellconsole_1", "dorm_available")
        screen = None
        state = S(db.var(t, "icon_state")) or ""
        fr, fps = frames_of(icon, state, dirn)
    if not fr or len(fr) < 2 or len(fr) > 40:
        continue
    if all(f.tobytes() == fr[0].tobytes() for f in fr[1:]):
        continue   # "animated" with identical frames
    name = "anim_%s_%s_%d" % ("screen" if screen else "idle", safe(path.rsplit("/", 1)[-1][:-4] + "_" + state), dirn)
    if name not in {e["name"] for e in entries}:
        save(name, fr, fps, path)
    kind = "screen" if screen else "idle"
    counts[kind] += 1
    anims.append({"type": t, "dir": dirn, "sprite": name, "kind": kind, "w": icon[1], "h": icon[2]})

path = os.path.join(RES, "Data", "sprites.json")
man = json.load(open(path, encoding="utf-8"))
by_name = {e["name"]: e for e in entries}
kept, known = [], {e["name"] for e in man["sprites"]}
for e in man["sprites"]:
    if e["name"] in by_name:
        kept.append(by_name[e["name"]])          # refresh an existing strip in place
    elif e["name"].startswith("anim_"):
        continue                                  # a strip the importer no longer makes
    else:
        kept.append(e)
kept += [e for e in entries if e["name"] not in known]   # only the new strips go to the end
man["sprites"] = kept
with open(path, "w", encoding="utf-8") as f:
    json.dump(man, f, ensure_ascii=False, indent=1)
with open(os.path.join(RES, "Data", "anims.json"), "w", encoding="utf-8") as f:
    json.dump({"anims": anims}, f, ensure_ascii=False, indent=1)
print("anim strips", len(entries), "bindings", len(anims), dict(collections.Counter(a["kind"] for a in anims)))
