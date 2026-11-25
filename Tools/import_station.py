"""Converts a BlueMoon/tgstation .dmm station map into STARFORGE station data.

Usage:
  python -E Tools/import_station.py <BlueMoon root> <map .dmm> <out dir> <station name>

Output (out dir):
  station.json   tiles, areas, objects, doors, spawn points (JsonUtility friendly)
  atlas_N.png    sprite atlases (32 px cells, larger sprites packed on shelves)
The output is generated from the user's own BlueMoon checkout: code AGPL v3, art CC BY-SA 3.0.
"""
import json, os, re, sys
from collections import defaultdict
from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from dm_types import DMTypes
import dmi as dmi_reader

ROOT, MAP, OUT, STATION_NAME = sys.argv[1], sys.argv[2], sys.argv[3], sys.argv[4]
os.makedirs(OUT, exist_ok=True)
db = DMTypes.load(ROOT)
print("types:", len(db.types))

# ---------------------------------------------------------------- DMM parsing

def split_top(s, sep):
    parts, depth, cur, q = [], 0, [], None
    for ch in s:
        if q:
            cur.append(ch)
            if ch == q:
                q = None
            continue
        if ch in "\"'":
            q = ch
        elif ch in "({[":
            depth += 1
        elif ch in ")}]":
            depth -= 1
        if ch == sep and depth == 0:
            parts.append("".join(cur))
            cur = []
        else:
            cur.append(ch)
    if cur:
        parts.append("".join(cur))
    return parts


def parse_dmm(path):
    text = open(path, encoding="utf-8", errors="replace").read()
    grid_at = text.find("\n(1,1,1)")
    header, grid = text[:grid_at], text[grid_at:]
    keys = {}
    for m in re.finditer(r'^"(\w+)" = \((.*?)\)\n(?="|\n|$)', header, re.S | re.M):
        objs = []
        for item in split_top(m.group(2).replace("\n", " "), ","):
            item = item.strip()
            if not item:
                continue
            brace = item.find("{")
            path = item if brace < 0 else item[:brace]
            vars_ = {}
            if brace >= 0:
                for part in split_top(item[brace + 1:item.rfind("}")], ";"):
                    if "=" in part:
                        k, v = part.split("=", 1)
                        vars_[k.strip()] = v.strip()
            objs.append((path.strip(), vars_))
        keys[m.group(1)] = objs
    columns = {}
    keylen = len(next(iter(keys)))
    for m in re.finditer(r'\((\d+),1,1\) = \{"\n(.*?)\n"\}', grid, re.S):
        columns[int(m.group(1))] = [row.strip() for row in m.group(2).split("\n")]
    width = max(columns)
    height = len(columns[1])
    tiles = [[None] * height for _ in range(width)]
    for x, rows in columns.items():
        for i, key in enumerate(rows):
            tiles[x - 1][height - 1 - i] = keys[key[:keylen]]
    return width, height, tiles


W, H, TILES = parse_dmm(MAP)
print("map", W, "x", H)

# Rooms that DM loads from templates at round start (landmark → template file, bottom-left at the landmark).
STATION_ROOMS = {
    "/obj/effect/landmark/stationroom/box/engine": "_maps/RandomRuins/StationRuins/Box/Engine/engine_sm.dmm",
    "/obj/effect/landmark/stationroom/box/cargo_shuttle_shuttters": "modular_bluemoon/_maps/RandomRuins/StationRuins/maint/box/cargo_shuttle_shuttters/good.dmm",
}


def stamp_rooms():
    marks = [(x, y, p) for x in range(W) for y in range(H) for p, _ in TILES[x][y] if p in STATION_ROOMS]
    for lx, ly, mark in marks:
        tw, th, tt = parse_dmm(os.path.join(ROOT, STATION_ROOMS[mark]))
        for tx in range(tw):
            for ty in range(th):
                x, y = lx + tx, ly + ty
                if not (0 <= x < W and 0 <= y < H):
                    continue
                base = [o for o in TILES[x][y] if o[0] != mark]
                new = [o for o in tt[tx][ty] if not o[0].startswith("/turf") and not o[0].startswith("/area")]
                turf = next((o for o in tt[tx][ty] if o[0].startswith("/turf")), None)
                area = next((o for o in tt[tx][ty] if o[0].startswith("/area")), None)
                if turf is None or turf[0] == "/turf/template_noop":
                    turf = next((o for o in base if o[0].startswith("/turf")), turf)
                if area is None or area[0] == "/area/template_noop":
                    area = next((o for o in base if o[0].startswith("/area")), area)
                keep = [o for o in base if not o[0].startswith("/turf") and not o[0].startswith("/area")]
                TILES[x][y] = keep + new + [o for o in (turf, area) if o is not None]
        print("station room:", mark.split("/")[-1], "->", STATION_ROOMS[mark].split("/")[-1], tw, "x", th, "at", lx, ly)


stamp_rooms()

# ---------------------------------------------------------------- shuttles (BM code/modules/shuttle)
# A stationary docking port with a roundstart_template loads that shuttle at round start (load_roundstart →
# SSshuttle.action_load). The template's mobile port is laid onto the stationary one: each turf of the mobile port's
# box (width × height around dwidth/dheight) goes to the same place of the box turned to the stationary port's dir
# (return_ordered_turfs), and the shuttle turns by dir2angle(new_dock.dir) - dir2angle(dir) (initiate_docking).
# The emergency shuttle and the cargo shuttle wait at CentCom at round start: they are laid onto their station docks
# too and the game keeps them away until they fly in.
DIR_ANGLE = {1: 0, 5: 45, 4: 90, 6: 135, 2: 180, 10: 225, 8: 270, 9: 315}
ANGLE_DIR = {v: k for k, v in DIR_ANGLE.items()}
DIR_NAMES = {"NORTH": 1, "SOUTH": 2, "EAST": 4, "WEST": 8, "NORTHEAST": 5, "NORTHWEST": 9, "SOUTHEAST": 6, "SOUTHWEST": 10}
# docks with no roundstart template that STARFORGE fills anyway: (template, kind, away at round start)
# BM: the emergency and supply shuttles wait at CentCom, the escape pods' recovery ship and the Lavaland outpost's public
# dock are where those shuttles go
SHUTTLE_AWAY = {"emergency_home": ("/datum/map_template/shuttle/emergency/box", "emergency", True),
                "supply_home": ("/datum/map_template/shuttle/cargo/box", "cargo", True),
                "emergency_away": ("/datum/map_template/shuttle/emergency/box", "emergency", False),
                "supply_away": ("/datum/map_template/shuttle/cargo/box", "cargo", False),
                "lavaland_common_away_xenoarch_1": ("/datum/map_template/shuttle/mining/box", "mining", True),
                "lavaland_common_away_xenoarch_2": ("/datum/map_template/shuttle/mining_common/meta", "mining_common", True),
                "pod_away": ("/datum/map_template/shuttle/escape_pod/default", "pod", True),
                "pod_2_away": ("/datum/map_template/shuttle/escape_pod/default", "pod", True),
                "pod_3_away": ("/datum/map_template/shuttle/escape_pod/default", "pod", True),
                "pod_4_away": ("/datum/map_template/shuttle/escape_pod/default", "pod", True),
                "mining_away": ("/datum/map_template/shuttle/mining/box", "mining", True),
                "lavaland_common_away": ("/datum/map_template/shuttle/mining_common/meta", "mining_common", True),
                "laborcamp_away": ("/datum/map_template/shuttle/labour/box", "labour", True),
                "transit_mining": ("/datum/map_template/shuttle/mining/box", "mining", True),
                "transit_labour": ("/datum/map_template/shuttle/labour/box", "labour", True),
                "transit_emergency": ("/datum/map_template/shuttle/emergency/box", "emergency", True),
                "transit_cargo": ("/datum/map_template/shuttle/cargo/box", "cargo", True),
                "transit_lavaland": ("/datum/map_template/shuttle/mining_common/meta", "mining_common", True),
                "transit_pod1": ("/datum/map_template/shuttle/escape_pod/default", "pod", True),
                "transit_pod2": ("/datum/map_template/shuttle/escape_pod/default", "pod", True),
                "transit_pod3": ("/datum/map_template/shuttle/escape_pod/default", "pod", True),
                "transit_pod4": ("/datum/map_template/shuttle/escape_pod/default", "pod", True)}
# the two ends of a run: the same template at both docks, flown between them (StationSim.Shuttles)
# BM mine_items.dm: the mining shuttle's console goes to mining_away and lavaland_common_away_xenoarch_1 ("Mining base
# public dock"), the public one's to lavaland_common_away and lavaland_common_away_xenoarch_2 ("Xenoarch Public Dock").
SHUTTLE_PAIRS = {"emergency_home": "emergency_away", "supply_home": "supply_away", "commonmining_home": "lavaland_common_away_xenoarch_2",
                 "mining_home": "mining_away", "laborcamp_home": "laborcamp_away"}
# what the shuttle consoles call each dock
DOCK_NAMES = {"emergency_away": "ЦентКом", "supply_away": "ЦентКом: снабжение", "pod_away": "ЦентКом: спасательный корабль",
              "pod_2_away": "ЦентКом: спасательный корабль", "pod_3_away": "ЦентКом: спасательный корабль", "pod_4_away": "ЦентКом: спасательный корабль",
              "lavaland_common_away_xenoarch_1": "Ксеноархеология: причал шахтёров", "lavaland_common_away_xenoarch_2": "Ксеноархеология: общий причал",
              "lavaland_common_away": "Лаваленд: шахтёрская станция",
              "mining_away": "Лаваленд: шахтёрская станция", "laborcamp_away": "Лаваленд: трудовой лагерь"}
SHUTTLE_PAIRS.update({v: k for k, v in list(SHUTTLE_PAIRS.items())})
SHUTTLE_KIND = {"escape_pod": "pod", "arrival": "arrival", "mining": "mining", "mining_common": "mining_common",
                "labour": "labour", "aux_base": "aux_base", "emergency": "emergency", "cargo": "cargo"}
SHUTTLE_NAME = {"pod": "Спасательная капсула", "arrival": "Шаттл прибытия", "mining": "Шахтёрский шаттл",
                "mining_common": "Шаттл на Лаваленд", "labour": "Шаттл трудового лагеря", "aux_base": "Вспомогательная база",
                "emergency": "Эвакуационный шаттл", "cargo": "Грузовой шаттл"}
SHUTTLES = []


def dm_dir(raw, default=2):
    if raw is None:
        return default
    raw = str(raw).strip()
    if raw.isdigit():
        return int(raw)
    return DIR_NAMES.get(raw, default)


def unq(raw):
    return (raw or "").strip().strip('"')


def dm_int(raw, default=0):
    try:
        return int(float(str(raw).strip()))
    except (TypeError, ValueError):
        return default


def port_box(path, ov):
    g = lambda n: ov[n] if n in ov else db.var(path, n)
    return dm_dir(g("dir"), 1), dm_int(g("width")), dm_int(g("height")), dm_int(g("dwidth")), dm_int(g("dheight"))


def port_turf(x0, y0, d, cx, cy):
    cos, sin = {8: (0, 1), 2: (-1, 0), 4: (0, -1)}.get(d, (1, 0))
    return x0 + cx * cos - cy * sin, y0 + cy * cos + cx * sin


def turned(path, ov, rot):
    """shuttleRotate: dir turns with the shuttle, pixel offsets turn about the tile centre."""
    if rot % 360 == 0:
        return path, ov
    ov = dict(ov)
    d = dm_dir(ov.get("dir"), dm_dir(db.var(path, "dir"), 2))
    if d in DIR_ANGLE:
        ov["dir"] = str(ANGLE_DIR[(DIR_ANGLE[d] + rot) % 360])
    if "pixel_x" in ov or "pixel_y" in ov:
        import math
        px, py = dm_int(ov.get("pixel_x")), dm_int(ov.get("pixel_y"))
        c, sn = round(math.cos(math.radians(rot))), round(math.sin(math.radians(rot)))
        ov["pixel_x"], ov["pixel_y"] = str(px * c + py * sn), str(py * c - px * sn)
    return path, ov


def stamp_shuttles():
    ports = []
    for x in range(W):
        for y in range(H):
            for p, ov in TILES[x][y]:
                if not p.startswith("/obj/docking_port/stationary"):
                    continue
                sid = (ov.get("shuttle_id") or db.var(p, "shuttle_id") or "").strip('"')
                tpl = ov.get("roundstart_template")
                away = False
                if not tpl and sid in SHUTTLE_AWAY:
                    tpl, away = SHUTTLE_AWAY[sid][0], SHUTTLE_AWAY[sid][2]
                if tpl:
                    ports.append((x, y, p, ov, tpl.strip(), sid, away))
    pods = 0
    for sx, sy, sp, sov, tpl, sid, away in ports:
        port_id, suffix = unq(db.var(tpl, "port_id")), unq(db.var(tpl, "suffix"))
        prefix = unq(db.var(tpl, "prefix")) or "_maps/shuttles/"
        path = os.path.join(ROOT, prefix, port_id + "_" + suffix + ".dmm")
        if not os.path.isfile(path):
            print("shuttle template missing:", path)
            continue
        tw, th, tt = parse_dmm(path)
        mobile = next(((x, y, p, ov) for x in range(tw) for y in range(th) for p, ov in tt[x][y]
                       if p.startswith("/obj/docking_port/mobile")), None)
        if mobile is None:
            print("shuttle template without a mobile port:", path)
            continue
        mx, my, mp, mov = mobile
        mdir, w, h, dw, dh = port_box(mp, mov)
        sdir = port_box(sp, sov)[0]
        rot = (DIR_ANGLE.get(sdir, 0) - DIR_ANGLE.get(mdir, 0)) % 360
        cells = []
        for dx in range(w):
            for dy in range(h):
                ox, oy = port_turf(mx, my, mdir, dx - dw, dy - dh)
                nx, ny = port_turf(sx, sy, sdir, dx - dw, dy - dh)
                if not (0 <= ox < tw and 0 <= oy < th and 0 <= nx < W and 0 <= ny < H):
                    continue
                src = tt[ox][oy]
                area = next((o for o in src if o[0].startswith("/area")), None)
                if area is None or area[0] == "/area/template_noop":
                    continue
                turf = next((o for o in src if o[0].startswith("/turf")), None)
                base = TILES[nx][ny]
                if turf is None or turf[0] == "/turf/template_noop":
                    turf = next((o for o in base if o[0].startswith("/turf")), turf)
                else:
                    turf = turned(turf[0], turf[1], rot)
                new = [turned(o[0], o[1], rot) for o in src
                       if not o[0].startswith("/turf") and not o[0].startswith("/area") and not o[0].startswith("/mob")
                       and not o[0].startswith("/obj/docking_port")]
                TILES[nx][ny] = new + [o for o in (turf, area) if o is not None]
                cells.append((nx, ny))
        if not cells:
            continue
        kind = SHUTTLE_KIND.get(port_id, port_id)
        name = SHUTTLE_NAME.get(kind, unq(db.var(tpl, "name")) or port_id)
        if kind == "pod" and (SPACE_TOP is None or sy < SPACE_TOP):
            pods += 1
            name += " " + str(pods)
        # the way it flies off: from the dock out through the shuttle's own body, away from the station
        cxm = sum(c[0] for c in cells) / float(len(cells)) - sx
        cym = sum(c[1] for c in cells) / float(len(cells)) - sy
        out = (4 if cxm > 0 else 8) if abs(cxm) >= abs(cym) else (1 if cym > 0 else 2)
        home = SPACE_TOP is None or sy < SPACE_TOP
        if kind == "pod" and not home:
            name = "Капсула на спасательном корабле ЦК"
        if sid.startswith("transit_"):
            name = SHUTTLE_NAME.get(kind, name) + " (блюспейс)"
        SHUTTLES.append({"id": sid or (port_id + "_" + str(len(SHUTTLES))), "kind": kind, "name": name, "away": away,
                         "dir": sdir, "out": out, "port": (sx, sy), "cells": cells, "template": os.path.basename(path),
                         "home": home, "pair": SHUTTLE_PAIRS.get(sid, ""), "group": ""})
        print("shuttle:", name, os.path.basename(path), len(cells), "tiles at", sx, sy, "turned", rot, "flies off", out,
              "(away)" if away else "")
    # the escape pods fly to the recovery ship at CentCom, one dock each, in the order they stand
    pods_home = [x for x in SHUTTLES if x["kind"] == "pod" and x["home"]]
    pods_away = sorted([x for x in SHUTTLES if x["kind"] == "pod" and not x["home"] and not x["id"].startswith("transit_")], key=lambda x: x["port"])
    for a, b in zip(pods_home, pods_away):
        a["pair"], b["pair"] = b["id"], a["id"]
    # each run goes through its own copy in the bluespace sector (transit), where the passengers can walk about
    for sh in SHUTTLES:
        sh["transit"] = ""
    route = {"emergency": "transit_emergency", "cargo": "transit_cargo", "mining_common": "transit_lavaland",
             "mining": "transit_mining", "labour": "transit_labour"}
    for sh in SHUTTLES:
        sh["dock"] = "Станция" if sh["home"] else DOCK_NAMES.get(sh["id"], "")
        if sh["id"].startswith("transit_") or sh["id"] == "backup_away" or (not sh["pair"] and sh["home"]):
            continue
        if sh["kind"] in route:
            sh["transit"] = route[sh["kind"]]
    for k, a in enumerate(pods_home):
        a["transit"] = "transit_pod%d" % (k + 1)
        b = next((x for x in SHUTTLES if x["id"] == a["pair"]), None)
        if b:
            b["transit"] = a["transit"]


