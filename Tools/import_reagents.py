"""BlueMoon chemistry into STARFORGE data: every reagent, its metabolism and effects, every chemical reaction.

Usage: python -E Tools/import_reagents.py <BlueMoon root> <Unity Resources dir>
Writes Resources/Data/reagents.json:
  reagents: id (type path), name, desc, color, state, metab (units per life tick), od (overdose threshold),
            addict, booze (boozepwr), nutri, taste, effects / odEffects: [stat, amount per life tick] parsed from
            on_mob_life / overdose_process — only unconditional lines (one tab deep) of the common calls
            (adjustBruteLoss, adjustFireLoss, adjustToxLoss, adjustOxyLoss, adjustStaminaLoss, adjustOrganLoss,
            heal_bodypart_damage, Jitter, Dizzy, AdjustSleeping, adjust_bodytemperature, losebreath, drowsyness,
            hallucination, set_drugginess, stuns, adjust_nutrition, blood_volume, radiation, adjust_disgust, slurring),
            with REM = REAGENTS_METABOLISM / 0.4 = 0.5 and delta_time = 2 s (SSmobs).
  reactions: id, results, required, catalysts, temp, cold, msg.
Adult reagents (arousal / fermichem lewd) are skipped. Data come from the user's own BlueMoon checkout (AGPL v3).
"""
import json, os, re, sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from dm_types import DMTypes

ROOT, RES = sys.argv[1], sys.argv[2]
db = DMTypes.load(ROOT)
S, N = db.string, db.number
ADULT = re.compile(r"(lewd|arous|aphro|crocin|hexacrocin|camphor|penis|breast|genital|succubus|incubus|cum|semen|milk_?lact|femcum|lust|fermi/)", re.I)
REM, DT = 0.5, 2.0

# ------------------------------------------------------------ proc bodies straight from the source
bodies = {}
proc_re = re.compile(r"^(/datum/reagent[\w/]*)/(on_mob_life|overdose_process)\(")
for base in ("code/modules/reagents", "modular_bluemoon", "modular_citadel", "modular_sand", "modular_splurt"):
    for root, _, files in os.walk(os.path.join(ROOT, base)):
        for f in files:
            if not f.endswith(".dm"):
                continue
            try:
                lines = open(os.path.join(root, f), encoding="utf-8", errors="ignore").read().split("\n")
            except OSError:
                continue
            k = 0
            while k < len(lines):
                m = proc_re.match(lines[k])
                if not m:
                    k += 1
                    continue
                body = []
                k += 1
                while k < len(lines) and (lines[k].startswith("\t") or not lines[k].strip()):
                    body.append(lines[k])
                    k += 1
                bodies[(m.group(1), m.group(2))] = body

NUM = re.compile(r"^[\d\s\.\+\-\*/\(\)]+$")


def ev(expr):
    e = expr.replace("REM", str(REM)).replace("delta_time", str(DT)).replace(" ", "")
    e = re.sub(r"(\d)\*(\d)", r"\1*\2", e)
    if not NUM.match(e):
        return None
    try:
        return float(eval(e, {"__builtins__": {}}, {}))
    except Exception:
        return None


