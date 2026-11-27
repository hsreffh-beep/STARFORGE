#!/usr/bin/env python3
"""WhiteMoon / S.P.L.U.R.T. lewd interaction .dm  ->  STARFORGE lewd_interactions.json

usage: wm_interactions.py <interactions/lewd dir> [<.../lewd/self dir>] <out.json>

Reads only var definitions of /datum/interaction/lewd/* types (procs are skipped),
resolves type inheritance, maps sounds to STARFORGE ids (lewd_<name>), groups by category.
"""
import json, os, re, sys

SKIP_FILES = set()  # harmful/, unholy/, portal_panties/ are not passed in at all

CATEGORY_RU = [
    ("Ласки",  ["kiss", "grope", "slap", "nipples", "titgrope", "cheek", "thigh"]),
]
# file -> category (Russian UI group)
FILE_CAT = {
    "kiss": "Ласки", "grope": "Ласки", "slap": "Ласки", "nipples": "Ласки",
    "finger": "Руками", "handjob": "Руками", "nuts": "Руками",
    "oral": "Ртом", "lick": "Ртом", "nipsuck": "Ртом",
    "fuck": "Секс", "mount": "Секс", "frotting": "Секс", "facefuck": "Секс",
    "thighs": "Секс", "breasts": "Грудь", "belly": "Живот", "armpit": "Подмышки",
    "feet": "Ступни",
}

PART = {
    "ORGAN_SLOT_PENIS": "penis", "ORGAN_SLOT_TESTICLES": "testicles",
    "ORGAN_SLOT_VAGINA": "vagina", "ORGAN_SLOT_BREASTS": "breasts",
    "ORGAN_SLOT_BELLY": "belly", "ORGAN_SLOT_BUTT": "butt", "ORGAN_SLOT_ANUS": "anus",
}
REQ = {
    "INTERACTION_REQUIRE_SELF_HAND": ("user", "hand"),
    "INTERACTION_REQUIRE_SELF_MOUTH": ("user", "mouth"),
    "INTERACTION_REQUIRE_SELF_FEET": ("user", "feet"),
    "INTERACTION_REQUIRE_SELF_TOPLESS": ("user", "topless"),
    "INTERACTION_REQUIRE_SELF_BOTTOMLESS": ("user", "bottomless"),
    "INTERACTION_REQUIRE_SELF_HUMAN": ("user", "human"),
    "INTERACTION_REQUIRE_TARGET_HAND": ("target", "hand"),
    "INTERACTION_REQUIRE_TARGET_MOUTH": ("target", "mouth"),
    "INTERACTION_REQUIRE_TARGET_FEET": ("target", "feet"),
    "INTERACTION_REQUIRE_TARGET_TOPLESS": ("target", "topless"),
    "INTERACTION_REQUIRE_TARGET_BOTTOMLESS": ("target", "bottomless"),
    "INTERACTION_REQUIRE_TARGET_HUMAN": ("target", "human"),
}


class P:
    def __init__(self, s):
        self.s, self.i = s, 0

    def ws(self):
        while self.i < len(self.s):
            c = self.s[self.i]
            if c in " \t\r\n":
                self.i += 1
            elif self.s.startswith("//", self.i):
                while self.i < len(self.s) and self.s[self.i] != "\n":
                    self.i += 1
            else:
                break

    def value(self):
        self.ws()
        s, i = self.s, self.i
        if s[i] == '"':
            j, out = i + 1, []
            while s[j] != '"':
                if s[j] == "\\":
                    out.append(s[j:j + 2]); j += 2
                else:
                    out.append(s[j]); j += 1
            self.i = j + 1
            txt = "".join(out).replace('\\"', '"').replace("\\the ", "the ").replace("\\The ", "The ")
            return ("str", txt)
        if s[i] == "'":
            j = s.index("'", i + 1)
            self.i = j + 1
            return ("path", s[i + 1:j])
        if s.startswith("list(", i):
            self.i += 5
            items = []
            while True:
                self.ws()
                if self.s[self.i] == ")":
                    self.i += 1
                    return ("list", items)
                k = self.value()
                self.ws()
                if self.s[self.i] == "=":
                    self.i += 1
                    v = self.value()
                    items.append((k, v))
                else:
                    items.append((None, k))
                self.ws()
                if self.s[self.i] == ",":
                    self.i += 1
        m = re.compile(r"[-\w.]+").match(s, i)
        self.i = m.end()
        w = m.group(0)
        if re.fullmatch(r"-?\d+(\.\d+)?", w):
            return ("num", float(w))
        return ("id", w)


