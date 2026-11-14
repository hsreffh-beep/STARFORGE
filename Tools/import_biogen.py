"""BM biogenerator designs as data for StationSim.Biogen.

Usage: python -E Tools/import_biogen.py <BlueMoon root> <Unity Resources dir>

Writes Resources/Data/biogen.json: every /datum/design with build_type BIOGENERATOR and the "initial" category (the
biogenerator's autounlocking techweb researches those), with its name, biomass cost, the reagents it pours into the
container (make_reagents) and the thing it builds (build_path), and its shown category.
"""
import json, os, re, sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from dm_types import DMTypes

ROOT, RES = sys.argv[1], sys.argv[2]
ADULT = re.compile(r"(lewd|arous|aphro|crocin|dildo|semen|lust|kink)", re.I)


def main():
    db = DMTypes.load(ROOT)
    out = []
    for t in sorted(db.types):
        if not t.startswith("/datum/design/"):
            continue
        if "BIOGENERATOR" not in (db.var(t, "build_type") or ""):
            continue
        cats = re.findall(r'"([^"]+)"', db.var(t, "category") or "")
        if "initial" not in cats:
            continue
        cost = 0
        m = re.search(r"/datum/material/biomass\s*=\s*([\d.]+)", db.var(t, "materials") or "")
        if m:
            cost = float(m.group(1))
        reagents = [{"id": r, "amount": float(a)} for r, a in re.findall(r"(/datum/reagent/[\w/]+)\s*=\s*([\d.]+)", db.var(t, "make_reagents") or "")]
        build = (db.var(t, "build_path") or "").strip()
        name = db.string(db.var(t, "name")) or t.split("/")[-1]
        if ADULT.search(t + name + build + " ".join(r["id"] for r in reagents)):
            continue
        if cost <= 0 or (not reagents and not build.startswith("/obj/item")):
            continue
        out.append({"id": db.string(db.var(t, "id")) or t.split("/")[-1], "name": name, "cost": cost, "reagents": reagents,
                    "path": build if build.startswith("/obj/item") else "", "category": next((c for c in cats if c != "initial"), "Misc")})
    with open(os.path.join(RES, "Data", "biogen.json"), "w", encoding="utf-8") as f:
        json.dump({"designs": out}, f, ensure_ascii=False, indent=1)
    print("biogen designs: %d" % len(out))


main()
