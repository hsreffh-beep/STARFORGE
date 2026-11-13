"""Checks that what the code asks for exists, and how much of BlueMoon's art and sound is in the project.

Usage: python -E Tools/asset_check.py [<BlueMoon root>]   (writes docs/ASSETS.md; exit 1 when something is missing)

1. Every sound id the code plays (Sfx("id") / Sound.Play("id")) has a file in Resources/Sounds (an id may stand for
   id1..idN variants), every sprite the code names (SpriteLibrary.Get / Frames / Frame("name")) is in sprites.json with
   its PNG, every item's atlas rect lies inside its sheet, every map object's sprite index is in the station atlas.
2. With the BM root: which of BM's .dmi icon files and sounds the project's things come from (items, map objects,
   fauna, sprites.json sources), against all of them.
"""
import json, os, re, sys
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)
RES = os.path.join(ROOT, "Assets", "STARFORGE", "Resources")
SCRIPTS = os.path.join(ROOT, "Assets", "STARFORGE", "Scripts")

code = ""
for r, _, fs in os.walk(SCRIPTS):
    for f in fs:
        if f.endswith(".cs"):
            code += open(os.path.join(r, f), encoding="utf-8-sig", errors="ignore").read() + "\n"

sounds = {os.path.splitext(f)[0] for f in os.listdir(os.path.join(RES, "Sounds")) if not f.endswith(".meta")}
sound_ids = set(re.findall(r'Sfx\("([\w-]+)"', code)) | set(re.findall(r'Sound\.Play\("([\w-]+)"', code))
missing_sounds = sorted(s for s in sound_ids if s not in sounds and not any(re.match(re.escape(s) + r"\d+$", x) for x in sounds))

man = json.load(open(os.path.join(RES, "Data", "sprites.json"), encoding="utf-8"))["sprites"]
names = {e["name"] for e in man}
pngs = {os.path.splitext(f)[0] for f in os.listdir(os.path.join(RES, "Sprites")) if f.endswith(".png")}
sprite_ids = set(re.findall(r'SpriteLibrary\.(?:Get|Frames|Frame|Fps)\("([\w-]+)"', code))
# a name ending in "_" is a prefix the code completes ("fx_" + kind): checked by the importers that make those sets
missing_sprites = sorted(s for s in sprite_ids if not s.endswith("_") and (s not in names or s not in pngs))
manifest_no_png = sorted(n for n in names if n not in pngs)

items = json.load(open(os.path.join(RES, "Data", "items.json"), encoding="utf-8-sig"))
items = items["items"] if isinstance(items, dict) else items
bad_items = []
sheets, rects = [], []
ia = os.path.join(RES, "Items")
n = 0
while os.path.exists(os.path.join(ia, "atlas_%d.png" % n)):
    sheets.append(Image.open(os.path.join(ia, "atlas_%d.png" % n)).size)
    n += 1
ij = os.path.join(ia, "atlas.json")
if os.path.exists(ij):
    rects = json.load(open(ij, encoding="utf-8-sig")).get("sprites", [])
for d in items:
    s = d.get("s", -1)
    if s is None or s < 0 or (rects and s >= len(rects)):
        bad_items.append(d["type"])
        continue
    if rects:
        r = rects[s]
        if r["sheet"] >= len(sheets) or r["x"] + r["w"] > sheets[r["sheet"]][0] or r["y"] + r["h"] > sheets[r["sheet"]][1] or r["w"] <= 0:
            bad_items.append(d["type"])

st = json.load(open(os.path.join(RES, "Stations", "BoxStation", "station.json"), encoding="utf-8-sig"))
nsp = len(st["sprites"])
bad_objs = sorted({o["type"] for o in st["objects"] if o.get("s", -1) >= nsp})
no_sprite_objs = sorted({o["type"] for o in st["objects"] if o.get("s", -1) < 0 and o.get("kind") not in ("decal", "lattice")})

