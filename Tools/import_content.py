"""Imports gameplay content from BlueMoon for STARFORGE.

Usage: python -E Tools/import_content.py <BlueMoon root> <Unity Resources dir>
Needs Resources/Stations/<id>/station.json (run import_station.py first) for the item types on the map.

Writes:
  Resources/Data/research.json    techweb nodes + designs (protolathe, autolathe, imprinter, exofab)
  Resources/Data/items.json       item database (name, desc, tool, force, slot, material, sprite rect)
  Resources/Items/atlas_N.png     item sprites
  Resources/Data/quirks.json      character quirks (SFW only)
  Resources/Data/accessories.json + Resources/Characters/acc_*.png  ears, tails, snouts, horns, frills, wings (SFW)
"""
import glob, json, os, re, sys
from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from dm_types import DMTypes
import dmi as dmi_reader

ROOT, RES = sys.argv[1], sys.argv[2]
db = DMTypes.load(ROOT)
os.makedirs(os.path.join(RES, "Items"), exist_ok=True)
os.makedirs(os.path.join(RES, "Characters"), exist_ok=True)

S = db.string


def num(t, name, default=0):
    return db.number(db.var(t, name), default)


def caliber_of(t):
    """Caliber of a magazine, ammo box or casing (BM caliber var, or the caliber of its ammo_type)."""
    raw = db.var(t, "caliber") or ""
    m = re.search(r'"([^"]+)"', raw)
    if m:
        return m.group(1)
    at = (db.var(t, "ammo_type") or "").strip()
    if at.startswith("/obj/item/ammo_casing") and at != t:
        return caliber_of(at)
    return ""


REAGENT_RU = {
    "water": "вода", "beer": "пиво", "coffee": "кофе", "tea": "чай", "milk": "молоко", "cola": "кола", "vodka": "водка",
    "whiskey": "виски", "wine": "вино", "rum": "ром", "gin": "джин", "tequila": "текила", "orangejuice": "апельсиновый сок",
    "tomatojuice": "томатный сок", "limejuice": "лаймовый сок", "lemonjuice": "лимонный сок", "applejuice": "яблочный сок",
    "ice": "лёд", "sugar": "сахар", "sodiumchloride": "соль", "blackpepper": "перец", "enzyme": "фермент", "soymilk": "соевое молоко",
    "space_up": "Space-Up", "spacemountainwind": "Space Mountain Wind", "dr_gibb": "Dr. Gibb", "lemon_lime": "лимонад",
    "hot_coco": "какао", "ethanol": "этанол", "kahlua": "кофейный ликёр", "cognac": "коньяк", "absinthe": "абсент",
    "ale": "эль", "sake": "саке", "nothing": "ничего", "cooking_oil": "масло", "ketchup": "кетчуп", "mayonnaise": "майонез",
    "capsaicin": "капсаицин", "frostoil": "морозное масло", "flour": "мука", "rice": "рис", "bicaridine": "бикаридин",
    "kelotane": "келотан", "antitoxin": "антитоксин", "epinephrine": "эпинефрин", "salglu_solution": "физраствор",
    "silver_sulfadiazine": "сульфадиазин серебра", "styptic_powder": "кровоостанавливающий порошок", "charcoal": "активированный уголь",
    "morphine": "морфин", "fuel": "сварочное топливо", "blood": "кровь", "space_cleaner": "очиститель", "lube": "смазка",
}


def reagent_info(t):
    """(volume, units per sip or transfer, starting reagent name, starting units) of a BM reagent container."""
    if not t.startswith("/obj/item/reagent_containers"):
        return 0, 0, "", 0
    vol = num(t, "volume", 0)
    tr = num(t, "amount_per_transfer_from_this", 5)
    raw = db.var(t, "list_reagents") or ""
    name, total = "", 0.0
    for path, amount in re.findall(r"(/datum/reagent[\w/]*)\s*=\s*([\d.]+)", raw):
        total += float(amount)
        if not name:
            key = path.rsplit("/", 1)[-1]
            name = REAGENT_RU.get(key) or (S(db.var(path, "name")) or key).lower()
    return float(vol or 0), float(tr or 5), name, min(total, float(vol or total))


def reagent_contents(t):
    """Every starting reagent of a BM reagent container or pill (list_reagents), as {id, amount}."""
    if not t.startswith("/obj/item/reagent_containers"):
        return []
    raw = db.var(t, "list_reagents") or ""
    return [{"id": p, "amount": float(a)} for p, a in re.findall(r"(/datum/reagent[\w/]*)\s*=\s*([\d.]+)", raw)]


def result_list(t, var):
    """BM grind_results / juice_results: what the All-In-One Grinder makes of the item, as {id, amount}. Grown produce
    replaces the amounts with its nutriment and inedible plants with their potency at grinding time (on_grind/on_juice)."""
    raw = db.var(t, var) or ""
    out = [{"id": p, "amount": float(a)} for p, a in re.findall(r"(/datum/reagent[\w/]*)\s*=\s*([\d.]+)", raw)]
    out += [{"id": p, "amount": 0.0} for p in re.findall(r"(/datum/reagent[\w/]*)\s*(?:,|\))", raw) if not any(o["id"] == p for o in out)]
    return out


def ammo_info(t):
    """(caliber, capacity, magazine type, internal) for guns, magazines, boxes and loose casings."""
    if t.startswith("/obj/item/gun/ballistic"):
        mag = (db.var(t, "mag_type") or "").strip()
        if not mag.startswith("/obj/item/ammo_box"):
            return "", 0, "", False
        return caliber_of(mag), int(num(mag, "max_ammo", 7)), mag, "/internal" in mag
    if t.startswith("/obj/item/ammo_box"):
        return caliber_of(t), int(num(t, "max_ammo", 7)), "", False
    if t.startswith("/obj/item/ammo_casing"):
        return caliber_of(t), 1, "", False
    return "", 0, "", False


