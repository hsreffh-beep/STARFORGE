"""BlueMoon bloodsuckers for STARFORGE: the powers and the numbers of the antagonist as the server compiles it.

BlueMoon ships two bloodsucker codebases: the Citadel one in code/modules/antagonists/bloodsucker (with BlueMoon edits
in modular_bluemoon/code/modules/antagonists/bloodsucker*.dm) is the one tgstation.dme includes; the newer
modular_bluemoon/.../bloodsucker_rework is not compiled. Types and defines therefore come from dm_types (it follows the
.dme), the per-file numbers from the compiled files.

Usage: python -E Tools/import_bloodsucker.py <BlueMoon root> <Unity Resources dir>
Writes Resources/Data/bloodsucker.json:
  powers:   every /datum/action/cooldown/bloodsucker/* — id (type tail), name, desc, bloodcost, cooldown (seconds),
            range (target_range, targeted powers), drain (blood a second while on, from the power's loop) and the
            flags amToggle, targeted, amSingleUse, canBuy, warnConstant, canUseInTorpor, mustBeCapacitated,
            canBeImmobilized, canBeStaked, cooldownStatic, mustBeConscious
  rules:    datum defaults (regen 0.3, feed 15, max blood 600, drain 0.1), rank up (+0.05 regen, +2 feed, +100 max blood,
            +10 max health, a new power costs 20 % of max blood), frenzy (below 25 + 10 × rank, out at 250 + 10 × rank),
            final death (burn ≥ 3 × max health), the night (900 s between ranks), Feed (windup 4.5 s silent / 2.5 s
            aggressive, −0.25 s a rank, at least 1.5 s; a sip every 2 s; silent takes 0.3), physiology (brute 0.8,
            stun 0.5), blood volume levels and the round-start ruleset (weight, antag cap, protected jobs)
  tutorial: the BlueMoon "Обратиться к инстинктам" text, line by line, without its 18+ lines
"""
import json, os, re, sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from dm_types import DMTypes

CODE = "code/modules/antagonists/bloodsucker"
POWER = "/datum/action/cooldown/bloodsucker"
NSFW = re.compile(r"оргазм|соити|возбужд|sexual|orgasm", re.I)


def read(root, rel):
    return open(os.path.join(root, rel), encoding="utf-8", errors="ignore").read()


def num(db, raw, default):
    n = db.number((raw or "").strip(), None)
    return n if n is not None else default


def ds(db, raw, default):
    """'15 SECONDS' or deciseconds -> seconds."""
    raw = (raw or "").strip().strip("()")
    m = re.match(r"^([\d.]+)\s*SECONDS$", raw)
    if m:
        return float(m.group(1))
    n = db.number(raw, None)
    return n / 10.0 if n is not None else default


def flag(db, t, var, default=False):
    v = (db.var(t, var) or "").strip()
    if not v:
        return default
    return v not in ("FALSE", "0", "null")


def drains(root):
    """Blood a second while a toggled power runs: AddBloodVolume(-x) in its loop, then sleep(n) deciseconds."""
    out = {}
    for f in os.listdir(os.path.join(root, CODE, "powers")):
        text = read(root, os.path.join(CODE, "powers", f))
        m = re.search(r"AddBloodVolume\(-([\d.]+)\)[\s\S]{0,900}?sleep\((\d+)\)", text)
        t = re.search(r"^/datum/action/cooldown/bloodsucker/(?:targeted/)?(\w+)\s*$", text, re.M)
        if m and t:
            out[t.group(1)] = round(float(m.group(1)) / (int(m.group(2)) / 10.0), 4)
    return out


def power_list(db, root):
    dr = drains(root)
    out = []
    for t in sorted(db.types):
        if not t.startswith(POWER + "/"):
            continue
        name = db.string(db.var(t, "name"))
        if not name or name == "Vampiric Gift":
            continue
        pid = t[len(POWER) + 1:].replace("targeted/", "")
        out.append({
            "id": pid, "name": name,
            "desc": re.sub(r"<[^>]+>", " ", db.string(db.var(t, "desc")) or "").strip(),
            "bloodcost": float(num(db, db.var(t, "bloodcost"), 10)),
            "cooldown": ds(db, db.var(t, "cooldown_time"), 2.0),
            "range": int(num(db, db.var(t, "target_range"), 99)) if t.startswith(POWER + "/targeted/") else 0,
            "drain": dr.get(pid.split("/")[-1], 0.0),
            "targeted": t.startswith(POWER + "/targeted/"),
            "amToggle": flag(db, t, "amToggle"), "amSingleUse": flag(db, t, "amSingleUse"),
            "canBuy": flag(db, t, "bloodsucker_can_buy"), "warnConstant": flag(db, t, "warn_constant_cost"),
            "canUseInTorpor": flag(db, t, "can_use_in_torpor"), "mustBeCapacitated": flag(db, t, "must_be_capacitated"),
            "canBeImmobilized": flag(db, t, "can_be_immobilized"), "canBeStaked": flag(db, t, "can_be_staked"),
            "cooldownStatic": flag(db, t, "cooldown_static"), "mustBeConscious": flag(db, t, "must_be_concious", True),
        })
    return out


