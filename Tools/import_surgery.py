"""BlueMoon surgery for STARFORGE: every /datum/surgery with its steps, and every /datum/surgery_step with its tools.

Usage: python -E Tools/import_surgery.py <BlueMoon root> <Unity Resources dir>
Writes Resources/Data/surgery.json:
  surgeries: id, name, desc, steps (step ids), zones (possible_locs as head/chest/l_arm/r_arm/l_leg/r_leg/eyes/mouth/groin),
             bodypart (requires_bodypart: true = on a present part, false = where it is missing), robotic (requires_bodypart_type
             robotic), tech (requires_tech: advanced, needs the disk or the research), lying (lying_required), anesthetic
             (OPERATION_NEED_FULL_ANESTHETIC), bonus (success_multiplier), healing (is_healing)
  steps:     id, name, tools ({key, pct}: key is a tool behaviour like "scalpel" or an item path; "hand" for an open hand,
             "any" for any item), time (deciseconds), repeatable, chems (chems_needed)
The surgery's effect is the step ids (heal, fix_brain, sever_limb, add_prosthetic, manipulate_organs...); STARFORGE
implements those steps' success() in StationSim.Surgery.cs. 18+ operations are left out.
"""
import json, os, re, sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from dm_types import DMTypes

ADULT = re.compile(r"(genital|breast|penis|vagina|womb|testicle|arous|lewd|nipple|anus|butt|belly|crotch|fluid|lactat|semen|sexual)", re.I)
ZONE = {"BODY_ZONE_HEAD": "head", "BODY_ZONE_CHEST": "chest", "BODY_ZONE_L_ARM": "l_arm", "BODY_ZONE_R_ARM": "r_arm",
        "BODY_ZONE_L_LEG": "l_leg", "BODY_ZONE_R_LEG": "r_leg", "BODY_ZONE_PRECISE_EYES": "eyes", "BODY_ZONE_PRECISE_MOUTH": "mouth",
        "BODY_ZONE_PRECISE_GROIN": "groin"}


def collect(db):
    S = db.string
    steps, surgeries = {}, []
    for t in sorted(db.types):
        if not t.startswith("/datum/surgery_step/"):
            continue
        raw = db.var(t, "implements") or ""
        tools = []
        for key, pct in re.findall(r"(TOOL_\w+|/obj/[\w/]+)\s*=\s*([\d.]+)", raw):
            tools.append({"key": key.replace("TOOL_", "").lower() if key.startswith("TOOL_") else key, "pct": float(pct)})
        if db.number(db.var(t, "accept_hand"), 0):
            tools.append({"key": "hand", "pct": 100.0})
        if db.number(db.var(t, "accept_any_item"), 0):
            tools.append({"key": "any", "pct": 100.0})
        steps[t] = {"id": t[len("/datum/surgery_step/"):], "name": S(db.var(t, "name")) or t.rsplit("/", 1)[-1], "tools": tools,
                    "time": float(db.number(db.var(t, "time"), 10) or 10),
                    "repeatable": bool(db.number(db.var(t, "repeatable"), 0)),
                    "chems": re.findall(r"(/datum/reagent[\w/]*)", db.var(t, "chems_needed") or ""),
                    # tend wounds / robot repair: brutehealing, burnhealing, missinghpbonus
                    "brute": float(db.number(db.var(t, "brutehealing"), 0) or 0), "burn": float(db.number(db.var(t, "burnhealing"), 0) or 0),
                    "bonus": float(db.number(db.var(t, "missinghpbonus"), 0) or 0)}
    # advanced surgeries come from techweb nodes (design_ids of /datum/design/surgery)
    design = {}
    for t in db.types:
        if t.startswith("/datum/design/surgery/"):
            s = (db.var(t, "surgery") or "").strip()
            if s:
                design[S(db.var(t, "id"))] = s
    node_of = {}
    for t in db.types:
        if t.startswith("/datum/techweb_node/"):
            for i in re.findall(r'"([^"]+)"', db.var(t, "design_ids") or ""):
                if i in design:
                    node_of.setdefault(design[i], S(db.var(t, "id")))
    for t in sorted(db.types):
        if not t.startswith("/datum/surgery/") or t == "/datum/surgery/advanced":
            continue
        name = S(db.var(t, "name")) or ""
        st = re.findall(r"/datum/surgery_step/[\w/]+", db.var(t, "steps") or "")
        hs = (db.var(t, "healing_step_type") or "").strip()
        if hs.startswith("/datum/surgery_step/"):
            # healing/New(): the generic heal step is swapped for the surgery's own healing_step_type
            st = [hs if s in ("/datum/surgery_step/heal", "/datum/surgery_step/robot_heal") else s for s in st]
        if not name or not st or ADULT.search(t + " " + name) or (db.var(t, "replaced_by") or "").strip() == "/datum/surgery":
            continue
        if any(s not in steps for s in st):
            continue
        mobs = db.var(t, "target_mobtypes") or "/mob/living/carbon/human"
        if "/mob/living/carbon/human" not in mobs and "/mob/living/carbon)" not in mobs and "/mob/living/carbon," not in mobs:
            continue   # monkeys, aliens, simple animals
        locs = [ZONE[z] for z in re.findall(r"BODY_ZONE_\w+", db.var(t, "possible_locs") or "") if z in ZONE]
        if not locs:
            continue
        surgeries.append({"id": t[len("/datum/surgery/"):], "name": name, "desc": re.sub(r"\s+", " ", S(db.var(t, "desc")) or "")[:200],
                          "steps": [s[len("/datum/surgery_step/"):] for s in st], "zones": locs,
                          "bodypart": (db.var(t, "requires_bodypart") or "TRUE").strip() not in ("FALSE", "0"),
                          "robotic": "BODYPART_ROBOTIC" in (db.var(t, "requires_bodypart_type") or "") or st[0].startswith("/datum/surgery_step/mechanic"),
                          "tech": bool(db.number(db.var(t, "requires_tech"), 0)) or t.startswith("/datum/surgery/advanced/"),
                          "node": node_of.get(t, ""),
                          "replaced": (db.var(t, "replaced_by") or "").strip()[len("/datum/surgery/"):] if (db.var(t, "replaced_by") or "").strip().startswith("/datum/surgery/") else "",
                          "lying": (db.var(t, "lying_required") or "TRUE").strip() not in ("FALSE", "0"),
                          "anesthetic": "OPERATION_NEED_FULL_ANESTHETIC" in (db.var(t, "special_surgery_traits") or ""),
                          "bonus": float(db.number(db.var(t, "success_multiplier"), 0) or 0),
                          "healing": (db.var(t, "is_healing") or "TRUE").strip() not in ("FALSE", "0")})
    used = {s for su in surgeries for s in su["steps"]}
    return surgeries, [v for k, v in steps.items() if v["id"] in used]


if __name__ == "__main__":
    ROOT, RES = sys.argv[1], sys.argv[2]
    db = DMTypes.load(ROOT)
    surgeries, steps = collect(db)
    with open(os.path.join(RES, "Data", "surgery.json"), "w", encoding="utf-8") as f:
        json.dump({"surgeries": surgeries, "steps": steps}, f, ensure_ascii=False, indent=1)
    print("surgeries", len(surgeries), "steps", len(steps), "advanced", sum(1 for s in surgeries if s["tech"]), "robotic", sum(1 for s in surgeries if s["robotic"]))
