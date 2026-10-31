"""Oracle for the pipe networks: builds BM pipenets from station.json and shows how gas reaches the vents.

Usage: python -E Tools/check_pipes.py Assets/STARFORGE/Resources/Stations/BoxStation/station.json
Rules (BM atmosinit): a pipe or device connects to the device on the neighbouring tile in each of its node directions
if that device has a node pointing back and both are on the same piping layer (layer manifolds join every layer).
"""
import json, sys
from collections import Counter, defaultdict

f = json.load(open(sys.argv[1], encoding="utf-8"))
VEC = {1: (0, 1), 2: (0, -1), 4: (1, 0), 8: (-1, 0)}
REV = {1: 2, 2: 1, 4: 8, 8: 4}
P = f["pipes"]
parent = list(range(len(P)))


def find(a):
    while parent[a] != a:
        parent[a] = parent[parent[a]]
        a = parent[a]
    return a


at = defaultdict(list)
for i, p in enumerate(P):
    at[(p["x"], p["y"])].append(i)


def layers_ok(a, b):
    return a["kind"] == "layer" or b["kind"] == "layer" or a["layer"] == b["layer"]


for i, p in enumerate(P):
    for d, (dx, dy) in VEC.items():
        if not p["dirs"] & d:
            continue
        for j in at[(p["x"] + dx, p["y"] + dy)]:
            q = P[j]
            if q["dirs"] & REV[d] and layers_ok(p, q):
                parent[find(i)] = find(j)
net = [find(i) for i in range(len(P))]
sizes = Counter(net)
print("pipes", len(P), "nets", len(sizes), "largest", sizes.most_common(6))


def turn(d, ang):
    order = [1, 4, 2, 8]   # clockwise
    k = order.index(d)
    return order[(k + ang // 90) % 4]


def node_net(x, y, d, layer):
    dx, dy = VEC.get(d, (0, 0))
    for j in at[(x + dx, y + dy)]:
        q = P[j]
        if q["dirs"] & REV[d] and (q["kind"] == "layer" or q["layer"] == layer):
            return net[j]
    return None


def nodes(m):
    d = m["dir"] if m["dir"] in VEC else 2
    c = m["cls"]
    if c in ("pump", "valve"):
        return {"in": node_net(m["x"], m["y"], REV[d], m["layer"]), "out": node_net(m["x"], m["y"], d, m["layer"])}
    if c in ("filter", "mixer"):
        side = turn(d, 270 if not m["flipped"] else 90)
        return {"in": node_net(m["x"], m["y"], REV[d], m["layer"]), "side": node_net(m["x"], m["y"], side, m["layer"]),
                "out": node_net(m["x"], m["y"], d, m["layer"])}
    return {"n": node_net(m["x"], m["y"], d, m["layer"])}


vent_nets = Counter()
scrub_nets = Counter()
for m in f["machines"]:
    if m["cls"] == "vent":
        vent_nets[nodes(m)["n"]] += 1
    if m["cls"] == "scrubber":
        scrub_nets[nodes(m)["n"]] += 1
print("vents by net", vent_nets.most_common(5), "unconnected", vent_nets[None])
print("scrubbers by net", scrub_nets.most_common(5), "unconnected", scrub_nets[None])
distro = vent_nets.most_common(1)[0][0]
waste = scrub_nets.most_common(1)[0][0]
for m in f["machines"]:
    if m["cls"] in ("pump", "valve", "filter", "mixer", "injector", "gas_tank", "connector") or (m["cls"] == "vent" and "siphon" in m["type"]):
        n = nodes(m)
        if distro in n.values() or waste in n.values() or m["cls"] in ("gas_tank",) or "siphon" in m["type"]:
            tag = {v: k for k, v in n.items()}
            print("%-9s %-32s at %s %s %s" % (m["cls"], m["name"][:32], (m["x"], m["y"]), "DISTRO:" + tag.get(distro, "-"), "WASTE:" + tag.get(waste, "-")),
                  {k: (v, sizes.get(v)) for k, v in n.items()})