def parse_file(path):
    text = open(path, encoding="utf-8", errors="replace").read()
    blocks = re.split(r"(?m)^(?=/datum/)", text)
    types = {}
    for b in blocks:
        if not b.startswith("/datum/interaction"):
            continue
        head = b.split("\n", 1)[0].strip()
        if "(" in head:  # proc definition
            continue
        body = b.split("\n", 1)[1] if "\n" in b else ""
        vars_ = {}
        # top-level assignments start with exactly one tab
        for m in re.finditer(r"(?m)^\t(\w+)\s*=\s*", body):
            p = P(body)
            p.i = m.end()
            try:
                vars_[m.group(1)] = p.value()
            except Exception as e:  # noqa
                print("parse fail", path, head, m.group(1), e, file=sys.stderr)
        types[head] = vars_
    return types


def strs(v):
    if not v or v[0] != "list":
        return []
    out = []
    for k, x in v[1]:
        if k is None and x[0] == "str" and "[" not in x[1]:
            out.append(x[1])
    return out


def sound_id(p):
    n = os.path.splitext(os.path.basename(p))[0]
    m = re.fullmatch(r"(.*?) \((\d+)\)", n)
    if m:
        n = m.group(1) + m.group(2)
    return "lewd_" + n


NAME_RU = {
    "grope_ass": "Облапать попу", "kiss": "Поцеловать", "nipplefuck": "Трахнуть сосок", "slap": "Шлёпнуть по попе",
    "fingerass": "Пальцы в анус", "finger": "Пальцы во влагалище", "handjob": "Подрочить", "nuts": "Яйца в рот (тибэг)",
    "nut_smack": "Шлёпнуть по яйцам", "lick_nuts": "Лизать яйца", "lickfeet": "Лизать ступни", "lick_sweat": "Слизать пот",
    "oral_vagina": "Куннилингус", "rimjob": "Римминг", "oral_penis": "Минет", "nipsuck": "Сосать соски",
    "breastsmother": "Прижать лицом к груди", "breastfeed": "Покормить грудью", "do_boobjob": "Пайзури (грудью)",
    "titgrope": "Мять грудь", "fuck_anal": "Трахнуть в попу", "breastfuck": "Трахнуть между грудей",
    "cockfuck": "Член в член", "footfuck_double": "Член между ступнями", "facefuck_penis": "Трахнуть в рот",
    "facefuck_vagina": "Сесть вагиной на лицо", "footfuck": "Тереться членом о ступню", "frotting": "Фроттаж (членом о член)",
    "fuck": "Трахнуть членом", "thighjob": "Бёдрами по члену", "mount_anus": "Оседлать попой", "mount_vagina": "Оседлать вагиной",
    "mount_face": "Сесть попой на лицо", "thighs_penis": "Зажать бёдрами (член к лицу)", "thighs_vagina": "Зажать бёдрами (вагина к лицу)",
    "thighfuck": "Трахнуть между бёдер", "throatfuck": "Трахнуть в горло", "tribadism": "Трибадизм (ножницы)",
    "footfuck_vag": "Тереться вагиной о ступню", "bellyfuck": "Тереться членом о живот", "nuzzle_belly": "Уткнуться в живот",
    "armpit_fuck": "Трахнуть подмышку", "armpit_smother": "Прижать к подмышке", "armpit_pitjob": "Подмышкой по члену",
    "armpit_lick": "Лизать подмышку", "footjob_double": "Дрочить двумя ступнями", "footjob": "Дрочить ступнёй",
    "titgrope_self": "Мять свою грудь", "self_nipsuck": "Сосать свои соски", "breastfuck_self": "Член между своих грудей",
    "finger_self_vagina": "Пальцы во влагалище (себе)", "finger_self_anus": "Пальцы в анус (себе)", "jack_self": "Дрочить себе",
    "oral_vagina_self": "Вылизать себя", "oral_self": "Отсосать себе",
    "grindface": "Ступнёй по лицу", "grindmouth": "Ступню в рот", "footjob_vagina": "Ступнёй по вагине",
}
CAT_OVERRIDE = {"nipplefuck": "Грудь", "nuts": "Секс", "breastfuck": "Грудь", "titgrope": "Ласки",
                "nipsuck": "Грудь", "slap": "Ласки", "nut_smack": "Руками"}
