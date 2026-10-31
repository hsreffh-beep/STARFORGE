"""Extracts SFW character parts, hair, clothing and the job table from BlueMoon.

Usage: python -E Tools/import_characters.py <BlueMoon root> <Unity Resources dir>
Writes Resources/Characters/*.png (4-frame strips in S,N,E,W order) and
Resources/Data/characters.json, Resources/Data/jobs.json.
Only base body parts are exported; no 18+ content from BlueMoon is read or converted.
"""
import json, os, re, sys
from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from dm_types import DMTypes
import dmi as dmi_reader

ROOT, RES = sys.argv[1], sys.argv[2]
OUT = os.path.join(RES, "Characters")
os.makedirs(OUT, exist_ok=True)
db = DMTypes.load(ROOT)
written = set()


def strip(icon, state):
    path = os.path.join(ROOT, icon)
    im, w, h, states = dmi_reader.read_meta(path)
    s = next((s for s in states if s["name"] == state), None)
    if s is None:
        return None
    img = Image.new("RGBA", (w * 4, h))
    for d in range(4):
        di = d if d < s["dirs"] else 0
        img.paste(dmi_reader.frame(im, w, h, s["index"] + di).convert("RGBA"), (d * w, 0))
    return img


def save(name, img):
    img.save(os.path.join(OUT, name + ".png"))
    written.add(name)
    return name


# ---------------- bodies ----------------
SPECIES = [("human", "Человек", True), ("lizard", "Ящер", True), ("moth", "Мотылёк", True)]
PARTS = ["r_leg_front", "l_leg_front", "chest", "r_arm", "l_arm", "r_hand", "l_hand", "head"]
species_out = []
for sp, ru, greyscale in SPECIES:
    ok = True
    for g in ("m", "f"):
        for part in PARTS:
            state = "%s_%s_%s" % (sp, part, g) if part in ("chest", "head") else "%s_%s" % (sp, part)
            img = strip("icons/mob/human_parts_greyscale.dmi", state)
            if img is not None and part.endswith("_leg_front"):
                # BM splits a leg into a front and a behind layer; together they make the whole leg in every direction
                behind = strip("icons/mob/human_parts_greyscale.dmi", state.replace("_front", "_behind"))
                if behind is not None:
                    img = Image.alpha_composite(behind, img)
            if img is None:
                ok = False
                break
            save("body_%s_%s_%s" % (sp, g, part) if part in ("chest", "head") else "body_%s_%s" % (sp, part), img)
    if ok:
        species_out.append({"id": sp, "name": ru, "greyscale": greyscale})

eyes = strip("icons/mob/human_face.dmi", "normal_left_eye")
eyes2 = strip("icons/mob/human_face.dmi", "normal_right_eye")
if eyes is not None and eyes2 is not None:
    save("eyes", Image.alpha_composite(eyes, eyes2))

# ---------------- hair ----------------
hair_out = []
for t, vars_ in sorted(db.types.items()):
    if not t.startswith("/datum/sprite_accessory/hair/") or t.count("/") != 4:
        continue
    name = db.string(db.var(t, "name"))
    state = db.string(db.var(t, "icon_state"))
    icon = db.string(db.var(t, "icon")) or "icons/mob/hair.dmi"
    if not name or not state or not os.path.isfile(os.path.join(ROOT, icon)):
        continue
    img = strip(icon, state)
    if img is None or img.getbbox() is None and state != "bald":
        continue
    hair_out.append({"id": state, "name": name, "sprite": save("hair_" + state, img)})
print("hair styles:", len(hair_out))

