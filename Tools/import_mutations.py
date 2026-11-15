"""BM genetic mutations (code/datums/mutations/*.dm) into Resources/Data/mutations.json.

Usage: python -E Tools/import_mutations.py <BlueMoon root> <Unity Resources dir>
Each /datum/mutation/human/X gets: name, desc, quality (POSITIVE / NEGATIVE / MINOR_NEGATIVE), locked, difficulty
(missing genes at birth, default 8), instability, blocks (gene blocks of 4 pairs, default 4), the gain/lose texts, and
the conflicts list. Subtypes inherit from their parent type, as DM does.
"""
import json, os, re, sys

ROOT, RES = sys.argv[1], sys.argv[2]
SRC = os.path.join(ROOT, "code", "datums", "mutations")
BASE = "/datum/mutation/human"

defs = {}
order = []
traits = {}   # mutation type -> the TRAIT_ names its on_acquiring adds (ADD_TRAIT(owner, TRAIT_X, ...))
for fn in sorted(os.listdir(SRC)):
    if not fn.endswith(".dm"):
        continue
    cur = None
    acq = None
    for line in open(os.path.join(SRC, fn), encoding="utf-8", errors="replace"):
        line = line.rstrip("\r\n")
        pm = re.match(r"^(/datum/mutation/human[\w/]*)/on_acquiring\(", line)
        if pm:
            cur = None
            acq = pm.group(1)
            continue
        if line.startswith("	") and acq:
            for tr in re.findall(r"ADD_TRAIT\(owner,\s*(TRAIT_\w+)", line):
                traits.setdefault(acq, []).append(tr)
        elif line.strip() and not line.startswith("	"):
            acq = None
        m = re.match(r"^(/datum/mutation/human[\w/]*)\s*$", line)
        if m:
            cur = m.group(1)
            if cur not in defs:
                defs[cur] = {}
                order.append(cur)
            continue
        if not line.startswith("\t") and line.strip():
            cur = None
            continue
        if cur is None:
            continue
        v = re.match(r"^\t(\w+)\s*=\s*(.+?)\s*(//.*)?$", line)
        if v:
            defs[cur][v.group(1)] = v.group(2)


def strip_html(s):
    s = re.sub(r"<[^>]+>", "", s)
    return s.replace("\\n", " ").strip()


def text(v):
    if v is None:
        return ""
    m = re.match(r'^"(.*)"$', v)
    return strip_html(m.group(1)) if m else ""


def resolved(t, key):
    while t.startswith(BASE):
        d = defs.get(t, {})
        if key in d:
            return d[key]
        if t == BASE:
            break
        t = t.rsplit("/", 1)[0]
    return None


def num(t, key, default):
    v = resolved(t, key)
    try:
        return float(v)
    except (TypeError, ValueError):
        return default


out = []
for t in order:
    if t == BASE:
        continue
    q = (resolved(t, "quality") or "").strip()
    conflicts = re.findall(r"(/datum/mutation/human[\w/]*|[A-Z_]{3,})", resolved(t, "conflicts") or "")
    out.append({
        "type": t, "name": text(resolved(t, "name")), "desc": text(resolved(t, "desc")),
        "quality": q if q in ("POSITIVE", "NEGATIVE", "MINOR_NEGATIVE") else "",
        "locked": (resolved(t, "locked") or "").strip() in ("TRUE", "1"),
        "difficulty": int(num(t, "difficulty", 8)), "instability": int(num(t, "instability", 0)), "blocks": int(num(t, "blocks", 4)),
        "gain": text(resolved(t, "text_gain_indication")), "lose": text(resolved(t, "text_lose_indication")),
        "conflicts": conflicts, "traits": sorted(set(traits.get(t, []))),
    })

path = os.path.join(RES, "Data", "mutations.json")
with open(path, "w", encoding="utf-8") as f:
    json.dump({"mutations": out}, f, ensure_ascii=False, indent=1)
print("mutations:", len(out), "pool:", sum(1 for m in out if m["quality"] and not m["locked"]))
