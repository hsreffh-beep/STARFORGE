"""BM diseases as data for StationSim.Diseases.

Usage: python -E Tools/import_diseases.py <BlueMoon root> <Unity Resources dir>

Writes Resources/Data/diseases.json: every /datum/disease of code/datums/diseases (not the advanced diseases and not the
ones that rewrite the body: transformations, retrovirus, dna spread, parrot possession) with
  name, desc, agent, cure_text, max_stages, stage_prob, cure_chance, infectivity, permeability, cures (reagent paths),
  curable, airborne, contagious, severity,
and its stage_act read into effects per stage: { stage, prob (the product of the prob() guards, percent), kind, value,
text } — kind is emote, message, tox, brute, burn, oxy, stun, knockdown, dizzy, jitter, vomit, organ:<slot>, cure,
cure_lying (only while lying down).
"""
import json, os, re, sys

ROOT, RES = sys.argv[1], sys.argv[2]
DIR = os.path.join(ROOT, "code", "datums", "diseases")
SKIP = re.compile(r"(transformation|retrovirus|dna_spread|parrotpossession|advance|death_sandwich|lewd|arous)", re.I)


def strip_comments(t):
    return re.sub(r"//[^\n]*", "", t)


def var(block, name, default=None):
    m = re.search(r"^\t" + name + r"\s*=\s*(.+)$", block, re.M)
    return m.group(1).strip() if m else default


def num(v, d):
    try:
        return float(v)
    except (TypeError, ValueError):
        return d


def text_of(s):
    m = re.search(r'"(.*)"', s)
    if not m:
        return ""
    t = re.sub(r"<[^>]+>", "", m.group(1))
    t = re.sub(r"\[[^\]]*\]", "", t)
    return t.strip()


EFFECT = [
    (re.compile(r'emote\("(\w+)"'), "emote", None),
    (re.compile(r"to_chat\("), "message", None),
    (re.compile(r"adjustToxLoss\(\s*(-?[\d.]+)"), "tox", 1),
    (re.compile(r"adjustBruteLoss\(\s*(-?[\d.]+)"), "brute", 1),
    (re.compile(r"adjustFireLoss\(\s*(-?[\d.]+)"), "burn", 1),
    (re.compile(r"adjustOxyLoss\(\s*(-?[\d.]+)"), "oxy", 1),
    (re.compile(r"adjustStaminaLoss\(\s*(-?[\d.]+)"), "stamina", 1),
    (re.compile(r"adjustOrganLoss\((ORGAN_SLOT_\w+),\s*(-?[\d.]+)"), "organ", 2),
    (re.compile(r"\.(?:Stun|Paralyze|Unconscious)\(\s*(?:rand\(\s*)?(\d+)"), "stun", 1),
    (re.compile(r"\.(?:Knockdown|DefaultCombatKnockdown)\(\s*(?:rand\(\s*)?(\d+)"), "knockdown", 1),
    (re.compile(r"\.(?:Dizzy|dizziness\s*\+?=|set_dizziness)\(?\s*(\d+)"), "dizzy", 1),
    (re.compile(r"\.(?:Jitter|jitteriness\s*\+?=)\(?\s*(\d+)"), "jitter", 1),
    (re.compile(r"\.vomit\("), "vomit", None),
    (re.compile(r"(?<![\w.])cure\(\)"), "cure", None),
]


def parse_stage_act(body, max_stages):
    """The switch(stage) of a stage_act: what each stage may do and how likely it is."""
    effects = []
    lines = body.split("\n")
    stage = None
    guards = []      # (indent, prob)
    for raw in lines:
        if not raw.strip():
            continue
        indent = len(raw) - len(raw.lstrip("\t"))
        line = raw.strip()
        while guards and guards[-1][0] >= indent:
            guards.pop()
        ms = re.match(r"if\((\d+)\)$", line) or re.match(r"if\((\d+)\s*to\s*\d+\)$", line)
        if ms and int(ms.group(1)) <= max_stages:
            stage = int(ms.group(1))
            guards = []
            continue
        if stage is None:
            continue
        if line.startswith("if(") or line.startswith("else if("):
            probs = [float(x) for x in re.findall(r"prob\(\s*([\d.]+)\s*\)", line)]
            p = 1.0
            for x in probs:
                p *= x / 100.0
            lying = "lying" in line or "IS_HORIZONTAL" in line or "resting" in line
            guards.append((indent, p, lying))
            # a guard with its statement on the same line
            rest = line.split(")", 1)[-1] if line.count("(") == line.count(")") else ""
            if not rest.strip():
                continue
            line = rest.strip()
        p = 1.0
        lying = False
        for g in guards:
            p *= g[1]
            lying = lying or g[2]
        for rx, kind, grp in EFFECT:
            m = rx.search(line)
            if not m:
                continue
            e = {"stage": stage, "prob": round(p * 100.0, 4), "kind": kind}
            if kind == "emote":
                e["text"] = m.group(1)
            elif kind == "message":
                e["text"] = text_of(line)
                if not e["text"]:
                    break
            elif kind == "organ":
                e["kind"] = "organ:" + m.group(1).replace("ORGAN_SLOT_", "").lower()
                e["value"] = float(m.group(2))
            elif grp:
                e["value"] = float(m.group(grp))
            if kind == "cure" and lying:
                e["kind"] = "cure_lying"
            effects.append(e)
            break
    return effects


def main():
    out = []
    for f in sorted(os.listdir(DIR)):
        if not f.endswith(".dm") or f.startswith("_") or SKIP.search(f):
            continue
        text = strip_comments(open(os.path.join(DIR, f), encoding="utf-8", errors="replace").read())
        for m in re.finditer(r"^(/datum/disease/[\w/]+)\n((?:\t.*\n|\n)*)", text, re.M):
            t, block = m.group(1), m.group(2)
            if "(" in t or SKIP.search(t):
                continue
            name = var(block, "name")
            if not name:
                continue
            ms = int(num(var(block, "max_stages"), 0))
            if ms <= 0:
                continue
            spread = var(block, "spread_flags", "DISEASE_SPREAD_AIRBORNE")
            flags = var(block, "disease_flags", "CURABLE")
            cures = re.findall(r"(/datum/reagent/[\w/]+)", var(block, "cures", "") or "")
            sa = re.search(r"^" + re.escape(t) + r"/stage_act\(\)\n((?:\t.*\n|\n)*)", text, re.M)
            effects = parse_stage_act(sa.group(1), ms) if sa else []
            out.append({"type": t, "name": name.strip('"'), "desc": (var(block, "desc", "") or "").strip('"'),
                        "agent": (var(block, "agent", "") or "").strip('"'), "cureText": (var(block, "cure_text", "") or "").strip('"'),
                        "maxStages": ms, "stageProb": num(var(block, "stage_prob"), 4), "cureChance": num(var(block, "cure_chance"), 8),
                        "infectivity": num(var(block, "infectivity"), 65), "permeability": num(var(block, "permeability_mod"), 1),
                        "cures": cures, "curable": "CURABLE" in flags, "airborne": "AIRBORNE" in spread,
                        "contagious": "NON_CONTAGIOUS" not in spread and "SPECIAL" not in spread,
                        "severity": (var(block, "severity", "DISEASE_SEVERITY_NONTHREAT") or "").replace("DISEASE_SEVERITY_", "").lower(),
                        "effects": effects})
    with open(os.path.join(RES, "Data", "diseases.json"), "w", encoding="utf-8") as fo:
        json.dump({"diseases": out}, fo, ensure_ascii=False, indent=1)
    print("diseases: %d, effects %d" % (len(out), sum(len(d["effects"]) for d in out)))


main()