def flags(raw):
    return list(dict.fromkeys(re.findall(r'[A-Z_][A-Z0-9_]+', raw or "")))   # BM's own order: a set would reshuffle every run


_dmi = {}


def frame(icon, state, d=0):
    if not icon:
        return None
    if icon not in _dmi:
        path = os.path.join(ROOT, icon)
        try:
            im, w, h, states = dmi_reader.read_meta(path) if os.path.isfile(path) else (None, 0, 0, [])
            _dmi[icon] = (im.convert("RGBA") if im else None, w, h, {s["name"]: s for s in states})
        except Exception:
            _dmi[icon] = (None, 0, 0, {})
    im, w, h, states = _dmi[icon]
    s = states.get(state)
    if im is None or s is None:
        return None
    return dmi_reader.frame(im, w, h, s["index"] + min(d, s["dirs"] - 1))


# ------------------------------------------------------------------ NSFW filter
# Short stems are matched as whole words: "cum" inside "documents", "erp" inside "interpreter", "milk" in a milk carton,
# "член" in "членов экипажа" or "грудь" on armour are not adult content.
NSFW = re.compile(r'(genital|horny|arous|lewd|\bvore|breast|penis|vagina|testic|womb|\bcum\b|femcum|semen|cumshot|cumming|milker|milking|\bsex|fetish|pregnan|nympho|bondage|'
                  r'breast milk|lactat|masoch|sadis|exhibitionis|breed|hypno|condom|dildo|buttplug|bdsm|vibrator|chastity|fleshlight|aphro|'
                  r'crotch|\bnude|nsfw|\berp\b|генитал|секс|эрот|возбужд|оргазм|беремен|бондаж|лактац|\bчлен\b|вагин|фетиш|'
                  r'нимфо|мастурб|похот|изнасил|секс-игрушк|пояс верности|нудист|сосок|сиськ|\bпопа\b|задниц|интим)', re.I)

# quirks left out whatever their text says (adult or offensive)
EXCLUDED_IDS = {"asiat", "ukraine", "bluemoon_devourer", "incubus", "succubus", "estrous_detection", "sensitive_to_pheramones",
                "nudist", "well_trained", "dominant_aura", "hydra"}


def sfw(*texts):
    return not any(NSFW.search(t or "") for t in texts)


# ------------------------------------------------------------------ research
MATERIAL_KEYS = {"iron": "iron", "glass": "glass", "silver": "silver", "gold": "gold", "diamond": "diamond",
                 "uranium": "uranium", "plasma": "plasma", "titanium": "titanium", "bluespace": "bluespace",
                 "plastic": "plastic", "bananium": "bananium", "adamantine": "adamantine", "mythril": "mythril",
                 "MAT_METAL": "iron", "MAT_GLASS": "glass", "MAT_SILVER": "silver", "MAT_GOLD": "gold", "MAT_DIAMOND": "diamond",
                 "MAT_URANIUM": "uranium", "MAT_PLASMA": "plasma", "MAT_TITANIUM": "titanium", "MAT_BLUESPACE": "bluespace"}


def materials(raw):
    out = []
    for key, amount in re.findall(r'(/datum/material/\w+|MAT_\w+)\s*=\s*([\w.*()+ -]+)', raw or ""):
        k = MATERIAL_KEYS.get(key.split("/")[-1]) or MATERIAL_KEYS.get(key)
        v = db.number(amount.strip())
        if v is None:
            m = re.match(r'([\d.]+)\s*\*\s*([\d.]+)', amount.strip())
            v = float(m.group(1)) * float(m.group(2)) if m else None
        if k and v:
            out.append({"id": k, "amount": int(v)})
    return out


BUILD = {"PROTOLATHE": "protolathe", "AUTOLATHE": "autolathe", "IMPRINTER": "imprinter", "MECHFAB": "mechfab"}
DEPT = {"DEPARTMENTAL_FLAG_SECURITY": "security", "DEPARTMENTAL_FLAG_MEDICAL": "medical", "DEPARTMENTAL_FLAG_CARGO": "supply",
        "DEPARTMENTAL_FLAG_SCIENCE": "science", "DEPARTMENTAL_FLAG_ENGINEERING": "engineering", "DEPARTMENTAL_FLAG_SERVICE": "service",
        "DEPARTMENTAL_FLAG_ALL": "all"}

designs = {}
for t, v in db.types.items():
    if not t.startswith("/datum/design/"):
        continue
    did = S(db.var(t, "id"))
    path = db.var(t, "build_path")
    if not did or did == "default" or not path or not path.startswith("/"):
        continue
    bt = [BUILD[f] for f in flags(db.var(t, "build_type")) if f in BUILD]
    if not bt:
        continue
    name = S(db.var(t, "name")) or did
    desc = S(db.var(t, "desc")) or ""
    if not sfw(name, desc, path, did):
        continue
    cats = re.findall(r'"([^"]+)"', db.var(t, "category") or "")
    designs[did] = {"id": did, "name": name, "desc": desc, "build": bt, "materials": materials(db.var(t, "materials")),
                    "path": path.strip(), "category": cats[0] if cats else "Прочее",
                    "departments": [DEPT[f] for f in flags(db.var(t, "departmental_flags")) if f in DEPT],
                    "time": float(num(t, "construction_time", 0)) / 10.0}

nodes = []
for t in db.types:
    if not t.startswith("/datum/techweb_node/"):
        continue
    nid = S(db.var(t, "id"))
    if not nid or nid.lower() == "error" or num(t, "hidden", 0) > 0:
        continue
    name = S(db.var(t, "display_name")) or nid
    desc = S(db.var(t, "description")) or ""
    if not sfw(name, desc, nid):
        continue
    cost_raw = db.var(t, "research_costs") or ""
    m = re.search(r'=\s*([\d.]+)', cost_raw)
    nodes.append({"id": nid, "name": name, "desc": desc,
                  "prereqs": re.findall(r'"([^"]+)"', db.var(t, "prereq_ids") or ""),
                  "designs": [d for d in re.findall(r'"([^"]+)"', db.var(t, "design_ids") or "") if d in designs],
                  "cost": int(float(m.group(1))) if m else 0,
                  "starting": num(t, "starting_node", 0) > 0})
