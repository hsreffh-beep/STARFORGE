"""Inventory of BlueMoon content against STARFORGE: emotes, person-to-person interactions, object families.

Usage: python -E Tools/inventory_bm.py <BlueMoon root> <STARFORGE root>
Writes docs/BM_INVENTORY.md. Adult (lewd) emotes and interactions are only counted, not listed or ported.
"""
import json, os, re, sys, collections

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from dm_types import DMTypes

ROOT, SF = sys.argv[1], sys.argv[2]
db = DMTypes.load(ROOT)
S = db.string

ADULT = re.compile(r'(lewd|genital|arous|breast|penis|vagina|testic|womb|cum|sex|fetish|pregnan|nympho|bondage|milk|lactat|'
                   r'masoch|sadis|exhibit|breed|hypno|condom|dildo|buttplug|bdsm|vibrator|chastity|fleshlight|aphro|crotch|nude|nsfw|erp|'
                   r'moan|grope|lick|kiss_lewd|orgasm|climax|fuck|thrust|butt|ass\b|spank|nipple|tits)', re.I)

types = db.types
emotes, interactions = [], []
for t in sorted(types):
    if t.startswith("/datum/emote/"):
        key = S(db.var(t, "key")) or ""
        msg = S(db.var(t, "message")) or ""
        if not key:
            continue
        adult = bool(ADULT.search(t + " " + key + " " + msg)) or "lewd" in t
        emotes.append((t, key, msg, adult))
    elif t.startswith("/datum/interaction"):
        name = S(db.var(t, "description")) or S(db.var(t, "name")) or t.rsplit("/", 1)[-1]
        lewd = "lewd" in t or (db.var(t, "lewd") or "").strip().upper() in ("TRUE", "1") or bool(ADULT.search(t + " " + name))
        interactions.append((t, name, lewd))

# What STARFORGE already has.
ui_src = ""
for root, _, files in os.walk(os.path.join(SF, "Assets", "STARFORGE", "Scripts")):
    for f in files:
        if f.endswith(".cs"):
            ui_src += open(os.path.join(root, f), encoding="utf-8").read()
have_emote = lambda k: ('"' + k + '"') in ui_src

station = json.load(open(os.path.join(SF, "Assets/STARFORGE/Resources/Stations/BoxStation/station.json"), encoding="utf-8"))
obj_fam = collections.Counter("/".join(o["type"].split("/")[:4]) for o in station["objects"])
mach_cls = collections.Counter(m.get("cls", "") for m in station["machines"])

out = ["# Инвентаризация BlueMoon → STARFORGE", "",
       "Сгенерировано Tools/inventory_bm.py из исходников BlueMoon и данных STARFORGE.", ""]
sfw_e = [e for e in emotes if not e[3]]
out += ["## Эмоуты", "",
        "Всего в BM: %d. Обычных: %d, из них в STARFORGE: %d. Взрослых (18+): %d — не переносятся, только счёт." %
        (len(emotes), len(sfw_e), sum(1 for e in sfw_e if have_emote(e[1])), len(emotes) - len(sfw_e)), "",
        "| ключ | текст BM | есть |", "|---|---|---|"]
seen = set()
for t, k, m, a in sfw_e:
    if k in seen:
        continue
    seen.add(k)
    out.append("| %s | %s | %s |" % (k, (m or "").replace("|", "/")[:70], "✅" if have_emote(k) else ""))
sfw_i = [i for i in interactions if not i[2]]
out += ["", "## Взаимодействия персонажей (меню взаимодействий BM)", "",
        "Всего: %d. Обычных: %d. Взрослых (18+): %d — не переносятся, только счёт." % (len(interactions), len(sfw_i), len(interactions) - len(sfw_i)), ""]
for t, n, _ in sfw_i:
    out.append("- %s — `%s`" % (n.replace("|", "/")[:90], t))
out += ["", "## Объекты BoxStation по семействам", "", "| семейство | на карте |", "|---|---|"]
for fam, n in obj_fam.most_common(80):
    out.append("| %s | %d |" % (fam, n))
out += ["", "## Машины BoxStation по классам STARFORGE (generic = без своего поведения)", "", "| класс | на карте |", "|---|---|"]
for c, n in mach_cls.most_common():
    out.append("| %s | %d |" % (c or "?", n))
os.makedirs(os.path.join(SF, "docs"), exist_ok=True)
with open(os.path.join(SF, "docs", "BM_INVENTORY.md"), "w", encoding="utf-8") as f:
    f.write("\n".join(out) + "\n")
print("emotes", len(emotes), "sfw", len(sfw_e), "| interactions", len(interactions), "sfw", len(sfw_i), "| families", len(obj_fam), "| machine classes", len(mach_cls))