lines = ["# Ресурсы: всё ли на месте", "", "Генерирует `Tools/asset_check.py`.", "",
         "| проверка | всего | нет |", "|---|---|---|",
         "| звуки, которые играет код | %d | %d |" % (len(sound_ids), len(missing_sounds)),
         "| спрайты, которые называет код | %d | %d |" % (len(sprite_ids), len(missing_sprites)),
         "| записи sprites.json без PNG | %d | %d |" % (len(names), len(manifest_no_png)),
         "| предметы с картинкой в атласе | %d | %d |" % (len(items), len(bad_items)),
         "| типы объектов карты со спрайтом | %d | %d (+%d без спрайта)|" % (len({o['type'] for o in st['objects']}), len(bad_objs), len(no_sprite_objs)), ""]
for title, l in (("Нет звуков", missing_sounds), ("Нет спрайтов", missing_sprites), ("Запись без PNG", manifest_no_png),
                 ("Предметы без картинки", bad_items), ("Объекты со сломанным спрайтом", bad_objs), ("Объекты без спрайта", no_sprite_objs)):
    if l:
        lines += ["## " + title, ""] + ["- `%s`" % x for x in l[:200]] + [""]

if len(sys.argv) > 1:
    bm = sys.argv[1]
    sys.path.insert(0, HERE)
    from dm_types import DMTypes
    db = DMTypes.load(bm)
    used = set()
    types = [d["type"] for d in items] + [o["type"] for o in st["objects"]]
    fauna = os.path.join(RES, "Data", "fauna.json")
    if os.path.exists(fauna):
        types += [d["type"] for d in json.load(open(fauna, encoding="utf-8"))["defs"]]
    for t in set(types):
        ic = (db.var(t, "icon") or "").strip().strip("'")
        if ic.endswith(".dmi"):
            used.add(ic.replace("\\", "/"))
        for v in ("worn_icon", "mob_overlay_icon", "lefthand_file", "righthand_file", "alternate_worn_icon"):
            w = (db.var(t, v) or "").strip().strip("'")
            if w.endswith(".dmi"):
                used.add(w.replace("\\", "/"))
    for e in man:
        m = re.search(r"([\w/.-]+\.dmi)", e.get("source", ""))
        if m:
            used.add(m.group(1))
    all_dmi, all_snd = set(), set()
    for r, _, fs in os.walk(bm):
        if os.sep + ".git" in r:
            continue
        for f in fs:
            rel = os.path.relpath(os.path.join(r, f), bm).replace("\\", "/")
            if f.endswith(".dmi"):
                all_dmi.add(rel)
            elif f.endswith((".ogg", ".wav")):
                all_snd.add(rel)
    dmi_in = used & all_dmi
    lines += ["## Сколько BlueMoon в проекте", "",
              "- иконки .dmi: %d из %d файлов дают картинки нашим вещам (%d %%)" % (len(dmi_in), len(all_dmi), round(100 * len(dmi_in) / max(1, len(all_dmi)))),
              "- звуки: %d в проекте из %d файлов BM (%d %%)" % (len(sounds), len(all_snd), round(100 * len(sounds) / max(1, len(all_snd)))),
              "- остальное: иконки и звуки вещей, которых в игре пока нет (антагонисты, события, карты других станций, 18+...),",
              "  и варианты (дубликаты, тестовые, неиспользуемые в BM).", ""]
    unused = sorted(all_dmi - used)
    top = {}
    for u in unused:
        k = "/".join(u.split("/")[:3])
        top[k] = top.get(k, 0) + 1
    lines += ["### Каких иконок ещё нет (по папкам)", ""] + ["- `%s` — %d" % (k, v) for k, v in sorted(top.items(), key=lambda kv: -kv[1])[:40]] + [""]
    print("dmi used %d/%d, sounds %d/%d" % (len(dmi_in), len(all_dmi), len(sounds), len(all_snd)))

os.makedirs(os.path.join(ROOT, "docs"), exist_ok=True)
open(os.path.join(ROOT, "docs", "ASSETS.md"), "w", encoding="utf-8").write("\n".join(lines) + "\n")
print("sounds missing %d/%d, sprites missing %d/%d, manifest without png %d, items bad %d/%d, objects bad %d, without sprite %d"
      % (len(missing_sounds), len(sound_ids), len(missing_sprites), len(sprite_ids), len(manifest_no_png), len(bad_items), len(items), len(bad_objs), len(no_sprite_objs)))
print("missing sounds:", missing_sounds[:40])
print("missing sprites:", missing_sprites[:40])
sys.exit(1 if missing_sounds or missing_sprites or bad_items or bad_objs else 0)
