"""Handheld gear from BM as data for StationSim.Gear (tg wiki "Objects": Head of Staff equipment, general items).

Usage: python -E Tools/import_gear.py <BlueMoon root> <Unity Resources dir>

Writes Resources/Data/gear.json:
  remotes   /obj/item/door_remote (control_wand.dm): department, the access list (get_region_accesses(region_access)
            from code/modules/jobs/access.dm, plus extra_access), our_domain (areas it may open although restricted)
  restricted  the areas a remote does not open outside its domain (control_wand.dm restricted_areas)
  gps       /obj/item/gps (gps.dm): gpstag of each type
"""
import json, os, re, sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from dm_types import DMTypes

ROOT, RES = sys.argv[1], sys.argv[2]
db = DMTypes.load(ROOT)
S = lambda raw: db.string(raw) if raw else None


def read(rel):
    return open(os.path.join(ROOT, rel), encoding="utf-8", errors="replace").read()


def access_numbers(raw):
    out = []
    for tok in re.findall(r"ACCESS_\w+", raw or ""):
        n = db.number(tok)
        if n is not None and int(n) not in out:
            out.append(int(n))
    return out


def regions():
    src = read("code/modules/jobs/access.dm")
    body = src[src.index("/proc/get_region_accesses(code)"):]
    body = body[:body.index("/proc/get_region_accesses_name")]
    out = {}
    for code, lst in re.findall(r"if\((\d+)\)[^\n]*\n\s*return list\(([^)]*)\)", body):
        out[int(code)] = access_numbers(lst)
    return out


def paths(raw):
    return re.findall(r"(/area[\w/]*)", raw or "")


def main():
    reg = regions()
    src = read("code/game/objects/items/control_wand.dm")
    m = re.search(r"restricted_areas = list\((.*?)\)\n", src, re.S)
    restricted = paths(m.group(1)) if m else []
    items = {i["type"] for i in json.load(open(os.path.join(RES, "Data", "items.json"), encoding="utf-8-sig"))["items"]}
    remotes = []
    for t in sorted(x for x in items if x.startswith("/obj/item/door_remote")):
        code = int(db.number(db.var(t, "region_access"), 1))
        acc = [] if code == 0 else list(reg.get(code, []))
        for a in access_numbers(db.var(t, "extra_access")):
            if a not in acc:
                acc.append(a)
        remotes.append({"type": t, "department": S(db.var(t, "department")) or "civilian", "all": code == 0,
                        "access": acc, "domain": paths(db.var(t, "our_domain"))})
    gps = [{"type": t, "tag": S(db.var(t, "gpstag")) or "COM0"} for t in sorted(x for x in items if x.startswith("/obj/item/gps"))]
    # implanters and implant cases (implanter.dm, implantcase.dm): the implant each starts with (imp_type)
    adult = re.compile(r"(slave|lewd|arous|aphro|kink|bdsm)", re.I)
    implants = []
    for t in sorted(x for x in items if x.startswith(("/obj/item/implanter", "/obj/item/implantcase"))):
        imp = (db.var(t, "imp_type") or "").strip()
        if adult.search(t) or adult.search(imp):
            continue
        implants.append({"type": t, "implant": imp if imp.startswith("/obj/item/implant") else ""})
    # gas tanks (tanks.dm, tank_types.dm): volume and the gas populate_gas() puts in, as atmospheres per gas
    src_tanks = read("code/game/objects/items/tanks/tank_types.dm")
    pops = {}
    for m in re.finditer(r"^(/obj/item/tank[\w/]*)/populate_gas\(\)\n((?:\t.*\n)*)", src_tanks, re.M):
        gases = {}
        for g, atm, frac in re.findall(r"set_moles\(GAS_(\w+),\s*\((\d+(?:\.\d+)?)\*ONE_ATMOSPHERE\)\*volume/\(R_IDEAL_GAS_EQUATION\*T20C\)\s*(?:\*\s*(\w+))?", m.group(2)):
            k = {"O2": "o2", "N2": "n2", "PLASMA": "pl", "NITROUS": "n2o", "CO2": "co2"}.get(g)
            if not k:
                continue
            share = {"O2STANDARD": 0.21, "N2STANDARD": 0.79}.get(frac, 1.0) if frac else 1.0
            gases[k] = gases.get(k, 0.0) + float(atm) * share
        pops[m.group(1)] = gases
    tanks = []
    for t in sorted(x for x in items if x.startswith("/obj/item/tank/")):
        p, gases = t, None
        while p and p.startswith("/obj/item/tank"):
            if p in pops:
                gases = pops[p]
                break
            p = p.rsplit("/", 1)[0]
        tanks.append({"type": t, "volume": float(db.number(db.var(t, "volume"), 70) or 70), "gas": gases or {}})
    with open(os.path.join(RES, "Data", "gear.json"), "w", encoding="utf-8") as f:
        json.dump({"remotes": remotes, "restricted": restricted, "gps": gps, "implants": implants, "tanks": tanks}, f, ensure_ascii=False, indent=1)
    print("gear: %d door remotes, restricted %s, %d GPS types, %d implanters/cases" % (len(remotes), restricted, len(gps), len(implants)))


main()
