"""STARFORGE map format (.sfmap) and its converters to and from BYOND maps (.dmm, TGM layout).

Usage:
  python -E Tools/sfmap.py dmm2sfmap <in.dmm> <out.sfmap> [name]
  python -E Tools/sfmap.py sfmap2dmm <in.sfmap> <out.dmm>
  python -E Tools/sfmap.py verify <in.dmm>          (dmm -> sfmap -> dmm, every tile compared object by object)
  python -E Tools/sfmap.py bundle <maps.js> <a.sfmap> [b.sfmap ...]   (the maps the editor offers in its list)

The .sfmap format (UTF-8 JSON, version 1)
-----------------------------------------
{
  "format": "starforge-map", "version": 1,
  "name": "BoxStation", "width": 255, "height": 255,
  "source": "_maps/map_files/BoxStation/BoxStation.dmm",   (where it came from, informative)
  "prefabs": [ {"type": "/obj/machinery/door/airlock/engineering", "vars": {"name": "\\"Engine Room\\"", "req_access_txt": "\\"10\\""}}, ... ],
  "stacks":  [ [12, 5, 3], ... ],      one tile's contents: prefab indices from the bottom object up to the turf and
                                      the area, in the order the .dmm lists them (objects..., turf, area)
  "grid":    [ 0, 0, 7, ... ]          the stack of every tile, x + y * width, y = 0 the BOTTOM row
}
Objects are real map objects, never pictures: a prefab is a BM type path and the variables set on that instance,
each value the exact DM literal text from the map ("\\"Engine Room\\"", 8, list(10,11), 'icons/obj/x.dmi', null...),
so a map converts to .dmm and back without losing a thing. Links between machines (buttons and blast doors, consoles
and their cameras, airlock controllers, pumps and their sensors) are what BM uses: shared values of variables such as
id, id_tag, network, frequency — the editor sets and draws them, the game reads them as before.
"""
import json, re, sys

# 18+ objects never come into a STARFORGE map (the game's importers skip them too)
ADULT = re.compile(r"(lewd|arous|aphro|crocin|succubus|incubus|lusty|dildo|buttplug|bdsm|vore|/obj/belly|genital|breast|penis|"
                   r"vibrator|fleshlight|chastity|condom|kink|bondage|fetish|nsfw|semen|cum)", re.I)

FORMAT, VERSION = "starforge-map", 1


# ---------------------------------------------------------------- DMM reading (the same reading as import_station)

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
    parts.append("".join(cur))
    return parts


def parse_dmm(path):
    """(width, height, keys {key: [(type, {var: literal})]}, columns {x: [key from the top row down]})."""
    text = open(path, encoding="utf-8", errors="replace").read().replace("\r\n", "\n")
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
            tpath = item if brace < 0 else item[:brace]
            vars_ = {}
            if brace >= 0:
                for part in split_top(item[brace + 1:item.rfind("}")], ";"):
                    if "=" in part:
                        k, v = part.split("=", 1)
                        vars_[k.strip()] = v.strip()
            objs.append((tpath.strip(), vars_))
        keys[m.group(1)] = objs
    columns = {}
    keylen = len(next(iter(keys)))
    for m in re.finditer(r'\((\d+),1,1\) = \{"\n(.*?)\n"\}', grid, re.S):
        columns[int(m.group(1))] = [row.strip()[:keylen] for row in m.group(2).split("\n")]
    width = max(columns)
    height = len(columns[1])
    return width, height, keys, columns


def dmm_to_sfmap(path, name=None, source=None):
    w, h, keys, columns = parse_dmm(path)
    prefabs, pindex, stacks, sindex = [], {}, [], {}

    def prefab(t, v):
        k = (t, tuple(sorted(v.items())))
        if k not in pindex:
            pindex[k] = len(prefabs)
            prefabs.append({"type": t, "vars": dict(v)})
        return pindex[k]

    key_stack = {}
    for key, objs in keys.items():
        st = tuple(prefab(t, v) for t, v in objs if not ADULT.search(t))
        if st not in sindex:
            sindex[st] = len(stacks)
            stacks.append(list(st))
        key_stack[key] = sindex[st]
    grid = [0] * (w * h)
    for x in range(1, w + 1):
        rows = columns[x]
        for i, key in enumerate(rows):
            y = h - 1 - i
            grid[(x - 1) + y * w] = key_stack[key]
    return {"format": FORMAT, "version": VERSION, "name": name or "map", "width": w, "height": h,
            "source": source or path, "prefabs": prefabs, "stacks": stacks, "grid": grid}


# ---------------------------------------------------------------- DMM writing (TGM: one object a line, vars indented)

KEYCHARS = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ"


def key_name(i, n):
    s = ""
    for _ in range(n):
        s = KEYCHARS[i % 52] + s
        i //= 52
    return s