node_ids = {n["id"] for n in nodes}
for n in nodes:
    n["prereqs"] = [p for p in n["prereqs"] if p in node_ids]
print("designs", len(designs), "nodes", len(nodes))

# ------------------------------------------------------------------ items
station_items = set()
for st in glob.glob(os.path.join(RES, "Stations", "*", "station.json")):
    sdata = json.load(open(st, encoding="utf-8"))
    for it in sdata.get("items", []):
        station_items.add(it["type"])
    for m in sdata.get("machines", []):            # vending stock and closet contents
        station_items.update(pr["type"] for pr in m.get("products", []))
        station_items.update(m.get("contents", []))
EXTRA = ["/obj/item/restraints/handcuffs", "/obj/item/melee/baton/loaded", "/obj/item/gun/energy/disabler", "/obj/item/gun/energy/e_gun",
         "/obj/item/stack/sheet/metal", "/obj/item/stack/sheet/glass", "/obj/item/stack/sheet/mineral/silver", "/obj/item/stack/sheet/mineral/gold",
         "/obj/item/stack/sheet/mineral/diamond", "/obj/item/stack/sheet/mineral/uranium", "/obj/item/stack/sheet/mineral/plasma",
         "/obj/item/stack/sheet/mineral/titanium", "/obj/item/stack/sheet/plastic", "/obj/item/stack/sheet/bluespace_crystal",
         "/obj/item/analyzer", "/obj/item/weldingtool", "/obj/item/crowbar", "/obj/item/screwdriver", "/obj/item/wirecutters",
         "/obj/item/wrench", "/obj/item/multitool", "/obj/item/stack/cable_coil", "/obj/item/stack/medical/bruise_pack",
         "/obj/item/stack/medical/ointment", "/obj/item/stock_parts/cell/high", "/obj/item/tank/internals/oxygen",
         "/obj/item/clothing/suit/space", "/obj/item/clothing/head/helmet/space", "/obj/item/extinguisher", "/obj/item/mop",
         "/obj/item/card/id", "/obj/item/flashlight", "/obj/item/storage/toolbox/mechanical", "/obj/item/mmi", "/obj/item/mmi/posibrain"]
EXTRA += ["/obj/item/organ/brain", "/obj/item/organ/heart", "/obj/item/organ/lungs", "/obj/item/organ/liver", "/obj/item/organ/stomach",
          "/obj/item/organ/eyes", "/obj/item/organ/tongue", "/obj/item/organ/appendix", "/obj/item/bodypart/l_arm", "/obj/item/bodypart/r_arm",
          "/obj/item/bodypart/l_leg", "/obj/item/bodypart/r_leg", "/obj/item/bodypart/head", "/obj/item/scalpel", "/obj/item/hemostat",
          "/obj/item/retractor", "/obj/item/circular_saw", "/obj/item/cautery", "/obj/item/surgicaldrill"]
EXTRA += ["/obj/item/bonesetter", "/obj/item/shard", "/obj/item/stack/medical/bone_gel", "/obj/item/stack/medical/gauze",
          "/obj/item/stack/medical/splint", "/obj/item/surgical_drapes"]
EXTRA += ["/obj/item/stack/rods", "/obj/item/stack/rods/fifty", "/obj/item/stack/tile/plasteel", "/obj/item/stack/sheet/metal/fifty",
          "/obj/item/stack/sheet/glass/fifty", "/obj/item/ammo_box/c38", "/obj/item/ammo_box/c38/lethal", "/obj/item/ammo_box/magazine/wt550m9",
          "/obj/item/ammo_box/magazine/m10mm", "/obj/item/ammo_box/magazine/pistolm9mm", "/obj/item/ammo_box/magazine/m45",
          "/obj/item/ammo_casing/shotgun", "/obj/item/ammo_casing/shotgun/beanbag", "/obj/item/ammo_casing/shotgun/buckshot",
          "/obj/item/ammo_box/a357", "/obj/item/gun/ballistic/revolver/detective", "/obj/item/gun/ballistic/automatic/wt550",
          "/obj/item/gun/ballistic/shotgun/riot", "/obj/item/gun/ballistic/automatic/pistol", "/obj/item/storage/box/lethalshot",
          "/obj/item/storage/box/rubbershot", "/obj/item/storage/box/beanbag"]
outfit_items = set()
jobs_path = os.path.join(RES, "Data", "jobs.json")
if os.path.isfile(jobs_path):                         # run import_characters.py first: every job's outfit and backpack
    for j in json.load(open(jobs_path, encoding="utf-8"))["jobs"]:
        outfit_items.update(k["type"] for k in j.get("outfit", []))
        outfit_items.update(j.get("backpack", []))
# Storage items (BM /obj/item/storage PopulateContents): what a toolbox, box, belt or kit holds at round start.
def _scan_storage():
    out = {}
    head = re.compile(r'^(/obj/item/storage[\w/]*)/PopulateContents\(\)')
    for base in ("code", "modular_bluemoon", "modular_citadel", "modular_sand"):
        root = os.path.join(ROOT, base)
        for dirpath, _, files in os.walk(root):
            for fn in files:
                if not fn.endswith(".dm"):
                    continue
                lines = open(os.path.join(dirpath, fn), encoding="utf-8", errors="replace").read().split("\n")
                for i, line in enumerate(lines):
                    m = head.match(line)
                    if not m:
                        continue
                    found, parent = [], False
                    for body in lines[i + 1:]:
                        if body.strip() and not body.startswith(("\t", " ")):
                            break
                        if "..()" in body:
                            parent = True
                        rn = re.search(r'for\s*\(var/\w+\s+in\s+1\s+to\s+(\d+)\)', body)
                        for path in re.findall(r'new\s+(/obj/item[\w/]*)', body):
                            found.extend([path] * (int(rn.group(1)) if rn else 1))
                    out[m.group(1)] = (found, parent)
    return out