# ---------------------------------------------------------------- deep space sectors (BM space ruin z-levels)
# BM loads its space ruins (_maps/RandomRuins/SpaceRuins, code/datums/ruins/space.dm) onto separate space z-levels that
# wrap into each other. STARFORGE keeps one map: the map grows to the east into "deep space" and a set of BM ruins is
# stamped there, each its own sector. The station's columns come first, so the station's sprite ids do not change.
RUINS = [
    ("bigderelict1.dmm", "Заброшенная торговая станция", "Когда-то шумный торговый пост: импорт, экспорт, контрабанда. Теперь тишина."),
    ("spacediner.dmm", "Космическая закусочная", "Присядь, путник: напиток, отдых и вид на звёзды."),
    ("whiteshipruin_box.dmm", "Медицинский корабль НТ", "Древний корабль — один из первых найденных дрейфующих обломков."),
    ("djstation.dmm", "Пиратская радиостанция", "До недавнего времени отсюда вещали пираты."),
    ("abandonedzoo.dmm", "Биологическое хранилище", "На случай, если цивилизация рухнет: здесь берегли образцы фауны."),
    ("nicelittlenest.dmm", "Уютный дом", "Тихое место для путников: здесь можно отдохнуть."),
    ("abandonedteleporter.dmm", "Заброшенный телепорт", "В космическом строительстве телепорт часто ставят первым."),
    ("arcade.dmm", "Космическая аркада", "Одинокий игровой зал в глубинах космоса."),
    ("cloning_facility.dmm", "Древняя лаборатория клонирования", "Экспериментальная лаборатория, оторванная от древнего корабля."),
    ("bus.dmm", "Застрявшие автобусы", "Пара автобусов остановилась на ремонт — и так и не уехала."),
    ("asteroid5.dmm", "Астероид 5", "Огромная глыба камня посреди пустоты."),
    ("asteroid3.dmm", "Астероид 3", "У этого астероида нет даже официального названия."),
]
SECTORS = []
STATION_X1 = None


SECTOR_COLS, SECTOR_ROWS = 3, 2
RUIN_SLOTS = []          # candidate ruins: two to a sector, the shift picks one, or an asteroid field, or nothing