def obj_text(p):
    t, v = p["type"], p.get("vars") or {}
    if not v:
        return t
    return t + "{\n" + ";\n".join("\t%s = %s" % (k, val) for k, val in v.items()) + "\n\t}"


def sfmap_to_dmm_text(m):
    w, h = m["width"], m["height"]
    used = sorted(set(m["grid"]))
    n = 1
    while 52 ** n < len(used):
        n += 1
    kname = {s: key_name(i, n) for i, s in enumerate(used)}
    out = ["//MAP CONVERTED BY dmm2tgm.py THIS HEADER COMMENT PREVENTS RECONVERSION, DO NOT REMOVE"]
    for s in used:
        objs = [obj_text(m["prefabs"][p]) for p in m["stacks"][s]]
        out.append('"%s" = (\n%s)' % (kname[s], ",\n".join(objs)))
    out.append("")
    for x in range(w):
        col = [kname[m["grid"][x + y * w]] for y in range(h - 1, -1, -1)]
        out.append('(%d,1,1) = {"\n%s\n"}' % (x + 1, "\n".join(col)))
    return "\n".join(out) + "\n"


def load_sfmap(path):
    m = json.load(open(path, encoding="utf-8-sig"))
    if m.get("format") != FORMAT:
        raise ValueError("not a STARFORGE map: " + path)
    return m


def save_sfmap(m, path):
    with open(path, "w", encoding="utf-8") as f:
        f.write('{"format": %s, "version": %d, "name": %s, "width": %d, "height": %d, "source": %s,\n' % (
            json.dumps(FORMAT), VERSION, json.dumps(m["name"], ensure_ascii=False), m["width"], m["height"], json.dumps(m.get("source", ""), ensure_ascii=False)))
        f.write('"prefabs": [\n' + ",\n".join(json.dumps(p, ensure_ascii=False) for p in m["prefabs"]) + "],\n")
        f.write('"stacks": [\n' + ",\n".join(json.dumps(s) for s in m["stacks"]) + "],\n")
        rows = [",".join(str(v) for v in m["grid"][y * m["width"]:(y + 1) * m["width"]]) for y in range(m["height"])]
        f.write('"grid": [\n' + ",\n".join(rows) + "]}\n")


def tiles_of(path):
    w, h, keys, columns = parse_dmm(path)
    t = {}
    for x in range(1, w + 1):
        for i, key in enumerate(columns[x]):
            t[(x, h - i)] = [(o, tuple(sorted(v.items()))) for o, v in keys[key] if not ADULT.search(o)]
    return w, h, t


def main():
    a = sys.argv[1:]
    try:
        sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    except Exception:
        pass
    if len(a) >= 3 and a[0] == "dmm2sfmap":
        m = dmm_to_sfmap(a[1], a[3] if len(a) > 3 else None)
        save_sfmap(m, a[2])
        print("sfmap: %dx%d, %d prefabs, %d stacks" % (m["width"], m["height"], len(m["prefabs"]), len(m["stacks"])))
    elif len(a) >= 3 and a[0] == "sfmap2dmm":
        m = load_sfmap(a[1])
        open(a[2], "w", encoding="utf-8", newline="\n").write(sfmap_to_dmm_text(m))
        print("dmm written:", a[2])
    elif len(a) >= 2 and a[0] == "verify":
        import os, tempfile
        m = dmm_to_sfmap(a[1])
        d = tempfile.mkdtemp()
        p1, p2 = os.path.join(d, "a.sfmap"), os.path.join(d, "b.dmm")
        save_sfmap(m, p1)
        open(p2, "w", encoding="utf-8", newline="\n").write(sfmap_to_dmm_text(load_sfmap(p1)))
        w1, h1, t1 = tiles_of(a[1])
        w2, h2, t2 = tiles_of(p2)
        bad = [k for k in t1 if t1[k] != t2.get(k)]
        print("round trip %dx%d -> %dx%d: %d tiles, %d differ" % (w1, h1, w2, h2, len(t1), len(bad)))
        for k in bad[:5]:
            print(k, t1[k], t2.get(k))
        return 1 if bad or (w1, h1) != (w2, h2) else 0
    elif len(a) >= 3 and a[0] == "bundle":
        with open(a[1], "w", encoding="utf-8") as f:
            f.write("window.SF_MAPS = window.SF_MAPS || {};\n")
            for p in a[2:]:
                m = load_sfmap(p)
                f.write("window.SF_MAPS[%s] = " % json.dumps(m["name"]))
                json.dump(m, f, ensure_ascii=False, separators=(",", ":"))
                f.write(";\n")
        print("bundled", len(a) - 2, "maps into", a[1])
    else:
        print(__doc__)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