STORAGE_POP = _scan_storage()


def storage_contents(p):
    found, t2 = [], p
    while t2 and t2.count("/") >= 3:
        if t2 in STORAGE_POP:
            own, parent = STORAGE_POP[t2]
            found.extend(own)
            if not parent:
                break
        t2 = t2.rsplit("/", 1)[0]
    return [x for x in found if x in db.types and sfw(x)][:21]


def storage_size(p):
    """Slots and the largest item class (BM storage component defaults per family)."""
    if p.startswith(("/obj/item/folder", "/obj/item/clipboard")):
        return 10, 1   # BM folders and clipboards hold papers and photos
    if p.startswith("/obj/item/storage/backpack"):
        return 21, 3
    if p.startswith("/obj/item/storage/toolbox"):
        return 7, 3
    if p.startswith("/obj/item/storage/belt"):
        return 7, 3
    if p.startswith("/obj/item/storage/pill_bottle"):
        return 14, 1
    if p.startswith(("/obj/item/storage/firstaid", "/obj/item/storage/box", "/obj/item/storage/fancy", "/obj/item/storage/lockbox", "/obj/item/storage/bag", "/obj/item/storage/ifak")):
        return 7, 2
    if p.startswith("/obj/item/storage"):
        return 7, 2
    return 0, 0


import import_antag   # traitor steal targets and uplink items (BM objective_items, uplink_items)
EXTRA += sorted(import_antag.ANTAG_ITEMS(db))
import import_slimes   # xenobiology: extracts, monkey cubes, what extracts make
EXTRA += sorted(import_slimes.EXTRA_ITEMS(ROOT))
import import_cooking   # kitchen: recipe ingredients and dishes, cooked, sliced, rolled and processed food
EXTRA += sorted(import_cooking.EXTRA_ITEMS(db, ROOT))
import import_botany   # hydroponics: seeds, what they grow, the botanist's tools and nutrients
EXTRA += sorted(import_botany.EXTRA_ITEMS(db))
import import_mining   # mining: ores and their sheets, picks and drills, scanners, the mining vendor prizes
EXTRA += sorted(import_mining.EXTRA_ITEMS(db, ROOT))
import import_paperwork   # paperwork: paper, pens, stamps, folders, clipboards, toner
EXTRA += sorted(import_paperwork.EXTRA_ITEMS(db))
import import_mod   # MODsuits: cores, construction parts, platings, modules (and the runtime pieces below)
import import_robotics   # cyborg endoskeleton stages (one sprite per set of limbs)
EXTRA += sorted(import_mod.EXTRA_ITEMS(db))
import import_stacks   # everything a sheet, rod or plank makes (BM stack recipes)
EXTRA += sorted(import_stacks.EXTRA_ITEMS(ROOT))
import import_mail   # BM mail: envelopes, packages, the mail bag and whatever letters bring
EXTRA += sorted(import_mail.EXTRA_ITEMS(ROOT))
import import_engine   # the antimatter engine kit: fuel jars, reactor section packages, the packed control unit
EXTRA += sorted(import_engine.EXTRA_ITEMS(ROOT))
# what the ChemMaster and CondiMaster print, and the grinder's butter
EXTRA += ["/obj/item/reagent_containers/pill", "/obj/item/reagent_containers/pill/patch", "/obj/item/reagent_containers/glass/bottle",
          "/obj/item/reagent_containers/food/condiment/pack", "/obj/item/reagent_containers/glass/bottle/vial/small",
          "/obj/item/reagent_containers/food/snacks/butter", "/obj/item/storage/pill_bottle"]
base_types = station_items | outfit_items | {d["path"] for d in designs.values()} | {t for t in EXTRA if t in db.types}
# every other item of BM too: anything that is a real object in a hand works through the generic item code (pick up,
# use, wear, hit, throw, tools, containers...). Left out are BM's internal pseudo-items, never a thing on the floor.
NON_ITEMS = ("/obj/item/projectile", "/obj/item/abstract", "/obj/item/ammo_casing/energy", "/obj/item/hand_item", "/obj/item/tk_grab",
             "/obj/item/riding_offhand", "/obj/item/twohanded/offhand", "/obj/item/offhand", "/obj/item/melee/arm_blade",
             "/obj/item/zombie_hand", "/obj/item/light_eater", "/obj/item/gun/magic/hook/sinew", "/obj/item/borg/projectile")
ALL_ITEMS = {t for t in db.types if t.startswith("/obj/item/") and not t.startswith(NON_ITEMS) and S(db.var(t, "icon_state"))}   # an abstract parent has no picture of its own
base_types |= ALL_ITEMS
for st in list(base_types):
    if st.startswith("/obj/item/storage"):
        base_types.update(storage_contents(st))
types = sorted(base_types)

SHEETS = {"/obj/item/stack/sheet/metal": "iron", "/obj/item/stack/sheet/iron": "iron", "/obj/item/stack/sheet/glass": "glass",
          "/obj/item/stack/sheet/mineral/silver": "silver", "/obj/item/stack/sheet/mineral/gold": "gold",
          "/obj/item/stack/sheet/mineral/diamond": "diamond", "/obj/item/stack/sheet/mineral/uranium": "uranium",
          "/obj/item/stack/sheet/mineral/plasma": "plasma", "/obj/item/stack/sheet/mineral/titanium": "titanium",
          "/obj/item/stack/sheet/plastic": "plastic", "/obj/item/stack/sheet/bluespace_crystal": "bluespace",
          "/obj/item/stack/sheet/plasteel": "plasteel"}
SLOTS = [("ITEM_SLOT_OCLOTHING", "suit"), ("ITEM_SLOT_ICLOTHING", "uniform"), ("ITEM_SLOT_HEAD", "head"), ("ITEM_SLOT_FEET", "feet"),
         ("ITEM_SLOT_GLOVES", "gloves"), ("ITEM_SLOT_MASK", "mask"), ("ITEM_SLOT_EYES", "eyes"), ("ITEM_SLOT_BACK", "back"),
         ("ITEM_SLOT_BELT", "belt"), ("ITEM_SLOT_ID", "id"), ("ITEM_SLOT_EARS", "ears"), ("ITEM_SLOT_NECK", "neck")]


