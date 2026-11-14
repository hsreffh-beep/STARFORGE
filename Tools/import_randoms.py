"""Random map objects of BlueMoon resolved the way their Initialize() does at round start (used by import_station.py).

In BM a "random" type is a placeholder with a question-mark icon that becomes a real thing when the round starts:
  /obj/effect/spawner/lootdrop/*      spawn_loot(): pickweight(loot) lootcount times (lootdoubles), "" spawns nothing;
                                      the maintenance ones use GLOB.maintenance_loot (_globalvars/lists/maintenance_loot.dm)
  /obj/machinery/vending/*/random     pick(subtypesof(base) - random) and qdel itself
  /obj/structure/sign/poster/*/random random_basetype: a random subtype that is not never_random
  /obj/item/kirbyplants/random        icon_state = pick(plant-01 ... plant-34, applebush): one of the potted plant types here
  /obj/item/stack/cable_coil/random   a random cable colour
  /obj/item/reagent_containers/blood/random   a random blood type
  /obj/item/reagent_containers/rag/towel/random, /obj/structure/bookcase/random/*: their plain type
The roll is seeded by the tile, so a reimport gives the same station. Adult content (18+) never comes out of a roll.
"""
import os, random, re

NSFW = re.compile(r'(genital|horny|arous|lewd|\bvore|breast|penis|vagina|testic|womb|\bcum\b|semen|fetish|pregnan|nympho|bondage|condom|dildo|buttplug|bdsm|'
                  r'vibrator|chastity|fleshlight|aphro|crotch|\bnude|nsfw|erp\b|kink|leash|collar/shock|ballgag|ball_gag|strapon|'
                  r'busty|lusty|pinup|babes|naked|topless|stripper|playboy|seductive|'
                  r'секс|эрот|возбужд|фетиш|интим)', re.I)

ENTRY = re.compile(r'(/[\w/]+|"")\s*(?:=\s*(\d+(?:\.\d+)?))?')


def parse_weighted(body):
    """list(/a = 5, /b, "" = 3) → [(type or None, weight)]."""
    out = []
    for path, w in ENTRY.findall(body or ""):
        out.append((None if path == '""' else path, float(w) if w else 1.0))
    return out


def global_list(root, name):
    """GLOBAL_LIST_INIT(name, list(...)) from the BM code."""
    for dirpath, _, files in os.walk(os.path.join(root, "code", "_globalvars")):
        for fn in files:
            if not fn.endswith(".dm"):
                continue
            text = open(os.path.join(dirpath, fn), encoding="utf-8", errors="ignore").read()
            m = re.search(r'GLOBAL_LIST_INIT\(\s*%s\s*,\s*list\((.*?)\)\s*\)\s*$' % re.escape(name), text, re.S | re.M)
            if m:
                return m.group(1)
    return ""


class Randoms:
    def __init__(self, db, root):
        self.db, self.root = db, root
        self.maint = parse_weighted(global_list(root, "maintenance_loot"))
        self.rolled, self.dropped = 0, 0

    def subtypes(self, base):
        return sorted(t for t in self.db.types if t.startswith(base + "/"))

    def clean(self, t):
        if t is None or t not in self.db.types:
            return False
        name = (self.db.var(t, "name") or "") + " " + (self.db.var(t, "desc") or "")
        return not NSFW.search(t) and not NSFW.search(name)

    def pick(self, rng, weighted):
        pool = [(t, w) for t, w in weighted if t is None or self.clean(t)]
        total = sum(w for _, w in pool)
        if total <= 0:
            return None
        r = rng.uniform(0, total)
        for t, w in pool:
            r -= w
            if r <= 0:
                return t
        return pool[-1][0]

    def loot(self, p, rng):
        """spawn_loot() of a lootdrop spawner: what lands on the tile."""
        body = self.db.var(p, "loot") or ""
        weighted = self.maint if p.startswith("/obj/effect/spawner/lootdrop/maintenance") else parse_weighted(body)
        count = self.db.number(self.db.var(p, "lootcount"), 1) or 1
        doubles = (self.db.var(p, "lootdoubles") or "TRUE").strip() != "FALSE"
        out = []
        pool = list(weighted)
        for _ in range(int(count)):
            if not pool:
                break
            t = self.pick(rng, pool)
            if not doubles:
                pool = [e for e in pool if e[0] != t]
            if t:
                out.append(t)
        self.rolled += len(out)
        return out

    def resolve(self, p, rng):
        """A random type → the real type it becomes (None: keep as it is)."""
        if p.startswith("/obj/machinery/vending/") and p.endswith("/random"):
            base = p[:-len("/random")]
            pool = [t for t in self.subtypes(base) if "/random" not in t and self.clean(t)]
            return rng.choice(pool) if pool else base
        if p.startswith("/obj/structure/sign/poster/") and "/random" in p:
            base = (self.db.var(p, "random_basetype") or "").strip() or p.split("/random")[0]
            pool = [t for t in self.subtypes(base) if "/random" not in t and (self.db.var(t, "never_random") or "").strip() not in ("TRUE", "1") and self.clean(t)]
            return rng.choice(pool) if pool else None
        if p == "/obj/item/kirbyplants/random":
            pool = [t for t in self.subtypes("/obj/item/kirbyplants") if "/random" not in t and "/dead" not in t and self.clean(t)] + ["/obj/item/kirbyplants"]
            return rng.choice(pool)
        if p.startswith("/obj/item/stack/cable_coil/random"):
            pool = [t for t in self.subtypes("/obj/item/stack/cable_coil") if t.count("/") == 5 and t.split("/")[-1] in
                    ("red", "yellow", "blue", "green", "pink", "orange", "cyan", "white")]
            return rng.choice(pool) if pool else "/obj/item/stack/cable_coil"
        if p == "/obj/item/reagent_containers/blood/random":
            pool = [t for t in self.subtypes("/obj/item/reagent_containers/blood") if t.split("/")[-1] in ("APlus", "AMinus", "BPlus", "BMinus", "OPlus", "OMinus", "lizard")]
            return rng.choice(pool) if pool else "/obj/item/reagent_containers/blood"
        if p == "/obj/item/reagent_containers/rag/towel/random":
            return "/obj/item/reagent_containers/rag/towel"
        # /obj/structure/bookcase/random/*: kept — StationSim.Library loads its books when first touched
        return None

    def expand(self, objs, x, y):
        """One tile's contents with every random thing resolved."""
        out = []
        for p, ov in objs:
            rng = random.Random("%d,%d,%s" % (x, y, p))
            if p.startswith(("/obj/item", "/obj/structure/sign")) and not self.clean(p):
                self.dropped += 1   # adult content stays out of the game (18+)
                continue
            if p.startswith("/obj/effect/spawner/lootdrop"):
                for t in self.loot(p, rng):
                    t = self.resolve(t, rng) or t   # loot can be random itself (a random-colour cable coil)
                    o = dict(ov)
                    for k in ("name", "desc", "icon", "icon_state", "loot", "lootcount"):
                        o.pop(k, None)
                    out.append((t, o))
                continue
            r = self.resolve(p, rng)
            if r:
                o = dict(ov)
                o.pop("icon_state", None)
                o.pop("name", None)
                out.append((r, o))
                continue
            out.append((p, ov))
        return out
