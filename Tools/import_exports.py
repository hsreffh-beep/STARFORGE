"""BM cargo exports as data for StationSim.Exports.

Usage: python -E Tools/import_exports.py <BlueMoon root> <Unity Resources dir>

Writes Resources/Data/exports.json: every /datum/export of code/modules/cargo/exports (in the order the DM compiler
meets them, which is the order sell() tries them), with cost, k_elasticity, export_types, exclude_types,
include_subtypes, unit_name, whether it counts a stack's amount, and its category (only EXPORT_CARGO is sold by the
supply shuttle; contraband and emag ones are left out, like an un-emagged console).
"""
import json, os, re, sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from dm_types import DMTypes

ROOT, RES = sys.argv[1], sys.argv[2]
ADULT = re.compile(r"(lewd|arous|aphro|dildo|buttplug|bdsm|vibrator|fleshlight|chastity|condom|kink|bondage|fetish|semen|genital)", re.I)


def main():
    db = DMTypes.load(ROOT)
    files = ["code/modules/cargo/exports.dm"] + sorted(os.path.join("code/modules/cargo/exports", f).replace("\\", "/")
                                                      for f in os.listdir(os.path.join(ROOT, "code/modules/cargo/exports")) if f.endswith(".dm"))
    order = []
    for rel in files:
        text = open(os.path.join(ROOT, rel), encoding="utf-8", errors="replace").read()
        for m in re.finditer(r"^(/datum/export[\w/]*)\s*$", text, re.M):
            if m.group(1) not in order:
                order.append(m.group(1))
    out = []
    for t in order:
        types = re.findall(r"(/[\w/]+)", db.var(t, "export_types") or "")
        if not types:
            continue
        cat = db.var(t, "export_category") or "EXPORT_CARGO"
        if "CONTRABAND" in cat or "EMAG" in cat or "PIRATE" in cat:
            continue
        if any(ADULT.search(x) for x in types):
            continue
        k = db.var(t, "k_elasticity") or "1/100"
        try:
            kv = eval(k.replace("1.", "1.0"), {"__builtins__": {}}) if re.match(r"^[\d./ ()+*-]+$", k) else 0.01
        except Exception:
            kv = 0.01
        cost = db.number(db.var(t, "cost"), 100) or 0
        if cost <= 0:
            continue
        stack = t.startswith("/datum/export/stack") or t.startswith("/datum/export/material")
        mat = ""
        if t.startswith("/datum/export/material"):
            mid = db.var(t, "material_id") or ""
            if not mid.strip().startswith("/datum/material/"):
                continue                         # the base material export applies to nothing (no material_id)
            mat = mid.strip().rsplit("/", 1)[-1]
        incl = (db.var(t, "include_subtypes") or "TRUE").strip() not in ("FALSE", "0")
        out.append({"type": t, "cost": float(cost), "k": float(kv), "types": types,
                    "exclude": re.findall(r"(/[\w/]+)", db.var(t, "exclude_types") or ""), "subtypes": incl,
                    "unit": (db.string(db.var(t, "unit_name")) or ""), "stack": stack, "material": mat})
    with open(os.path.join(RES, "Data", "exports.json"), "w", encoding="utf-8") as f:
        json.dump({"exports": out}, f, ensure_ascii=False, indent=1)
    print("exports: %d" % len(out))


main()