SKIP_IDS = {"inflate_belly", "deflate_belly", "clothesplosion"}   # driven by procs (belly size changes), not by texts


def main(srcs, out):
    all_types, origin = {}, {}
    for src in srcs:
        for fn in sorted(os.listdir(src)):
            if not fn.endswith(".dm"):
                continue
            t = parse_file(os.path.join(src, fn))
            for k, v in t.items():
                all_types[k] = v
                origin[k] = fn[:-3]

    def resolved(path):
        chain = []
        p = path
        while p.startswith("/datum/interaction"):
            if p in all_types:
                chain.append(all_types[p])
            p = p.rsplit("/", 1)[0]
        merged = {}
        for d in reversed(chain):
            merged.update(d)
        return merged

    res = []
    for path in all_types:
        if path == "/datum/interaction/lewd":
            continue
        v = resolved(path)
        if "name" not in v:
            continue
        msgs = [m if m[-1:] in ".!?" else m + "." for m in strs(v.get("message"))]
        if not msgs:
            continue
        iid = path[len("/datum/interaction/lewd/"):].replace("/", "_")
        if iid in SKIP_IDS:
            continue
        upart, tpart, req = {}, {}, []
        for key, dst in (("user_required_parts", upart), ("target_required_parts", tpart)):
            lv = v.get(key)
            if lv and lv[0] == "list":
                for k, x in lv[1]:
                    if k and k[1] in PART:
                        dst[PART[k[1]]] = "any" if x[1] == "REQUIRE_GENITAL_ANY" else "exposed"
        lv = v.get("interaction_requires")
        if lv and lv[0] == "list":
            for _, x in lv[1]:
                if x[1] in REQ:
                    who, what = REQ[x[1]]
                    req.append(who + ":" + what)
        sounds = []
        sv = v.get("sound_possible")
        if sv and sv[0] == "list" and v.get("sound_use", ("id", "FALSE"))[1] != "FALSE":
            sounds = [sound_id(x[1]) for _, x in sv[1] if x[0] == "path"]
        usage = v.get("usage", ("id", "INTERACTION_OTHER"))[1]
        num = lambda k: int(v[k][1]) if k in v and v[k][0] == "num" else 0
        res.append({
            "id": iid,
            "name": v["name"][1],
            "name_ru": NAME_RU.get(iid, ""),
            "description": v.get("description", ("str", ""))[1],
            "category": "На себе" if usage == "INTERACTION_SELF" else CAT_OVERRIDE.get(iid, FILE_CAT.get(origin[path], "Разное")),
            "usage": {"INTERACTION_SELF": "self", "INTERACTION_BOTH": "both"}.get(usage, "other"),
            "userParts": [k + ("?" if v == "any" else "") for k, v in upart.items()],
            "targetParts": [k + ("?" if v == "any" else "") for k, v in tpart.items()],
            "requires": req,
            "messages": msgs,
            "userMessages": strs(v.get("user_messages")),
            "targetMessages": strs(v.get("target_messages")),
            "sounds": sounds,
            "userPleasure": num("user_pleasure"), "targetPleasure": num("target_pleasure"),
            "userArousal": num("user_arousal"), "targetArousal": num("target_arousal"),
            "userPain": num("user_pain"), "targetPain": num("target_pain"),
            "source": "WhiteMoon/S.P.L.U.R.T. modular_zzplurt/.../lewd/" + origin[path] + ".dm",
        })
    order = ["На себе", "Ласки", "Руками", "Ртом", "Грудь", "Секс", "Живот", "Подмышки", "Ступни", "Разное"]
    res.sort(key=lambda r: (order.index(r["category"]), r["name"]))
    json.dump({"interactions": res}, open(out, "w", encoding="utf-8"), ensure_ascii=False, indent=1)
    print(len(res), "interactions")
    snd = sorted({s for r in res for s in r["sounds"]})
    print("sounds:", snd)


if __name__ == "__main__":
    main(sys.argv[1:-1], sys.argv[-1])
