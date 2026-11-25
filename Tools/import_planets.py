"""Planet types and their biomes for the planetoid rolled each shift (StationSim.Planetoid), from Celadon / Shiptest's
planet generators (code/datums/mapgen/planetary/*Generator.dm, code/datums/mapgen/_biome.dm).

Usage: python -E Tools/import_planets.py <Shiptest root> <BlueMoon root> [station dir]

  For each planet type (beach: an ocean world like Earth, jungle, snow, sand, rock, lava): perlin zoom, mountain height,
  the biome table (heat x humidity -> biome) and the cave table. For each biome: its ground (weighted; lava and water
  marked), its flora (weighted, with the chance a tile gets one; trees dense), its creatures (weighted, with the chance
  a tile gets one) mapped onto the fauna STARFORGE has from BlueMoon, plus a few BM animals of the same climate.
  The ground and flora art is Shiptest's (AGPL / CC BY-SA), cut from the user's own checkout into a new atlas sheet;
  station.json gets the sprites and a "planets" table. Run after Tools/import_rotations.py (which rewrites the sheets
  after the station's own).
"""
import json, os, re, sys, uuid
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from dm_types import DMTypes
import dmi as dmi_reader

SHIP = sys.argv[1]
BM = sys.argv[2]
OUT = sys.argv[3] if len(sys.argv) > 3 else os.path.join(os.path.dirname(HERE), "Assets", "STARFORGE", "Resources", "Stations", "BoxStation")
SIZE = 2048
HEAT = ["coldest", "cold", "perfect", "warm", "hot", "hottest"]           # Celadon's order by heat value
HEAT_KEYS = {"BIOME_COLDEST": "coldest", "BIOME_COLD": "cold", "BIOME_WARM": "warm", "BIOME_TEMPERATE": "perfect", "BIOME_HOT": "hot", "BIOME_HOTTEST": "hottest"}
CAVE_KEYS = {"BIOME_COLDEST_CAVE": 0, "BIOME_COLD_CAVE": 1, "BIOME_WARM_CAVE": 2, "BIOME_HOT_CAVE": 3}
HUM_KEYS = {"BIOME_LOWEST_HUMIDITY": 0, "BIOME_LOW_HUMIDITY": 1, "BIOME_MEDIUM_HUMIDITY": 2, "BIOME_HIGH_HUMIDITY": 3, "BIOME_HIGHEST_HUMIDITY": 4}
# heat bands of the surface table, coldest to hottest (Celadon get_biome: 0.2 / 0.4 / 0.6 / 0.65 / 0.8)
SURFACE_ORDER = ["coldest", "cold", "warm", "perfect", "hot", "hottest"]
PLANETS = [
    # id, generator, name, description, air, how often
    ("beach", "beach", "Океанический планетоид", "Тёплый мир морей и пляжей, трава и леса, воздух пригоден для дыхания. Почти как Земля.", "earth", 3),
    ("jungle", "jungle", "Планетоид джунглей", "Густые леса, лианы и болота. Влажно, жарко, дышать можно; звери не всегда дружелюбны.", "jungle", 3),
    ("snow", "snow", "Ледяной планетоид", "Снег, лёд и хвойные леса; холодно, но воздух есть. Волки, медведи, лёд под ногами.", "cold", 2),
    ("sand", "sand", "Пустынный планетоид", "Белые пески, грибы и редкая трава под жарким солнцем; воздух жидкий.", "desert", 2),
    ("rock", "rock", "Скалистый планетоид", "Красные скалы мира в разгар терраформирования: кактусы, мох, разреженный воздух.", "thin", 1),
    ("lava", "lava", "Лавовый планетоид", "Вулканы и лава, пепел и базальт. Без скафандра не выйти.", "lava", 1),
]
# BM animals of the same climate (the Celadon tables lean on mining fauna; a hermit's world has game to hunt too)
EXTRA_FAUNA = {
    "beach": [("/mob/living/simple_animal/crab", 4), ("/mob/living/simple_animal/deer", 3), ("/mob/living/simple_animal/cow", 2),
              ("/mob/living/simple_animal/hostile/retaliate/goat", 2), ("/mob/living/simple_animal/chicken", 3), ("/mob/living/simple_animal/chicken/rabbit", 3),
              ("/mob/living/simple_animal/butterfly", 2), ("/mob/living/simple_animal/parrot", 1)],
    "jungle": [("/mob/living/simple_animal/hostile/gorilla/jungle", 2), ("/mob/living/simple_animal/parrot", 3), ("/mob/living/simple_animal/hostile/retaliate/poison/snake", 2),
               ("/mob/living/simple_animal/hostile/retaliate/frog", 3), ("/mob/living/simple_animal/chicken", 2), ("/mob/living/simple_animal/butterfly", 2)],
    "snow": [("/mob/living/simple_animal/hostile/asteroid/polarbear", 2), ("/mob/living/simple_animal/pet/penguin/emperor", 3), ("/mob/living/simple_animal/pet/penguin/baby", 1),
             ("/mob/living/simple_animal/hostile/bear/snow", 1), ("/mob/living/simple_animal/pet/fox", 2)],
    "sand": [("/mob/living/simple_animal/hostile/scorpion", 2), ("/mob/living/simple_animal/pet/fox/fennec", 3), ("/mob/living/simple_animal/hostile/lizard", 3),
             ("/mob/living/simple_animal/hostile/retaliate/poison/snake", 2)],
    "rock": [("/mob/living/simple_animal/hostile/lizard", 3), ("/mob/living/simple_animal/hostile/rat", 2), ("/mob/living/simple_animal/hostile/asteroid/basilisk", 1)],
    "lava": [],
}

