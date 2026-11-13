"""BlueMoon mail (modular_bluemoon/code/modules/mail, code/controllers/subsystem/mail.dm) for STARFORGE.

Usage: python -E Tools/import_mail.py <BlueMoon root> <Unity Resources dir>

Writes Resources/Data/mail.json:
  rules     the SSmail numbers: fire every 5 min, clamp(living / rand(1, 5), 1, 50) letters a fire, no more while 80 sealed
            letters are on the station, an unopened letter disappears after 20 min, the crate holds 50, category weights
  patterns  every non-adult /datum/mail_pattern: id, category, name, weight (MAIL_WEIGHT_*), envelope or package, sender
            (random name / female / male / a fixed one), letter title, text (the BM HTML turned into our paper text) and
            signature, contents and the "one of" groups its apply() picks from (pick(), prob() branches), the species
            and job filters, mindshield rules and the bad-feeling question.
The lewd category and adult patterns are left out.
"""
import json, os, re, sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from dm_types import DMTypes

MAIL = os.path.join("modular_bluemoon", "code", "modules", "mail")
ADULT = re.compile(r"kinky|mistress|stocking|maid|lewd|self_act|horny|condom|dildo|buttplug|bdsm|секс|эрот|пошл|чулк|госпож|горнич|интим|возбужд", re.I)
WEIGHTS = {"MAIL_WEIGHT_EXTREMELY_RARE": 5, "MAIL_WEIGHT_RARE": 20, "MAIL_WEIGHT_UNCOMMON": 60, "MAIL_WEIGHT_DEFAULT": 100, "MAIL_WEIGHT_FREQUENT": 200}
SENDERS = {"MAIL_SENDER_RANDOM_NAME": "@random", "MAIL_SENDER_RANDOM_FEMALE": "@female", "MAIL_SENDER_RANDOM_MALE": "@male",
           "MAIL_SENDER_CENTCOM": "Центральное Командование"}
SYNTH = ["mammal_synthetic", "ipc", "synthliz"]
CATEGORY_WEIGHTS = {"misc": 5, "antag": 3, "money": 5, "family": 5, "job": 5, "shop": 6, "spam": 5}


def dm_string(raw):
    """A DM string literal, plain or {" ... "}, with the HTML of a letter turned into paper text."""
    if raw is None:
        return None
    s = raw.strip()
    if s in ("null", ""):
        return None
    if s.startswith('{"') and s.endswith('"}'):
        s = s[2:-2]
    elif s.startswith('"') and s.endswith('"'):
        s = s[1:-1]
    else:
        return s
    s = re.sub(r"\s*\n\s*", " ", s)
    s = re.sub(r"<br\s*/?>\s*", "\n", s, flags=re.I)
    s = re.sub(r"</?p[^>]*>", "\n", s, flags=re.I)
    s = re.sub(r"<(/?)(b|i|u)>", r"<\1\2>", s, flags=re.I)
    s = re.sub(r"<(?!/?[biu]>)[^>]+>", "", s)
    s = s.replace("\\n", "\n").replace('\\"', '"').replace("&nbsp;", " ")
    return re.sub(r"\n{3,}", "\n\n", s).strip()


def path_list(raw, db):
    if not raw:
        return []
    raw = raw.strip()
    if raw in db.defines:
        raw = db.defines[raw]
    return re.findall(r"(/[\w/]+)", raw)


def species_ids(raw, db):
    if not raw:
        return []
    if raw.strip() == "MAIL_RECIPIENT_SYNTH":
        return list(SYNTH)
    return [p[len("/datum/species/"):].replace("/", "_") for p in path_list(raw, db) if p.startswith("/datum/species/")]


def proc_bodies(text, owner, proc):
    """Bodies of '<owner>/<proc>(...)' overrides in a DM file (indented lines up to the next top-level line)."""
    out = []
    for m in re.finditer(r"^" + re.escape(owner) + "/" + proc + r"\([^\n]*\)\s*\n((?:[ \t]+[^\n]*\n|\s*\n)+)", text, re.M):
        out.append(m.group(1))
    return out


def picks(body):
    """'one of' groups an apply() adds: pick(a, b, c) lists and prob() / else branches with initial_contents +=."""
    groups = []
    for m in re.finditer(r"initial_contents\s*\+=\s*pick\s*\(([^)]*)\)", body, re.S):
        g = re.findall(r"(/obj/[\w/]+)", m.group(1))
        if g:
            groups.append(g)
    branch = re.search(r"if\s*\(\s*prob\s*\(\s*(\d+)\s*\)\s*\)\s*\n\s*initial_contents\s*\+=\s*(/obj/[\w/]+)\s*\n\s*else\s*\n\s*initial_contents\s*\+=\s*(/obj/[\w/]+)", body)
    if branch:
        p = int(branch.group(1))
        groups.append({"chance": p, "a": branch.group(2), "b": branch.group(3)})
    return groups


