"""Medical data from BM for StationSim.Medical: blood compatibility and filled blood packs.

Usage: python -E Tools/import_medical.py <BlueMoon root> <Unity Resources dir>      (after import_content.py)

Writes Resources/Data/medical.json:
  safeBlood   get_safe_blood (code/modules/mob/living/blood.dm): for each blood type, the donor types it takes safely
  ivDrip      the IV drip's numbers (code/game/machinery/iv_drip.dm): units per process, blood pack multiplier,
              dripfeed units, units taken per process, process period
and patches Resources/Data/items.json: every /obj/item/reagent_containers/blood type gets its blood_type ("bloodType";
"random" for the random pack, which picks at spawn like its Initialize) and, when it has one, the 200 units of blood
its Initialize adds (reagents.add_reagent(/datum/reagent/blood, 200, ...)).
"""
import json, os, re, sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from dm_types import DMTypes

ROOT, RES = sys.argv[1], sys.argv[2]
db = DMTypes.load(ROOT)
BLOOD = "/datum/reagent/blood"


def read(rel):
    return open(os.path.join(ROOT, rel), encoding="utf-8", errors="replace").read()


def safe_blood():
    src = read("code/modules/mob/living/blood.dm")
    body = src[src.index("/proc/get_safe_blood"):]
    body = body[:body.index("var/safe = bloodtypes_safe")]
    body = re.sub(r"//.*", "", body)   # "HF" = list("HF"), // BLUEMOON EDIT - было "HF" = list("HF", "SY")
    out = []
    for key, lst in re.findall(r'"([^"]+)"\s*=\s*list\(([^)]*)\)', body):
        out.append({"type": key, "safe": re.findall(r'"([^"]+)"', lst)})
    return out


def pack_fill():
    src = read("code/modules/reagents/reagent_containers/blood_pack.dm")
    m = re.search(r"add_reagent\(/datum/reagent/blood,\s*(\d+)", src)
    return float(m.group(1)) if m else 200.0


def random_choices():
    src = read("code/modules/reagents/reagent_containers/blood_pack.dm")
    m = re.search(r"/obj/item/reagent_containers/blood/random/Initialize.*?pick\(([^)]*)\)", src, re.S)
    return re.findall(r'"([^"]+)"', m.group(1)) if m else []


def iv_numbers():
    src = read("code/game/machinery/iv_drip.dm")
    num = lambda pat, d: float(re.search(pat, src).group(1)) if re.search(pat, src) else d
    return {"inject": num(r"var/transfer_amount = (\d+)", 5), "dripfeed": num(r"transfer_amount = (\d+)\s*\n\s*if\(istype\(beaker, /obj/item/reagent_containers/blood", 1),
            "packMult": num(r"transfer_amount \*= (\d+)", 2), "take": num(r"amount = min\(amount, (\d+)\)", 4), "period": 2.0}


def main():
    safe = safe_blood()
    fill = pack_fill()
    items_path = os.path.join(RES, "Data", "items.json")
    data = json.load(open(items_path, encoding="utf-8-sig"))
    packs = 0
    for it in data["items"]:
        t = it["type"]
        if not t.startswith("/obj/item/reagent_containers/blood"):
            continue
        bt = "random" if t.endswith("/random") else db.string(db.var(t, "blood_type") or "") if (db.var(t, "blood_type") or "").strip() not in ("", "null") else ""
        it["bloodType"] = bt or ""
        if bt:
            it["reagents"] = [{"id": BLOOD, "amount": min(fill, it.get("volume") or fill)}]
            packs += 1
    with open(items_path, "w", encoding="utf-8") as f:
        json.dump(data, f, ensure_ascii=False, separators=(",", ":"))
    out = {"safeBlood": safe, "randomPack": random_choices(), "iv": iv_numbers()}
    with open(os.path.join(RES, "Data", "medical.json"), "w", encoding="utf-8") as f:
        json.dump(out, f, ensure_ascii=False, indent=1)
    print("medical: %d blood types, %d filled blood packs, random pick %s, IV %s" % (len(safe), packs, out["randomPack"], out["iv"]))


main()
