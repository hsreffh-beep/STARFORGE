"""BYOND .dmm maps, both layouts:
  classic:  "aa" = (/turf/x,/area/y)  ...  (1,1,1) = {"<row>\\n<row>..."}   one block per z, rows top to bottom
  TGM:      "aa" = (\\n/turf/x,\\n/area/y)  ...  (1,1,1) = {"\\naa\\nab\\n"}   one block per column x, top to bottom
A key's content is a list of type paths with optional {var = value; ...} overrides, in BYOND order (movables first,
the turf, the area last). parse(path) -> {keylen, keys: {key: [[type, {vars}]...]}, size: [x, y, z], grid: {z: [rows,
bottom row first, each a list of keys]}}; the grid keeps every cell exactly as written.
"""
import re

KEY_RE = re.compile(r'^"(\w+)" = \((.*?)\)\s*$', re.S | re.M)
BLOCK_RE = re.compile(r'\((\d+),(\d+),(\d+)\) = \{"\n?(.*?)\n?"\}', re.S)


def split_top(s, sep):
    out, depth, cur, q = [], 0, [], None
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
            out.append("".join(cur))
            cur = []
        else:
            cur.append(ch)
    if cur:
        out.append("".join(cur))
    return out


def parse_content(raw):
    objs = []
    for item in split_top(raw.replace("\n", " "), ","):
        item = item.strip()
        if not item:
            continue
        b = item.find("{")
        path = (item if b < 0 else item[:b]).strip()
        vs = {}
        if b >= 0:
            for part in split_top(item[b + 1:item.rfind("}")], ";"):
                if "=" in part:
                    k, v = part.split("=", 1)
                    vs[k.strip()] = v.strip()
        objs.append([path, vs])
    return objs


def parse(path):
    text = open(path, encoding="utf-8", errors="replace").read().replace("\r\n", "\n")
    first = text.find("\n(")
    header = text[:first] if first >= 0 else text
    keys = {}
    for m in re.finditer(r'^"(\w+)" = \(', header, re.M):
        # the content runs to the matching ")" (vars may hold parentheses and newlines)
        i, depth, q = m.end(), 1, None
        while i < len(header) and depth:
            ch = header[i]
            if q:
                if ch == q:
                    q = None
            elif ch in "\"'":
                q = ch
            elif ch == "(":
                depth += 1
            elif ch == ")":
                depth -= 1
            i += 1
        keys[m.group(1)] = parse_content(header[m.end():i - 1])
    if not keys:
        raise ValueError("no keys")
    keylen = len(next(iter(keys)))
    cells = {}
    maxx = maxy = maxz = 0
    for b in BLOCK_RE.finditer(text):
        x0, y0, z = int(b.group(1)), int(b.group(2)), int(b.group(3))
        rows = [r for r in b.group(4).split("\n")]
        h = len(rows)
        for i, row in enumerate(rows):
            y = y0 + h - 1 - i                 # rows are written top first
            for j in range(0, len(row) // keylen):
                x = x0 + j
                cells[(x, y, z)] = row[j * keylen:(j + 1) * keylen]
                maxx, maxy, maxz = max(maxx, x), max(maxy, y), max(maxz, z)
    grid = {}
    for z in range(1, maxz + 1):
        grid[str(z)] = [[cells.get((x, y, z), "") for x in range(1, maxx + 1)] for y in range(1, maxy + 1)]
    tgm = "//MAP CONVERTED BY dmm2tgm" in text[:200]
    return {"format": "tgm" if tgm else "classic", "keylen": keylen, "keys": keys, "size": [maxx, maxy, maxz], "grid": grid,
            "missing_keys": sorted({k for k in cells.values() if k not in keys})}


def type_counts(m):
    """How many cells hold each type (a type twice in one cell counts twice)."""
    use = {}
    for z, rows in m["grid"].items():
        for row in rows:
            for k in row:
                use[k] = use.get(k, 0) + 1
    out = {}
    for k, n in use.items():
        for t, _ in m["keys"].get(k, []):
            out[t] = out.get(t, 0) + n
    return out
