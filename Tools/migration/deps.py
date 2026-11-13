"""Dependency Analyzer: the links between the extracted resources.

  map cell type  -> DM type (exists?)                         every type a map places
  DM type        -> icon .dmi (exists?) -> icon_state (in the DMI?)   inherited through parent_type, as BYOND does
  DM type        -> sounds it names (exist?)
  design         -> build_path (a DM type?) ; techweb node -> design ids, prereq nodes
  DMI file       -> used by a DM type or a .dm reference? (unused sprites)
Writes <work>/deps/dependencies.json; the report DEPENDENCIES.md is made from it.
"""
import json, os, re
from collections import Counter, defaultdict

STR = re.compile(r'^"(.*)"$')
ICON = re.compile(r"^'([^']+\.dmi)'$")


def resolve(types, t, var, depth=0):
    """A var as BYOND sees it: the type's own value, else its parent's."""
    while t and depth < 64:
        d = types.get(t)
        if d is None:
            return None
        v = d["vars"].get(var)
        if v is not None:
            return v
        t = d["parent"]
        depth += 1
    return None


def analyze(work):
    root = work.root
    types = json.load(open(os.path.join(root, "dm", "types.json"), encoding="utf-8"))
    refs = json.load(open(os.path.join(root, "dm", "references.json"), encoding="utf-8"))
    prod = json.load(open(os.path.join(root, "dm", "production.json"), encoding="utf-8"))
    dmi_states, real_name = {}, {}
    for r in work.state["stages"].get("dmi", {}).get("done", {}):
        jp = os.path.join(root, "dmi", r + ".json")
        if os.path.exists(jp):
            # keyed in lower case: BYOND (a Windows program) finds 'icons/mob/ai.dmi' as icons/mob/AI.dmi
            dmi_states[r.lower()] = {s["name"] for s in json.load(open(jp, encoding="utf-8"))["states"]}
            real_name[r.lower()] = r
    # every type -> its icon and state
    icon_of = {}
    missing_icon, missing_state = Counter(), defaultdict(set)
    used_dmi = Counter()
    for t in types:
        if not t.startswith(("/obj", "/mob", "/turf", "/area")):
            continue
        iv = resolve(types, t, "icon")
        m = ICON.match((iv or "").strip())
        if not m:
            continue
        key = m.group(1).replace("\\", "/").lower()
        sv = (resolve(types, t, "icon_state") or "").strip()
        sm = STR.match(sv)
        state = sm.group(1) if sm else None
        if key not in dmi_states:
            icon_of[t] = [m.group(1), state]
            missing_icon[m.group(1)] += 1
            continue
        icon = real_name[key]
        icon_of[t] = [icon, state]
        used_dmi[key] += 1
        if state is not None and "[" not in state and state not in dmi_states[key]:
            missing_state[icon].add(state)
    for i in refs["icons"]:
        if i.lower() in dmi_states:
            used_dmi[i.lower()] += 1
    unused_dmi = sorted(real_name[r] for r in dmi_states if r not in used_dmi)
    # maps -> types
    map_types = Counter()
    unknown_by_map = {}
    for r, rec in work.state["stages"].get("dmm", {}).get("done", {}).items():
        jp = os.path.join(root, "dmm", r + ".json")
        if not os.path.exists(jp):
            continue
        tc = json.load(open(jp, encoding="utf-8"))["types"]
        for t, n in tc.items():
            map_types[t] += n
        unk = [t for t in tc if t not in types]
        if unk:
            unknown_by_map[r] = sorted(unk)
    unknown_map_types = sorted({t for u in unknown_by_map.values() for t in u})
    ids = {d["id"] for d in prod["designs"]}
    out = {
        "types_with_icon": len(icon_of),
        "missing_icon_files": dict(missing_icon.most_common()),
        "missing_icon_states": {k: sorted(v) for k, v in sorted(missing_state.items())},
        "missing_icon_state_count": sum(len(v) for v in missing_state.values()),
        "unused_dmi": unused_dmi,
        "dmi_count": len(dmi_states),
        "map_type_count": len(map_types),
        "map_placements": sum(map_types.values()),
        "unknown_map_types": unknown_map_types,
        "unknown_by_map": unknown_by_map,
        "top_map_types": map_types.most_common(60),
        "sounds_missing": sorted(s for s, v in refs["sounds"].items() if not v["exists"]),
        "icons_missing": sorted(i for i, v in refs["icons"].items() if not v["exists"]),
        "designs": len(prod["designs"]),
        "designs_bad_path": sorted({d["build_path"] for d in prod["designs"] if d["build_path"] and d["build_path"] not in types}),
        "techweb_nodes": len(prod["techweb"]),
        "techweb_missing_designs": sorted({d for n in prod["techweb"] for d in n["designs"] if d not in ids}),
        "crafting": len(prod["crafting"]),
        "crafting_bad_result": sorted({c["result"] for c in prod["crafting"] if c["result"] and c["result"] not in types}),
    }
    work.write_json("deps/dependencies.json", out)
    work.write_json("deps/icon_of.json", icon_of, compact=True)
    print("deps: %d types with icons, %d missing icon files, %d missing states, %d unused DMI, %d map types (%d unknown)"
          % (len(icon_of), len(missing_icon), out["missing_icon_state_count"], len(unused_dmi), len(map_types), len(unknown_map_types)))
    return out