def stamp_ruins():
    global W, TILES, STATION_X1
    xs, ys = [], []
    for x in range(W):
        for y in range(H):
            objs = TILES[x][y]
            turf = next((p for p, _ in objs if p.startswith("/turf")), "")
            if not turf.startswith("/turf/open/space") or any(p.startswith("/obj/structure/lattice") for p, _ in objs):
                xs.append(x)
                ys.append(y)
    sx1, sy0, sy1 = max(xs) + 3, min(ys), max(ys)
    STATION_X1 = sx1
    blank = list(TILES[0][0])
    # BM space z-levels, as sectors of one map: a grid east of the station. Each holds two candidate ruins (one in each
    # half); a shift shows one of them, or an asteroid field, or leaves the sector empty (StationSim.Sectors).
    sec_w, sec_h = 66, (sy1 - sy0 + 1) // SECTOR_ROWS
    x0 = sx1 + 30
    need = x0 + SECTOR_COLS * sec_w + 10
    while W < need:
        TILES.append([list(blank) for _ in range(H)])
        W += 1
    pool = [r for r in RUINS if os.path.isfile(os.path.join(ROOT, "_maps", "RandomRuins", "SpaceRuins", r[0]))]
    k = 0
    for row in range(SECTOR_ROWS):
        for col in range(SECTOR_COLS):
            n = row * SECTOR_COLS + col + 1
            sx, sy = x0 + col * sec_w, sy0 + row * sec_h
            SECTORS.append({"name": "Сектор %d" % n, "desc": "", "kind": "space", "x": sx, "y": sy, "w": sec_w, "h": sec_h})
            for half in range(2):
                if k >= len(pool):
                    break
                name, ru, desc = pool[k]
                k += 1
                tw, th, tt = parse_dmm(os.path.join(ROOT, "_maps", "RandomRuins", "SpaceRuins", name))
                cx = sx + max(2, (sec_w - tw) // 2 + (-6 if half == 0 else 6))
                cy = sy + half * (sec_h // 2) + max(2, (sec_h // 2 - th) // 2)
                for tx in range(tw):
                    for ty in range(th):
                        src = tt[tx][ty]
                        turf = next((o for o in src if o[0].startswith("/turf")), None)
                        area = next((o for o in src if o[0].startswith("/area")), None)
                        base = TILES[cx + tx][cy + ty]
                        if turf is None or turf[0] == "/turf/template_noop":
                            turf = next((o for o in base if o[0].startswith("/turf")), turf)
                        if area is None or area[0] == "/area/template_noop":
                            area = next((o for o in base if o[0].startswith("/area")), area)
                        new = [o for o in src if not o[0].startswith("/turf") and not o[0].startswith("/area") and not o[0].startswith("/mob")]
                        TILES[cx + tx][cy + ty] = new + [o for o in (turf, area) if o is not None]
                RUIN_SLOTS.append({"name": ru, "desc": desc, "source": name, "x": cx, "y": cy, "w": tw, "h": th, "sector": "Сектор %d" % n})
                print("sector", n, "candidate ruin:", name, tw, "x", th, "at", cx, cy)


stamp_ruins()

# ---------------------------------------------------------------- isolated levels (BM z-levels you cannot drift to)
# Above space a band of indestructible void holds the levels BM keeps on their own z-levels: CentCom with the
# Thunderdome and its arena (CentCom.dmm), the Lavaland xenoarchaeology outpost (Lavaland.dmm, BlueMoon's), and a cave
# under it reached by the outpost's ladder. Nothing there is reachable by drifting through space: admins teleport in,
# the evacuation, cargo and pod runs dock at CentCom, the lavaland shuttle at the outpost.
VOID_TURF, VOID_AREA = "/turf/closed/indestructible/starforge_void", "/area/starforge/void"
# STARFORGE's own areas (no BM type): name, department, power (1: powered without an APC)
STARFORGE_AREAS = {"/area/starforge/planetoid": ("Планетоид", "space", 2), "/area/starforge/hermit": ("Убежище отшельника", "civilian", 1)}
PLANET_GROUND = "/turf/open/floor/plating/asteroid/basalt/lava_land_surface"
# what a hermit needs to build everything else (BM gives a research paper and the ruin's junk; here a proper kit):
# sheets, boards, parts, tools and a working autolathe; the ruin brings two PACMAN generators and plasma
HERMIT_KIT = ["/obj/item/stack/sheet/metal/fifty", "/obj/item/stack/sheet/metal/fifty", "/obj/item/stack/sheet/glass/fifty",
              "/obj/item/stack/sheet/glass/fifty", "/obj/item/stack/rods/fifty", "/obj/item/stack/sheet/plasteel/twenty",
              "/obj/item/stack/sheet/mineral/wood/fifty", "/obj/item/stack/cable_coil", "/obj/item/stack/cable_coil",
              "/obj/item/storage/toolbox/electrical", "/obj/item/weldingtool/largetank", "/obj/item/storage/box/stockparts/basic",
              "/obj/item/circuitboard/machine/protolathe", "/obj/item/circuitboard/machine/smes", "/obj/item/flashlight/lantern",
              "/obj/item/storage/box/survival"]
SPACE_TOP = None
LEVELS, LEVEL_POINTS, LADDERS = [], [], []
PLANETARY, LAVA, EXTRA_ROCK = set(), set(), set()
POOL_CELLS = []   # /turf/open/pool tiles of the station (StationSim.Pool)
LAVALAND_AIR = "LAVALAND"


def stamp_level(path, crop, at, ground=None):
    sx0, sy0, sx1, sy1 = crop
    tw, th, tt = parse_dmm(os.path.join(ROOT, path))
    marks = []
    for x in range(sx0, sx1 + 1):
        for y in range(sy0, sy1 + 1):
            src = tt[x][y]
            nx, ny = at[0] + x - sx0, at[1] + y - sy0
            turf = next((o for o in src if o[0].startswith("/turf")), ("/turf/open/space/basic", {}))
            area = next((o for o in src if o[0].startswith("/area")), ("/area/space", {}))
            if ground and turf[0] == "/turf/template_noop":
                turf = (ground[0], {})
            if ground and area[0] == "/area/template_noop":
                area = (ground[1], {})
            for o in src:
                if o[0].startswith("/obj/effect/landmark/thunderdome") or o[0].startswith("/obj/structure/ladder"):
                    marks.append((o[0], nx, ny))
            t = turf[0]
            if t.startswith("/turf/open/lava") or t.startswith("/turf/open/chasm"):
                LAVA.add((nx, ny))
            raw = db.var(t, "initial_gas_mix") or ""
            if "LAVALAND" in str(raw):
                PLANETARY.add((nx, ny))
            if t.startswith("/turf/closed/mineral"):
                EXTRA_ROCK.add((nx, ny))
            new = [o for o in src if not o[0].startswith("/turf") and not o[0].startswith("/area") and not o[0].startswith("/mob")]
            TILES[nx][ny] = new + [turf, area]
    return marks


def area_center(x0, y0, x1, y1, prefix):
    pts = [(x, y) for x in range(x0, x1 + 1) for y in range(y0, y1 + 1)
           if any(p.startswith(prefix) for p, _ in TILES[x][y]) and any(p.startswith("/turf/open") for p, _ in TILES[x][y])]
    if not pts:
        return None
    cx, cy = sum(p[0] for p in pts) / len(pts), sum(p[1] for p in pts) / len(pts)
    return min(pts, key=lambda p: (p[0] - cx) ** 2 + (p[1] - cy) ** 2)


LAVA_RUINS_DIR = "_maps/RandomRuins/LavaRuins"
# BM lava ruins that come along (the ash walkers twice, east and west; the rest picked by seed). Left out: the sin of
# lust (adult), and the ones that are bare boss arenas with no ground around them.
LAVA_RUIN_SKIP = {"lavaland_surface_lust.dmm", "kinggoatboss.dmm"}


def stamp_template(path, at, ground_turf, ground_area):
    """A ruin template laid over what is there: template_noop keeps the tile under it (rock)."""
    tw, th, tt = parse_dmm(os.path.join(ROOT, path))
    marks = []
    for x in range(tw):
        for y in range(th):
            nx, ny = at[0] + x, at[1] + y
            src = tt[x][y]
            base = TILES[nx][ny]
            turf = next((o for o in src if o[0].startswith("/turf")), None)
            area = next((o for o in src if o[0].startswith("/area")), None)
            if turf is None or turf[0] == "/turf/template_noop":
                turf = next((o for o in base if o[0].startswith("/turf")), (ground_turf, {}))
            if area is None or area[0] == "/area/template_noop":
                area = next((o for o in base if o[0].startswith("/area")), (ground_area, {}))
            for o in src:
                if o[0].startswith("/obj/structure/ladder"):
                    marks.append((o[0], nx, ny))
            t = turf[0]
            if t.startswith("/turf/open/lava") or t.startswith("/turf/open/chasm"):
                LAVA.add((nx, ny))
            raw = db.var(t, "initial_gas_mix") or ""
            if "LAVALAND" in str(raw):
                PLANETARY.add((nx, ny))
            if t.startswith("/turf/closed/mineral"):
                EXTRA_ROCK.add((nx, ny))
            else:
                EXTRA_ROCK.discard((nx, ny))
            new = [o for o in src if not o[0].startswith("/turf") and not o[0].startswith("/area") and not o[0].startswith("/mob")
                   and o[0] != "/obj/effect/mapping_helpers/no_lava"]
            TILES[nx][ny] = new + [turf, area]
    return tw, th, marks


def all_rock(x0, y0, w, h):
    for x in range(x0, x0 + w):
        for y in range(y0, y0 + h):
            if x >= W or y >= len(TILES[x]):
                return False
            t = next((p for p, _ in TILES[x][y] if p.startswith("/turf")), "")
            a = next((p for p, _ in TILES[x][y] if p.startswith("/area")), "")
            if not t.startswith("/turf/closed/mineral") or not a.startswith("/area/lavaland/surface/outdoors"):
                return False
    return True


# BlueMoon's xenoarchaeology outpost sits in a corner of Lavaland.dmm (/area/mine/xenoarch*, its two public docks); it
# is a level of its own here, cut out of the planet (tiles of the map, 0-based: x0, y0, x1, y1).
XENO_CROP = (114, 0, 184, 60)


def stamp_levels():
    """Each BM z-level gets a band of its own above space, deeper the further up the map (the z-levels top to bottom):
    the station's space sectors; xenoarchaeology (BlueMoon's outpost with its two docks, cut out of Lavaland.dmm, and
    the dig cave under it, down the ladder); Lavaland (BM's Lavaland.dmm, 255 x 255, with the mining station, ash walker
    nests east and west and BM lava ruins; caves and lava rivers are rolled each shift by StationSim.CaveGen); empty
    sectors for the admins; CentCom with the bluespace transit at the bottom (the admins' level)."""
    global H, SPACE_TOP
    top = max(y for x in range(W) for y in range(H)
              if not next((p for p, _ in TILES[x][y] if p.startswith("/turf")), "/turf/open/space").startswith("/turf/open/space")
              or any(p.startswith("/obj/structure/lattice") for p, _ in TILES[x][y])) + 16
    SPACE_TOP = top
    left = min(x for x in range(W) if any(not next((p for p, _ in TILES[x][y] if p.startswith("/turf")), "/turf/open/space").startswith("/turf/open/space") for y in range(0, top, 4)))
    lw, lh = 255, 255
    vw, vh = 56, 44                    # the xenoarch dig cave
    OX0, OY0, OX1, OY1 = XENO_CROP     # the xenoarch outpost
    ow, oh = OX1 - OX0 + 1, OY1 - OY0 + 1
    ew, eh, en = 64, 64, 3             # the admins' empty sectors
    cw, ch = 109, 140
    gap = 12
    xy0 = top + 6                      # xenoarchaeology: the outpost and its dig cave
    ly0 = xy0 + max(vh, oh) + gap      # Lavaland
    ey0 = ly0 + lh + gap               # the empty sectors
    cy0 = ey0 + eh + gap               # CentCom and the transit
    band = (cy0 + ch + 6) - top
    for x in range(W):
        while len(TILES[x]) < top + band:
            TILES[x].append([])
        for y in range(top, top + band):
            TILES[x][y] = [(VOID_TURF, {}), (VOID_AREA, {})]
    H = top + band
    lx0 = left + 6
    if lx0 + lw >= W:
        lx0 = max(1, W - lw - 2)

    # ---- Lavaland, whole
    lv = (lx0, ly0)
    marks = stamp_level("_maps/map_files/Mining/Lavaland.dmm", (0, 0, lw - 1, lh - 1), lv)
    # the xenoarch outpost goes to its own level: its corner of the planet becomes rock for the shift's caves
    ex0, ey0_, ex1, ey1 = lv[0] + OX0, lv[1] + OY0, lv[0] + OX1, lv[1] + OY1
    marks = [m for m in marks if not (ex0 <= m[1] <= ex1 and ey0_ <= m[2] <= ey1)]
    for xx in range(ex0, ex1 + 1):
        for yy in range(ey0_, ey1 + 1):
            TILES[xx][yy] = [("/turf/closed/mineral/random/volcanic", {}), ("/area/lavaland/surface/outdoors/unexplored", {})]
            EXTRA_ROCK.add((xx, yy)); PLANETARY.discard((xx, yy)); LAVA.discard((xx, yy))
    taken = []   # rects already used on the planet
    # the xenoarch outpost and Deep Space One are in the map: keep the generator and the ruins off them
    for prefix in ("/area/mine", "/area/ruin/lavaland/unpowered/deepspaceone"):
        pts = [(x, y) for x in range(lv[0], lv[0] + lw) for y in range(lv[1], lv[1] + lh) if any(p.startswith(prefix) for p, _ in TILES[x][y])]
        if pts:
            taken.append((min(p[0] for p in pts) - 4, min(p[1] for p in pts) - 4, max(p[0] for p in pts) + 4, max(p[1] for p in pts) + 4))

    def free(x0, y0, w, h):
        for (a0, b0, a1, b1) in taken:
            if x0 <= a1 and x0 + w - 1 >= a0 and y0 <= b1 and y0 + h - 1 >= b0:
                return False
        return all_rock(x0, y0, w, h)

    rnd = __import__("random").Random(23)
    # the mining station (BM loads it onto Lavaland as a station ruin): in the middle of the planet
    mst = "_maps/RandomRuins/StationRuins/Lavaland/Mining_Station/Mining_Station_Public_01.dmm"
    mw, mh = 74, 55
    ms = None
    for r in range(0, 90, 3):
        for cand in ((lv[0] + (lw - mw) // 2 + dx, lv[1] + (lh - mh) // 2 + dy) for dx in range(-r, r + 1, 3) for dy in range(-r, r + 1, 3)):
            if free(cand[0] - 3, cand[1] - 3, mw + 6, mh + 6):
                ms = cand
                break
        if ms:
            break
    if ms is None:
        ms = (lv[0] + (lw - mw) // 2, lv[1] + (lh - mh) // 2)
    # a basalt clearing round the station, so it stands on open ground
    for xx in range(ms[0] - 3, ms[0] + mw + 3):
        for yy in range(ms[1] - 3, ms[1] + mh + 3):
            TILES[xx][yy] = [("/turf/open/floor/plating/asteroid/basalt/lava_land_surface", {}), ("/area/lavaland/surface/outdoors", {})]
            PLANETARY.add((xx, yy)); EXTRA_ROCK.discard((xx, yy))
    mmarks = stamp_level(mst, (0, 0, mw - 1, mh - 1), ms,
                         ("/turf/open/floor/plating/asteroid/basalt/lava_land_surface", "/area/lavaland/surface/outdoors"))
    for xx in range(ms[0], ms[0] + mw):
        for yy in range(ms[1], ms[1] + mh):
            t = next((q for q, _ in TILES[xx][yy] if q.startswith("/turf")), "")
            if t.startswith("/turf/open/floor/plating/asteroid/basalt"):
                PLANETARY.add((xx, yy))
    taken.append((ms[0] - 6, ms[1] - 6, ms[0] + mw + 6, ms[1] + mh + 6))
    marks += mmarks

    # BM lava ruins: the ash walkers' nest in the west and in the east, then others by seed
    names = sorted(n for n in os.listdir(os.path.join(ROOT, LAVA_RUINS_DIR)) if n.endswith(".dmm") and n not in LAVA_RUIN_SKIP)
    picks = [("lavaland_surface_ash_walker1.dmm", "west"), ("lavaland_surface_ash_walker1.dmm", "east")]
    others = [n for n in names if "ash_walker" not in n]
    rnd.shuffle(others)
    picks += [(n, None) for n in others[:14]]
    ruins = []
    for name, side in picks:
        path = LAVA_RUINS_DIR + "/" + name
        tw, th, _ = parse_dmm(os.path.join(ROOT, path))
        if tw > 60 or th > 60:
            continue
        spot = None
        for attempt in range(400):
            if side == "west":
                x0 = lv[0] + 6 + rnd.randint(0, 40)
            elif side == "east":
                x0 = lv[0] + lw - tw - 6 - rnd.randint(0, 40)
            else:
                x0 = lv[0] + 6 + rnd.randint(0, lw - tw - 12)
            y0 = lv[1] + 6 + rnd.randint(0, lh - th - 12)
            if free(x0 - 2, y0 - 2, tw + 4, th + 4):
                spot = (x0, y0)
                break
        if spot is None:
            continue
        stamp_template(path, spot, "/turf/closed/mineral/random/volcanic", "/area/lavaland/surface/outdoors")
        taken.append((spot[0] - 4, spot[1] - 4, spot[0] + tw + 4, spot[1] + th + 4))
        label = ("Гнездо пеплоходцев (" + ("запад" if side == "west" else "восток") + ")") if side else name.replace("lavaland_surface_", "").replace(".dmm", "")
        ruins.append((label, spot[0], spot[1], tw, th))
        # a level point in the ruin, so the shift's caves always lead to it (StationSim.CaveGen joins level points)
        c = (spot[0] + tw // 2, spot[1] + th // 2)
        LEVEL_POINTS.append({"name": "lavaruin_%d" % len(ruins), "x": c[0], "y": c[1]})
    LEVELS.append({"name": "Лаваленд", "desc": "Планетоид: лава, базальт и пещеры, шахтёрская станция, гнёзда пеплоходцев на западе и востоке, руины. Воздух не для дыхания.",
                   "kind": "lavaland", "x": lv[0], "y": lv[1], "w": lw, "h": lh})
    c = area_center(ms[0], ms[1], ms[0] + mw - 1, ms[1] + mh - 1, "/area/mine")
    if c:
        LEVEL_POINTS.append({"name": "lavaland_mine", "x": c[0], "y": c[1]})
        LEVEL_POINTS.append({"name": "lavaland", "x": c[0], "y": c[1]})
    print("lavaland: whole map at", lv, "mining station at", ms, "ruins:", ", ".join(r[0] for r in ruins))

    # ---- the planetoid: an isolated world rolled anew each shift (StationSim.Planetoid, the Celadon / Shiptest planet
    # generators), with BM's space hermit's home (spacehermit.dmm) in the middle: the hermit ghost role wakes there
    pw, ph = 150, 150
    px0 = lv[0] + lw + gap
    if px0 + pw < W - 2:
        for xx in range(px0, px0 + pw):
            for yy in range(ly0, ly0 + ph):
                TILES[xx][yy] = [(PLANET_GROUND, {}), ("/area/starforge/planetoid", {})]
        hp = "_maps/RandomRuins/SpaceRuins/spacehermit.dmm"
        htw, hth, _ = parse_dmm(os.path.join(ROOT, hp))
        hx, hy = px0 + (pw - htw) // 2, ly0 + (ph - hth) // 2
        stamp_template(hp, (hx, hy), PLANET_GROUND, "/area/starforge/planetoid")
        sleeper, floors = None, []
        # the home is what was built: titanium floors, built walls and the tiles with things on them (and the ones next
        # to them); the asteroid round it (rock, bare ground, space) is the planet's ground, rolled with the planet
        def built(t):
            turf = next((o for o in t if o[0].startswith("/turf")), ("", {}))[0]
            if turf.startswith(("/turf/closed/wall", "/turf/open/floor/mineral", "/turf/open/floor/wood", "/turf/open/floor/plasteel", "/turf/open/floor/plating/")) and not turf.startswith("/turf/open/floor/plating/asteroid"):
                return True
            return turf.startswith("/turf/open/floor/plating/asteroid") and any(o[0].startswith(("/obj/machinery", "/obj/structure", "/obj/item", "/obj/effect/mob_spawn")) for o in t)
        home = set()
        for xx in range(hx, hx + htw):
            for yy in range(hy, hy + hth):
                if built(TILES[xx][yy]):
                    for dx in (-1, 0, 1):
                        for dy in (-1, 0, 1):
                            home.add((xx + dx, yy + dy))
        for xx in range(hx, hx + htw):
            for yy in range(hy, hy + hth):
                t = TILES[xx][yy]
                turf = next((o for o in t if o[0].startswith("/turf")), ("", {}))
                if (xx, yy) not in home or turf[0].startswith(("/turf/open/space", "/turf/closed/mineral")):
                    TILES[xx][yy] = [o for o in t if not o[0].startswith(("/turf", "/area", "/obj/structure/lattice"))] + [(PLANET_GROUND, {}), ("/area/starforge/planetoid", {})]
                    EXTRA_ROCK.discard((xx, yy))
                    continue
                if turf[0].startswith("/turf/open/floor/plating/asteroid"):
                    t = [o for o in t if not o[0].startswith("/turf")] + [("/turf/open/floor/wood", {})]   # the home's own ground: a wooden floor
                    turf = ("/turf/open/floor/wood", {})
                TILES[xx][yy] = [o for o in t if not o[0].startswith("/area")] + [("/area/starforge/hermit", {})]
                if any(o[0].startswith("/obj/effect/mob_spawn/human/hermit") for o in t):
                    sleeper = (xx, yy)
                if turf[0].startswith("/turf/open") and not any(o[0].startswith(("/obj/structure", "/obj/machinery")) for o in t):
                    floors.append((xx, yy))
        if sleeper is None and floors:
            sleeper = floors[len(floors) // 2]
        if sleeper:
            LEVEL_POINTS.append({"name": "ghostrole_hermit", "x": sleeper[0], "y": sleeper[1]})
            floors.sort(key=lambda p: abs(p[0] - sleeper[0]) + abs(p[1] - sleeper[1]))
            near = [p for p in floors if p != sleeper]
            for k, it in enumerate(HERMIT_KIT):
                if near:
                    p = near[(k // 4) % len(near)]
                    TILES[p[0]][p[1]].insert(0, (it, {}))
            if len(near) > 6:
                p = near[6]
                TILES[p[0]][p[1]].insert(0, ("/obj/machinery/autolathe", {}))
        LEVELS.append({"name": "Планетоид", "desc": "Отдельный мир, каждый раз новый: джунгли, океан, снега, пустыня, скалы или лава. Посреди — убежище отшельника.",
                       "kind": "planetoid", "x": px0, "y": ly0, "w": pw, "h": ph})
        print("planetoid at", (px0, ly0), "hermit home at", (hx, hy), "sleeper", sleeper)

    # ---- xenoarchaeology: BlueMoon's outpost (both public docks, the dig sites a/b/c) on a level of its own
    ox = (left + 6, xy0)
    omarks = stamp_level("_maps/map_files/Mining/Lavaland.dmm", XENO_CROP, ox)
    LEVELS.append({"name": "Ксеноархеология: аванпост", "desc": "Аванпост ксеноархеологов: два причала (шахтёрский и общий шаттлы), лаборатории, раскопки. Лестница ведёт в пещеру под ним.",
                   "kind": "xenoarch", "x": ox[0], "y": ox[1], "w": ow, "h": oh})
    c = area_center(ox[0], ox[1], ox[0] + ow - 1, ox[1] + oh - 1, "/area/mine/xenoarch")
    if c:
        LEVEL_POINTS.append({"name": "xenoarch_outpost", "x": c[0], "y": c[1]})

    # ---- the cave under the outpost: the ladder's other end
    import import_mining
    vx, vy = ox[0] + ow + gap, xy0
    grid, (pdx, pdy) = import_mining.generate_cave(vw, vh)
    rnd2 = __import__("random").Random(17)
    for xx in range(vw):
        for yy in range(vh):
            gx, gy = vx + xx, vy + yy
            if grid[xx][yy]:
                TILES[gx][gy] = [("/turf/closed/mineral/random/volcanic", {}), ("/area/mine/xenoarch_area_c", {})]
                EXTRA_ROCK.add((gx, gy))
            else:
                objs = []
                if rnd2.random() < 0.035 and abs(xx - pdx) + abs(yy - pdy) > 4:
                    objs.append(("/obj/item/strangerock", {}))
                TILES[gx][gy] = objs + [("/turf/open/floor/plating/asteroid/basalt/lava_land_surface", {}), ("/area/mine/xenoarch_area_c", {})]
                PLANETARY.add((gx, gy))
    ladder = (vx + pdx, vy + pdy)
    TILES[ladder[0]][ladder[1]] = [("/obj/structure/ladder", {})] + [o for o in TILES[ladder[0]][ladder[1]] if o[0].startswith(("/turf", "/area"))]
    LEVELS.append({"name": "Ксеноархеология: нижний уровень", "desc": "Пещера под аванпостом: странные породы и древние артефакты. Воздух планетоида.",
                   "kind": "xenoarch_cave", "x": vx, "y": vy, "w": vw, "h": vh})
    LEVEL_POINTS.append({"name": "xenoarch", "x": ladder[0], "y": ladder[1]})

    # ---- the admins' empty sectors: open space to try things in, out of everyone's way
    for k in range(en):
        sx = left + 6 + k * (ew + gap)
        for xx in range(sx, sx + ew):
            for yy in range(ey0, ey0 + eh):
                TILES[xx][yy] = [("/turf/open/space/basic", {}), ("/area/space", {})]
        LEVELS.append({"name": "Пустой сектор %d" % (k + 1), "desc": "Пустой космос для администрации: проверить, построить, испытать.",
                       "kind": "empty", "x": sx, "y": ey0, "w": ew, "h": eh})
        LEVEL_POINTS.append({"name": "empty_%d" % (k + 1), "x": sx + ew // 2, "y": ey0 + eh // 2})

    # ---- CentCom: the control centre, evacuation dock, supply and pod docks, the Thunderdome and the CentCom arena
    cc = (left + 6, cy0)
    crop = (138, 37, 246, 176)
    cmarks = stamp_level("_maps/map_files/generic/CentCom.dmm", crop, cc)
    LEVELS.append({"name": "Центральное командование", "desc": "ЦентКом НаноТрейзен: сюда приходят эвакуационный шаттл и капсулы. Не на карте космоса.",
                   "kind": "centcom", "x": cc[0], "y": cc[1], "w": cw, "h": ch})
    for name, prefix in (("centcom", "/area/centcom/control"), ("arena", "/area/centcom/arena"), ("tdome", "/area/tdome/tdomeobserve")):
        c = area_center(cc[0], cc[1], cc[0] + cw - 1, cc[1] + ch - 1, prefix)
        if c:
            LEVEL_POINTS.append({"name": name, "x": c[0], "y": c[1]})
    for team in ("one", "two", "admin"):
        m = next((m for m in cmarks if m[0] == "/obj/effect/landmark/thunderdome/" + team), None)
        if m:
            LEVEL_POINTS.append({"name": "tdome_" + team, "x": m[1], "y": m[2]})
    # bluespace transit (BM transit levels): space nobody walks in, the shuttles' copies hang in it during a run
    tx0, ty0 = cc[0] + cw + 14, cy0
    tw_, th_ = min(96, W - tx0 - 6), 60
    for xx in range(tx0, tx0 + tw_):
        for yy in range(ty0, ty0 + th_):
            TILES[xx][yy] = [("/turf/open/space/basic", {}), ("/area/starforge/transit", {})]

    def transit_port(sid, x, y, d):
        TILES[x][y] = [("/obj/docking_port/stationary", {"shuttle_id": '"%s"' % sid, "dir": str(d)})] + TILES[x][y]

    transit_port("transit_emergency", tx0 + 8, ty0 + 30, 4)
    transit_port("transit_cargo", tx0 + 34, ty0 + 24, 8)
    transit_port("transit_lavaland", tx0 + 50, ty0 + 24, 8)
    transit_port("transit_mining", tx0 + 50, ty0 + 52, 8)
    transit_port("transit_labour", tx0 + 34, ty0 + 52, 8)
    for k in range(4):
        transit_port("transit_pod%d" % (k + 1), tx0 + 60 + k * 7, ty0 + 40, 1)
    LEVELS.append({"name": "Блюспейс-переход", "desc": "Шаттл летит сквозь блюспейс: снаружи — тоннель из света.",
                   "kind": "transit", "x": tx0, "y": ty0, "w": tw_, "h": th_})
    for m in marks + omarks:
        if m[0].startswith("/obj/structure/ladder"):
            LADDERS.append((m[1], m[2], ladder[0], ladder[1]))
    print("levels band at y", top, "height", band, ":", ", ".join(l["name"] for l in LEVELS), "ladders", len(LADDERS))


stamp_levels()
stamp_shuttles()

# ---------------------------------------------------------------- Hilbert's hotel, the Infinite Dormitories (BM modular_bluemoon hilbertshotel)
# BM loads a room template (/datum/map_template/hilbertshotel/*) into a reserved block for each room number and stores it
# when everyone has left. Here every template is laid HOTEL_COPIES times into a band of its own above the levels; a room
# number takes a free copy of the chosen template and keeps it (with whatever was left in it) for the round.
HOTEL_SLOT, HOTEL_COPIES = 20, 4
HOTEL_CAT = {"GHC_MISC": "Misc", "GHC_APARTMENT": "Apartment", "GHC_BEACH": "Beach", "GHC_STATION": "Station", "GHC_WINTER": "Winter", "GHC_SPECIAL": "Special"}
HOTEL_ADULT = re.compile(r"(lewd|(?<![a-z])erp|sex|kink|bdsm|dungeon|strip)", re.I)
HOTEL = []


def stamp_hotel():
    global H
    tpls = []
    for t in sorted(db.types):
        if not t.startswith("/datum/map_template/hilbertshotel") or t.startswith(("/datum/map_template/hilbertshotel/lore", "/datum/map_template/hilbertshotelstorage")):
            continue
        mp = (db.var(t, "mappath") or "").strip().strip("'")
        name = db.string(db.var(t, "name") or "") or t.split("/")[-1]
        if not mp or not os.path.exists(os.path.join(ROOT, mp)) or HOTEL_ADULT.search(name + " " + mp):
            continue
        tid = re.sub(r"[^a-z0-9]+", "_", t[len("/datum/map_template/"):].lower()).strip("_")
        cat = (db.var(t, "category") or "GHC_MISC").strip()
        tpls.append({"type": t, "id": tid, "name": name, "path": mp, "category": HOTEL_CAT.get(cat, "Misc"),
                     "lx": int(db.number(db.var(t, "landingZoneRelativeX"), 2)), "ly": int(db.number(db.var(t, "landingZoneRelativeY"), 8))})
    if not tpls:
        return
    cols = max(1, (W - 8) // HOTEL_SLOT)
    rows = (len(tpls) * HOTEL_COPIES + cols - 1) // cols
    top = H + 8
    band = rows * HOTEL_SLOT + 8
    for x in range(W):
        while len(TILES[x]) < top + band:
            TILES[x].append([])
        for y in range(H, top + band):
            TILES[x][y] = [(VOID_TURF, {}), (VOID_AREA, {})]
    H = top + band
    k = 0
    for copy in range(HOTEL_COPIES):
        for tp in tpls:
            sx, sy = 4 + (k % cols) * HOTEL_SLOT, top + (k // cols) * HOTEL_SLOT
            tw, th, tt = parse_dmm(os.path.join(ROOT, tp["path"]))
            doors = []
            for x in range(tw):
                for y in range(th):
                    src = tt[x][y]
                    turf = next((o for o in src if o[0].startswith("/turf")), ("/turf/open/floor/plasteel", {}))
                    area = next((o for o in src if o[0].startswith("/area")), ("/area/hilbertshotel", {}))
                    TILES[sx + x][sy + y] = [o for o in src if not o[0].startswith(("/turf", "/area", "/mob"))] + [turf, area]
                    if turf[0].startswith("/turf/closed/indestructible/hoteldoor"):
                        doors.append((sx + x, sy + y))
            HOTEL.append(dict(tp, copy=copy, x=sx, y=sy, w=tw, h=th, doors=doors))
            k += 1
    LEVELS.append({"name": "Отель Гильберта", "desc": "Бесконечные дормы: комнаты по номерам за блюспейс-сферой. Своя энергия и воздух.",
                   "kind": "hotel", "x": 4, "y": top, "w": cols * HOTEL_SLOT, "h": rows * HOTEL_SLOT})
    print("hotel:", len(tpls), "room templates x", HOTEL_COPIES, "=", len(HOTEL), "rooms, band at y", top)


stamp_hotel()

# ---------------------------------------------------------------- the holodeck programs (BM code/modules/holodeck)
# The program areas of CentCom.dmm (/area/holodeck/rec_center/<program>, 9 x 10 each, all within x 205-253, y 200-253)
# are laid into a band of their own; the console copies one into the station's holodeck (StationSim.Holodeck).
HOLO = []
HOLO_CROP = (204, 199, 254, 254)


def stamp_holodeck():
    global H
    x0, y0, x1, y1 = HOLO_CROP
    top = H + 8
    band = (y1 - y0 + 1) + 8
    for x in range(W):
        while len(TILES[x]) < top + band:
            TILES[x].append([])
        for y in range(H, top + band):
            TILES[x][y] = [(VOID_TURF, {}), (VOID_AREA, {})]
    H = top + band
    at = (4, top)
    stamp_level("_maps/map_files/generic/CentCom.dmm", HOLO_CROP, at)
    boxes = {}
    for x in range(at[0], at[0] + x1 - x0 + 1):
        for y in range(at[1], at[1] + y1 - y0 + 1):
            area = next((p for p, _ in TILES[x][y] if p.startswith("/area")), "")
            if area.startswith("/area/holodeck/rec_center/"):
                b = boxes.setdefault(area, [x, y, x, y])
                b[0], b[1], b[2], b[3] = min(b[0], x), min(b[1], y), max(b[2], x), max(b[3], y)
            elif not area.startswith("/area/holodeck"):
                TILES[x][y] = [(VOID_TURF, {}), (VOID_AREA, {})]   # only the programs, nothing of CentCom around them
    # the stash is not a place: no machines (igniters, mass drivers and consoles with ids of their own), no mobs, and the
    # void's area, so nothing of the station treats the programs as rooms
    for x in range(at[0], at[0] + x1 - x0 + 1):
        for y in range(at[1], at[1] + y1 - y0 + 1):
            TILES[x][y] = [o for o in TILES[x][y] if not o[0].startswith(("/obj/machinery", "/mob", "/area", "/obj/effect/landmark"))] + [(VOID_AREA, {})]
    for area, b in sorted(boxes.items()):
        HOLO.append({"id": area.split("/")[-1], "area": area, "x": b[0], "y": b[1], "w": b[2] - b[0] + 1, "h": b[3] - b[1] + 1})
    print("holodeck programs:", len(HOLO))


stamp_holodeck()


def expand_spawners(objs):
    """Structure spawners (windows) create their spawn_list at round start in DM; do it here."""
    out = []
    for p, ov in objs:
        if p.startswith("/obj/effect/spawner/structure"):
            for t in re.findall(r'/[\w/]+', db.var(p, "spawn_list") or ""):
                if "firedoor" not in t:
                    out.append((t, dict(ov)))
            continue
        out.append((p, ov))
    return out


expanded = 0
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import import_randoms
RANDOMS = import_randoms.Randoms(db, ROOT)
for _x in range(W):
    for _y in range(H):
        before = len(TILES[_x][_y])
        TILES[_x][_y] = RANDOMS.expand(expand_spawners(TILES[_x][_y]), _x, _y)
        expanded += len(TILES[_x][_y]) != before
print("expanded spawner tiles:", expanded, "loot rolled:", RANDOMS.rolled, "adult left out:", RANDOMS.dropped, "maintenance loot table:", len(RANDOMS.maint))

# ---------------------------------------------------------------- sprites

DIR_INDEX = {2: 0, 1: 1, 4: 2, 8: 3, 6: 4, 10: 5, 5: 6, 9: 7}
_dmi_cache = {}


def load_dmi(icon):
    if icon in _dmi_cache:
        return _dmi_cache[icon]
    path = os.path.join(ROOT, icon)
    res = None
    if os.path.isfile(path):
        try:
            im, w, h, states = dmi_reader.read_meta(path)
            res = (im.convert("RGBA"), w, h, {s["name"]: s for s in states})
        except Exception as e:
            print("bad dmi", icon, e)
    _dmi_cache[icon] = res
    return res


def frame_of(icon, state, direction=2):
    d = load_dmi(icon)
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


def frames_of(icon, state, direction=2):
    """All animation frames of a state for one direction (DMI order: frame by frame, directions inside)."""
    d = load_dmi(icon)
    if d is None or state not in d[3]:
        return []
    im, w, h, states = d
    s = states[state]
    di = DIR_INDEX.get(direction, 0)
    if di >= s["dirs"]:
        di = 0
    return [dmi_reader.frame(im, w, h, s["index"] + f * s["dirs"] + di) for f in range(s["frames"])]


def has_state(icon, state):
    d = load_dmi(icon)
    return d is not None and state in d[3]


class Atlas:
    """Packs sprites into 2048² sheets: 32×32 cells first, bigger sprites on shelves."""
    SIZE = 2048

    def __init__(self):
        self.sheets = []
        self.sprites = []          # (sheet, x, y, w, h)
        self.index = {}
        self.cursor = None

    def _new_sheet(self):
        self.sheets.append(Image.new("RGBA", (self.SIZE, self.SIZE)))
        self.cursor = [0, 0, 0]   # x, y, shelf height

    def add(self, key, image):
        if key in self.index:
            return self.index[key]
        if image is None:
            self.index[key] = -1
            return -1
        bbox = image.getbbox()
        if bbox is None:
            self.index[key] = -1
            return -1
        w, h = image.size
        if not self.sheets:
            self._new_sheet()
        x, y, shelf = self.cursor
        if x + w > self.SIZE:
            x, y, shelf = 0, y + shelf, 0
        if y + h > self.SIZE:
            self._new_sheet()
            x, y, shelf = 0, 0, 0
        self.sheets[-1].paste(image, (x, y))
        sid = len(self.sprites)
        self.sprites.append((len(self.sheets) - 1, x, y, w, h))
        self.cursor = [x + w, y, max(shelf, h)]
        self.index[key] = sid
        return sid


ATLAS = Atlas()

# ---------------------------------------------------------------- helpers

def s_(raw):
    return db.string(raw) if raw is not None else None


def var(t, name, overrides=None, default=None):
    if overrides and name in overrides:
        return overrides[name]
    return db.var(t, name, default)


def icon_of(t, ov):
    return s_(var(t, "icon", ov))


def state_of(t, ov):
    if t.startswith("/obj/structure/bookcase/random") and not (ov and "icon_state" in ov):
        return "book-2"     # BM bookcase update_icon_state: a loaded random shelf ("random_bookcase" is the map editor's)
    v = var(t, "icon_state", ov)
    return s_(v) if v is not None else ""


def num(t, name, ov, default=0.0):
    return db.number(var(t, name, ov), default)


SMOOTH_CORNERS = ((1, (0, 1), (-1, 0), (-1, 1), "n", "w", "nw"),
                  (2, (0, 1), (1, 0), (1, 1), "n", "e", "ne"),
                  (3, (0, -1), (-1, 0), (-1, -1), "s", "w", "sw"),
                  (4, (0, -1), (1, 0), (1, -1), "s", "e", "se"))


def smooth_image(icon, connected):
    """connected(dx, dy) -> bool. Builds the corner-smoothed tile from the 1-i..4-f states."""
    out = None
    for corner, v, h, d, vn, hn, dn in SMOOTH_CORNERS:
        cv, ch, cd = connected(*v), connected(*h), connected(*d)
        if cv and ch:
            suffix = "f" if cd else dn
        elif cv:
            suffix = vn
        elif ch:
            suffix = hn
        else:
            suffix = "i"
        img = frame_of(icon, "%d-%s" % (corner, suffix))
        if img is None:
            return None
        out = img.copy() if out is None else Image.alpha_composite(out, img)
    return out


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


def can_smooth(icon):
    return icon is not None and has_state(icon, "1-i") and has_state(icon, "4-f")


# ---------------------------------------------------------------- classification

DEPARTMENTS = [
    ("security", ("/area/security", "/area/brig", "/area/prison", "/area/ai_monitored/security")),
    ("command", ("/area/bridge", "/area/crew_quarters/heads", "/area/command", "/area/teleporter", "/area/ai_monitored/turret_protected", "/area/ai_monitored/command", "/area/ai_monitored/storage/eva", "/area/tcommsat")),
    ("robotics", ("/area/science/robotics", "/area/science/mechbay", "/area/assembly")),
    ("science", ("/area/science", "/area/toxins", "/area/research")),
    ("medical", ("/area/medical",)),
    ("engineering", ("/area/engine", "/area/engineering", "/area/construction", "/area/storage/tech", "/area/solar", "/area/maintenance/solars")),
    ("supply", ("/area/cargo", "/area/quartermaster", "/area/mining")),
    ("service", ("/area/service", "/area/crew_quarters/kitchen", "/area/crew_quarters/bar", "/area/hydroponics", "/area/janitor", "/area/chapel", "/area/library", "/area/crew_quarters/theatre", "/area/crew_quarters/cafeteria", "/area/service", "/area/lawoffice")),
    ("living", ("/area/crew_quarters", "/area/commons", "/area/holodeck")),
    ("maintenance", ("/area/maintenance",)),
    ("hallway", ("/area/hallway", "/area/storage", "/area/gateway", "/area/hydroponics/garden", "/area/router")),
    ("shuttle", ("/area/shuttle",)),
    ("space", ("/area/space", "/area/mine", "/area/lavaland")),
]
ROLES = [("kitchen", "/area/crew_quarters/kitchen"), ("bar", "/area/crew_quarters/bar"), ("cafeteria", "/area/crew_quarters/cafeteria"),
         ("kitchen", "/area/service/kitchen"), ("bar", "/area/service/bar"), ("cafeteria", "/area/service/cafeteria"),
         ("dorms", "/area/crew_quarters/dorms"), ("dorms", "/area/commons/dorms"), ("toilet", "/area/commons/toilet"),
         ("fitness", "/area/commons/fitness"), ("park", "/area/service/park"),
         ("brig", "/area/security/brig"), ("arrivals", "/area/hallway/secondary/entry"), ("bridge", "/area/command/bridge"),
         ("hydroponics", "/area/service/hydroponics"), ("medbay", "/area/medical/medbay"), ("rnd", "/area/science/research"),
         ("robotics", "/area/science/robotics"), ("cargo", "/area/cargo/storage"), ("engine", "/area/engineering/main"),
         ("security_office", "/area/security/office")]


def department(area):
    for dept, prefixes in DEPARTMENTS:
        if any(area == p or area.startswith(p + "/") for p in prefixes):
            return dept
    return "other"


def role(area):
    for r, p in ROLES:
        if area == p or area.startswith(p + "/"):
            return r
    return ""


# 18+ objects of the BM map never reach the station
MAP_ADULT = re.compile(r"(lewd|arous|aphro|crocin|dildo|buttplug|bdsm|vibrator|fleshlight|chastity|condom|kink|bondage|fetish|semen|lusty|genital)", re.I)
SKIP_PREFIXES = ("/obj/machinery/vending/kink", "/obj/structure/cable", "/obj/structure/disposalpipe",
                 "/obj/effect/spawner", "/obj/effect/mapping_helpers", "/obj/effect/landmark",
                 "/obj/machinery/door/firedoor/border_only", "/obj/machinery/door/firedoor/window",
                 "/obj/effect/baseturf_helper", "/obj/machinery/navbeacon", "/obj/docking_port",
                 "/mob/")
DECAL_PREFIXES = ("/obj/effect/turf_decal", "/obj/effect/decal")


def access_ids(raw):
    """list(ACCESS_X, ACCESS_Y) or "12;5" → access numbers."""
    ids = []
    for tok in re.findall(r'ACCESS_\w+|\d+', raw or ""):
        n = db.number(tok) if tok.startswith("ACCESS_") else int(tok)
        if n and n > 0:
            ids.append(int(n))
    return sorted(set(ids))


def access_list(t, ov):
    """Door access as DM sets it: req_access_txt from the map wins ("0" = none), otherwise the type's req_access list."""
    out = []
    for txt, lst in (("req_access_txt", "req_access"), ("req_one_access_txt", "req_one_access")):
        raw = s_(var(t, txt, ov))
        if raw and raw != "0":
            out.append(access_ids(raw))
        elif txt in ov:                       # the map explicitly cleared it
            out.append([])
        else:                                 # "0" is only the root default: the type's list decides
            out.append(access_ids(var(t, lst, ov)))
    return out


def layer_of(t, ov):
    return num(t, "layer", ov, 3.0)


def object_sprite(t, ov, direction):
    icon, state = icon_of(t, ov), state_of(t, ov)
    if not icon:
        return -1, 32, 32
    key = (icon, state, direction, t)
    img = frame_of(icon, state, direction)
    if img is None and state:
        img = frame_of(icon, "", direction)
    if img is None:
        return -1, 32, 32
    color = s_(var(t, "color", ov))
    alpha = num(t, "alpha", ov, 255)
    if (color and re.match(r'^#[0-9a-fA-F]{6}', color)) or alpha < 255:
        img = tint(img, color, alpha)
        key = key + (color, alpha)
    # Computer screens and keyboards are overlays in DM.
    if t.startswith("/obj/machinery/computer"):
        for v in ("icon_keyboard", "icon_screen"):
            ov_state = s_(var(t, v, ov))
            if ov_state:
                o = frame_of(icon, ov_state, direction)
                if o is not None and o.size == img.size:
                    img = Image.alpha_composite(img.copy(), o)
    return ATLAS.add(key, img), img.size[0], img.size[1]


# ---------------------------------------------------------------- conversion

def bbox():
    xs, ys = [], []
    for x in range(W):
        for y in range(H):
            objs = TILES[x][y]
            turf = next((p for p, _ in objs if p.startswith("/turf")), "")
            if turf == VOID_TURF:
                continue   # the void between levels does not stretch the map
            if not turf.startswith("/turf/open/space") or any(p.startswith("/obj/structure/lattice") for p, _ in objs):
                xs.append(x)
                ys.append(y)
    m = 3
    return max(0, min(xs) - m), max(0, min(ys) - m), min(W - 1, max(xs) + m), min(H - 1, max(ys) + m)


# ---------------------------------------------------------------- ghost roles (BM ghost_role_spawners.dm)
# Every sleeper, shell and egg a ghost can take on the maps (BM /obj/effect/mob_spawn with death = FALSE and roundstart =
# FALSE): what it is called, its story and rules (short_desc, flavour_text, important_info), the outfit (the spawner's
# own uniform / shoes / ... vars or its /datum/outfit), the species. Corpses (death = TRUE) stay out, and adult ones.
GHOST_ADULT = re.compile(r"(lewd|erp|lust|succub|incub|brothel|slave|breed|kink|bdsm)", re.I)
OUTFIT_SLOTS = {"uniform": "uniform", "suit": "suit", "shoes": "shoes", "gloves": "gloves", "ears": "ears", "glasses": "glasses",
                "mask": "mask", "head": "head", "belt": "belt", "back": "back", "id": "id", "r_pocket": "r_pocket", "l_pocket": "l_pocket"}


def collect_ghost_roles():
    out = []
    seen = set()
    for x in range(len(TILES)):
        col = TILES[x]
        for y in range(len(col)):
            for path, ov in col[y]:
                if not path.startswith("/obj/effect/mob_spawn") or "/corpse" in path:
                    continue
                if str(ov.get("death", db.var(path, "death") or "TRUE")).strip().upper() not in ("FALSE", "0"):
                    continue
                if str(ov.get("roundstart", db.var(path, "roundstart") or "TRUE")).strip().upper() not in ("FALSE", "0"):
                    continue
                def v(name):
                    r = ov.get(name, db.var(path, name))
                    return (s_(r) or "") if r is not None else ""
                name = v("job_description") or v("mob_name") or v("name") or path.split("/")[-1]
                text = " ".join([name, v("short_desc"), v("flavour_text"), v("assignedrole")])
                if GHOST_ADULT.search(text) or "ghostrole_hermit" in seen and path.endswith("/hermit"):
                    continue
                outfit = {}
                otype = (ov.get("outfit") or db.var(path, "outfit") or "").strip()
                if otype.startswith("/datum/outfit"):
                    for sl in OUTFIT_SLOTS:
                        r = db.var(otype, sl)
                        if r and str(r).strip().startswith("/obj/item"):
                            outfit[OUTFIT_SLOTS[sl]] = str(r).strip()
                for sl in OUTFIT_SLOTS:
                    r = ov.get(sl, db.var(path, sl))
                    if r and str(r).strip().startswith("/obj/item"):
                        outfit[OUTFIT_SLOTS[sl]] = str(r).strip()
                species = str(ov.get("mob_species", db.var(path, "mob_species") or "")).strip()
                mtype = str(ov.get("mob_type", db.var(path, "mob_type") or "")).strip()
                lx, ly = x - X0, y - Y0
                if lx < 0 or ly < 0:
                    continue
                out.append({"type": path, "x": lx, "y": ly, "name": name, "short": v("short_desc"), "flavour": v("flavour_text"),
                            "important": v("important_info"), "role": v("assignedrole"), "species": species.split("/")[-1] if species else "",
                            "mob": mtype, "slots": list(outfit.keys()), "items": list(outfit.values()),
                            "uses": int(db.number(ov.get("uses", db.var(path, "uses")), 1))})
                seen.add(path)
    print("ghost roles", len(out), ", ".join(sorted(set(r["name"] for r in out)))[:600])
    return out


X0, Y0, X1, Y1 = bbox()
OW, OH = X1 - X0 + 1, Y1 - Y0 + 1
print("cropped to", OW, "x", OH, "offset", X0, Y0)


def tile(x, y):
    if 0 <= x < W and 0 <= y < H:
        return TILES[x][y]
    return []


def turf_of(x, y):
    for p, ov in tile(x, y):
        if p.startswith("/turf"):
            return p, ov
    return "/turf/open/space", {}


def smooth_group(t, icon):
    if t.startswith("/turf/closed/wall") or t.startswith("/obj/structure/falsewall"):
        return "wall"
    if t.startswith("/obj/structure/window") and "fulltile" in t:
        return "window"
    return icon


def groups_at(x, y):
    g = set()
    for p, ov in tile(x, y):
        if p.startswith("/area"):
            continue
        icon = icon_of(p, ov)
        if can_smooth(icon) or p.startswith("/turf/closed/wall"):
            g.add(smooth_group(p, icon))
        if p.startswith("/turf/closed/wall"):
            g.add("window")  # fulltile windows connect to walls
    return g


MACHINES = [
    ("medipen_refiller", "/obj/machinery/medipen_refiller"), ("holodeck", "/obj/machinery/computer/holodeck"),
    ("pool_controller", "/obj/machinery/pool/controller"), ("pool_drain", "/obj/machinery/pool/drain"), ("pool_filter", "/obj/machinery/pool/filter"),
    ("cryo_console", "/obj/machinery/computer/cryopod"), ("cryopod", "/obj/machinery/cryopod"), ("ai_slipper", "/obj/machinery/ai_slipper"), ("color_mate", "/obj/machinery/gear_painter"),
    ("dna_console", "/obj/machinery/computer/scan_consolenew"), ("dna_scanner", "/obj/machinery/dna_scannernew"),
    ("rnd_console", "/obj/machinery/computer/rdconsole"), ("rd_server", "/obj/machinery/rnd/server"),
    ("protolathe", "/obj/machinery/rnd/production/protolathe"), ("imprinter", "/obj/machinery/rnd/production/circuit_imprinter"),
    ("analyzer", "/obj/machinery/rnd/destructive_analyzer"), ("autolathe", "/obj/machinery/autolathe"),
    ("mechfab", "/obj/machinery/mecha_part_fabricator"), ("security_records", "/obj/machinery/computer/secure_data"),
    ("security_records", "/obj/machinery/computer/records/security"), ("crew_monitor", "/obj/machinery/computer/crew"),
    ("med_records", "/obj/machinery/computer/med_data"), ("cargo", "/obj/machinery/computer/cargo"),
    ("comms", "/obj/machinery/computer/communications"), ("id_console", "/obj/machinery/computer/card"),
    ("robotics", "/obj/machinery/computer/robotics"), ("mech_console", "/obj/machinery/computer/mecha"),
    ("power_monitor", "/obj/machinery/computer/monitor"), ("atmos_console", "/obj/machinery/computer/atmos_control"),
    ("camera_console", "/obj/machinery/computer/security"), ("apc", "/obj/machinery/power/apc"), ("smes", "/obj/machinery/power/smes"),
    ("supermatter", "/obj/machinery/power/supermatter_crystal"), ("emitter", "/obj/machinery/power/emitter"),
    ("generator", "/obj/machinery/power/port_gen"), ("solar_control", "/obj/machinery/power/solar_control"),
    ("solar", "/obj/machinery/power/solar"), ("solar", "/obj/machinery/power/tracker"),
    ("collector", "/obj/machinery/power/rad_collector"),
    ("conveyor", "/obj/machinery/conveyor"), ("lever", "/obj/machinery/conveyor_switch"),
    ("ext_cabinet", "/obj/structure/extinguisher_cabinet"), ("disposal", "/obj/machinery/disposal/bin"),
    ("disposal_out", "/obj/structure/disposaloutlet"), ("watertank", "/obj/structure/reagent_dispensers/watertank"),
    ("fueltank", "/obj/structure/reagent_dispensers/fueltank"), ("shower", "/obj/machinery/shower"), ("sink", "/obj/structure/sink"),
    ("status_display", "/obj/machinery/status_display"), ("requests", "/obj/machinery/requests_console"),
    ("newscaster", "/obj/machinery/newscaster"), ("heater", "/obj/machinery/space_heater"), ("meter", "/obj/machinery/meter"),
    ("morgue", "/obj/structure/bodycontainer/morgue"),
    ("pump", "/obj/machinery/atmospherics/components/binary/pump"), ("pump", "/obj/machinery/atmospherics/components/binary/volume_pump"),
    ("pump", "/obj/machinery/atmospherics/components/binary/passive_gate"), ("valve", "/obj/machinery/atmospherics/components/binary/valve"),
    ("filter", "/obj/machinery/atmospherics/components/trinary/filter"), ("mixer", "/obj/machinery/atmospherics/components/trinary/mixer"),
    ("injector", "/obj/machinery/atmospherics/components/unary/outlet_injector"),
    ("connector", "/obj/machinery/atmospherics/components/unary/portables_connector"),
    ("thermo", "/obj/machinery/atmospherics/components/unary/thermomachine"), ("miner", "/obj/machinery/atmospherics/miner"),
    ("gas_tank", "/obj/machinery/atmospherics/components/unary/tank"),
    ("vent", "/obj/machinery/atmospherics/components/unary/vent_pump"), ("scrubber", "/obj/machinery/atmospherics/components/unary/vent_scrubber"),
    ("air_alarm", "/obj/machinery/airalarm"), ("fire_alarm", "/obj/machinery/firealarm"),
    ("canister", "/obj/machinery/portable_atmospherics/canister"), ("vending", "/obj/machinery/vending"),
    ("recharge_station", "/obj/machinery/recharge_station"), ("mech_bay", "/obj/machinery/mech_bay_recharge_port"),
    ("cell_charger", "/obj/machinery/cell_charger"), ("recharger", "/obj/machinery/recharger"),
    ("camera", "/obj/machinery/camera"), ("sleeper", "/obj/machinery/sleeper"), ("cryo", "/obj/machinery/atmospherics/components/unary/cryo_cell"),
    ("chem_dispenser", "/obj/machinery/chem_dispenser"), ("microwave", "/obj/machinery/microwave"), ("grill", "/obj/machinery/grill"),
    ("hydro_tray", "/obj/machinery/hydroponics"), ("ore_silo", "/obj/machinery/ore_silo"), ("holopad", "/obj/machinery/holopad"),
    ("teleporter", "/obj/machinery/teleport"), ("gravity", "/obj/machinery/gravity_generator"), ("light_switch", "/obj/machinery/light_switch"),
    ("closet", "/obj/structure/closet"), ("rack", "/obj/structure/rack"),
    ("suit_storage", "/obj/machinery/suit_storage_unit"), ("door_button", "/obj/machinery/button/door"), ("brig_timer", "/obj/machinery/door_timer"),
    ("flasher_button", "/obj/machinery/button/flasher"), ("flasher", "/obj/machinery/flasher"),
    ("pscrubber", "/obj/machinery/portable_atmospherics/scrubber"), ("ppump", "/obj/machinery/portable_atmospherics/pump"),
    ("curtain", "/obj/structure/curtain"), ("filing", "/obj/structure/filingcabinet"),
    ("keycard", "/obj/machinery/keycard_auth"),
    ("station_alert", "/obj/machinery/computer/station_alert"), ("atmos_alert", "/obj/machinery/computer/atmos_alert"),
    ("slot_machine", "/obj/machinery/computer/slot_machine"), ("operating", "/obj/machinery/computer/operating"),
    ("apc_control", "/obj/machinery/computer/apc_control"), ("arcade", "/obj/machinery/computer/arcade/battle"),
    ("tele_console", "/obj/machinery/computer/teleporter"), ("bank_machine", "/obj/machinery/computer/bank_machine"),
    ("prisoner", "/obj/machinery/computer/prisoner/management"), ("toilet", "/obj/structure/toilet"),
    ("linen_bin", "/obj/structure/bedsheetbin"), ("bounty", "/obj/machinery/computer/bounty"),
    ("bookcase", "/obj/structure/bookcase"), ("bookbinder", "/obj/machinery/bookbinder"),
    ("satellite", "/obj/machinery/satellite"), ("biogen", "/obj/machinery/biogenerator"),
    ("stacker", "/obj/machinery/mineral/stacking_machine"), ("smartfridge", "/obj/machinery/smartfridge"),
    ("deepfryer", "/obj/machinery/deepfryer"), ("washer", "/obj/machinery/washing_machine"),
    ("recycler", "/obj/machinery/recycler"), ("sparker", "/obj/machinery/sparker"), ("ignition_button", "/obj/machinery/button/ignition"),
    ("massdriver", "/obj/machinery/mass_driver"), ("massdriver_button", "/obj/machinery/button/massdriver"),
    ("turret", "/obj/machinery/porta_turret"), ("turret_control", "/obj/machinery/turretid"),
    ("defib_mount", "/obj/machinery/defibrillator_mount"), ("shieldwallgen", "/obj/machinery/shieldwallgen"),
    ("civ_bounty", "/obj/machinery/computer/piratepad_control/civilian"), ("civ_pad", "/obj/machinery/piratepad/civilian"),
    ("plate_press", "/obj/machinery/plate_press"), ("protolathe", "/obj/machinery/rnd/production/techfab"),
    ("tank_dispenser", "/obj/structure/tank_dispenser"), ("reagent_tank", "/obj/structure/reagent_dispensers"),
    ("loot_pile", "/obj/structure/loot_pile"), ("mirror", "/obj/structure/mirror"),
    ("noticeboard", "/obj/structure/noticeboard"), ("desk_bell", "/obj/structure/desk_bell"),
    ("janicart", "/obj/structure/janitorialcart"), ("piano", "/obj/structure/musician"),
    ("displaycase", "/obj/structure/displaycase/"), ("displaycase", "/obj/structure/displaycase"), ("sat_control", "/obj/machinery/computer/sat_control"),
]


def seat_over(p, ov, direction):
    """BM chairs draw part of themselves over whoever is buckled in (ABOVE_MOB_LAYER): the "behind" overlay, the
    armrests of comfy chairs, sofas and pews (chair.dm GetArmrest, sofa.dm "[icon_state]_armrest")."""
    icon = icon_of(p, ov)
    if not icon:
        return -1
    base = state_of(p, ov) or ""
    names = []
    behind = s_(var(p, "behind", ov))
    if behind:
        names.append(behind)
    names.append(base + "_armrest")
    if p.startswith("/obj/structure/chair/comfy/plywood"):
        names.append("plywood_chair_armrest")
    elif p.startswith("/obj/structure/chair/comfy/shuttle"):
        names.append("shuttle_chair_armrest")
    elif p.startswith("/obj/structure/chair/comfy"):
        names.append("comfychair_armrest")
    if "pew" in p:
        names += ["pewend_left_armrest" if "left" in p else "pewend_right_armrest"]
    for n in names:
        if frame_of(icon, n, direction) is not None:
            return state_sprite(p, ov, direction, n)
    return -1


def state_sprite(p, ov, direction, st):
    """The object drawn in another icon_state (with its mapped colour and alpha)."""
    o = dict(ov)
    o["icon_state"] = '"%s"' % st
    return object_sprite(p, o, direction)[0]


def curtain_state(p, ov, opened):
    """modular_splurt bathroom.dm: icon_state is "curtain_open"; closed is the same with "open" → "closed"."""
    base = state_of(p, ov) or "curtain_open"
    if "open" not in base:
        base = base + "_open"
    return base if opened else base.replace("open", "closed")


def second_sprite(cls, p, ov, direction):
    """The other look of a toggling object: curtain_open, a filing cabinet's "-open" drawer, auth_on."""
    if cls == "closet":
        return ATLAS.add(("closet", p, "open"), closet_sprites(p, ov, direction)[1])
    if cls == "curtain":
        return state_sprite(p, ov, direction, curtain_state(p, ov, True))
    if cls == "filing":
        return state_sprite(p, ov, direction, (state_of(p, ov) or "filingcabinet") + "-open")
    if cls == "keycard":
        return state_sprite(p, ov, direction, "auth_on")
    if cls == "linen_bin":                                # bedsheet_bin.dm: linenbin-empty
        return state_sprite(p, ov, direction, "linenbin-empty")
    if cls == "toilet":                                   # watercloset.dm: toilet[open][cistern], the lid up
        return state_sprite(p, ov, direction, "toilet10")
    return -1


def machine_class(p):
    if p == "/obj/machinery/computer/arcade":     # BM random arcade cabinet: the battle arcade here
        return "arcade"
    for cls, prefix in MACHINES:
        if p == prefix or p.startswith(prefix + "/"):
            return cls
    return None


def resolve_string(raw, depth=0):
    if raw is None or depth > 6:
        return None
    s = s_(raw)
    if s is not None:
        return s
    return resolve_string(db.defines.get(raw.strip()), depth + 1)


def light_of(p, ov):
    if p.startswith("/obj/machinery/light") and not p.startswith(("/obj/machinery/light_switch", "/obj/machinery/light/built")):
        rng = num(p, "brightness", ov, 6)
        color = resolve_string(var(p, "bulb_colour", ov)) or "#ffffff"
        return {"range": rng, "color": color, "power": num(p, "bulb_power", ov, 1), "fixture": True}
    rng = num(p, "light_range", ov, 0)
    if rng and rng > 0:
        color = resolve_string(var(p, "light_color", ov)) or "#ffffff"
        return {"range": rng, "color": color, "power": num(p, "light_power", ov, 1), "fixture": False}
    return None


def _scan_populate():
    """closet type → (items created in PopulateContents, calls ..()) from the DM sources."""
    out = {}
    head = re.compile(r'^(/obj/(?:structure/closet|machinery/suit_storage_unit)[\w/]*)/PopulateContents\(\)')
    for base in ("code", "modular_bluemoon", "modular_citadel", "modular_splurt", "modular_sand"):
        root = os.path.join(ROOT, base)
        for dirpath, _, files in os.walk(root):
            for fn in files:
                if not fn.endswith(".dm"):
                    continue
                lines = open(os.path.join(dirpath, fn), encoding="utf-8", errors="replace").read().split("\n")
                for i, line in enumerate(lines):
                    m = head.match(line)
                    if not m:
                        continue
                    items, parent = [], False
                    for body in lines[i + 1:]:
                        if body.strip() and not body.startswith(("\t", " ")):
                            break
                        if "..()" in body:
                            parent = True
                        rep_n = re.search(r'for\s*\(var/\w+\s+in\s+1\s+to\s+(\d+)\)', body)
                        for path in re.findall(r'new\s+(/obj/item[\w/]*)', body):
                            items.extend([path] * (int(rep_n.group(1)) if rep_n else 1))
                    out[m.group(1)] = (items, parent)
    return out


POPULATE = _scan_populate()
print("closet types with contents:", len(POPULATE))


def fridge_contents(p):
    """BM smartfridge initial_contents: list(/type = n, ...) into n entries each (a bare type is one)."""
    out = []
    for path, n in re.findall(r"(/obj/item/[\w/]+)\s*(?:=\s*(\d+))?", var(p, "initial_contents") or ""):
        out.extend([path] * int(n or 1))
    return out[:60]


def closet_contents(p):
    """Walk up the type tree like DM: a PopulateContents that calls ..() also gets the parent's items."""
    items, t2 = [], p
    while t2 and t2.count("/") >= 3:
        if t2 in POPULATE:
            own, parent = POPULATE[t2]
            items.extend(own)
            if not parent:
                break
        t2 = t2.rsplit("/", 1)[0]
    if p.startswith("/obj/machinery/suit_storage_unit"):
        for v in ("suit_type", "helmet_type", "mask_type", "storage_type"):
            path = var(p, v)
            if path and path.startswith("/obj/item"):
                items.append(path.strip())
    return items[:24]


def closet_sprites(p, ov, direction):
    """A DM closet is its base state plus a door overlay: "<door>_door" when closed, "<door>_open" when open."""
    icon, base = icon_of(p, ov), state_of(p, ov)
    door = s_(var(p, "icon_door", ov)) or base
    body = frame_of(icon, base, direction) if icon else None
    if body is None:
        return None, None
    if p.startswith("/obj/structure/closet/crate"):
        # BM crate update_icon_state: icon_state + "open" (no door overlay)
        opened = frame_of(icon, base + "open", direction)
        return body, (opened if opened is not None else body)
    out = []
    # BM closet_update_overlays: shut, "[icon_door || icon_state]_door"; open, "[icon_state]_open" (the door's
    # own "_open" only when the state has none)
    for names in ((door + "_door",), (base + "_open", door + "_open")):
        over = None
        for n in names:
            over = frame_of(icon, n, direction)
            if over is not None:
                break
        out.append(Image.alpha_composite(body.copy(), over) if over is not None and over.size == body.size else body)
    return out[0], out[1]


def closet_body(p, ov, direction):
    """The closet without its door overlay: what BM shows under the swinging door (closet_update_overlays skips the
    door while is_animating_door)."""
    icon, base = icon_of(p, ov), state_of(p, ov)
    return frame_of(icon, base, direction) if icon else None


def products_of(p, ov):
    """Vending stock from the type: products + premium (contraband stays hidden); BM vendors list theirs by
    product_categories (modular_bluemoon vending overrides)."""
    out = []
    for v in ("products", "premium", "product_categories"):
        for path, amount in re.findall(r'(/obj/item[\w/]*)\s*=\s*(\d+)', var(p, v, ov) or ""):
            out.append({"type": path, "amount": int(amount)})
    return out


def id_of(p, ov):
    if p.startswith("/obj/structure/reagent_dispensers"):   # "reagent_id;tank_volume" for StationSim.Dispensers
        rid = (var(p, "reagent_id", ov) or "").strip()
        return "%s;%g" % (rid if rid.startswith("/datum/reagent") else "none", num(p, "tank_volume", ov, 1000) or 1000)
    if p.startswith("/obj/machinery/mineral/"):   # mining machines: "input_dir,output_dir" (BM defaults EAST, WEST)
        return "%d,%d" % (int(num(p, "input_dir", ov, 4) or 4), int(num(p, "output_dir", ov, 8) or 8))
    raw = var(p, "id", ov)
    if raw is None:
        return ""
    s = s_(raw)
    s = s if s is not None else raw.strip()
    return "" if s in ("null", "None") else s


def door_entry(p, ov, x, y, name, direction):
    """Airlocks, windoors, multi-tile airlocks, blast doors and shutters, with their opening animation."""
    icon = icon_of(p, ov)
    acc = access_list(p, ov)
    windoor = p.startswith("/obj/machinery/door/window")
    pod = p.startswith("/obj/machinery/door/poddoor")
    fire = p.startswith("/obj/machinery/door/firedoor")   # firelocks: door_closed / door_open / door_opening, open at round start
    multi = p.startswith("/obj/machinery/door/airlock/multi_tile")
    glass = num(p, "glass", ov, 0) > 0 or "glass" in p
    if fire:
        closed, opened = frame_of(icon, "door_closed", direction), frame_of(icon, "door_open", direction)
        anim = frames_of(icon, "door_opening", direction)
    elif windoor:
        st = state_of(p, ov) or "left"
        st = st[:-4] if st.endswith("open") else st
        closed, opened = frame_of(icon, st, direction), frame_of(icon, st + "open", direction)
        anim = frames_of(icon, st + "opening", direction)
    else:
        closed, opened = frame_of(icon, "closed", direction), frame_of(icon, "open", direction)
        anim = frames_of(icon, "opening", direction)
        if closed is not None and not glass and not pod:
            fill = frame_of(icon, "fill_closed", direction)
            if fill is not None:
                closed = Image.alpha_composite(closed.copy(), fill)
            fills = frames_of(icon, "fill_opening", direction)
            if len(fills) == len(anim):
                anim = [Image.alpha_composite(a.copy(), f) for a, f in zip(anim, fills)]
    if len(anim) > 8:                       # shutters have 27 frames; 8 are plenty
        anim = [anim[int(i * len(anim) / 8)] for i in range(8)]
    key = ("door", icon, glass, direction, windoor, p if (pod or fire) else "")
    span = (0, 0)
    if multi:
        span = (1, 0) if direction in (1, 2) else (0, 1)   # the filler tile: EAST of a N/S door, NORTH of an E/W door
    return {"x": x, "y": y, "name": name, "type": p,
            "kind": "firelock" if fire else "windoor" if windoor else ("shutter" if pod else "airlock"),
            "closed": ATLAS.add(key + ("closed",), closed), "open": ATLAS.add(key + ("open",), opened),
            "anim": [ATLAS.add(key + ("opening", i), a) for i, a in enumerate(anim)],
            "access": acc[0], "oneAccess": acc[1], "windoor": windoor, "dir": direction,
            "startOpen": bool((pod or fire) and num(p, "density", ov, 1) == 0),
            "id": id_of(p, ov), "spanX": span[0], "spanY": span[1]}


items, machines, lights = [], [], []
turf_kind = [0] * (OW * OH)
turf_sprite = [-1] * (OW * OH)
# Runtime wall smoothing (BM smooth_icon on every change): every smoothing wall icon gets the sprite for each of the 256
# combinations of its 8 neighbours; turfSmooth says which set a wall tile uses.
N8 = ((-1, 1), (0, 1), (1, 1), (-1, 0), (1, 0), (-1, -1), (0, -1), (1, -1))
turf_smooth = [-1] * (OW * OH)
SMOOTH_SET_IDS = {}
smooth_sets = []


def smooth_set(icon):
    if icon in SMOOTH_SET_IDS:
        return SMOOTH_SET_IDS[icon]
    sprites = []
    for mask in range(256):
        conn = {N8[k]: bool(mask >> k & 1) for k in range(8)}
        conn[(0, 0)] = True
        for ddx, ddy in ((-1, 1), (1, 1), (-1, -1), (1, -1)):   # a diagonal only shows when both sides beside it connect
            conn[(ddx, ddy)] = conn[(ddx, ddy)] and conn[(ddx, 0)] and conn[(0, ddy)]
        img = smooth_image(icon, lambda dx, dy: conn[(dx, dy)])
        key = ("smooth", icon, tuple(conn[(dx, dy)] for dx in (-1, 0, 1) for dy in (-1, 0, 1)))
        sprites.append(ATLAS.add(key, img) if img is not None else -1)
    SMOOTH_SET_IDS[icon] = len(smooth_sets)
    smooth_sets.append({"icon": icon, "sprites": sprites})
    return SMOOTH_SET_IDS[icon]
area_index = [0] * (OW * OH)
areas, area_ids = [], {}
objects, doors, spawns, latejoin = [], [], [], []
cables, terminals, plating = [], [], []
# BM turf footstep var (code/__DEFINES/footsteps.dm) -> the families STARFORGE plays (StationSim.Footsteps)
STEP_FAMILY = {"FOOTSTEP_WOOD": "wood", "FOOTSTEP_CARPET": "carpet", "FOOTSTEP_GRASS": "grass", "FOOTSTEP_SAND": "sand",
               "FOOTSTEP_WATER": "water", "FOOTSTEP_LAVA": "lava", "FOOTSTEP_CATWALK": "catwalk", "FOOTSTEP_PLATING": "plating"}
STEPS = {}
pipes, tank_turfs, disposals = [], [], []                   # atmospherics: pipes with their node directions and layer, tank chambers' gas
CARD = (1, 2, 4, 8)


def pipe_layer(p, ov):
    for n in (1, 2, 3):
        if p.endswith("/layer%d" % n):
            return n
    return int(num(p, "piping_layer", ov, 2))


def pipe_dirs(p, d):
    """BM SetInitDirections: node directions as a DM dir bitmask."""
    if "/pipe/manifold4w" in p or "/manifold4w/" in p:
        return 15
    if "/pipe/manifold" in p or "heat_exchanging/manifold" in p:
        return 15 & ~d
    if "/pipe/layer_manifold" in p:
        return 3 if d in (1, 2) else 12
    if d in (5, 6, 9, 10):
        return d
    return 3 if d in (1, 2) else 12


CCW = {1: 8, 8: 2, 2: 4, 4: 1}   # DM turn(dir, 90)
CW = {1: 4, 4: 2, 2: 8, 8: 1}    # DM turn(dir, -90)


def disposal_entry(p, ov, x, y):
    """BM disposalpipe/Initialize: dpdir from dir and initialize_dirs (LEFT = turn 90, RIGHT = turn -90, FLIP = 180),
    a bent (diagonal) pipe keeps its dir as the mask. Kind: segment, junction, trunk, sort (mail tags) or wrap."""
    d = int(num(p, "dir", ov, 2))
    if d not in (1, 2, 4, 8, 5, 6, 9, 10):
        d = 2
    if "/broken" in p:
        return None
    if "/trunk" in p:
        kind, flags = "trunk", 0
    elif "/sorting/wrap" in p:
        kind, flags = "wrap", (1 | 4) if p.endswith("/flip") else (2 | 4)
    elif "/sorting" in p:
        kind, flags = "sort", (1 | 4) if p.endswith("/flip") else (2 | 4)
    elif "/yjunction" in p:
        kind, flags = "junction", 1 | 2
    elif "/junction" in p:
        kind, flags = "junction", (1 | 4) if p.endswith("/flip") else (2 | 4)
    else:
        kind, flags = "segment", 4
    if d in (5, 6, 9, 10):
        dp = d
    else:
        dp = d
        if flags & 1:
            dp |= CCW[d]
        if flags & 2:
            dp |= CW[d]
        if flags & 4:
            dp |= {1: 2, 2: 1, 4: 8, 8: 4}[d]
    tags = []
    raw = var(p, "sortTypes", ov) or ""
    tags += [int(n) for n in re.findall(r"\d+", raw)]
    st = var(p, "sortType", ov) or ""
    tags += [int(n) for n in re.findall(r"\d+", str(st)) if int(n) not in tags]
    return {"x": x, "y": y, "kind": kind, "dir": d, "dirs": dp, "tags": tags if kind == "sort" else []}


def gas_mix(raw):
    """BM initial_gas_mix string "o2=2644;n2=10580;TEMP=293.15" (or a define) into moles."""
    s = resolve_string(raw) or ""
    out = {"o2": 0.0, "n2": 0.0, "co2": 0.0, "pl": 0.0, "temp": 293.15}
    keys = {"o2": "o2", "n2": "n2", "co2": "co2", "plasma": "pl", "n2o": "n2", "TEMP": "temp"}
    for part in s.split(";"):
        if "=" in part:
            k, v = part.split("=", 1)
            k = k.strip()
            try:
                val = float(v)
            except ValueError:
                continue
            if k in keys:
                out[keys[k]] = val if keys[k] == "temp" else out[keys[k]] + val
    return out      # power network (BM /obj/structure/cable d1-d2, /obj/machinery/power/terminal)
TURF_SPACE, TURF_FLOOR, TURF_WALL = 0, 1, 2

for x in range(X0, X1 + 1):
    for y in range(Y0, Y1 + 1):
        i = (x - X0) + (y - Y0) * OW
        objs = tile(x, y)
        t, tov = turf_of(x, y)
        area = next((p for p, _ in objs if p.startswith("/area")), "/area/space")
        if area not in area_ids:
            area_ids[area] = len(areas)
            if area in STARFORGE_AREAS:
                nm, dp, pw_ = STARFORGE_AREAS[area]
                areas.append({"path": area, "name": nm, "department": dp, "role": "", "power": pw_})
            else:
                areas.append({"path": area, "name": s_(db.var(area, "name")) or area.split("/")[-1],
                              "department": department(area), "role": role(area),
                              # 0: powered by an APC, 1: needs no power, 2: never powered (space)
                              "power": 2 if num(area, "always_unpowered", {}, 0) > 0 else (1 if num(area, "requires_power", {}, 1) == 0 else 0)})
        area_index[i] = area_ids[area]

        if t == VOID_TURF:
            turf_kind[i] = TURF_WALL   # the void between levels: a wall nothing can break, drawn as nothing
            turf_sprite[i] = -1
            continue
        if t.startswith("/turf/open/pool"):
            POOL_CELLS.append(i)
        if t.startswith("/turf/open/space"):
            turf_kind[i] = TURF_SPACE
        else:
            turf_kind[i] = TURF_WALL if t.startswith("/turf/closed") else TURF_FLOOR
            if t.startswith("/turf/open/floor/engine/"):
                mix = gas_mix(db.var(t, "initial_gas_mix"))
                mix["i"] = i
                tank_turfs.append(mix)
            if t.startswith(("/turf/open/floor/plating", "/turf/open/floor/engine")) or t == "/turf/open/floor":
                plating.append(i)     # bare floor: cables and pipes under it are visible
            fam = STEP_FAMILY.get(str(db.var(t, "footstep") or "").strip())
            if fam and fam != "plating" and turf_kind[i] == TURF_FLOOR:
                STEPS.setdefault(fam, []).append(i)
            icon, state = icon_of(t, tov), state_of(t, tov)
            img = None
            if can_smooth(icon):
                grp = smooth_group(t, icon)
                img = smooth_image(icon, lambda dx, dy: grp in groups_at(x + dx, y + dy))
                key = ("smooth", icon, tuple(grp in groups_at(x + dx, y + dy) for dx in (-1, 0, 1) for dy in (-1, 0, 1)))
                if img is not None and turf_kind[i] == TURF_WALL:
                    turf_smooth[i] = smooth_set(icon)
            else:
                key = (icon, state, num(t, "dir", tov, 2))
            if img is None:
                img = frame_of(icon, state, int(num(t, "dir", tov, 2))) if icon else None
                key = (icon, state, num(t, "dir", tov, 2))
            turf_sprite[i] = ATLAS.add(key, img)

        for p, ov in objs:
            if p.startswith("/turf") or p.startswith("/area"):
                continue
            if p.startswith("/obj/effect/landmark/start") and SPACE_TOP is not None and y >= SPACE_TOP:
                continue   # the outpost's own staff spawns: the shift starts on the station
            if p.startswith("/obj/effect/landmark/start"):
                job = s_(db.var(p, "name")) or p.split("/")[-1]
                spawns.append({"job": job, "x": x - X0, "y": y - Y0})
                continue
            if p.startswith("/obj/effect/landmark/latejoin") or p.startswith("/obj/effect/landmark/start/new_player"):
                latejoin.append({"x": x - X0, "y": y - Y0})
                continue
            if p.startswith("/obj/structure/cable"):
                st = s_(var(p, "icon_state", ov)) or "0-1"
                if "-" in st:
                    a, b = st.split("-", 1)
                    try:
                        d1, d2 = sorted((int(a), int(b)))
                        cables.append({"x": x - X0, "y": y - Y0, "d1": d1, "d2": d2, "color": s_(var(p, "cable_color", ov)) or "red"})
                    except ValueError:
                        pass
                continue
            if p.startswith("/obj/machinery/atmospherics/pipe"):
                d = int(num(p, "dir", ov, 2))
                kind = "he" if "heat_exchanging" in p else "layer" if "layer_manifold" in p else "pipe"
                color = "supply" if "/supply" in p else "scrubbers" if "/scrubbers" in p else (p.split("/")[6] if len(p.split("/")) > 6 and kind == "pipe" else "")
                pipes.append({"x": x - X0, "y": y - Y0, "dirs": pipe_dirs(p, d), "layer": pipe_layer(p, ov), "kind": kind,
                              "color": color, "visible": "/visible" in p})
                continue
            if p.startswith("/obj/structure/disposalpipe"):
                dp = disposal_entry(p, ov, x - X0, y - Y0)
                if dp:
                    disposals.append(dp)
                continue
            if p.startswith("/obj/machinery/power/terminal"):
                terminals.append({"x": x - X0, "y": y - Y0, "dir": int(num(p, "dir", ov, 2))})
                continue
            if p.startswith(SKIP_PREFIXES) or MAP_ADULT.search(p):
                continue
            if p.startswith("/obj/effect") and not p.startswith(DECAL_PREFIXES):
                continue
            direction = int(num(p, "dir", ov, 2))
            px, py = num(p, "pixel_x", ov, 0), num(p, "pixel_y", ov, 0)
            name = s_(var(p, "name", ov)) or p.split("/")[-1]
            if p.startswith("/obj/structure/bookcase/random/adult"):
                name = "bookcase"
            if p.startswith(("/obj/machinery/door/airlock", "/obj/machinery/door/window", "/obj/machinery/door/poddoor", "/obj/machinery/door/firedoor")):
                doors.append(door_entry(p, ov, x - X0, y - Y0, name, direction))
                # BM cyclelink_helper on the airlock's tile: the airlock pair (inner/outer) never stands open together
                for hp, hov in objs:
                    if hp.startswith("/obj/effect/mapping_helpers/airlock/cyclelink_helper") and p.startswith("/obj/machinery/door/airlock"):
                        doors[-1]["cycleDir"] = int(num(hp, "dir", hov, 2))
                continue
            if p.startswith("/obj/machinery/door/password"):
                continue
            if p.startswith("/obj/item"):
                items.append({"type": p, "x": x - X0, "y": y - Y0, "px": px, "py": py, "dir": direction})
                continue
            light = light_of(p, ov)
            if light:
                light.update({"x": x - X0, "y": y - Y0, "dir": direction})
                lights.append(light)
            icon = icon_of(p, ov)
            if p.startswith(DECAL_PREFIXES):
                sid, w, h = object_sprite(p, ov, direction)
                if sid >= 0:
                    objects.append({"x": x - X0, "y": y - Y0, "s": sid, "px": px, "py": py, "layer": min(2.4, num(p, "layer", ov, 2.03)), "dense": False,
                                    "kind": "decal", "type": p, "name": name})
                continue
            if can_smooth(icon):
                grp = smooth_group(p, icon)
                img = smooth_image(icon, lambda dx, dy: grp in groups_at(x + dx, y + dy))
                key = ("smooth", icon, p, tuple(grp in groups_at(x + dx, y + dy) for dx in (-1, 0, 1) for dy in (-1, 0, 1)))
                sid = ATLAS.add(key, img) if img is not None else object_sprite(p, ov, direction)[0]
            else:
                sid = object_sprite(p, ov, direction)[0]
            if sid < 0:
                continue
            dense = num(p, "density", ov, 0) > 0
            kind = "object"
            if p.startswith("/obj/structure/fans"):
                kind = "fan"           # holds air, lets people through
                dense = False
            elif p.startswith("/obj/structure/plasticflaps"):
                kind = "flaps"
                dense = False
            elif p.startswith("/obj/structure/window"):
                kind = "window"
                dense = "fulltile" in p
            elif p.startswith("/obj/structure/grille"):
                kind = "grille"
            elif p.startswith("/obj/item"):
                kind = "item"
                dense = False
            elif p.startswith("/obj/machinery/computer"):
                kind = "computer"
            elif p.startswith("/obj/machinery"):
                kind = "machine"
            elif p.startswith(("/obj/structure/table", "/obj/structure/rack")):
                kind = "table"
            elif p.startswith("/obj/structure/bed"):
                kind = "bed"
            elif p.startswith("/obj/structure/chair"):
                kind = "seat"
                over_sid = seat_over(p, ov, direction)
            elif p.startswith("/obj/structure/closet"):
                kind = "closet"
                closed_img, open_img = closet_sprites(p, ov, direction)
                if closed_img is not None:
                    sid = ATLAS.add(("closet", p, "closed"), closed_img)
            elif p.startswith("/obj/structure/lattice"):
                kind = "lattice"
            if kind != "seat":
                over_sid = -1
            objects.append({"x": x - X0, "y": y - Y0, "s": sid, "over": over_sid, "px": px, "py": py, "layer": layer_of(p, ov),
                            "dense": dense, "kind": kind, "type": p, "name": name, "dir": direction})
            cls = machine_class(p)
            if cls == "curtain":
                # BM curtain: Initialize() toggles it open; the base sprite is the closed one
                cs = state_sprite(p, ov, direction, curtain_state(p, ov, False))
                if cs >= 0:
                    objects[-1]["s"] = cs
                objects[-1]["dense"] = False
            if cls:
                acc = access_list(p, ov)
                machines.append({"x": x - X0, "y": y - Y0, "cls": cls, "type": p, "name": name, "obj": len(objects) - 1,
                                 "dept": s_(var(p, "department_tag", ov)) or "", "id": id_of(p, ov),
                                 "access": acc[0], "oneAccess": acc[1],
                                 "products": products_of(p, ov) if cls == "vending" else [],
                                 "contents": closet_contents(p) if cls in ("closet", "suit_storage") else fridge_contents(p) if cls == "smartfridge" else [],
                                 "spriteOpen": second_sprite(cls, p, ov, direction),
                                 "spriteBody": ATLAS.add(("closet", p, "body"), closet_body(p, ov, direction)) if cls == "closet" and closet_body(p, ov, direction) is not None else -1,
                                 "locked": cls == "closet" and num(p, "locked", ov, 0) > 0,
                                 "areaPath": (s_(var(p, "areastring", ov)) or "") if cls == "apc" else "",
                                 "dir": direction, "layer": pipe_layer(p, ov) if p.startswith("/obj/machinery/atmospherics") else 0,
                                 "on": num(p, "on", ov, 0) > 0 or "/on" in p,
                                 "pressure": float(num(p, "target_pressure", ov, 0) or num(p, "external_pressure_bound", ov, 0) or 0),
                                 "gas": (resolve_string(var(p, "filter_type", ov)) or (var(p, "filter_type", ov) or "")).split("/")[-1].strip('"') if cls == "filter"
                                        else (var(p, "spawn_id", ov) or p.split("/")[-1]) if cls in ("miner", "canister") else "",
                                 "flipped": num(p, "flipped", ov, 0) > 0 or "/flipped" in p or "/inverted" in p})

# ---------------------------------------------------------------- ThunderHome
# An admin test room in empty space (not in BM): every kind of item, machines, a gas loop, lights; no APC needed.
TH_W, TH_H = 26, 18
TEST_ITEMS = ["/obj/item/wrench", "/obj/item/screwdriver", "/obj/item/crowbar", "/obj/item/wirecutters", "/obj/item/weldingtool",
              "/obj/item/multitool", "/obj/item/analyzer", "/obj/item/t_scanner", "/obj/item/stack/cable_coil", "/obj/item/storage/toolbox/mechanical",
              "/obj/item/storage/toolbox/electrical", "/obj/item/storage/belt/utility", "/obj/item/storage/firstaid/regular", "/obj/item/storage/box",
              "/obj/item/gun/energy/disabler", "/obj/item/gun/energy/laser", "/obj/item/gun/energy/e_gun", "/obj/item/melee/baton/loaded",
              "/obj/item/restraints/handcuffs", "/obj/item/kitchen/knife", "/obj/item/flashlight", "/obj/item/defibrillator/loaded",
              "/obj/item/bonesetter", "/obj/item/stack/medical/gauze", "/obj/item/stack/medical/bruise_pack", "/obj/item/stack/medical/ointment",
              "/obj/item/clothing/gloves/color/yellow", "/obj/item/clothing/head/welding", "/obj/item/clothing/glasses/meson",
              "/obj/item/clothing/shoes/magboots", "/obj/item/clothing/suit/space", "/obj/item/clothing/head/helmet/space",
              "/obj/item/tank/internals/oxygen", "/obj/item/clothing/mask/breath", "/obj/item/card/id", "/obj/item/stack/sheet/metal",
              "/obj/item/stack/sheet/glass", "/obj/item/extinguisher", "/obj/item/clothing/under/color/grey", "/obj/item/radio/headset"]


def find_empty(w, h):
    limit = min(OW, STATION_X1 - X0 + 1) if STATION_X1 is not None else OW
    for y0 in range(4, OH - h - 4, 2):
        for x0 in range(4, limit - w - 4, 2):
            ok = True
            for yy in range(y0 - 3, y0 + h + 3):
                for xx in range(x0 - 3, x0 + w + 3):
                    if turf_kind[xx + yy * OW] != TURF_SPACE:
                        ok = False
                        break
                if not ok:
                    break
            if ok:
                return x0, y0
    return None


spot = find_empty(TH_W, TH_H)
if spot:
    tx, ty = spot
    floor_sprite = max(set(s for i, s in enumerate(turf_sprite) if turf_kind[i] == TURF_FLOOR and s >= 0), key=lambda s: sum(1 for v in turf_sprite[:20000] if v == s))
    wall_sprite = max(set(s for i, s in enumerate(turf_sprite) if turf_kind[i] == TURF_WALL and s >= 0), key=lambda s: sum(1 for v in turf_sprite[:20000] if v == s))
    areas.append({"path": "/area/centcom/thunderhome", "name": "ThunderHome", "department": "admin", "role": "", "power": 1})
    th_area = len(areas) - 1
    for yy in range(ty, ty + TH_H):
        for xx in range(tx, tx + TH_W):
            i = xx + yy * OW
            edge = xx in (tx, tx + TH_W - 1) or yy in (ty, ty + TH_H - 1)
            turf_kind[i] = TURF_WALL if edge else TURF_FLOOR
            turf_sprite[i] = wall_sprite if edge else floor_sprite
            area_index[i] = th_area
    # Lamps along the walls.
    lamp = next((l for l in lights if l.get("fixture")), None)
    for xx in range(tx + 3, tx + TH_W - 2, 5):
        for yy in (ty + 1, ty + TH_H - 2):
            if lamp:
                nl = dict(lamp)
                nl.update({"x": xx, "y": yy})
                lights.append(nl)
    # Items in rows on the left half.
    for k, it in enumerate(TEST_ITEMS):
        items.append({"type": it, "x": tx + 2 + (k % 10), "y": ty + TH_H - 4 - (k // 10) * 2, "px": 0, "py": 0, "dir": 2})

    def clone_machine(cls, x, y, pick=lambda m: True, extra=None):
        src = next((m for m in machines if m["cls"] == cls and pick(m)), None)
        if not src or src["obj"] < 0:
            return None
        o = dict(objects[src["obj"]])
        o.update({"x": x, "y": y})
        objects.append(o)
        m = dict(src)
        m.update({"x": x, "y": y, "obj": len(objects) - 1, "areaPath": ""})
        if extra:
            m.update(extra)
        machines.append(m)
        return m

    clone_machine("vending", tx + 14, ty + TH_H - 2, lambda m: m["name"] == "NanoMed Plus")
    clone_machine("vending", tx + 16, ty + TH_H - 2, lambda m: m["name"] == "RoboDrobe")
    clone_machine("closet", tx + 18, ty + TH_H - 2, lambda m: len(m.get("contents", [])) > 3)
    clone_machine("comms", tx + 20, ty + TH_H - 2)
    # Gas loop: air canister on a connector -> pipe -> vent (tests that gas enters and leaves pipes).
    gy = ty + 3
    clone_machine("canister", tx + 14, gy, lambda m: "air" in m["type"])
    clone_machine("connector", tx + 14, gy, extra={"dir": 4, "layer": 2, "on": True})
    for xx in range(tx + 15, tx + 20):
        pipes.append({"x": xx, "y": gy, "dirs": 12, "layer": 2, "kind": "pipe", "color": "cyan", "visible": True})
    clone_machine("vent", tx + 20, gy, lambda m: "siphon" not in m["type"], extra={"dir": 8, "layer": 2, "on": True, "pressure": 101.325})
    # A second loop with a pump between two pipes and a pressure gauge point.
    clone_machine("canister", tx + 14, gy + 3, lambda m: "toxins" in m["type"] or "plasma" in m["type"])
    clone_machine("connector", tx + 14, gy + 3, extra={"dir": 4, "layer": 2, "on": True})
    pipes.append({"x": tx + 15, "y": gy + 3, "dirs": 12, "layer": 2, "kind": "pipe", "color": "orange", "visible": True})
    clone_machine("pump", tx + 16, gy + 3, extra={"dir": 4, "layer": 2, "on": False, "pressure": 101.325, "name": "ThunderHome test pump"})
    pipes.append({"x": tx + 17, "y": gy + 3, "dirs": 12, "layer": 2, "kind": "pipe", "color": "orange", "visible": True})
    clone_machine("injector", tx + 18, gy + 3, extra={"dir": 8, "layer": 2, "on": False})
    plating.extend(xx + yy * OW for yy in range(gy, gy + 4) for xx in range(tx + 14, tx + 21))
    thunderhome = {"x": tx, "y": ty, "w": TH_W, "h": TH_H}
    print("ThunderHome at", tx, ty)
else:
    thunderhome = {"x": -1, "y": -1, "w": 0, "h": 0}
    print("ThunderHome: no empty space found")

# ---------------------------------------------------------------- the mining asteroid
# BM sends its miners down to Lavaland; STARFORGE keeps one map, so the mining shuttle flies to a rock carved in the
# empty space with BM's CaveGenerator. Its outer ring is indestructible rock (no breach into space); the cave holds air.
import import_mining
CAVE_W, CAVE_H = 44, 34
asteroid = {"x": -1, "y": -1, "w": 0, "h": 0, "padX": -1, "padY": -1, "dockX": -1, "dockY": -1, "rockSprite": -1,
            "floorSprites": [], "rock": [], "edge": []}
cave_spot = None   # the mining asteroid is gone: Lavaland is where the miners go (below)
dock_console = next((o for o in objects if o["type"] == "/obj/machinery/computer/shuttle/mining"
                     and areas[area_index[o["x"] + o["y"] * OW]]["name"] == "Mining Dock"), None)
if cave_spot and dock_console:
    cx, cy = cave_spot
    grid, (pdx, pdy) = import_mining.generate_cave(CAVE_W, CAVE_H)
    rock_sprite, floor_sprites = import_mining.cave_sprites(ROOT, ATLAS)
    areas.append({"path": "/area/mine/explored", "name": "Mining Asteroid", "department": "cargo", "role": "mining", "power": 1})
    cave_area = len(areas) - 1
    rnd = __import__("random").Random(7)
    for yy in range(CAVE_H):
        for xx in range(CAVE_W):
            i = cx + xx + (cy + yy) * OW
            area_index[i] = cave_area
            if grid[xx][yy]:
                turf_kind[i] = TURF_WALL
                turf_sprite[i] = rock_sprite
                (asteroid["edge"] if xx in (0, CAVE_W - 1) or yy in (0, CAVE_H - 1) else asteroid["rock"]).append(i)
            else:
                turf_kind[i] = TURF_FLOOR
                turf_sprite[i] = floor_sprites[1 + rnd.randrange(len(floor_sprites) - 1)] if rnd.random() < 0.2 else floor_sprites[0]
    # the return console on the landing pad, and a few lamps
    pad_x, pad_y = cx + pdx, cy + pdy
    console = dict(dock_console)
    console.update({"x": pad_x, "y": pad_y + 2})
    objects.append(console)
    lamp = next((l for l in lights if l.get("fixture")), None)
    for lx, ly in ((pad_x - 2, pad_y - 2), (pad_x + 2, pad_y + 2), (pad_x + 2, pad_y - 2)):
        if lamp:
            nl = dict(lamp)
            nl.update({"x": lx, "y": ly})
            lights.append(nl)
    # where the shuttle sets down at the station: the floor next to the dock console
    dense_at = {(o["x"], o["y"]) for o in objects if o.get("dense")}
    door_at = {(d["x"], d["y"]) for d in doors}

    def open_floor(x, y):
        return turf_kind[x + y * OW] == TURF_FLOOR and (x, y) not in dense_at and (x, y) not in door_at

    # a floor tile by the console that is not a dead end (two open neighbours at least), the nearest such
    dock, dock_score = None, None
    for dy in range(-3, 4):
        for dx in range(-3, 4):
            x, y = dock_console["x"] + dx, dock_console["y"] + dy
            if not open_floor(x, y):
                continue
            ways = sum(1 for ex, ey in ((1, 0), (-1, 0), (0, 1), (0, -1)) if open_floor(x + ex, y + ey))
            if ways < 2:
                continue
            score = abs(dx) + abs(dy)
            if dock_score is None or score < dock_score:
                dock, dock_score = (x, y), score
    asteroid.update({"x": cx, "y": cy, "w": CAVE_W, "h": CAVE_H, "padX": pad_x, "padY": pad_y, "rockSprite": rock_sprite, "floorSprites": floor_sprites,
                     "dockX": dock[0] if dock else -1, "dockY": dock[1] if dock else -1})
    print("mining asteroid at", cx, cy, "rock", len(asteroid["rock"]), "pad", pad_x, pad_y, "dock", dock)
elif dock_console:
    # Lavaland is the mining level: its rock (with the cave's) holds the veins, its rect is "the mine", the pad is the
    # mining station's dock, the station-side dock is the floor by the mining dock console
    rock_sprite, floor_sprites = import_mining.cave_sprites(ROOT, ATLAS)
    lvl = next((l for l in LEVELS if l["kind"] == "lavaland"), None)
    mine = next((sh for sh in SHUTTLES if sh["id"] == "mining_away"), None)
    dense_at = {(o["x"], o["y"]) for o in objects if o.get("dense")}
    door_at = {(d["x"], d["y"]) for d in doors}

    def open_floor(x, y):
        return 0 <= x < OW and 0 <= y < OH and turf_kind[x + y * OW] == TURF_FLOOR and (x, y) not in dense_at and (x, y) not in door_at

    dock, dock_score = None, None
    for dy in range(-3, 4):
        for dx in range(-3, 4):
            x, y = dock_console["x"] + dx, dock_console["y"] + dy
            if not open_floor(x, y):
                continue
            ways = sum(1 for ex, ey in ((1, 0), (-1, 0), (0, 1), (0, -1)) if open_floor(x + ex, y + ey))
            if ways >= 2 and (dock_score is None or abs(dx) + abs(dy) < dock_score):
                dock, dock_score = (x, y), abs(dx) + abs(dy)
    # the pad: an open floor beside the Lavaland end of the mining shuttle, on the station's side of it
    pad = None
    if mine:
        px, py = mine["port"][0] - X0, mine["port"][1] - Y0
        for r in range(1, 6):
            for dx in range(-r, r + 1):
                for dy in range(-r, r + 1):
                    if pad is None and open_floor(px + dx, py + dy) and (px + dx + X0, py + dy + Y0) not in mine["cells"]:
                        pad = (px + dx, py + dy)
    if lvl:
        asteroid.update({"x": lvl["x"] - X0, "y": lvl["y"] - Y0, "w": lvl["w"], "h": lvl["h"], "rockSprite": rock_sprite, "floorSprites": floor_sprites,
                         "padX": pad[0] if pad else -1, "padY": pad[1] if pad else -1,
                         "dockX": dock[0] if dock else -1, "dockY": dock[1] if dock else -1})
    print("mining: Lavaland", lvl["x"] - X0 if lvl else -1, "pad", pad, "dock", dock)
else:
    print("mining: no mining dock console")

missing_turfs = sum(1 for i in range(OW * OH) if turf_kind[i] != TURF_SPACE and turf_sprite[i] < 0)
print("cables", len(cables), "terminals", len(terminals), "plating tiles", len(plating), "pipes", len(pipes), "tank turfs", len(tank_turfs))
print("objects", len(objects), "doors", len(doors), "items", len(items), "machines", len(machines), "lights", len(lights),
      "spawns", len(spawns), "sprites", len(ATLAS.sprites), "sheets", len(ATLAS.sheets), "turfs without sprite", missing_turfs)

# The hotel rooms for the JSON, and a preview of each template: its converted floors, walls and objects as the game
# draws them (the same atlas sprites, by layer), for the room picker.
hotel_out = []
if HOTEL:
    def atlas_img(sid):
        sh, ax, ay, aw, ah = ATLAS.sprites[sid]
        return ATLAS.sheets[sh].crop((ax, ay, ax + aw, ay + ah))
    objs_at = defaultdict(list)
    for o in objects:
        objs_at[(o["x"], o["y"])].append(o)
    previews = 0
    for r in HOTEL:
        rx, ry = r["x"] - X0, r["y"] - Y0
        hotel_out.append({"id": r["id"], "name": r["name"], "category": r["category"], "copy": r["copy"], "x": rx, "y": ry, "w": r["w"], "h": r["h"],
                          "landX": rx + r["lx"], "landY": ry + r["ly"], "doors": [v for dx, dy in r["doors"] for v in (dx - X0, dy - Y0)],
                          "preview": "hotel_" + r["id"]})
        if r["copy"] != 0:
            continue
        img = Image.new("RGBA", (r["w"] * 32, r["h"] * 32), (10, 12, 18, 255))
        for x in range(r["w"]):
            for y in range(r["h"]):
                cx, cy = rx + x, ry + y
                if not (0 <= cx < OW and 0 <= cy < OH):
                    continue
                left, bottom = x * 32, (r["h"] - y) * 32
                ts = turf_sprite[cx + cy * OW]
                if ts >= 0:
                    im = atlas_img(ts)
                    img.paste(im, (left, bottom - im.height), im)
                for o in sorted(objs_at.get((cx, cy), []), key=lambda o: o.get("layer", 2.0)):
                    for key in ("s", "over"):
                        sid = o.get(key, -1)
                        if sid is not None and sid >= 0:
                            im = atlas_img(sid)
                            img.paste(im, (left + int(o.get("px", 0)), bottom - im.height - int(o.get("py", 0))), im)
        img.save(os.path.join(OUT, "hotel_%s.png" % r["id"]))
        previews += 1
    print("hotel rooms", len(hotel_out), "previews", previews)

# Structures the stack recipes build (chairs, beds, racks, frames, sculptures...) that the map itself has none of:
# their sprite, density, kind and machine class, so a crafted one can be placed like a map object.
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import import_stacks, import_mail, import_engine
on_map = {o["type"] for o in objects}
templates = []
# ...and every other structure and machine of BM, so any of them can be placed (admin spawn, buildmode) and works as
# its kind does on the map. Left out: what has its own system here (doors, pipes, cables, lights, disposals, APCs and
# power terminals, shuttle parts, turf-like catwalks and lattices) and 18+ content.
OWN_SYSTEM = ("/obj/machinery/door", "/obj/machinery/atmospherics", "/obj/structure/cable", "/obj/machinery/light", "/obj/structure/disposal",
              "/obj/machinery/disposal", "/obj/machinery/power/apc", "/obj/machinery/power/terminal", "/obj/structure/shuttle",
              "/obj/structure/lattice", "/obj/machinery/porta_turret_cover", "/obj/structure/transit_tube", "/obj/machinery/conveyor",
              "/obj/structure/fluff/airlock_filler", "/obj/machinery/navbeacon", "/obj/structure/overmap", "/obj/machinery/hologram/holopad/secure/debug")
TPL_ADULT = re.compile(r"(lewd|arous|aphro|genital|breast|penis|vagina|dildo|buttplug|fetish|kink|bdsm|bondage|condom|sexual|\bsex|horny|stripper|milking)", re.I)
all_structures = {p for p in db.types if p.startswith(("/obj/structure/", "/obj/machinery/")) and not p.startswith(OWN_SYSTEM) and not TPL_ADULT.search(p)}
for p in sorted(import_stacks.STRUCTURES(ROOT) | import_mail.STRUCTURES | import_engine.STRUCTURES | all_structures):
    if p in on_map or p not in db.types:
        continue
    if TPL_ADULT.search(s_(db.var(p, "name")) or ""):
        continue
    kind, dense = "object", num(p, "density", {}, 0) > 0
    if p.startswith(("/obj/structure/table", "/obj/structure/rack")): kind = "table"
    elif p.startswith("/obj/structure/bed"): kind = "bed"
    elif p.startswith("/obj/structure/chair"): kind = "seat"
    elif p.startswith("/obj/structure/closet"): kind = "closet"
    elif p.startswith("/obj/structure/window"): kind, dense = "window", "fulltile" in p
    elif p.startswith("/obj/structure/grille"): kind = "grille"
    elif p.startswith("/obj/machinery/computer"): kind = "computer"
    elif p.startswith("/obj/machinery"): kind = "machine"
    sid, open_s, body_s = -1, -1, -1
    if kind == "closet":
        closed_img, open_img = closet_sprites(p, {}, 2)
        if closed_img is not None:
            sid = ATLAS.add(("closet", p, "closed"), closed_img)
            open_s = ATLAS.add(("closet", p, "open"), open_img)
            b = closet_body(p, {}, 2)
            body_s = ATLAS.add(("closet", p, "body"), b) if b is not None else -1
    else:
        sid = object_sprite(p, {}, 2)[0]
    if sid < 0:
        continue
    templates.append({"type": p, "name": s_(db.var(p, "name")) or p.split("/")[-1], "s": sid, "dense": dense, "kind": kind,
                      "layer": layer_of(p, {}), "cls": machine_class(p) or "", "spriteOpen": open_s, "spriteBody": body_s})
# the antimatter reactor's looks by its neighbours ("<type>|<icon_state>")
# fluid ducts by the sides they join (ducts.dm update_icon_state: "nduct" + _n _s _e _w in GLOB.cardinals order)
DUCT_VARIANTS = [("/obj/machinery/duct", "nduct" + "".join(s for s, b in (("_n", 1), ("_s", 2), ("_e", 4), ("_w", 8)) if m & b)) for m in range(1, 16)]
# the pool water overlays (pool_main.dm: /obj/effect/overlay/water "bottom", /top "top")
POOL_VARIANTS = [("/obj/effect/overlay/water", "bottom"), ("/obj/effect/overlay/water/top", "top")]
for p, st in import_engine.VARIANTS + DUCT_VARIANTS + POOL_VARIANTS:
    if p not in db.types:
        continue
    sid = object_sprite(p, {"icon_state": '"%s"' % st}, 2)[0]
    if sid >= 0:
        templates.append({"type": p + "|" + st, "name": s_(db.var(p, "name")) or p, "s": sid, "dense": True, "kind": "machine",
                          "layer": layer_of(p, {}), "cls": "", "spriteOpen": -1, "spriteBody": -1})
print("structure templates", len(templates))
# the atlas is written last: the structure templates above add their sprites to it too
for n, sheet in enumerate(ATLAS.sheets):
    sheet.save(os.path.join(OUT, "atlas_%d.png" % n))
print("atlas sheets", len(ATLAS.sheets))

# ---------------------------------------------------------------- levels, sectors and candidate ruins for the JSON
def local(x, y):
    return (x - X0) + (y - Y0) * OW if X0 <= x <= X1 and Y0 <= y <= Y1 else None


occupied = set()
for coll in (objects, doors, machines, items, lights):
    for o in coll:
        occupied.add(o["x"] + o["y"] * OW)
ruin_regions = []
ruin_shuttles = {}
for sh in SHUTTLES:
    for r in RUIN_SLOTS:
        if r["x"] - 4 <= sh["port"][0] < r["x"] + r["w"] + 4 and r["y"] - 4 <= sh["port"][1] < r["y"] + r["h"] + 4:
            ruin_shuttles.setdefault(r["source"], []).append(sh)
SHUTTLES[:] = [sh for sh in SHUTTLES if not any(sh in v for v in ruin_shuttles.values())]
for r in RUIN_SLOTS:
    cells = []
    for sh in ruin_shuttles.get(r["source"], []):
        cells += [i for i in (local(x, y) for x, y in sh["cells"]) if i is not None]
    for x in range(r["x"], r["x"] + r["w"]):
        for y in range(r["y"], r["y"] + r["h"]):
            i = local(x, y)
            if i is not None and (turf_kind[i] != TURF_SPACE or i in occupied) and i not in cells:
                cells.append(i)
    ruin_regions.append({"id": "ruin_" + r["source"].replace(".dmm", ""), "kind": "ruin", "name": r["name"], "away": False, "dir": 1, "outDir": 1,
                         "portX": r["x"] - X0 + r["w"] // 2, "portY": r["y"] - Y0 + r["h"] // 2, "template": r["source"],
                         "home": True, "pair": "", "group": r["sector"], "desc": r["desc"], "cells": cells})
# mineral rock of the levels digs like the asteroid's (veins by BM mineral/random)
if asteroid["x"] >= 0:
    asteroid["rock"] += [i for i in (local(x, y) for x, y in sorted(EXTRA_ROCK)) if i is not None and turf_kind[i] == TURF_WALL]
space_h = (SPACE_TOP - Y0) if SPACE_TOP is not None else OH
print("ruin candidates", len(ruin_regions), "levels", len(LEVELS), "lava", len(LAVA), "planetary", len(PLANETARY), "space height", space_h)

# BM animals mapped in (Ian, Runtime, the goat; goliaths, legions and watchers on Lavaland; carp in ruins): the
# simulation brings them to life (StationSim.Fauna). Bots and slimes have their own systems; megafauna stays out.
MOBS = []
for mx in range(len(TILES)):
    for my in range(len(TILES[mx])):
        for mp, _ in TILES[mx][my]:
            if not mp.startswith("/mob/living/simple_animal/") or "/bot/" in mp or mp.startswith("/mob/living/simple_animal/slime") or "/megafauna/" in mp:
                continue
            li = local(mx, my)
            if li is not None:
                MOBS.append({"type": mp, "x": mx - X0, "y": my - Y0})
print("mobs", len(MOBS))

data = {
    "version": 1,
    "mobs": MOBS,
    "name": STATION_NAME,
    "source": os.path.relpath(MAP, ROOT).replace("\\", "/"),
    "width": OW, "height": OH,
    "turfKind": turf_kind, "turfSprite": turf_sprite, "area": area_index,
    "turfSmooth": turf_smooth, "smoothSets": smooth_sets, "templates": templates, "hotel": hotel_out,
    "holodeck": [{"id": h["id"], "name": s_(db.var(h["area"], "name")) or h["id"], "restricted": num(h["area"], "restricted", {}, 0) > 0,
                  "x": h["x"] - X0, "y": h["y"] - Y0, "w": h["w"], "h": h["h"]} for h in HOLO],
    "areas": areas,
    "sprites": [{"sheet": s, "x": x, "y": Atlas.SIZE - y - h, "w": w, "h": h} for s, x, y, w, h in ATLAS.sprites],
    "objects": objects, "doors": doors, "spawns": spawns, "latejoin": latejoin,
    "items": items, "machines": machines, "lights": lights,
    "thunderhome": thunderhome,
    "asteroid": asteroid,
    "sectors": [{"name": "Станция NTSS Box", "desc": "Станция и её окрестности.", "kind": "station", "x": 0, "y": 0, "w": (STATION_X1 - X0 + 1) if STATION_X1 is not None else OW, "h": space_h}]
               + [{"name": r["name"], "desc": r["desc"], "kind": r.get("kind", "ruin"), "x": r["x"] - X0, "y": r["y"] - Y0, "w": r["w"], "h": r["h"]} for r in SECTORS]
               + [{"name": r["name"], "desc": r["desc"], "kind": r["kind"], "x": r["x"] - X0, "y": r["y"] - Y0, "w": r["w"], "h": r["h"]} for r in LEVELS],
    "spaceHeight": space_h,
    "levelPoints": [{"name": q["name"], "x": q["x"] - X0, "y": q["y"] - Y0} for q in LEVEL_POINTS],
    "ghostRoles": collect_ghost_roles(),
    "ladders": [{"ax": a - X0, "ay": b - Y0, "bx": c - X0, "by": d - Y0} for a, b, c, d in LADDERS],
    "lava": sorted(i for i in (local(x, y) for x, y in LAVA) if i is not None),
    "pool": sorted(POOL_CELLS),
    "planetary": sorted(i for i in (local(x, y) for x, y in PLANETARY) if i is not None and turf_kind[i] == TURF_FLOOR),
    "cables": cables, "terminals": terminals, "disposals": disposals, "plating": plating, "pipes": pipes, "tankTurfs": tank_turfs,
    "steps": [{"kind": k, "cells": sorted(v)} for k, v in sorted(STEPS.items())],
    # cells in template order: the two ends of a run match tile for tile (passengers keep their seats)
    "shuttles": [{"id": sh["id"], "kind": sh["kind"], "name": sh["name"], "away": sh["away"], "dir": sh["dir"], "outDir": sh["out"],
                  "portX": sh["port"][0] - X0, "portY": sh["port"][1] - Y0, "template": sh["template"],
                  "home": sh["home"], "pair": sh["pair"], "group": sh["group"], "desc": sh.get("dock", ""), "transit": sh.get("transit", ""),
                  "cells": [(x - X0) + (y - Y0) * OW for x, y in sh["cells"] if X0 <= x <= X1 and Y0 <= y <= Y1]}
                 for sh in SHUTTLES] + ruin_regions,
    # Descriptions for examine (BM desc of every object, door and machine type on the map).
    "descs": [{"type": ty, "desc": re.sub(r"<[^>]+>", "", db.string(db.var(ty, "desc")) or "")[:300]}
              for ty in sorted({o["type"] for o in objects} | {d["type"] for d in doors} | {m["type"] for m in machines})
              if db.string(db.var(ty, "desc"))],
}
with open(os.path.join(OUT, "station.json"), "w", encoding="utf-8") as f:
    json.dump(data, f, ensure_ascii=False, separators=(",", ":"))
print("done:", os.path.join(OUT, "station.json"))