ORGANS = {"ORGAN_SLOT_BRAIN": "brain", "ORGAN_SLOT_HEART": "heart", "ORGAN_SLOT_LIVER": "liver", "ORGAN_SLOT_LUNGS": "lungs", "ORGAN_SLOT_STOMACH": "stomach", "ORGAN_SLOT_EYES": "eyes"}
CALLS = [
    (r"adjustBruteLoss\(([^,\)]+)", "brute"), (r"adjustFireLoss\(([^,\)]+)", "burn"), (r"adjustToxLoss\(([^,\)]+)", "tox"),
    (r"adjustOxyLoss\(([^,\)]+)", "oxy"), (r"adjustStaminaLoss\(([^,\)]+)", "stamina"), (r"adjustCloneLoss\(([^,\)]+)", "tox"),
    (r"Jitter\(([^,\)]+)", "jitter"), (r"Dizzy\(([^,\)]+)", "dizzy"), (r"AdjustSleeping\(([^,\)]+)", "sleep"), (r"\bSleeping\(([^,\)]+)", "sleep"),
    (r"adjust_bodytemperature\(([^,\)]+)", "bodytemp"), (r"losebreath\s*\+=\s*([^\n;]+)", "losebreath"), (r"losebreath\s*-=\s*([^\n;]+)", "-losebreath"),
    (r"drowsyness\s*\+=\s*([^\n;]+)", "drowsy"), (r"hallucination\s*\+=\s*([^\n;]+)", "hallucinate"), (r"set_drugginess\(([^,\)]+)", "drugged"),
    (r"AdjustAllImmobility\(([^,\)]+)", "stun"), (r"AdjustStun\(([^,\)]+)", "stun"), (r"AdjustKnockdown\(([^,\)]+)", "stun"), (r"AdjustUnconscious\(([^,\)]+)", "stun"),
    (r"adjust_nutrition\(([^,\)]+)", "nutrition"), (r"blood_volume\s*\+=\s*([^\n;]+)", "blood"), (r"radiation\s*-=\s*([^\n;]+)", "-radiation"),
    (r"adjust_disgust\(([^,\)]+)", "nausea"), (r"slurring\s*\+=\s*([^\n;]+)", "slur"), (r"adjust_fire_stacks\(([^,\)]+)", "fire"),
]


def effects(path, proc):
    """Effects of the reagent or the nearest parent that defines the proc (the ..() chain is not followed)."""
    t = path
    while t and (t, proc) not in bodies:
        t = t.rsplit("/", 1)[0] if t.count("/") > 2 else None
    body = bodies.get((t, proc), [])
    out = []
    for line in body:
        if not line.startswith("\t") or line.startswith("\t\t"):
            continue   # only what always happens, not branches
        s = line.strip()
        if s.startswith("//"):
            continue
        for pat, stat in CALLS:
            m = re.search(pat, s)
            if not m:
                continue
            v = ev(m.group(1))
            if v is None:
                continue
            if stat.startswith("-"):
                stat, v = stat[1:], -v
            out.append({"s": stat, "v": round(v, 3)})
        m = re.search(r"adjustOrganLoss\((ORGAN_SLOT_\w+)\s*,\s*([^,\)]+)", s)
        if m and m.group(1) in ORGANS:
            v = ev(m.group(2))
            if v is not None:
                out.append({"s": "organ_" + ORGANS[m.group(1)], "v": round(v, 3)})
        m = re.search(r"heal_bodypart_damage\(([^,\)]+)\s*,\s*([^,\)]+)", s)
        if m:
            b, f = ev(m.group(1)), ev(m.group(2))
            if b is not None: out.append({"s": "brute", "v": -round(b, 3)})
            if f is not None: out.append({"s": "burn", "v": -round(f, 3)})
    return out


reagents = []
seen = set()
for t in sorted(db.types):
    if not t.startswith("/datum/reagent/") or ADULT.search(t):
        continue
    name = S(db.var(t, "name")) or ""
    if not name or name == "Reagent" or ADULT.search(name):
        continue
    color = (S(db.var(t, "color")) or "#000000").strip()
    rec = {
        "id": t, "name": name, "desc": (S(db.var(t, "description")) or "")[:200], "color": color if color.startswith("#") else "#888888",
        "state": (db.var(t, "reagent_state") or "LIQUID").strip(),
        "metab": N(db.var(t, "metabolization_rate"), 0.2) if (db.var(t, "metabolization_rate") or "").strip() not in ("REAGENTS_METABOLISM", "") else 0.2,
        "od": N(db.var(t, "overdose_threshold"), 0), "addict": N(db.var(t, "addiction_threshold"), 0),
        "booze": N(db.var(t, "boozepwr"), 0) if t.startswith("/datum/reagent/consumable/ethanol") else 0,
        "nutri": N(db.var(t, "nutriment_factor"), 0) if t.startswith("/datum/reagent/consumable") else 0,
        "taste": (S(db.var(t, "taste_description")) or "")[:60],
        "effects": effects(t, "on_mob_life"), "odEffects": effects(t, "overdose_process"),
    }
    mr = (db.var(t, "metabolization_rate") or "").strip()
    if "*" in mr and "REAGENTS_METABOLISM" in mr:
        v = ev(mr.replace("REAGENTS_METABOLISM", "0.2"))
        if v is not None:
            rec["metab"] = v
    reagents.append(rec)
