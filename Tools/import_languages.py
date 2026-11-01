"""BlueMoon languages for STARFORGE: every /datum/language and which species speak and understand what.

Usage: python -E Tools/import_languages.py <BlueMoon root> <Unity Resources dir>
Writes Resources/Data/languages.json:
  languages: id (the type's last part), name, desc, key (the ,x prefix), syllables, sentence (sentence_chance), space
             (space_chance), priority (default_priority), verbs (says/asks/exclaims), the BlueMoon "complex" scramble
             extras (apostrophe and prefix/ending chances and lists), flags
             restricted (not on the character setup's additional language list unless the species whitelists it)
  species:   species id -> understood and spoken language ids, from its species_language_holder (/datum/language_holder);
             species without one get the base holder (Galactic Common); whitelist (languagewhitelist: restricted
             languages its members may still pick)
  maxExtra:  additional languages a character may pick (Sandstorm config max_languages, default 1)
"""
import json, os, re, sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from dm_types import DMTypes


RAW = {}   # type -> {var: raw value}, read straight from the source so multi-line list(...) values stay whole


def read_blocks(root):
    """Type blocks ("/datum/language..." at column 0, then indented var = value lines) with values whose
    parentheses span several lines kept whole. Only files tgstation.dme includes, in its order, so the last
    definition wins as in the compiler (modular_splurt's unused vox.dm stays out)."""
    with open(os.path.join(root, "tgstation.dme"), encoding="utf-8", errors="replace") as f:
        includes = [m.group(1).replace("\\", "/") for m in (re.match(r'^#include\s+"(.+?)"', l) for l in f) if m]
    for rel in includes:
        if not rel.endswith(".dm") or not os.path.exists(os.path.join(root, rel)):
            continue
        src = open(os.path.join(root, rel), encoding="utf-8", errors="ignore").read().replace("\r\n", "\n")
        if "/datum/language" not in src:
            continue
        for m in re.finditer(r"^(/datum/language(?:_holder)?(?:/[\w]+)*)[ \t]*\n((?:[ \t]+[^\n]*\n|[ \t]*\n)+)", src, re.M):
            body, vars_ = m.group(2), RAW.setdefault(m.group(1), {})
            for vm in re.finditer(r"^[ \t]+(?:var/)?(\w+)\s*=\s*", body, re.M):
                start, depth, j = vm.end(), 0, vm.end()
                while j < len(body):
                    ch = body[j]
                    if ch == "(":
                        depth += 1
                    elif ch == ")":
                        depth -= 1
                    elif ch == "\n" and depth <= 0:
                        break
                    j += 1
                vars_[vm.group(1)] = re.sub(r"//[^\n]*", "", body[start:j]).strip()


def var(db, t, name):
    """The raw value from the source block, walking up the parents, else what dm_types has."""
    p = t
    while p:
        if p in RAW and name in RAW[p]:
            return RAW[p][name]
        p = p.rsplit("/", 1)[0] if p.count("/") > 2 else ""
    return db.var(t, name)


def strs(db, t, name):
    return re.findall(r'"((?:[^"\\]|\\.)*)"', var(db, t, name) or "")


# language_holder/synthetic (androids, synths, IPCs) and drones get every language but these (SILICON_LANGUAGE_BLACKLIST)
SILICON_BLACKLIST = ("codespeak", "corpspeak", "old_codes", "ratvar", "narsie")


def is_language(t):
    """/datum/language/<id>, or /datum/language/modular_<x>/<id> (BlueMoon, Splurt and Sand add theirs one level down)."""
    parts = t.split("/")
    if len(parts) == 4:
        return not parts[3].startswith("modular_")
    return len(parts) == 5 and parts[3].startswith("modular_")


def langs(raw):
    return [p.rsplit("/", 1)[-1] for p in re.findall(r"(/datum/language/[\w/]+)", raw or "")]


