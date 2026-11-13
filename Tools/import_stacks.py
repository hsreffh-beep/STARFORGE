"""Every BM stack recipe (what a sheet, a rod or a plank makes when used in hand) for STARFORGE.

Usage: python -E Tools/import_stacks.py <BlueMoon root> <Unity Resources dir>   (after import_content.py: items.json)

Reads GLOBAL_LIST_INIT(<name>_recipes, list(new/datum/stack_recipe(...), new/datum/stack_recipe_list("title", list(...))))
from code/ and modular_*/, and binds each list to its stack through /obj/item/stack/.../get_main_recipes() { . += GLOB.<name> }.
Writes Resources/Data/stack_recipes.json — per stack type its recipes: name, result, cost (req_amount), yield (res_amount),
maxYield, time (seconds), onePerTurf, onFloor, category (the stack_recipe_list title, "" for the top level).
Adult entries are left out.
"""
import json, os, re, sys

NSFW = re.compile(r"bdsm|lewd|genital|dildo|buttplug|fleshlight|bondage|chastity|condom|\bsex|fetish|horny|stripper|pole|эрот|секс", re.I)
ARGS = ["title", "result_type", "req_amount", "res_amount", "max_res_amount", "time", "one_per_turf", "on_floor", "window_checks"]


def dm_files(root):
    for top in ("code", "modular_citadel", "modular_bluemoon", "modular_splurt", "modular_sand"):
        base = os.path.join(root, top)
        for d, _, fs in os.walk(base):
            for f in fs:
                if f.endswith(".dm"):
                    yield os.path.join(d, f)


def balanced(s, i):
    """s[i] is "(": the index of its closing bracket (strings and comments skipped)."""
    depth, q = 0, None
    while i < len(s):
        c = s[i]
        if q:
            if c == "\\":
                i += 2
                continue
            if c == q:
                q = None
        elif c in "\"'":
            q = c
        elif c == "(":
            depth += 1
        elif c == ")":
            depth -= 1
            if depth == 0:
                return i
        i += 1
    return -1


def split_args(s):
    out, depth, q, cur = [], 0, None, ""
    for c in s:
        if q:
            cur += c
            if c == q:
                q = None
            continue
        if c in "\"'":
            q = c
        elif c in "([":
            depth += 1
        elif c in ")]":
            depth -= 1
        elif c == "," and depth == 0:
            out.append(cur.strip())
            cur = ""
            continue
        cur += c
    if cur.strip():
        out.append(cur.strip())
    return out


def num(v, default):
    v = (v or "").strip()
    if v in ("TRUE",):
        return 1
    if v in ("FALSE", "null", ""):
        return default if v == "" else 0
    m = re.match(r"^([\d.]+)\s*SECONDS$", v)
    if m:
        return float(m.group(1)) * 10
    m = re.match(r"^([\d.]+)\s*\*\s*([\d.]+)$", v)
    if m:
        return float(m.group(1)) * float(m.group(2))
    try:
        return float(v)
    except ValueError:
        return default


def parse_list(body, category, out):
    i = 0
    while True:
        m = re.compile(r"new\s*/datum/stack_recipe(_list)?\s*\(").search(body, i)
        if not m:
            return
        start = m.end() - 1
        end = balanced(body, start)
        if end < 0:
            return
        inner = body[start + 1:end]
        if m.group(1):   # a sub list: "title", list(...)
            t = re.match(r'\s*"([^"]*)"\s*,\s*list\s*\(', inner)
            if t:
                lst = inner.index("list", t.end() - 6)
                lb = inner.index("(", lst)
                parse_list(inner[lb + 1:balanced(inner, lb)], t.group(1), out)
        else:
            args = split_args(inner)
            kv, pos = {}, 0
            for a in args:
                km = re.match(r"^(\w+)\s*=\s*(.+)$", a, re.S)
                if km and not a.startswith('"'):
                    kv[km.group(1)] = km.group(2).strip()
                elif pos < len(ARGS):
                    kv[ARGS[pos]] = a
                    pos += 1
            title = (kv.get("title") or "").strip().strip('"')
            res = (kv.get("result_type") or "").strip()
            if title and res.startswith("/"):
                out.append({"name": title, "result": res, "cost": int(num(kv.get("req_amount"), 1)),
                            "yield": int(num(kv.get("res_amount"), 1)), "maxYield": int(num(kv.get("max_res_amount"), 1)),
                            "time": num(kv.get("time"), 0) / 10.0, "onePerTurf": num(kv.get("one_per_turf"), 0) > 0,
                            "onFloor": num(kv.get("on_floor"), 0) > 0, "category": category})
        i = end + 1


def collect(root):
    """(lists, binds): every GLOBAL_LIST_INIT of stack recipes and which stack types use which lists."""
    lists, binds = {}, {}
    for f in dm_files(root):
        s = open(f, encoding="utf-8", errors="replace").read().replace("\\\r\n", "\n").replace("\\\n", "\n")
        s = re.sub(r"//[^\n]*", "", s)
        for m in re.finditer(r"GLOBAL_LIST_INIT\(\s*(\w+)\s*,\s*list\s*\(", s):
            lb = m.end() - 1
            out = []
            parse_list(s[lb + 1:balanced(s, lb)], "", out)
            if out:
                lists[m.group(1)] = out
        for m in re.finditer(r"^(/obj/item/stack[\w/]*)/get_main_recipes\(\)\s*\n((?:[ \t]+[^\n]*\n)+)", s, re.M):
            for g in re.findall(r"GLOB\.(\w+)", m.group(2)):
                binds.setdefault(m.group(1), []).append(g)
    return lists, binds


_cache = {}


def recipes(root):
    """[(stack type, recipe dict)] for every bound, non-adult recipe."""
    if root in _cache:
        return _cache[root]
    lists, binds = collect(root)
    out = []
    for stype, names in sorted(binds.items()):
        for n in names:
            for r in lists.get(n, []):
                if not NSFW.search(r["name"] + " " + r["result"]):
                    out.append((stype, r))
    _cache[root] = out
    return out


def EXTRA_ITEMS(root):
    """Items the recipes make, for import_content.py (it skips types it cannot draw)."""
    return {r["result"] for _, r in recipes(root) if r["result"].startswith("/obj/item")}


def STRUCTURES(root):
    """Structures and machines the recipes build, for import_station.py templates."""
    return {r["result"] for _, r in recipes(root) if not r["result"].startswith("/obj/item")}


if __name__ == "__main__":
    ROOT, RES = sys.argv[1], sys.argv[2]
    items = {i["type"] for i in json.load(open(os.path.join(RES, "Data", "items.json"), encoding="utf-8"))["items"]}
    by = {}
    for stype, r in recipes(ROOT):
        r = dict(r)
        r["item"] = r["result"] in items
        by.setdefault(stype, []).append(r)
    stacks = [{"type": t, "recipes": rs} for t, rs in sorted(by.items())]
    with open(os.path.join(RES, "Data", "stack_recipes.json"), "w", encoding="utf-8") as f:
        json.dump({"stacks": stacks}, f, ensure_ascii=False, indent=1)
    sys.stdout.reconfigure(encoding="utf-8")
    print("stacks", len(stacks), "recipes", sum(len(s["recipes"]) for s in stacks),
          "items known", sum(1 for s in stacks for r in s["recipes"] if r["item"]))
