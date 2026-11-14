"""BM supply packs (the cargo catalogue) as data for StationSim.Supply.

Usage: python -E Tools/import_supply.py <BlueMoon root> <Unity Resources dir>

Writes Resources/Data/supply.json: every orderable /datum/supply_pack of code/modules/cargo/packs with its name,
group, description, cost, contents (with repeats, in order), crate type and name, and the crate's access
(req_access / req_one_access as access numbers). Hidden (emag), contraband, special, drop-pod-only, admin-only and
18+ packs are left out, as on an un-hacked console.
"""
import json, os, re, sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from dm_types import DMTypes

ROOT, RES = sys.argv[1], sys.argv[2]
ADULT = re.compile(r"(lewd|arous|aphro|dildo|buttplug|bdsm|vibrator|fleshlight|chastity|condom|kink|bondage|fetish|semen|genital|slave|lust)", re.I)


def truthy(v):
    return (v or "FALSE").strip() not in ("FALSE", "0", "null", "")


def main():
    db = DMTypes.load(ROOT)

    def access(raw):
        out = []
        for tok in re.findall(r"ACCESS_\w+", raw or ""):
            n = db.number(tok)
            if n is not None and int(n) not in out:
                out.append(int(n))
        return out

    out = []
    for t in sorted(db.types):
        if not t.startswith("/datum/supply_pack/"):
            continue
        name = db.string(db.var(t, "name"))
        contains = re.findall(r"(/obj/[\w/]+|/mob/[\w/]+)", db.var(t, "contains") or "")
        if not name or not contains or name == "Crate":
            continue
        if any(truthy(db.var(t, v)) for v in ("hidden", "contraband", "special", "DropPodOnly", "admin_spawned")):
            continue
        desc = db.string(db.var(t, "desc")) or ""
        if ADULT.search(t + " " + name + " " + desc) or any(ADULT.search(c) for c in contains):
            continue
        out.append({"type": t, "name": name, "group": db.string(db.var(t, "group")) or "Misc", "desc": desc,
                    "cost": int(db.number(db.var(t, "cost"), 700) or 700), "contains": contains,
                    "crate": (db.var(t, "crate_type") or "/obj/structure/closet/crate").strip(),
                    "crateName": db.string(db.var(t, "crate_name")) or "crate",
                    "access": access(db.var(t, "access")), "accessAny": access(db.var(t, "access_any")),
                    "goody": (db.var(t, "goody") or "PACK_GOODY_NONE").strip() != "PACK_GOODY_NONE"})
    with open(os.path.join(RES, "Data", "supply.json"), "w", encoding="utf-8") as f:
        json.dump({"packs": out}, f, ensure_ascii=False, indent=1)
    groups = {}
    for p in out:
        groups[p["group"]] = groups.get(p["group"], 0) + 1
    print("supply packs: %d, locked %d %s" % (len(out), sum(1 for p in out if p["access"] or p["accessAny"]), groups))


main()