# ---------------- jobs ----------------
RU = {
    "Captain": ("Капитан", "command"), "Head of Personnel": ("Глава персонала", "command"), "Bridge Officer": ("Офицер мостика", "command"),
    "Blueshield": ("Блюшилд", "command"), "Head of Security": ("Глава службы безопасности", "security"), "Warden": ("Смотритель", "security"),
    "Detective": ("Детектив", "security"), "Security Officer": ("Офицер СБ", "security"), "Brig Physician": ("Врач брига", "security"),
    "Peacekeeper": ("Миротворец", "security"), "Chief Engineer": ("Старший инженер", "engineering"), "Station Engineer": ("Инженер", "engineering"),
    "Atmospheric Technician": ("Атмосферный техник", "engineering"), "Research Director": ("Директор исследований", "science"),
    "Scientist": ("Учёный", "science"), "Roboticist": ("Робототехник", "robotics"), "Chief Medical Officer": ("Главный врач", "medical"),
    "Medical Doctor": ("Врач", "medical"), "Paramedic": ("Парамедик", "medical"), "Chemist": ("Химик", "medical"),
    "Geneticist": ("Генетик", "medical"), "Virologist": ("Вирусолог", "medical"), "Psychologist": ("Психолог", "medical"),
    "Quartermaster": ("Квартирмейстер", "supply"), "Cargo Technician": ("Грузчик", "supply"), "Shaft Miner": ("Шахтёр", "supply"),
    "Bartender": ("Бармен", "service"), "Cook": ("Повар", "service"), "Botanist": ("Ботаник", "service"), "Janitor": ("Уборщик", "service"),
    "Curator": ("Библиотекарь", "service"), "Chaplain": ("Священник", "service"), "Lawyer": ("Адвокат", "service"),
    "Clown": ("Клоун", "service"), "Mime": ("Мим", "service"), "Bouncer": ("Вышибала", "service"), "Assistant": ("Ассистент", "civilian"),
}
SKILLS = {"command": {"social": 60, "combat": 30}, "security": {"combat": 60, "social": 30}, "engineering": {"engineering": 65},
          "science": {"science": 65}, "robotics": {"robotics": 65, "engineering": 30}, "medical": {"medicine": 65},
          "supply": {"logistics": 60, "piloting": 25}, "service": {"cooking": 40, "botany": 40, "social": 40}, "civilian": {}}
HEADS = {"Captain", "Head of Personnel", "Head of Security", "Chief Engineer", "Research Director", "Chief Medical Officer", "Quartermaster"}


def access_ids(raw):
    ids = []
    for name in re.findall(r'ACCESS_\w+', raw or ""):
        n = db.number(name)
        if n:
            ids.append(int(n))
    return sorted(set(ids))


def worn(item_type, icon):
    if not item_type or not item_type.startswith("/"):
        return None
    img = None
    override = db.string(db.var(item_type, "mob_overlay_icon"))
    if override and os.path.isfile(os.path.join(ROOT, override)):
        icon = override
    for v in ("icon_state", "item_state"):
        state = db.string(db.var(item_type, v))
        if state:
            img = strip(icon, state)
            if img is not None:
                break
    if img is None:
        return None
    return save("worn_" + os.path.basename(icon).split(".")[0] + "_" + state, img)


OUTFIT_SLOTS = [("uniform", "uniform"), ("suit", "suit"), ("shoes", "feet"), ("gloves", "gloves"), ("ears", "ears"),
                ("glasses", "eyes"), ("mask", "mask"), ("head", "head"), ("belt", "belt"), ("backpack", "back"), ("id", "id"),
                ("l_pocket", "pocket_l"), ("r_pocket", "pocket_r"), ("suit_store", "suit_storage")]

SUPERVISORS_RU = {
    "nanotrasen officials and space law": "представителям NanoTrasen и космическому закону",
    "the captain": "капитану",
    "absolutely everyone": "абсолютно всем",
    "the chief engineer": "старшему инженеру",
    "the chief medical officer": "главному врачу",
    "the chief medical officer and research director": "главному врачу и директору исследований",
    "the chief medical officer, and head of personnel": "главному врачу и главе персонала",
    "the head of personnel": "главе персонала",
    "the head of security": "главе службы безопасности",
    "the head of security, and the head of personel": "главе СБ и главе персонала",
    "the head of security, and the head of your assigned department (if applicable)": "главе СБ и главе отдела, к которому вы приписаны",
    "the quartermaster": "квартирмейстеру",
    "the research director": "директору исследований",
}