def load(root):
    db = DMTypes.load(root)
    texts = {}
    for d, _, fs in os.walk(os.path.join(root, MAIL)):
        for f in fs:
            if f.endswith(".dm") and f != "lewd.dm":
                texts[f] = open(os.path.join(d, f), encoding="utf-8", errors="replace").read()
    pats = []
    for t in sorted(db.types):
        if not t.startswith("/datum/mail_pattern/"):
            continue
        parts = t.split("/")
        cat = parts[3] if len(parts) > 3 else ""
        name = dm_string(db.var(t, "name"))
        if not name or cat not in CATEGORY_WEIGHTS:
            continue
        title = dm_string(db.var(t, "letter_title")) or ""
        html = dm_string(db.var(t, "letter_html")) or ""
        desc = dm_string(db.var(t, "description")) or ""
        if ADULT.search(" ".join([t, name, desc, title, html])):
            continue
        sender_raw = (db.var(t, "sender") or "").strip()
        sender = SENDERS.get(sender_raw) or dm_string(sender_raw) or "@random"
        sign_raw = db.var(t, "letter_sign")
        sign = None if sign_raw is not None and sign_raw.strip() == "null" else (dm_string(sign_raw) if sign_raw else "С уважением, %%подпись%%")
        groups = []
        for txt in texts.values():
            for body in proc_bodies(txt, t, "apply"):
                groups += picks(body)
        contents = [p for p in path_list(db.var(t, "initial_contents"), db) if p.startswith("/obj/")]
        pats.append({
            "id": t[len("/datum/mail_pattern/"):].replace("/", "_"), "category": cat, "name": name, "description": desc,
            "weight": WEIGHTS.get((db.var(t, "weight") or "").strip(), int(db.number(db.var(t, "weight"), 0) or 0)),
            "package": (db.var(t, "envelope_type") or "").strip() == "MAIL_TYPE_PACKAGE",
            "sender": sender, "title": title or "БЛАНК ПОЛУЧЕНИЯ", "text": html, "sign": sign or "",
            "contents": contents,
            "pickOne": [{"items": g} for g in groups if isinstance(g, list)],   # JsonUtility reads no nested arrays
            "chance": [g for g in groups if isinstance(g, dict)],
            "speciesOnly": species_ids(db.var(t, "whitelisted_species"), db), "speciesNot": species_ids(db.var(t, "blacklisted_species"), db),
            "jobsOnly": re.findall(r'"([^"]+)"', db.var(t, "whitelisted_jobs") or ""), "jobsNot": re.findall(r'"([^"]+)"', db.var(t, "blacklisted_jobs") or ""),
            "noMindshield": (db.var(t, "mindshield_prohibited") or "").strip() == "TRUE",
            "needMindshield": (db.var(t, "mindshield_required") or "").strip() == "TRUE",
            "badFeeling": dm_string(db.var(t, "bad_feeling")) or "",
        })
    return db, [p for p in pats if p["weight"] > 0]


def EXTRA_ITEMS(root):
    """Items mail brings, for import_content.py."""
    _, pats = load(root)
    out = {"/obj/item/mail", "/obj/item/storage/bag/mail", "/obj/item/paper"}
    for p in pats:
        out.update(p["contents"])
        for g in p["pickOne"]:
            out.update(g["items"])
        for c in p["chance"]:
            out.update([c["a"], c["b"]])
    return out


def SYNTHETIC_ITEMS(db, root):
    """The envelope and the package, sealed and opened (BM mail_small / mail_large and their tampered states)."""
    icon = "icons/obj/bureaucracy.dmi"
    base = {"desc": "Сертифицированный ПАКТом почтовый конверт с датчиком отпечатков пальцев.", "icon": icon, "slot": "", "kind": "mail"}
    out = []
    for t, name, state in (("/obj/item/mail/envelope", "Postal Envelope", "mail_small"), ("/obj/item/mail/envelope/opened", "Postal Envelope", "mail_small_tempered"),
                           ("/obj/item/mail/package", "Postal Package", "mail_large"), ("/obj/item/mail/package/opened", "Postal Package", "mail_large_tampered")):
        d = dict(base)
        package = "/package" in t
        # BM: an envelope holds 3 tiny things, a package (convert_to_package) small ones; WEIGHT_CLASS_SMALL / NORMAL
        d.update({"type": t, "name": name, "state": state, "wclass": 3 if package else 2, "storage": 6 if package else 3, "storageClass": 2 if package else 1})
        out.append(d)
    return out


STRUCTURES = {"/obj/structure/closet/crate/mail"}


def write(root, res):
    db, pats = load(root)
    rules = {"fireEvery": 300, "maxPerFire": int(db.number(db.defines.get("MAX_MAIL_PER_FIRE"), 50) or 50),
             "maxSealed": int(db.number(db.defines.get("MAX_SEALED_MESSAGES"), 80) or 80), "disappearAfter": 1200,
             "crateCapacity": 50, "categoryWeights": [{"category": k, "weight": v} for k, v in CATEGORY_WEIGHTS.items()]}
    with open(os.path.join(res, "Data", "mail.json"), "w", encoding="utf-8") as f:
        json.dump({"rules": rules, "patterns": pats}, f, ensure_ascii=False, indent=1)
    return pats


if __name__ == "__main__":
    ROOT, RES = sys.argv[1], sys.argv[2]
    pats = write(ROOT, RES)
    sys.stdout.reconfigure(encoding="utf-8")
    from collections import Counter
    print("patterns", len(pats), Counter(p["category"] for p in pats))
    for p in pats[:6]:
        print(" ", p["id"], p["weight"], p["package"], p["sender"], len(p["text"]), p["contents"][:3], p["pickOne"][:1], p["chance"], p["speciesNot"], p["jobsOnly"][:3])