def collect(db, root):
    if not RAW:
        read_blocks(root)
    S = db.string
    out = []
    for t in sorted(db.types):
        if not t.startswith("/datum/language/") or not is_language(t):
            continue
        syl = strs(db, t, "syllables")
        key = S(var(db, t, "key")) or ""
        if not syl and t.rsplit("/", 1)[-1] != "common" or len(key) != 1 or not key.isprintable():
            continue   # abstract parents, languages with no words (schechi) and broken keys (old_codes)
        out.append({"id": t.rsplit("/", 1)[-1], "name": S(db.var(t, "name")) or t.rsplit("/", 1)[-1], "desc": (S(db.var(t, "desc")) or "")[:200],
                    "key": key, "syllables": syl,
                    "sentence": float(db.number(db.var(t, "sentence_chance"), 5) or 0), "space": float(db.number(db.var(t, "space_chance"), 55) or 0),
                    "priority": int(db.number(db.var(t, "default_priority"), 0) or 0),
                    "says": S(db.var(t, "speech_verb")) or "says", "asks": S(db.var(t, "ask_verb")) or "asks", "exclaims": S(db.var(t, "exclaim_verb")) or "exclaims",
                    "complex": bool(db.number(db.var(t, "complex_language"), 0)),
                    "apostrophe": float(db.number(db.var(t, "apostrophe_chance"), 0) or 0), "apostrophePrefix": strs(db, t, "apostrophe_prefix"),
                    "apostropheEnding": strs(db, t, "apostrophe_ending"), "additions": float(db.number(db.var(t, "syllables_additions_chance"), 0) or 0),
                    "prefixes": strs(db, t, "syllables_prefix"), "endings": strs(db, t, "syllables_endings"),
                    "flags": var(db, t, "flags") or "",
                    "restricted": (var(db, t, "restricted") or "TRUE").strip() not in ("FALSE", "0")})
    ids = [l["id"] for l in out]
    holders = {}
    for t in db.types:
        if t == "/datum/language_holder" or t.startswith("/datum/language_holder/"):
            holders[t] = (langs(var(db, t, "understood_languages")), langs(var(db, t, "spoken_languages")))
    every = [i for i in ids if i not in SILICON_BLACKLIST]
    holders["/datum/language_holder/synthetic"] = (every, every)
    species = []
    for t in sorted(db.types):
        if not t.startswith("/datum/species/"):
            continue
        raw = (db.var(t, "id") or "").strip()
        sid = S(db.defines.get(raw, raw))
        if not sid:
            continue
        h = (var(db, t, "species_language_holder") or "/datum/language_holder").strip()
        u, s = holders.get(h, holders.get("/datum/language_holder", (["common"], ["common"])))
        names = re.findall(r'"([^"]+)"', db.var(t, "languagewhitelist") or "")
        white = [l["id"] for l in out if l["name"] in names]
        species.append({"id": sid, "understood": [i for i in u if i in ids] or ["common"], "spoken": [i for i in s if i in ids] or ["common"],
                        "whitelist": white})
    return out, species


def max_extra(root):
    """config/sandstorm/config.txt MAX_LANGUAGES when set, else the entry's default (1)."""
    try:
        for line in open(os.path.join(root, "config", "sandstorm", "config.txt"), encoding="utf-8", errors="ignore"):
            m = re.match(r"^MAX_LANGUAGES\s+(-?\d+)", line)
            if m:
                return int(m.group(1))
    except OSError:
        pass
    return 1


if __name__ == "__main__":
    ROOT, RES = sys.argv[1], sys.argv[2]
    db = DMTypes.load(ROOT)
    languages, species = collect(db, ROOT)
    with open(os.path.join(RES, "Data", "languages.json"), "w", encoding="utf-8") as f:
        json.dump({"languages": languages, "species": species, "maxExtra": max_extra(ROOT)}, f, ensure_ascii=False, indent=1)
    print("languages", len(languages), [(l["id"], l["key"], len(l["syllables"]), l["priority"]) for l in languages])
    print("species", [(s["id"], s["spoken"]) for s in species if s["spoken"] != ["common"]][:40])
