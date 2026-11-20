"""BlueMoon reagent dispensers into STARFORGE data: what each /obj/machinery/chem_dispenser subtype pours.

Usage: python -E Tools/import_dispensers.py <BlueMoon root> <Unity Resources dir>
Writes Resources/Data/dispensers.json:
  dispensers: type, name, kind (chem / soda / booze from dispenser_type), pour (dispensable_reagents),
              up1..up3 (upgrade_reagents, upgrade_reagents2, upgrade_reagents3), emag (emagged_reagents).
The recipe book of the dispenser UI is computed in the game from these lists and reagents.json reactions.
Data come from the user's own BlueMoon checkout (AGPL v3).
"""
import json, os, re, sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from dm_types import DMTypes

ROOT, RES = sys.argv[1], sys.argv[2]
db = DMTypes.load(ROOT)
PATH = re.compile(r"/datum/reagent[\w/]*")
KIND = {"DISPENSER_TYPE_SODA": "soda", "DISPENSER_TYPE_BOOZE": "booze"}


def paths(t, name):
    raw = db.var(t, name) or ""
    out = []
    for p in PATH.findall(raw):
        if p not in out:
            out.append(p)
    return out


dispensers = []
for t in sorted(x for x in db.types if x.startswith("/obj/machinery/chem_dispenser")):
    if "debug" in (db.string(db.var(t, "name")) or "") or t.endswith("/chem_synthesizer"):
        continue
    dispensers.append({
        "type": t,
        "name": db.string(db.var(t, "name")) or t.split("/")[-1],
        "kind": KIND.get((db.var(t, "dispenser_type") or "").strip(), "chem"),
        "pour": paths(t, "dispensable_reagents"),
        "up1": paths(t, "upgrade_reagents"),
        "up2": paths(t, "upgrade_reagents2"),
        "up3": paths(t, "upgrade_reagents3"),
        "emag": paths(t, "emagged_reagents"),
    })

out = os.path.join(RES, "Data", "dispensers.json")
with open(out, "w", encoding="utf-8") as f:
    json.dump({"dispensers": dispensers}, f, ensure_ascii=False, indent=1)
for d in dispensers:
    print(d["type"], d["kind"], len(d["pour"]), "+", len(d["up1"]) + len(d["up2"]) + len(d["up3"]), "emag", len(d["emag"]))