class Atlas:
    SIZE = 2048

    def __init__(self):
        self.sheets, self.rects, self.cur = [], [], None

    def add(self, img):
        w, h = img.size
        if not self.sheets:
            self.sheets.append(Image.new("RGBA", (self.SIZE, self.SIZE)))
            self.cur = [0, 0, 0]
        x, y, sh = self.cur
        if x + w > self.SIZE:
            x, y, sh = 0, y + sh, 0
        if y + h > self.SIZE:
            self.sheets.append(Image.new("RGBA", (self.SIZE, self.SIZE)))
            x, y, sh = 0, 0, 0
        self.sheets[-1].paste(img, (x, y))
        self.cur = [x + w, y, max(sh, h)]
        self.rects.append((len(self.sheets) - 1, x, self.SIZE - y - h, w, h))
        return len(self.rects) - 1


# Worn sprites (BM build_worn_icon): mob_overlay_icon or the slot's default file; belts, backs, gloves and ears
# use item_state first. Written as 4-direction strips to Resources/Characters/worn/.
WORN_FILE = {"uniform": "icons/mob/clothing/uniform.dmi", "suit": "icons/mob/clothing/suit.dmi", "feet": "icons/mob/clothing/feet.dmi",
             "gloves": "icons/mob/clothing/hands.dmi", "eyes": "icons/mob/clothing/eyes.dmi", "mask": "icons/mob/clothing/mask.dmi",
             "head": "icons/mob/clothing/head.dmi", "belt": "icons/mob/clothing/belt.dmi", "back": "icons/mob/clothing/back.dmi",
             "ears": "icons/mob/clothing/ears.dmi", "neck": "icons/mob/clothing/neck.dmi"}
ITEM_STATE_FIRST = {"belt", "back", "gloves", "ears"}
os.makedirs(os.path.join(RES, "Characters", "worn"), exist_ok=True)
worn_done = {}


# Where BM's worn states also live: the old per-slot files (icons/mob/ears.dmi...) and the modular packs
# (modular_sand/icons/mob/clothing/ears.dmi...) that BM's own code reaches through its slot's icon lookup.
SLOT_HINT = {"uniform": ("uniform", "under"), "suit": ("suit",), "feet": ("feet", "shoe"), "gloves": ("hands", "glove"), "eyes": ("eyes", "glasses"),
             "mask": ("mask",), "head": ("head",), "belt": ("belt",), "back": ("back",), "ears": ("ears",), "neck": ("neck",)}
_worn_index = None


def worn_candidates(slot, states):
    """Every 32x32 four-direction mob icon file that has one of these states: files named for the slot first."""
    global _worn_index
    if _worn_index is None:
        _worn_index = {}
        for p in glob.glob(os.path.join(ROOT, "**", "icons", "mob*", "**", "*.dmi"), recursive=True):
            rp = os.path.relpath(p, ROOT).replace(os.sep, "/")
            low = rp.lower()
            if any(x in low for x in ("inhand", "/species/", "taur", "digitigrade", "/actions/", "/hud", "screen_", "large-worn", "lewd")):
                continue
            try:
                _, w, h, sts = dmi_reader.read_meta(p)
            except Exception:
                continue
            if w != 32 or h != 32:
                continue
            for s in sts:
                if s["dirs"] >= 4:
                    _worn_index.setdefault(s["name"], []).append(rp)
    out, seen = [], set()
    for st in states:
        for rp in _worn_index.get(st, []):
            hinted = any(k in os.path.basename(rp).lower() for k in SLOT_HINT.get(slot, ()))
            if (hinted or "/clothing/" in rp) and rp not in seen:
                seen.add(rp)
                out.append((0 if hinted else 1, rp))
    return [rp for _, rp in sorted(out)]


def worn_sprite(t, slot):
    if slot not in WORN_FILE:
        return ""
    files = []
    mo = S(db.var(t, "mob_overlay_icon"))
    if mo and slot not in ("belt", "ears") and os.path.isfile(os.path.join(ROOT, mo)):
        files.append(mo)
    files.append(WORN_FILE[slot])
    # then the other files BM finds the same state in (old per-slot icons, modular packs)
    files += [f for f in worn_candidates(slot, [x for x in (S(db.var(t, "icon_state")), S(db.var(t, "item_state"))) if x]) if f not in files]
    states = [S(db.var(t, "item_state")), S(db.var(t, "icon_state"))]
    if slot not in ITEM_STATE_FIRST:
        states.reverse()
    for icon in files:
        for st in states:
            if not st:
                continue
            key = (icon, st)
            if key in worn_done:
                return worn_done[key]
            frames = [frame(icon, st, d) for d in range(4)]
            if frames[0] is None or any(f is None or f.size != (32, 32) for f in frames):
                continue
            img = Image.new("RGBA", (128, 32))
            for d, f in enumerate(frames):
                img.paste(f.convert("RGBA"), (d * 32, 0))
            if img.getbbox() is None:
                continue
            name = "worn/%s_%d" % (slot, len(worn_done))
            img.save(os.path.join(RES, "Characters", name + ".png"))
            worn_done[key] = name
            return name
    return ""


def armor_of(t):
    raw = db.var(t, "armor") or ""
    out = []
    for key in ("MELEE", "BULLET", "LASER"):
        m = re.search(r'["]?' + key + r'["]?\s*=\s*(-?\d+)', raw, re.I)
        out.append(int(m.group(1)) if m else 0)
    return out