def rules(db, root):
    B = "/datum/antagonist/bloodsucker"
    datum, life, feed = read(root, CODE + "/datum_bloodsucker.dm"), read(root, CODE + "/bloodsucker_life.dm"), read(root, CODE + "/powers/feed.dm")
    sun = read(root, CODE + "/bloodsucker_sunlight.dm")

    def rx(text, pattern, default, cast=float):
        m = re.search(pattern, text)
        return cast(m.group(1)) if m else default

    m_feed = re.search(r"feed_time = \(amSilent \? (\d+) : (\d+)\) - \(([\d.]+) \* level_current\)", feed)
    r = {
        "regen": float(num(db, db.var(B, "regen_rate"), 0.3)), "feedAmount": float(num(db, db.var(B, "feed_amount"), 15)),
        "maxBlood": float(num(db, db.var(B, "max_blood_volume"), 600)), "passiveDrain": -float(num(db, db.var(B, "passive_blood_drain"), -0.1)),
        "unspent": int(num(db, db.var(B, "bloodsucker_level_unspent"), 1)),
        "rankRegen": rx(datum, r"regen_rate \+= ([\d.]+)", 0.05), "rankFeed": rx(datum, r"feed_amount \+= ([\d.]+)", 2),
        "rankMax": rx(datum, r"max_blood_volume \+= ([\d.]+)", 100), "rankHealth": rx(datum, r"maxHealth \+ (\d+)\)", 10),
        "rankCost": rx(datum, r"level_bloodcost = max_blood_volume \* ([\d.]+)", 0.2),
        "bruteMod": rx(datum, r"brute_mod \*= ([\d.]+)", 0.8), "stunMod": rx(datum, r"stun_mod \*= ([\d.]+)", 0.5),
        "frenzyEnter": float(num(db, db.defines.get("FRENZY_THRESHOLD_ENTER", "25"), 25)),
        "frenzyExit": float(num(db, db.defines.get("FRENZY_THRESHOLD_EXIT", "250"), 250)),
        "frenzyPerRank": rx(life, r"FRENZY_THRESHOLD_ENTER \+ \(bloodsucker_level \* (\d+)\)", 10),
        "finalBurn": rx(life, r"getFireLoss\(\) >= owner\.current\.maxHealth \* (\d+)", 3),
        "coffinMult": rx(life, r"mult \*= (\d+) // Increase multiplier if we're sleeping in a coffin", 4),
        "nightSeconds": rx(sun, r"nighttime_duration = (\d+)", 900),
        "feedSilent": int(m_feed.group(1)) / 10.0 if m_feed else 4.5, "feedLoud": int(m_feed.group(2)) / 10.0 if m_feed else 2.5,
        "feedPerLevel": float(m_feed.group(3)) / 10.0 if m_feed else 0.25,
        "feedMin": rx(feed, r"feed_time = max\((\d+), feed_time\)", 15) / 10.0,
        "feedTick": rx(feed, r"do_mob\(user, target, (\d+) SECONDS", 2), "silentMult": rx(feed, r"amSilent \? ([\d.]+) : 1", 0.3),
        "noticeRange": float(num(db, db.var(POWER + "/feed", "notice_range"), 2)),
        "volumeNormal": float(num(db, db.defines.get("BLOOD_VOLUME_NORMAL"), 560)), "volumeSafe": float(num(db, db.defines.get("BLOOD_VOLUME_SAFE"), 475)),
        "volumeOkay": float(num(db, db.defines.get("BLOOD_VOLUME_OKAY"), 336)), "volumeBad": float(num(db, db.defines.get("BLOOD_VOLUME_BAD"), 224)),
        "volumeSurvive": float(num(db, db.defines.get("BLOOD_VOLUME_SURVIVE"), 122)), "nutritionFed": float(num(db, db.defines.get("NUTRITION_LEVEL_FED"), 350)),
    }
    rs = "/datum/dynamic_ruleset/roundstart/bloodsuckers"
    cap = db.var(rs, "antag_cap") or ""
    md, mo = re.search(r'"denominator"\s*=\s*(\d+)', cap), re.search(r'"offset"\s*=\s*(\d+)', cap)
    r.update({
        "weight": float(num(db, db.var(rs, "weight"), 6)), "traitorWeight": float(num(db, db.var("/datum/dynamic_ruleset/roundstart/traitor", "weight"), 13)),
        "capDenominator": int(md.group(1)) if md else 39, "capOffset": int(mo.group(1)) if mo else 1,
        "protectedJobs": re.findall(r'"([^"]+)"', db.var(rs, "protected_roles") or ""),
    })
    return r


def tutorial(root):
    text = read(root, "modular_bluemoon/code/modules/antagonists/bloodsucker.dm")
    body = text.split("/datum/action/cooldown/bloodsucker/tutorial/ActivatePower()")[1].split("to_chat(owner, bloodsucker_tutorial)")[0]
    body = re.sub(r"\\\s*\n\s*", " ", body)
    lines = []
    for kind, s in re.findall(r'span_(\w+)\("((?:[^"\\]|\\.)*)"\)', body):
        s = re.sub(r"<[^>]+>", "", s).strip()
        if not s or NSFW.search(s):
            continue
        lines.append(("## " if kind == "userdanger" else "") + s)
    return lines


if __name__ == "__main__":
    ROOT, RES = sys.argv[1], sys.argv[2]
    db = DMTypes.load(ROOT)
    data = {"rules": rules(db, ROOT), "powers": power_list(db, ROOT), "tutorial": tutorial(ROOT)}
    with open(os.path.join(RES, "Data", "bloodsucker.json"), "w", encoding="utf-8") as f:
        json.dump(data, f, ensure_ascii=False, indent=1)
    sys.stdout.reconfigure(encoding="utf-8")
    print("rules", data["rules"])
    for p in data["powers"]:
        print(" ", p["id"], p["bloodcost"], p["cooldown"], p["range"], p["drain"], [k for k in ("targeted", "amToggle", "amSingleUse", "canBuy", "warnConstant", "canUseInTorpor", "mustBeCapacitated", "canBeStaked", "cooldownStatic") if p[k]], "conscious" if p["mustBeConscious"] else "")
    print("tutorial", len(data["tutorial"]), data["tutorial"][:3])
