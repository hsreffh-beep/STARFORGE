"""Which map objects BlueMoon leaves unfastened (anchored = FALSE): those can be pulled about.

Usage: python -E Tools/import_anchored.py <BlueMoon root> <Unity Resources dir>

Reads every object type on the station map and resolves its inherited `anchored` var with dm_types. Writes
Resources/Data/anchored.json: {"unanchored": [type, ...]} — water and fuel tanks, kegs, unbolted chairs, bookcases,
frames, carts, statues, closets and crates (closets are machines in STARFORGE but follow the same rule).
"""
import json, os, re, sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from dm_types import DMTypes

ROOT, RES = sys.argv[1], sys.argv[2]
db = DMTypes.load(ROOT)
station = json.load(open(os.path.join(RES, "Stations", "BoxStation", "station.json"), encoding="utf-8-sig"))
types = sorted({o["type"] for o in station["objects"] if o["kind"] not in ("decal", "lattice")})
ADULT = re.compile(r"(semen|\bcum\b|lewd|arous|aphro|genital|breast|penis|dildo|buttplug|bdsm|vibrator|fleshlight|chastity|condom)", re.I)   # 18+ never ships
loose = [t for t in types if (db.var(t, "anchored") or "").strip().upper() in ("FALSE", "0") and not ADULT.search(t)]
# frames and girders built during the shift (their own rules live in StationSim.Construction)
for t in ("/obj/structure/frame/machine", "/obj/structure/frame/computer"):
    if t not in loose and (db.var(t, "anchored") or "").strip().upper() in ("FALSE", "0"):
        loose.append(t)
with open(os.path.join(RES, "Data", "anchored.json"), "w", encoding="utf-8") as f:
    json.dump({"source": "BlueMoon anchored var (inherited)", "unanchored": sorted(loose)}, f, ensure_ascii=False, indent=0)
print("types on the map:", len(types), "unanchored:", len(loose))