VERBS_RU = {"attacked": "бьёт", "bashed": "колотит", "battered": "лупит", "bludgeoned": "огревает", "whacked": "лупит", "stabbed": "колет",
            "slashed": "режет", "sliced": "рубит", "cut": "режет", "poked": "тычет", "hit": "бьёт", "struck": "бьёт", "smashed": "крушит",
            "beaten": "избивает", "robusted": "робастит", "pinched": "щиплет", "nipped": "щиплет", "slapped": "шлёпает", "chopped": "рубит",
            "torn": "рвёт", "ripped": "рвёт", "diced": "кромсает", "lacerated": "рассекает", "sawed": "пилит", "shoved": "толкает"}


def verb_of(t):
    raw = db.var(t, "attack_verb") or db.var(t, "attack_verb_continuous") or ""
    for v in re.findall(r'"([^"]+)"', raw):
        if v in VERBS_RU:
            return VERBS_RU[v]
    return ""


# weapons that switch on in hand (import_uses toggle): their own force is the "off" one, force_on comes when active
TOGGLED = ("/obj/item/melee/transforming", "/obj/item/melee/classic_baton/telescopic", "/obj/item/lighter")


def alt_states(t, slot, st):
    """BM's second look of a piece of clothing: a jumpsuit rolled down (rolldown: "_d"), a mask pulled down
    (adjustmask: "_up"), a welding visor up ("up"), a hardhat's light on (hardhat0_ -> hardhat1_), a cap flipped
    ("_flipped"), a hood or a collar up ("_t" toggles)."""
    if slot == "uniform":
        return [st + "_d"]
    if slot in ("mask", "head", "eyes"):
        out = [st + "_up", st + "up", st + "_flipped", st + "_t", st + "_open"]
        if "0" in st:
            out.append(st.replace("0", "1", 1))
        return out
    if slot == "suit":
        return [st + "_t", st + "_open"]
    return []


def worn_rolled(t, slot):
    """The alternative worn strip (see alt_states), searched like the worn sprite."""
    st = S(db.var(t, "icon_state"))
    if not st or slot not in WORN_FILE:
        return ""
    alts = alt_states(t, slot, st)
    if not alts:
        return ""
    files = []
    mo = S(db.var(t, "mob_overlay_icon"))
    if mo and os.path.isfile(os.path.join(ROOT, mo)):
        files.append(mo)
    files.append(WORN_FILE[slot])
    files += [f for f in worn_candidates(slot, alts) if f not in files]
    for icon in files:
        for alt in alts:
            frames = [frame(icon, alt, d) for d in range(4)]
            if frames[0] is None or any(f is None or f.size != (32, 32) for f in frames):
                continue
            img = Image.new("RGBA", (128, 32))
            for d, f in enumerate(frames):
                img.paste(f.convert("RGBA"), (d * 32, 0))
            if img.getbbox() is None:
                continue
            name = "worn/rolled_%d" % len(worn_done)
            worn_done[(icon, alt)] = name
            img.save(os.path.join(RES, "Characters", name + ".png"))
            return name
    return ""