db = DMTypes.load(SHIP, "shiptest.dme")
fauna = set(d["type"] for d in json.load(open(os.path.join(os.path.dirname(HERE), "Assets", "STARFORGE", "Resources", "Data", "fauna.json"), encoding="utf-8-sig"))["defs"])
path = os.path.join(OUT, "station.json")
data = json.load(open(path, encoding="utf-8"))


def s_(raw):
    return db.string(raw) if raw is not None else None


def var_up(t, name):
    """A var of a type or the nearest parent path that sets it (DM inheritance down the path)."""
    while t and t.count("/") > 1:
        v = db.var(t, name)
        if v is not None:
            return v
        t = t.rsplit("/", 1)[0]
    return None


def weights(raw):
    """A DM list(/type = n, ...) as [(type, n)]."""
    out = []
    if not raw:
        return out
    for m in re.finditer(r"(/[\w/]+)\s*(?:=\s*([\d.]+))?", raw):
        out.append((m.group(1), float(m.group(2) or 1)))
    return out


def number(raw, d):
    try:
        return float(str(raw).strip())
    except Exception:
        return d


# ---------------------------------------------------------------- sprites
existing = [p for p in (data.get("planets") or {}).get("sheets", [])]
if existing:
    sheet_no = min(existing)
    data["sprites"] = [s for s in data["sprites"] if s["sheet"] < sheet_no]
else:
    sheet_no = max(s["sheet"] for s in data["sprites"]) + 1
sheet = Image.new("RGBA", (SIZE, SIZE))
cursor = [0, 0, 0]
sheets = [[sheet_no, sheet]]   # the planets' sheets: a new one when one is full
_dmi = {}
_spr = {}


def load(icon):
    if icon not in _dmi:
        p = os.path.join(SHIP, icon)
        res = None
        if os.path.isfile(p):
            try:
                im, w, h, states = dmi_reader.read_meta(p)
                res = (im.convert("RGBA"), w, h, states)
            except Exception as e:
                print("bad dmi", icon, e)
        _dmi[icon] = res
    return _dmi[icon]


def pack(img):
    x, y, shelf = cursor
    w, h = img.size
    if x + w > SIZE:
        x, y, shelf = 0, y + shelf, 0
    if y + h > SIZE:
        sheets.append([sheets[-1][0] + 1, Image.new("RGBA", (SIZE, SIZE))])
        x, y, shelf = 0, 0, 0
    no, sh = sheets[-1]
    sh.paste(img, (x, y))
    cursor[:] = [x + w, y, max(shelf, h)]
    data["sprites"].append({"sheet": no, "x": x, "y": SIZE - y - h, "w": w, "h": h})
    return len(data["sprites"]) - 1


def game_icon(t):
    """The icon the game draws: smooth_icon when set, else MAP_SWITCH(compile_time, map_time)'s first argument."""
    sm = var_up(t, "smooth_icon")
    q = re.findall(r"'([^']+\.dmi)'", str(sm or ""))
    if q:
        return q[0]
    raw = var_up(t, "icon")
    q = re.findall(r"'([^']+\.dmi)'", str(raw or ""))
    return q[0] if q else s_(raw)


EDGES = {}   # a smoothed ground's full sprite -> its edge states (the transparent ones, drawn over the neighbour's ground)
PRIO = {}    # full sprite -> how high the ground lies: grass and snow over sand, sand over dirt and rock (only the higher draws its edge)


def ground_prio(t):
    p = t.lower()
    if "grass" in p or "jungle" in p or "moss" in p or "snow" in p:
        return 3
    if "sand" in p or "beach" in p or "whitesands" in p:
        return 2
    if "dirt" in p or "mud" in p:
        return 1
    return 0


