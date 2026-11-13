"""The DM code of BlueMoon as a database (not a line-by-line translation):
  types: every type path in tgstation.dme's include order, its parent, its own vars (raw DM), the procs it defines;
  systems: which game system each type belongs to (items, weapons, clothing, mobs, species, medical, chemistry, atmos,
           power, machinery, production, research, technology, robotics, mechs, circuits, consoles, shuttles, jobs,
           departments...), by path;
  references: every icon ('*.dmi') and sound ('*.ogg|wav') a .dm file names, with whether the file exists;
  production: /datum/design (build_path, materials, build_type: protolathe, autolathe, circuit imprinter, exosuit
              fabricator...), techweb nodes (prereq_ids, design_ids), crafting recipes (result, reqs, tools);
  ported: which types STARFORGE already has (items.json, the map's objects and machines, fauna, reagents).
"""
import json, os, re, sys
from collections import Counter, defaultdict

TOOLS = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, TOOLS)
from dm_types import DMTypes

SYSTEMS = [
    ("weapons", ("/obj/item/gun", "/obj/item/melee", "/obj/item/ammo", "/obj/item/grenade", "/obj/item/projectile", "/obj/projectile", "/obj/item/twohanded", "/obj/item/kinetic")),
    ("clothing", ("/obj/item/clothing",)),
    ("medical", ("/obj/item/reagent_containers/medigel", "/obj/item/stack/medical", "/obj/item/organ", "/obj/item/bodypart", "/obj/item/surgical", "/obj/item/scalpel",
                 "/obj/item/retractor", "/obj/item/hemostat", "/obj/item/cautery", "/obj/item/surgicaldrill", "/obj/item/circular_saw", "/datum/surgery", "/datum/disease",
                 "/obj/machinery/sleeper", "/obj/machinery/stasis", "/obj/machinery/atmospherics/components/unary/cryo_cell", "/obj/machinery/computer/operating")),
    ("chemistry", ("/datum/reagent", "/datum/chemical_reaction", "/obj/item/reagent_containers", "/obj/machinery/chem")),
    ("atmos", ("/obj/machinery/atmospherics", "/obj/machinery/portable_atmospherics", "/datum/gas", "/obj/machinery/airalarm", "/obj/item/tank")),
    ("power", ("/obj/machinery/power", "/obj/structure/cable", "/obj/item/stock_parts/cell", "/obj/machinery/gravity_generator", "/obj/machinery/field")),
    ("production", ("/obj/machinery/rnd/production", "/obj/machinery/autolathe", "/obj/machinery/mecha_part_fabricator", "/obj/machinery/limbgrower", "/datum/design",
                    "/obj/machinery/mineral", "/obj/item/stack/sheet", "/datum/crafting_recipe", "/datum/stack_recipe")),
    ("research", ("/datum/techweb", "/obj/machinery/rnd", "/obj/machinery/computer/rdconsole", "/obj/item/disk/tech_disk", "/obj/item/disk/design_disk")),
    ("robotics", ("/mob/living/silicon", "/obj/item/robot_module", "/obj/item/borg", "/obj/item/robot_suit", "/obj/machinery/recharge_station", "/obj/item/mmi")),
    ("mechs", ("/obj/vehicle/sealed/mecha", "/obj/mecha", "/obj/item/mecha_parts", "/obj/structure/mecha_wreckage")),
    ("circuits", ("/obj/item/integrated_circuit", "/obj/item/electronic_assembly", "/obj/item/circuit_component", "/obj/item/integrated_electronics", "/obj/item/circuitboard", "/obj/item/electronics")),
    ("consoles", ("/obj/machinery/computer", "/obj/machinery/modular_computer", "/obj/item/modular_computer")),
    ("shuttles", ("/obj/docking_port", "/datum/map_template/shuttle", "/obj/machinery/computer/shuttle", "/obj/structure/shuttle", "/area/shuttle")),
    ("jobs", ("/datum/job", "/datum/outfit/job", "/obj/effect/landmark/start")),
    ("departments", ("/datum/department", "/area/")),
    ("species", ("/datum/species", "/datum/sprite_accessory", "/datum/quirk", "/datum/language")),
    ("mobs", ("/mob/",)),
    ("machinery", ("/obj/machinery",)),
    ("structures", ("/obj/structure",)),
    ("turfs", ("/turf",)),
    ("effects", ("/obj/effect", "/datum/effect_system")),
    ("items", ("/obj/item",)),
    ("datums", ("/datum",)),
]
PROC_RE = re.compile(r"^(/[\w/]+?)/(?:proc/|verb/)?(\w+)\(", re.M)


