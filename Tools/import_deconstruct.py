"""How BlueMoon takes map objects apart: which tool, how long, what falls out.

Usage: python -E Tools/import_deconstruct.py <BlueMoon root> <Unity Resources dir>   (after import_station.py)
Writes Resources/Data/deconstruct.json: { type: { tool, seconds, drops: [{type, amount}], unanchor } }.

For every object type on our map (structures and machines without a circuit board) the nearest definitions along its
parent chain are read:
  * the tool procs (wrench_act, screwdriver_act, crowbar_act, welder_act, wirecutter_act; attackby checking
    tool_behaviour == TOOL_X or istype(W, /obj/item/x)): the first whose body takes the thing apart (deconstruct(),
    qdel(src), new ...) is the tool, its use_tool(..., N) delay the time (deciseconds);
  * deconstruct(): what it makes — `new /obj/... (loc, N)` lines and the vars it names (buildstacktype /
    buildstackamount, material_drop / material_drop_amount, framestack / framestackamount, buildstack);
  * a wrench_act that only toggles anchored (default_unfasten_wrench / set_anchored) marks it as unanchorable.
NODECONSTRUCT and INDESTRUCTIBLE things are left out.
"""
import json, os, re, sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from dm_types import DMTypes

TOOLS = ["wrench", "screwdriver", "crowbar", "welder", "wirecutter"]
PROC_RE = re.compile(r"^(/obj/[\w/]+?)/(?:proc/)?(\w+)\((.*)$")


def procs(root):
    """{(type, proc): body} for every proc defined at column 0 in the code."""
    out = {}
    for base in ("code", "modular_bluemoon", "modular_citadel", "modular_sand", "modular_splurt"):
        top = os.path.join(root, base)
        if not os.path.isdir(top):
            continue
        for r, _, fs in os.walk(top):
            for f in fs:
                if not f.endswith(".dm"):
                    continue
                lines = open(os.path.join(r, f), encoding="utf-8", errors="ignore").read().split("\n")
                i = 0
                while i < len(lines):
                    m = PROC_RE.match(lines[i])
                    if not m:
                        i += 1
                        continue
                    body = []
                    j = i + 1
                    while j < len(lines) and (lines[j].startswith(("\t", " ")) or lines[j].strip() == ""):
                        body.append(lines[j])
                        j += 1
                    out[(m.group(1), m.group(2))] = "\n".join(body)
                    i = j
    return out


def main():
    root, res = sys.argv[1], sys.argv[2]
    db = DMTypes.load(root)
    P = procs(root)
    st = json.load(open(os.path.join(res, "Stations", "BoxStation", "station.json"), encoding="utf-8-sig"))
    machines = {m.get("type") for m in st.get("machines", [])}
    types = sorted({o["type"] for o in st["objects"] if o.get("type")})

    def chain(t):
        while t and t.startswith("/obj"):
            yield t
            t = db.parent(t)

    def nearest(t, name):
        for a in chain(t):
            if (a, name) in P:
                return a, P[(a, name)]
        return None, None

    def var(t, name):
        return db.var(t, name)

    def num(raw, default=0):
        v = db.number(raw, None) if raw else None
        return int(v) if v is not None else default

    def path_of(raw):
        m = re.search(r"(/obj/[\w/]+)", raw or "")
        return m.group(1) if m else None

    out = {}
    for t in types:
        if not t.startswith(("/obj/structure", "/obj/machinery")) or t.startswith(("/obj/machinery/door", "/obj/structure/window",
                "/obj/structure/grille", "/obj/structure/table", "/obj/structure/lattice", "/obj/structure/cable", "/obj/machinery/atmospherics",
                # their own paths: computers come apart into a frame with the board, APCs and solars belong to the power
                # net, lamps are light sources, canisters hold gas, shuttle parts fly
                "/obj/machinery/computer", "/obj/machinery/power", "/obj/machinery/light", "/obj/machinery/portable_atmospherics",
                "/obj/structure/shuttle", "/obj/machinery/door", "/obj/structure/disposalpipe", "/obj/machinery/disposal")):
            continue
        flags = (var(t, "flags_1") or "") + " " + (var(t, "resistance_flags") or "")
        if "NODECONSTRUCT" in flags or "INDESTRUCTIBLE" in flags:
            continue
        if t in machines and (var(t, "circuit") or "null").strip() not in ("null", ""):
            continue   # machines with a board: the screwdriver + crowbar path (StationSim.Construction TakeApart)
        tool, secs, unanchor = None, 2.0, False
        for tl in TOOLS:
            owner, body = nearest(t, tl + "_act")
            if body is None:
                continue
            takes = "deconstruct(" in body or "qdel(src)" in body or re.search(r"\bnew\s+/obj", body)
            fasten = "default_unfasten_wrench" in body or "set_anchored" in body or "anchored = !anchored" in body
            if takes:
                tool = tl
                m = re.search(r"use_tool\([^,]*,[^,]*,\s*([\d.]+)", body)
                if m:
                    secs = float(m.group(1)) / 10.0
                break
            if tl == "wrench" and fasten:
                unanchor = True
        if tool is None:
            owner, body = nearest(t, "attackby")
            if body:
                for tl in TOOLS:
                    behaviour = "TOOL_" + ("WELDER" if tl == "welder" else tl.upper())
                    if (behaviour in body or ("/obj/item/" + tl) in body) and ("deconstruct(" in body or "qdel(src)" in body or "new /obj" in body):
                        tool = tl
                        m = re.search(r"use_tool\([^,]*,[^,]*,\s*([\d.]+)", body)
                        if m:
                            secs = float(m.group(1)) / 10.0
                        break
        if tool is None and not unanchor:
            continue
        drops = []
        owner, body = nearest(t, "deconstruct")
        if body:
            for m in re.finditer(r"new\s+(/obj/[\w/]+)\s*\(\s*[\w.]+\s*(?:,\s*(\d+))?", body):
                if m.group(1).startswith("/obj/item"):
                    drops.append({"type": m.group(1), "amount": int(m.group(2) or 1)})
            for tv, av in (("buildstacktype", "buildstackamount"), ("material_drop", "material_drop_amount"), ("framestack", "framestackamount"), ("buildstack", "buildstackamount")):
                if tv in body and path_of(var(t, tv)):
                    drops.append({"type": path_of(var(t, tv)), "amount": max(1, num(var(t, av), 1))})
        # the same drop named twice (a var and its line): once
        seen, uniq = set(), []
        for d in drops:
            if d["type"] not in seen:
                seen.add(d["type"])
                uniq.append(d)
        out[t] = {"tool": tool or "", "seconds": round(min(max(secs, 0.5), 10.0), 1), "drops": uniq[:4], "unanchor": unanchor}
    with open(os.path.join(res, "Data", "deconstruct.json"), "w", encoding="utf-8") as f:
        json.dump({"objects": [dict(type=k, **v) for k, v in sorted(out.items())]}, f, ensure_ascii=False, indent=0)
    n_tool = sum(1 for v in out.values() if v["tool"])
    print("map object types %d, deconstructable %d, with drops %d, unanchor only %d" % (len(types), n_tool, sum(1 for v in out.values() if v["drops"]), sum(1 for v in out.values() if not v["tool"])))


if __name__ == "__main__":
    main()