ids = {r["id"] for r in reagents}


def reagent_list(raw):
    out = {}
    for path, amount in re.findall(r"(/datum/reagent[\w/]*)\s*=\s*([\d.]+)", raw or ""):
        out[path] = float(amount)
    return out


reactions = []
for t in sorted(db.types):
    if not t.startswith("/datum/chemical_reaction/") or ADULT.search(t):
        continue
    res = reagent_list(db.var(t, "results"))
    req = reagent_list(db.var(t, "required_reagents"))
    if not req:
        continue
    if any(ADULT.search(k) for k in list(res) + list(req)):
        continue
    # reactions inside a slime extract or another special container, or needing something besides reagents (BM required_container / required_other)
    rc = (db.var(t, "required_container") or "null").strip()
    ro = (db.var(t, "required_other") or "0").strip()
    if rc not in ("null", "", "0") or ro not in ("0", "", "null", "FALSE"):
        continue
    # BM on_reaction effects (recipes/pyrotechnics.dm): reagent_explosion -> dyn_explosion(modifier + mult / strengthdiv);
    # the powders flash, smoke or bang unless a stabilizing agent is in the mix; phlogiston burns, emp_pulse pulses
    leaf = t.rsplit("/", 1)[-1]
    effect, stab = "", False
    if t.startswith("/datum/chemical_reaction/reagent_explosion") and (db.var(t, "noexplosion") or "").strip() not in ("TRUE", "1"):
        effect = "explosion"
        stab = "nitroglycerin" in t
    elif leaf in ("flash_powder", "flash_powder_flash"):
        effect, stab = "flash", leaf == "flash_powder"
    elif leaf in ("smoke_powder", "smoke_powder_smoke"):
        effect, stab = "smoke", leaf == "smoke_powder"
    elif leaf in ("sonic_powder", "sonic_powder_deafen"):
        effect, stab = "bang", leaf == "sonic_powder"
    elif leaf in ("phlogiston", "napalm", "clf3", "pyrosium_oxygen"):
        effect = "fire"
    elif leaf in ("cryostylane_oxygen",):
        effect = "cold"
    elif leaf == "emp_pulse":
        effect = "emp"
    elif leaf in ("sorium", "sorium_vortex"):
        effect, stab = "push", leaf == "sorium"
    elif leaf in ("liquid_dark_matter", "ldm_vortex"):
        effect, stab = "pull", leaf == "liquid_dark_matter"
    elif "foam" in leaf:
        effect = "foam"
    reactions.append({
        "effect": effect, "stabilizable": stab,
        "strengthdiv": N(db.var(t, "strengthdiv"), 10), "modifier": N(db.var(t, "modifier"), 0),
        "id": t.rsplit("/", 1)[-1], "results": [{"id": k, "amount": v} for k, v in res.items()],
        "required": [{"id": k, "amount": v} for k, v in req.items()],
        "catalysts": [{"id": k, "amount": v} for k, v in reagent_list(db.var(t, "required_catalysts")).items()],
        "temp": N(db.var(t, "required_temp"), 0), "cold": (db.var(t, "is_cold_recipe") or "").strip() in ("TRUE", "1"),
        "msg": (S(db.var(t, "mix_message")) or "")[:80],
    })

with open(os.path.join(RES, "Data", "reagents.json"), "w", encoding="utf-8") as f:
    json.dump({"reagents": reagents, "reactions": reactions}, f, ensure_ascii=False)
with_fx = sum(1 for r in reagents if r["effects"])
print("reagents", len(reagents), "with effects", with_fx, "reactions", len(reactions), "unresolved ids",
      sum(1 for x in reactions for r in x["required"] + x["results"] if r["id"] not in ids))
