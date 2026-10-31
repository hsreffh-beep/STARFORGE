"""Oracle for the power network: builds BM powernets from station.json and reports what is connected.

Usage: python -E Tools/check_power.py Assets/STARFORGE/Resources/Stations/BoxStation/station.json
Rules (BM cable.dm): a cable joins cables on its tile that share an end (0 = the knot in the middle) and cables on the
neighbouring tile whose end points back. Machines join the net of a knot cable (d1 = 0) on their own tile; an SMES takes
input from the terminal next to it and outputs to the knot under itself.
"""
import json, sys
from collections import Counter

f = json.load(open(sys.argv[1], encoding="utf-8"))
W = f["width"]
VEC = {1: (0, 1), 2: (0, -1), 4: (1, 0), 8: (-1, 0), 5: (1, 1), 6: (1, -1), 9: (-1, 1), 10: (-1, -1)}
REV = {1: 2, 2: 1, 4: 8, 8: 4, 5: 10, 10: 5, 6: 9, 9: 6}
cab = f["cables"]
parent = list(range(len(cab)))


def find(a):
    while parent[a] != a:
        parent[a] = parent[parent[a]]
        a = parent[a]
    return a


ends = {}
for i, c in enumerate(cab):
    for e in (c["d1"], c["d2"]):
        ends.setdefault((c["x"], c["y"], e), []).append(i)
for i, c in enumerate(cab):
    for e in (c["d1"], c["d2"]):
        for j in ends.get((c["x"], c["y"], e), []):
            parent[find(i)] = find(j)
        if e:
            dx, dy = VEC[e]
            for j in ends.get((c["x"] + dx, c["y"] + dy, REV[e]), []):
                parent[find(i)] = find(j)
net = [find(i) for i in range(len(cab))]
node = {}
for i, c in enumerate(cab):
    if c["d1"] == 0:
        node[(c["x"], c["y"])] = net[i]
sizes = Counter(net)
print("cables", len(cab), "nets", len(sizes), "largest", sizes.most_common(5))
by = {}
for m in f["machines"]:
    by.setdefault(m["cls"], []).append(m)
apcs = by.get("apc", [])
print("APCs on a net:", sum(1 for a in apcs if (a["x"], a["y"]) in node), "/", len(apcs))
apc_nets = Counter(node.get((a["x"], a["y"])) for a in apcs)
print("APC nets:", apc_nets.most_common(6))
for s in by.get("smes", []):
    out = node.get((s["x"], s["y"]))
    term = next((t for t in f["terminals"] if abs(t["x"] - s["x"]) + abs(t["y"] - s["y"]) == 1), None)
    tin = node.get((term["x"], term["y"])) if term else None
    print("SMES", s["name"], (s["x"], s["y"]), "out net", out, "size", sizes.get(out), "in net", tin, "size", sizes.get(tin))
for cls in ("collector", "emitter", "solar_control", "generator"):
    for m in by.get(cls, []):
        n = node.get((m["x"], m["y"]))
        print(cls, (m["x"], m["y"]), "net", n, "size", sizes.get(n))
solars = by.get("solar", [])
print("solars on a net:", sum(1 for s in solars if (s["x"], s["y"]) in node), "/", len(solars), Counter(node.get((s["x"], s["y"])) for s in solars).most_common(4))
