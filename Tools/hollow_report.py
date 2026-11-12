"""Which BlueMoon things are still hollow in STARFORGE: drawn, but with nothing behind them.

Usage: python -E Tools/hollow_report.py   (writes docs/HOLLOW.md)

A map object is alive when the simulation runs it: a machine class (station.json machines), a kind the simulation
handles (doors, windows, grilles, tables, seats, closets, lights, pipes, cables...), or a type the C# code names (any
"/obj/..." string literal in Scripts that is a prefix of it). An item is alive when it does something: a weapon (force),
a tool, a kind, a container of reagents, storage, clothing with a slot, a stack, or a type the code names.
Everything else is listed, most common first: the next things to port.
"""
import json, os, re
from collections import Counter

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)
RES = os.path.join(ROOT, "Assets", "STARFORGE", "Resources")
SCRIPTS = os.path.join(ROOT, "Assets", "STARFORGE", "Scripts")
KINDS = {"door", "window", "grille", "table", "seat", "closet", "light", "lattice", "decal", "sign", "railing", "bed", "rack", "pipe",
         "vent", "plant", "machine", "girder", "statue", "curtain", "shower", "sink", "toilet", "mirror", "frame", "barricade"}

prefixes = set()
for root, _, files in os.walk(SCRIPTS):
    for f in files:
        if f.endswith(".cs"):
            for m in re.finditer(r'"(/obj/[\w/]+)', open(os.path.join(root, f), encoding="utf-8-sig", errors="ignore").read()):
                prefixes.add(m.group(1))
# "/obj/item" or "/obj/structure" alone says nothing about a type: a name counts from three path parts on
plist = sorted((q for q in prefixes if len([x for x in q.split("/") if x]) >= 3), key=len, reverse=True)


def named(t):
    return any(t.startswith(p) for p in plist)


st = json.load(open(os.path.join(RES, "Stations", "BoxStation", "station.json"), encoding="utf-8-sig"))
mach = {m.get("type") for m in st.get("machines", [])}
objs = Counter()
alive_o, hollow_o = Counter(), Counter()
for o in st["objects"]:
    t = o.get("type") or ""
    objs[t] += 1
    if t in mach or (o.get("kind") or "") in KINDS or named(t):
        alive_o[t] += 1
    else:
        hollow_o[t] += 1

it = json.load(open(os.path.join(RES, "Data", "items.json"), encoding="utf-8-sig"))
items = it["items"] if isinstance(it, dict) else it
alive_i, hollow_i = [], []
for d in items:
    t = d["type"]
    # "item" is the catch-all kind: a plain item does something only as a weapon, a tool, a container, storage, a stack,
    # something worn, or when the code names its type
    does = (d.get("force") or 0) >= 5 or d.get("tool") or (d.get("kind") or "item") != "item" or (d.get("volume") or 0) > 0 \
        or (d.get("storage") or 0) > 0 or d.get("slot") or d.get("stack") or d.get("reagents") or named(t)
    (alive_i if does else hollow_i).append(t)

lines = ["# Что ещё «пустышка»", "",
         "Генерирует `Tools/hollow_report.py`: объекты карты и предметы BlueMoon, за которыми в симуляции пока нет поведения.", "",
         "| | живые | пустышки | доля живых |", "|---|---|---|---|",
         "| объекты карты (штук) | %d | %d | %d %% |" % (sum(alive_o.values()), sum(hollow_o.values()), round(100 * sum(alive_o.values()) / max(1, sum(objs.values())))),
         "| типы объектов карты | %d | %d | %d %% |" % (len(alive_o), len(hollow_o), round(100 * len(alive_o) / max(1, len(alive_o) + len(hollow_o)))),
         "| типы предметов | %d | %d | %d %% |" % (len(alive_i), len(hollow_i), round(100 * len(alive_i) / max(1, len(items)))), "",
         "## Объекты карты без поведения (по числу на карте)", ""]
for t, n in hollow_o.most_common(150):
    lines.append("- `%s` ×%d" % (t, n))
lines += ["", "## Предметы без поведения", ""]
groups = Counter("/".join(t.split("/")[:4]) for t in hollow_i)
for g, n in groups.most_common(80):
    lines.append("- `%s/…` — %d" % (g, n))
os.makedirs(os.path.join(ROOT, "docs"), exist_ok=True)
open(os.path.join(ROOT, "docs", "HOLLOW.md"), "w", encoding="utf-8").write("\n".join(lines) + "\n")
print("map objects alive %d / hollow %d; item types alive %d / hollow %d" % (sum(alive_o.values()), sum(hollow_o.values()), len(alive_i), len(hollow_i)))