atlas = Atlas()
items = []
for t in types:
    name = S(db.var(t, "name"))
    if t.startswith("/obj/item/bodypart/") and t.count("/") == 4:
        name = {"l_arm": "left arm", "r_arm": "right arm", "l_leg": "left leg", "r_leg": "right leg", "head": "head", "chest": "chest"}.get(t.split("/")[-1], name)
    elif not name or not sfw(name, t, S(db.var(t, "desc"))):
        continue
    icon, state = S(db.var(t, "icon")), S(db.var(t, "icon_state")) or ""
    img = frame(icon, state) or frame(icon, "")
    if (img is None or img.getbbox() is None) and t.startswith("/obj/item/bodypart/") and t.count("/") == 4:
        # Severed human limbs: the greyscale body part (south view) in a plain skin tone.
        zone = t.split("/")[-1]
        g = frame("icons/mob/human_parts_greyscale.dmi", "human_" + zone + ("_m" if zone in ("head", "chest") else "")) or frame("icons/mob/human_parts_greyscale.dmi", "human_" + zone + "_front")
        if g is not None:
            g = g.convert("RGBA")
            px = g.load()
            for yy in range(g.size[1]):
                for xx in range(g.size[0]):
                    r_, g_, b_, a_ = px[xx, yy]
                    px[xx, yy] = (r_ * 232 // 255, g_ * 190 // 255, b_ * 160 // 255, a_)
            img = g
    if img is None or img.getbbox() is None:
        continue
    slot = ""
    sf = flags(db.var(t, "slot_flags"))
    for f, s in SLOTS:
        if f in sf:
            slot = s
            break
    tool = (db.var(t, "tool_behaviour") or "").replace("TOOL_", "").lower()
    if tool in ("null", "0"):
        tool = ""
    cf = flags(db.var(t, "clothing_flags"))
    kind = "item"
    if t.startswith("/obj/item/gun"):
        kind = "gun"
    elif t.startswith("/obj/item/restraints/handcuffs"):
        kind = "cuffs"
    elif t.startswith(("/obj/item/ammo_box", "/obj/item/ammo_casing")):
        kind = "ammo"
    elif t.startswith("/obj/item/stack/sheet") or t in SHEETS:
        kind = "sheet"
    elif t.startswith("/obj/item/stack/medical"):
        kind = "medical"
    elif t.startswith(("/obj/item/reagent_containers/food/drinks", "/obj/item/reagent_containers/food/condiment")):
        kind = "drink"
    elif t.startswith("/obj/item/reagent_containers/food") or t.startswith("/obj/item/food"):
        kind = "food"
    elif t.startswith(("/obj/item/reagent_containers/pill", "/obj/item/reagent_containers/medspray", "/obj/item/reagent_containers/hypospray",
                       "/obj/item/storage/firstaid", "/obj/item/storage/pill_bottle")):
        kind = "medical"
    elif t.startswith("/obj/item/card/id"):
        kind = "id"
    elif t.startswith("/obj/item/clothing"):
        kind = "clothing"
    elif t.startswith("/obj/item/stock_parts/cell"):
        kind = "cell"
    elif t.startswith("/obj/item/stock_parts"):
        kind = "part"
    elif t.startswith("/obj/item/organ/"):
        kind = "organ"
    elif t.startswith("/obj/item/bodypart/") and t.count("/") == 4:
        kind = "bodypart"
    elif t.startswith("/obj/item/melee/baton"):
        kind = "baton"
    elif t.startswith(("/obj/item/mmi", "/obj/item/robot_suit", "/obj/item/bodypart", "/obj/item/mecha_parts", "/obj/item/mod/")):
        kind = "robotics"
    material = next((m for p, m in SHEETS.items() if t == p or t.startswith(p + "/")), "")
    items.append({"type": t, "name": name, "desc": (S(db.var(t, "desc")) or "")[:240], "s": atlas.add(img), "kind": kind,
                  "tool": tool, "force": int(num(t, "force", 0) if t.startswith(TOGGLED) else max(num(t, "force", 0), num(t, "force_on", 0))), "wclass": int(num(t, "w_class", 3)), "slot": slot,
                  "pressureProof": "STOPSPRESSUREDAMAGE" in cf, "material": material,
                  "stack": int(num(t, "amount", 1)) if kind == "sheet" or t.startswith(("/obj/item/stack/rods", "/obj/item/stack/tile")) else 1,
                  "caliber": ammo_info(t)[0], "maxAmmo": ammo_info(t)[1], "magType": ammo_info(t)[2], "internalMag": ammo_info(t)[3],
                  "rating": int(num(t, "rating", 1)) if kind == "part" else 0,
                  "anchored": num(t, "anchored", 0) > 0 or t.startswith("/obj/item/hilbertshotel"),
                  "worn": worn_sprite(t, slot),
                  "throwforce": int(num(t, "throwforce", 0)),
                  "sharp": bool(re.search(r'SHARP_EDGED|SHARP_POINTY|IS_SHARP', db.var(t, "sharpness") or "")) and "NONE" not in (db.var(t, "sharpness") or ""),
                  "armor": armor_of(t) if kind == "clothing" else [0, 0, 0],
                  "slowdown": float(num(t, "slowdown", 0) or 0), "flashProtect": int(num(t, "flash_protect", 0) or 0),
                  "verb": verb_of(t),
                  "storage": storage_size(t)[0], "storageClass": storage_size(t)[1],
                  "contents": storage_contents(t) if t.startswith("/obj/item/storage") else [],
                  "wornAlt": worn_rolled(t, slot),
                  "volume": reagent_info(t)[0], "transfer": reagent_info(t)[1], "reagent": reagent_info(t)[2], "reagentAmount": reagent_info(t)[3],
                  "reagents": reagent_contents(t),
                  "grind": result_list(t, "grind_results"), "juice": result_list(t, "juice_results"),
                  "bite": float(num(t, "bitesize", 2) or 2) if kind == "food" else 0.0,
                  "trash": (db.var(t, "trash") or "").strip() if kind == "food" and (db.var(t, "trash") or "").strip().startswith("/obj/item") else "",
                  "text": import_paperwork.paper_text(db, t), "ink": import_paperwork.ink(db, t), "stampMark": import_paperwork.stamp_mark(db, t)})


def worn_explicit(icons, state):
    """A worn strip (4 directions) straight from given mob icons and state, for items BM only builds at runtime."""
    for icon in icons:
        key = (icon, state)
        if key in worn_done:
            return worn_done[key]
        frames = [frame(icon, state, d) for d in range(4)]
        if frames[0] is None or any(f is None or f.size != (32, 32) for f in frames):
            continue
        img = Image.new("RGBA", (128, 32))
        for d, f in enumerate(frames):
            img.paste(f.convert("RGBA"), (d * 32, 0))
        name = "worn/mod_%d" % len(worn_done)
        img.save(os.path.join(RES, "Characters", name + ".png"))
        worn_done[key] = name
        return name
    return ""


# MOD pieces BM creates at runtime (shell steps, control units and suit parts per theme, sealed or not)
have_types = {i["type"] for i in items}
for syn in import_mod.SYNTHETIC_ITEMS(db, ROOT) + import_robotics.SYNTHETIC_ITEMS(db, ROOT) + import_mail.SYNTHETIC_ITEMS(db, ROOT) + import_engine.SYNTHETIC_ITEMS(db, ROOT):
    if syn["type"] in have_types:
        continue
    img = None
    for icon in syn.get("icons", [syn.get("icon")]):
        img = frame(icon, syn["state"])
        if img is not None and img.getbbox() is not None:
            break
    if img is None or img.getbbox() is None:
        continue
    for ov in syn.get("overlays", []):   # update_overlays layers (cyborg endoskeleton limbs)
        layer = frame(syn["icon"], ov)
        if layer is not None:
            img = img.convert("RGBA")
            img.alpha_composite(layer.convert("RGBA").resize(img.size))
    items.append({"type": syn["type"], "name": syn["name"], "desc": syn["desc"][:240], "s": atlas.add(img), "kind": syn["kind"],
                  "tool": "", "force": 0, "wclass": syn.get("wclass", 4 if syn["slot"] == "back" else 3), "slot": syn["slot"],
                  "pressureProof": bool(syn.get("pressureProof")), "material": "", "stack": 1,
                  "caliber": "", "maxAmmo": 0, "magType": "", "internalMag": False, "rating": 0, "anchored": False,
                  "worn": worn_explicit(syn.get("wornIcons", []), syn["wornState"]) if syn.get("wornState") else "",
                  "throwforce": 0, "sharp": False, "armor": [0, 0, 0], "slowdown": 0.0, "verb": "", "storage": syn.get("storage", 0), "storageClass": syn.get("storageClass", 0),
                  "contents": [], "wornAlt": "", "volume": 0.0, "transfer": 0.0, "reagent": "", "reagentAmount": 0.0, "reagents": [], "grind": [], "juice": [],
                  "bite": 0.0, "trash": "", "text": "", "ink": "", "stampMark": ""})
import_mod.write(db, RES, sfw)
import_mail.write(ROOT, RES)

for n, sh in enumerate(atlas.sheets):
    sh.save(os.path.join(RES, "Items", "atlas_%d.png" % n))
item_types = {i["type"] for i in items}
for d in list(designs.values()):
    if d["path"] not in item_types:
        del designs[d["id"]]
for n in nodes:
    n["designs"] = [d for d in n["designs"] if d in designs]
print("worn sprites", len(worn_done))
print("items", len(items), "sheets", len(atlas.sheets), "designs with sprites", len(designs))

with open(os.path.join(RES, "Data", "items.json"), "w", encoding="utf-8") as f:
    json.dump({"items": items, "sprites": [{"sheet": s, "x": x, "y": y, "w": w, "h": h} for s, x, y, w, h in atlas.rects]},
              f, ensure_ascii=False, separators=(",", ":"))
with open(os.path.join(RES, "Data", "research.json"), "w", encoding="utf-8") as f:
    json.dump({"nodes": nodes, "designs": list(designs.values())}, f, ensure_ascii=False, separators=(",", ":"))

# ------------------------------------------------------------------ quirks
quirks = []
for t in sorted(db.types):
    if not t.startswith("/datum/quirk/") or t.count("/") != 3:
        continue
    name, desc = S(db.var(t, "name")), S(db.var(t, "desc"))
    if not name or not sfw(name, desc, t) or t.split("/")[-1] in EXCLUDED_IDS:
        continue
    quirks.append({"id": t.split("/")[-1], "name": name, "desc": re.sub(r'<[^>]+>', '', desc or ""), "value": int(num(t, "value", 0))})
with open(os.path.join(RES, "Data", "quirks.json"), "w", encoding="utf-8") as f:
    json.dump({"quirks": quirks}, f, ensure_ascii=False, indent=1)
print("quirks (SFW)", len(quirks))

# ------------------------------------------------------------------ accessories
ACC = [("ears", ["ears", "mam_ears"], "Уши"), ("tails", ["tail", "mam_tail", "tail_human", "tail_lizard"], "Хвост"),
       ("snouts", ["snout", "mam_snouts", "mam_snout"], "Морда"), ("horns", ["horns"], "Рога"), ("frills", ["frills"], "Гребень"),
       ("wings", ["wings", "deco_wings", "insect_wings"], "Крылья")]
LAYERS_BEHIND, LAYERS_FRONT = ("BEHIND",), ("ADJ", "FRONT", "HORNS")


def acc_strip(icon, keys, state, layers, dim=(32, 32)):
    """The four directions of an accessory layer as a 128 x 32 strip. Bigger icons (wings are 96 x 34) are placed the
    way BM center_image(dimension_x, dimension_y) offsets them, then cut to the body's 32 x 32 cell."""
    out = None
    ox = int(round(-((dim[0] / 32.0) - 1) * 16)) if dim[0] != 32 else 0
    oy = int(round(-((dim[1] / 32.0) - 1) * 16)) if dim[1] != 32 else 0
    for layer in layers:
        for key in keys:
            st = "m_%s_%s_%s" % (key, state, layer)
            d = _dmi.get(icon) or (frame(icon, "__probe__") or True) and _dmi.get(icon)
            if not d or st not in d[3]:
                continue
            strip = Image.new("RGBA", (128, 32))
            for k in range(4):
                f = frame(icon, st, k)
                if f is None:
                    continue
                if f.size == (32, 32):
                    strip.paste(f, (k * 32, 0))
                    continue
                cell = Image.new("RGBA", (32, 32))
                if dim == (32, 32):   # no dimension vars: centre the canvas on the body
                    px_, py_ = (32 - f.width) // 2, 32 - f.height
                else:                 # BYOND: pixel_x/pixel_y move the image's bottom-left corner
                    px_, py_ = ox, 32 - f.height - oy
                cell.paste(f, (px_, py_), f)
                strip.paste(cell, (k * 32, 0))
            out = strip if out is None else Image.alpha_composite(out, strip)
            break
    return out


accessories = []
for group, keys, ru in ACC:
    base = "/datum/sprite_accessory/" + group
    for t in sorted(db.types):
        extra = ("/datum/sprite_accessory/deco_wings/", "/datum/sprite_accessory/insect_wings/") if group == "wings" else ()
        if not t.startswith(base + "/") and not t.startswith("/datum/sprite_accessory/mam_" + group + "/") and not t.startswith(extra):
            continue
        name, state = S(db.var(t, "name")), S(db.var(t, "icon_state"))
        icon = S(db.var(t, "icon"))
        if not name or not state or state.lower() == "none" or not icon or not sfw(name, t):
            continue
        dim = (int(num(t, "dimension_x", 32)), int(num(t, "dimension_y", 32))) if num(t, "center", 0) else (32, 32)
        behind = acc_strip(icon, keys, state, LAYERS_BEHIND, dim)
        front = acc_strip(icon, keys, state, LAYERS_FRONT, dim)
        if behind is None and front is None:
            continue
        aid = group + "_" + re.sub(r'\W+', '_', t.split("/")[-1])
        if any(a["id"] == aid for a in accessories):
            continue
        entry = {"id": aid, "group": group, "groupName": ru, "name": name,
                 "matrixed": "MATRIXED" in (db.var(t, "color_src") or ""), "behind": "", "front": ""}
        if behind is not None:
            behind.save(os.path.join(RES, "Characters", "acc_" + aid + "_b.png"))
            entry["behind"] = "acc_" + aid + "_b"
        if front is not None:
            front.save(os.path.join(RES, "Characters", "acc_" + aid + "_f.png"))
            entry["front"] = "acc_" + aid + "_f"
        accessories.append(entry)
from collections import Counter
print("accessories", len(accessories), Counter(a["group"] for a in accessories))
with open(os.path.join(RES, "Data", "accessories.json"), "w", encoding="utf-8") as f:
    json.dump({"accessories": accessories}, f, ensure_ascii=False, indent=1)