def add_edges(t, full):
    """A ground that smooths (tg SMOOTH_BITMASK: grass, sand, snow...): its "<base>-<junction>" states as they are, with
    their see-through edges, so a tile at the border shows the neighbour's ground under its own edge."""
    if full in EDGES:
        return
    flags = str(var_up(t, "smoothing_flags") or "")
    PRIO[full] = ground_prio(t)
    if "BITMASK" not in flags:
        return
    masks, sprites = rock_set(t)
    keep = [(m, s) for m, s in zip(masks, sprites) if m != 255]
    if keep:
        EDGES[full] = keep


def rock_set(t):
    """A smoothed rock's look (tg SMOOTH_BITMASK): every "<base>-<junction>" state of its icon, the junction the
    neighbours it joins (N 1, S 2, E 4, W 8, NE 16, SE 32, SW 64, NW 128; a corner only with both of its sides)."""
    icon = game_icon(t)
    base = s_(var_up(t, "base_icon_state")) or ""
    dm = load(icon) if icon else None
    masks, sprites = [], []
    if not dm or not base:
        return masks, sprites
    im, w, h, states = dm
    for s in states:
        m = re.match(re.escape(base) + r"-(\d+)$", s["name"])
        if not m:
            continue
        img = dmi_reader.frame(im, w, h, s["index"])
        if w != 32 or h != 32:
            img = img.crop(((w - 32) // 2, (h - 32) // 2, (w - 32) // 2 + 32, (h - 32) // 2 + 32))
        masks.append(int(m.group(1)))
        sprites.append(pack(img))
    return masks, sprites


def opaque(img):
    """Ground never shows through: transparent pixels (shore and smoothing edges) take the sprite's own mean colour."""
    px = img.load()
    w, h = img.size
    rs = gs = bs = n = 0
    for y in range(h):
        for x in range(w):
            r, g, b, a = px[x, y]
            if a > 200:
                rs += r; gs += g; bs += b; n += 1
    if n == 0:
        return img
    mean = (rs // n, gs // n, bs // n, 255)
    out = Image.new("RGBA", img.size, mean)
    out.alpha_composite(img)
    return out


def sprites_of(t, variants=1, ground=False):
    """The type's look: its icon_state's first frame facing south, and up to `variants` numbered variants
    (tree1, tree2, ... as Initialize picks them)."""
    key = (t, variants, ground)
    if key in _spr:
        return _spr[key]
    icon = game_icon(t)
    st = s_(var_up(t, "icon_state")) or ""
    base = s_(var_up(t, "base_icon_state"))
    res = []
    dm = load(icon) if icon else None
    if dm:
        im, w, h, states = dm
        names = [s["name"] for s in states]
        picks = [st] if st in names else []
        if not picks and base and (base + "-255") in names:
            picks = [base + "-255"]
        if not picks and base in names:
            picks = [base]
        stem = re.sub(r"[_\-]?\d+$", "", st)
        if variants > 1:
            more = [n for n in names if re.match(re.escape(stem) + r"[_\-]?\d+$", n) and n not in picks]
            picks += more[:variants - len(picks)]
        if not picks and names:
            picks = [names[0]]
        for n in picks[:max(1, variants)]:
            s = next(x for x in states if x["name"] == n)
            img = dmi_reader.frame(im, w, h, s["index"])
            if img.getbbox() is not None:
                res.append(pack(opaque(img) if ground else img))
    _spr[key] = res
    return res


def fauna_of(t):
    """A Shiptest mob type as the nearest one STARFORGE has (its BlueMoon fauna), or None."""
    t = t.replace("/mob/living/basic/", "/mob/living/simple_animal/")
    while t.count("/") > 3:
        if t in fauna:
            return t
        t = t.rsplit("/", 1)[0]
    return t if t in fauna else None


# ---------------------------------------------------------------- biomes
biomes = {}


def biome(bt):
    bt = bt.strip()
    if bt in biomes:
        return bt
    cave = bt.startswith("/datum/biome/cave")
    turfs, tw, tk, tsteps = [], [], [], []
    for tt, w in weights(var_up(bt, "open_turf_types")):
        ss = sprites_of(tt, 1, True)
        if not ss:
            continue
        add_edges(tt, ss[0])
        turfs.append(ss[0]); tw.append(int(w)); tk.append(1 if tt.startswith("/turf/open/lava") else 2 if tt.startswith("/turf/open/water") else 0)
        fs = str(var_up(tt, "footstep") or "")
        tsteps.append("water" if "WATER" in fs or tt.startswith("/turf/open/water") else "lava" if "LAVA" in fs else "grass" if "GRASS" in fs or "grass" in tt
                      else "wood" if "WOOD" in fs else "sand")
    flora, ftype, fw, fd, fpx, fpy = [], [], [], [], [], []
    for ft, w in weights(var_up(bt, "flora_spawn_list")):
        if not ft.startswith("/obj/structure/flora") and not ft.startswith("/obj/structure/spacevine"):
            continue
        for s in sprites_of(ft, 3):
            flora.append(s); ftype.append(ft); fw.append(max(1, int(w)))
            fd.append(bool(number(var_up(ft, "density"), 0)) or "/tree" in ft)
            fpx.append(int(number(var_up(ft, "pixel_x"), 0))); fpy.append(int(number(var_up(ft, "pixel_y"), 0)))
    mobs, mw = [], []
    for mt, w in weights(var_up(bt, "mob_spawn_list")):
        f = fauna_of(mt)
        if f and f not in mobs:
            mobs.append(f); mw.append(max(1, int(w)))
    biomes[bt] = {"id": bt, "cave": cave, "turfs": turfs, "turfW": tw, "turfKind": tk, "turfStep": tsteps,
                  "flora": flora, "floraType": ftype, "floraW": fw, "floraDense": fd, "floraPx": fpx, "floraPy": fpy,
                  "floraChance": number(var_up(bt, "flora_spawn_chance"), 2), "mobs": mobs, "mobW": mw,
                  "mobChance": number(var_up(bt, "mob_spawn_chance"), 6)}
    return bt


def table(raw, keys, rows):
    """biome_table / cave_biome_table: list(HEAT = list(HUMIDITY = /datum/biome/x, ...), ...) as rows x 5 biome ids."""
    out = [""] * (rows * 5)
    if not raw:
        return out
    for m in re.finditer(r"(BIOME_\w+)\s*=\s*list\((.*?)\)\s*(?:,|$)", raw, re.S):
        if m.group(1) not in keys:
            continue
        r = keys[m.group(1)]
        for h in re.finditer(r"(BIOME_\w+)\s*=\s*(/datum/biome[\w/]*)", m.group(2)):
            if h.group(1) in HUM_KEYS:
                out[r * 5 + HUM_KEYS[h.group(1)]] = biome(h.group(2))
    return out


planets = []
for pid, gen, name, desc, air, weight in PLANETS:
    g = "/datum/map_generator/planet_generator/" + gen
    surface_keys = {k: SURFACE_ORDER.index(v) for k, v in HEAT_KEYS.items()}
    tbl = table(var_up(g, "biome_table"), surface_keys, 6)
    cave = table(var_up(g, "cave_biome_table"), CAVE_KEYS, 4)
    # the world's rock: its cave biomes' closed turf (Celadon closed_turf_types)
    rock_type = None
    for cb in cave:
        if cb:
            ct = weights(var_up(cb, "closed_turf_types"))
            if ct:
                rock_type = ct[0][0]
                break
    rmasks, rsprites = rock_set(rock_type) if rock_type else ([], [])
    print(pid, "rock", rock_type, len(rmasks), "states")
    extra = [(t, w) for t, w in EXTRA_FAUNA.get(pid, []) if t in fauna]
    planets.append({"id": pid, "name": name, "desc": desc, "air": air, "weight": weight,
                    "zoom": number(var_up(g, "perlin_zoom"), 65), "mountain": number(var_up(g, "mountain_height"), 0.85),
                    "table": tbl, "cave": cave, "rockMask": rmasks, "rockSprite": rsprites, "extraMobs": [t for t, _ in extra], "extraMobW": [int(w) for _, w in extra]})
    print(pid, "biomes", len(set(x for x in tbl + cave if x)), "missing cells", sum(1 for x in tbl if not x))

for no, sh in sheets:
    sh.save(os.path.join(OUT, "atlas_%d.png" % no))
    meta = os.path.join(OUT, "atlas_%d.png.meta" % no)
    if not os.path.exists(meta):
        tpl = open(os.path.join(OUT, "atlas_0.png.meta"), encoding="utf-8").read()
        open(meta, "w", encoding="utf-8", newline="").write(re.sub(r"guid: [0-9a-f]+", "guid: " + uuid.uuid4().hex, tpl))
data["planets"] = {"sheets": [no for no, _ in sheets], "types": planets, "biomes": list(biomes.values()),
                   "edges": [{"full": full, "prio": PRIO.get(full, 0), "masks": [m for m, _ in v], "sprites": [s for _, s in v]} for full, v in EDGES.items()],
                   "prioFull": list(PRIO.keys()), "prioValue": list(PRIO.values())}
print("edge sets", len(EDGES))
with open(path, "w", encoding="utf-8") as f:
    json.dump(data, f, ensure_ascii=False, separators=(",", ":"))
print("planets", len(planets), "biomes", len(biomes), "sprites", len(_spr), "sheets", [no for no, _ in sheets])
