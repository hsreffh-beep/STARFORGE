"""BM cargo bounties as data for StationSim.Bounties.

Usage: python -E Tools/import_bounties.py <BlueMoon root> <Unity Resources dir>

Writes Resources/Data/bounties.json: every item bounty of code/modules/cargo/bounties (/datum/bounty/item/...) with its
category (the path segment after item), name, description, reward, required_count, wanted_types, exclude_types,
include_subtypes. The 18+ category and the lewd ones are left out.
"""
import json, os, re, sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from dm_types import DMTypes

ROOT, RES = sys.argv[1], sys.argv[2]
ADULT = re.compile(r"(lewd|arous|aphro|dildo|buttplug|bdsm|vibrator|fleshlight|chastity|condom|kink|bondage|fetish|semen|genital|breast|penis)", re.I)


def main():
    db = DMTypes.load(ROOT)
    out = []
    for t in sorted(db.types):
        if not t.startswith("/datum/bounty/item/") or ADULT.search(t):
            continue
        name = db.string(db.var(t, "name"))
        desc = db.string(db.var(t, "description"))
        wanted = re.findall(r"(/obj/[\w/]+|/mob/[\w/]+)", db.var(t, "wanted_types") or "")
        if not name or not wanted or ADULT.search(name + " " + (desc or "")) or any(ADULT.search(w) for w in wanted):
            continue
        cat = t[len("/datum/bounty/item/"):].split("/")[0]
        out.append({"type": t, "cat": cat, "name": name, "desc": desc or "", "reward": int(db.number(db.var(t, "reward"), 1000) or 1000),
                    "count": int(db.number(db.var(t, "required_count"), 1) or 1), "wanted": wanted,
                    "exclude": re.findall(r"(/obj/[\w/]+|/mob/[\w/]+)", db.var(t, "exclude_types") or ""),
                    "subtypes": (db.var(t, "include_subtypes") or "TRUE").strip() not in ("FALSE", "0")})
    with open(os.path.join(RES, "Data", "bounties.json"), "w", encoding="utf-8") as f:
        json.dump({"bounties": out}, f, ensure_ascii=False, indent=1)
    cats = {}
    for b in out:
        cats[b["cat"]] = cats.get(b["cat"], 0) + 1
    print("bounties: %d %s" % (len(out), cats))


main()