def system_of(t):
    for name, pre in SYSTEMS:
        if t.startswith(pre):
            return name
    return "other"


def analyze(bm, ported_types):
    db = DMTypes.load(bm)
    procs = defaultdict(set)
    icons, sounds = defaultdict(set), defaultdict(set)
    files = 0
    for base in ("code", "modular_bluemoon", "modular_citadel", "modular_sand", "modular_splurt", "_maps"):
        top = os.path.join(bm, base)
        if not os.path.isdir(top):
            continue
        for r, _, fs in os.walk(top):
            for f in fs:
                if not f.endswith(".dm"):
                    continue
                files += 1
                p = os.path.join(r, f)
                rp = os.path.relpath(p, bm).replace("\\", "/")
                text = open(p, encoding="utf-8", errors="ignore").read()
                for m in PROC_RE.finditer(text):
                    procs[m.group(1)].add(m.group(2))
                for m in re.finditer(r"'([\w/ .-]+\.dmi)'", text):
                    icons[m.group(1)].add(rp)
                for m in re.finditer(r"'([\w/ .-]+\.(?:ogg|wav|mp3|mid))'", text):
                    sounds[m.group(1)].add(rp)
    types = {}
    by_system = Counter()
    for t, vs in db.types.items():
        sysn = system_of(t)
        by_system[sysn] += 1
        types[t] = {"parent": db.parent(t), "system": sysn, "vars": {k: v for k, v in vs.items() if k != "parent_type"}, "procs": sorted(procs.get(t, ())),
                    "ported": t in ported_types}
    refs = {"icons": {i: {"exists": os.path.exists(os.path.join(bm, i)), "used_in": sorted(u)[:5], "uses": len(u)} for i, u in icons.items()},
            "sounds": {s: {"exists": os.path.exists(os.path.join(bm, s)), "used_in": sorted(u)[:5], "uses": len(u)} for s, u in sounds.items()}}
    S = lambda raw: db.string(raw) if raw else None
    P = lambda raw: re.findall(r"(/[\w/]+)", raw or "")
    designs, nodes, crafting = [], [], []
    for t in sorted(db.types):
        if t.startswith("/datum/design/") and db.var(t, "build_path"):
            designs.append({"type": t, "id": S(db.var(t, "id")) or t.rsplit("/", 1)[-1], "name": S(db.var(t, "name")), "build_path": (P(db.var(t, "build_path")) or [None])[0],
                            "build_type": (db.var(t, "build_type") or "").strip(), "materials": dict(re.findall(r"(/datum/material/\w+|MAT_\w+)\s*=\s*([\w.*/ ]+)", db.var(t, "materials") or "")),
                            "category": re.findall(r'"([^"]+)"', db.var(t, "category") or "")})
        elif t.startswith("/datum/techweb_node/"):
            nodes.append({"type": t, "id": S(db.var(t, "id")) or t.rsplit("/", 1)[-1], "name": S(db.var(t, "display_name")),
                          "prereqs": re.findall(r'"([^"]+)"', db.var(t, "prereq_ids") or ""), "designs": re.findall(r'"([^"]+)"', db.var(t, "design_ids") or ""),
                          "cost": (db.var(t, "research_costs") or "").strip()})
        elif t.startswith("/datum/crafting_recipe/") and db.var(t, "result"):
            crafting.append({"type": t, "name": S(db.var(t, "name")), "result": (P(db.var(t, "result")) or [None])[0],
                             "reqs": dict(re.findall(r"(/[\w/]+)\s*=\s*(\d+)", db.var(t, "reqs") or "")), "tools": P(db.var(t, "tools"))})
    design_ids = {d["id"] for d in designs}
    node_ids = {n["id"] for n in nodes}
    unresolved = {"node_prereqs": sorted({p for n in nodes for p in n["prereqs"] if p not in node_ids}),
                  "node_designs": sorted({d for n in nodes for d in n["designs"] if d not in design_ids}),
                  "design_paths": sorted({d["build_path"] for d in designs if d["build_path"] and d["build_path"] not in db.types}),
                  "icons": sorted(i for i, v in refs["icons"].items() if not v["exists"]),
                  "sounds": sorted(s for s, v in refs["sounds"].items() if not v["exists"])}
    return {"dm_files": files, "type_count": len(types), "by_system": dict(by_system), "types": types, "references": refs,
            "production": {"designs": designs, "techweb": nodes, "crafting": crafting}, "unresolved": unresolved}, db