ALL_ACCESS = sorted({int(db.number(k)) for k in db.defines if re.match(r'^ACCESS_\w+$', k) and db.number(k) and 0 < db.number(k) < 300})
jobs = []
for t in sorted(db.types):
    if not t.startswith("/datum/job/") or t.count("/") != 3:
        continue
    title = db.string(db.var(t, "title"))
    if not title or title not in RU:
        continue
    total = int(db.number(db.var(t, "total_positions"), 0))
    spawn = int(db.number(db.var(t, "spawn_positions"), 0))
    outfit = db.var(t, "outfit")
    uniform = shoes = head = None
    if outfit and outfit.startswith("/"):
        uniform = worn(db.var(outfit, "uniform"), "icons/mob/clothing/uniform.dmi")
        shoes = worn(db.var(outfit, "shoes"), "icons/mob/clothing/feet.dmi")
        head = worn(db.var(outfit, "head"), "icons/mob/clothing/head.dmi")
    kit, contents = [], []
    if outfit and outfit.startswith("/"):
        # Every slot of the BM outfit; the department backpack replaces the generic one (DBACKPACK preference).
        for var, slot in OUTFIT_SLOTS:
            v = db.var(outfit, var)
            if v and v.strip().startswith("/") and v.strip() in db.types:
                kit.append({"slot": slot, "type": v.strip()})
        contents = [c for c in re.findall(r'(/obj/[\w/]+)', db.var(outfit, "backpack_contents") or "") if c in db.types]
    ru, dept = RU[title]
    jobs.append({
        "id": t.split("/")[-1], "title": title, "name": ru, "department": dept,
        "slots": total if total >= 0 else 99, "spawnSlots": spawn if spawn >= 0 else 99,
        "head": title in HEADS,
        "supervisors": SUPERVISORS_RU.get((db.string(db.var(t, "supervisors")) or "").lower(), "Центральному командованию"),
        "color": db.string(db.var(t, "selection_color")) or "#dddddd",
        # Maintenance tunnels are open to the whole crew (BM config JOBS_HAVE_MAINT_ACCESS).
        "access": ALL_ACCESS if title == "Captain" else sorted(set(access_ids(db.var(t, "access")) + [int(db.number("ACCESS_MAINT_TUNNELS"))])),
        "uniform": uniform or "", "shoes": shoes or "", "hat": head or "",
        "outfit": kit, "backpack": contents,
        "skills": [{"id": k, "value": v} for k, v in SKILLS.get(dept, {}).items()],
    })
print("jobs:", len(jobs))

# ---------------- silicons and mechs ----------------
bodies = []
for bid, icon, state, ru in (("cyborg_standard", "icons/mob/robots.dmi", "robot", "Стандартный киборг"),
                             ("cyborg_medical", "icons/mob/robots.dmi", "medical", "Медицинский киборг"),
                             ("cyborg_engineering", "icons/mob/robots.dmi", "engineer", "Инженерный киборг"),
                             ("cyborg_security", "icons/mob/robots.dmi", "Security", "Охранный киборг"),
                             ("cyborg_service", "icons/mob/robots.dmi", "service_m", "Сервисный киборг"),
                             ("mech_ripley", "icons/mecha/mecha.dmi", "ripley", "АПЛУ «Рипли»"),
                             ("mech_ripley_empty", "icons/mecha/mecha.dmi", "ripley-empty", "АПЛУ «Рипли» (пустой)")):
    img = strip(icon, state)
    if img is None:
        print("missing body", bid)
        continue
    bodies.append({"id": bid, "name": ru, "sprite": save(bid, img)})

with open(os.path.join(RES, "Data", "characters.json"), "w", encoding="utf-8") as f:
    json.dump({"species": species_out, "hair": hair_out, "bodies": bodies}, f, ensure_ascii=False, indent=1)
with open(os.path.join(RES, "Data", "jobs.json"), "w", encoding="utf-8") as f:
    json.dump({"jobs": jobs}, f, ensure_ascii=False, indent=1)
print("species:", [s["id"] for s in species_out], "files:", len(written))
