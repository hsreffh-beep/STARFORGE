"""BlueMoon access regions and names (code/modules/jobs/access.dm) for the ID console.

Usage: python -E Tools/import_access.py <BlueMoon root> <Unity Resources dir>
Writes Resources/Data/access.json:
  accesses: id (ACCESS_* number), define, desc (get_access_desc), ru (Russian name, STARFORGE)
  regions:  code 1..7 (get_region_accesses), name (get_region_accesses_name), ru, ids
Data come from the user's own BlueMoon checkout (AGPL v3).
"""
import json, os, re, sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from dm_types import DMTypes

ROOT, RES = sys.argv[1], sys.argv[2]
db = DMTypes.load(ROOT)
src = open(os.path.join(ROOT, "code/modules/jobs/access.dm"), encoding="utf-8", errors="ignore").read()

REGION_RU = {1: "Общие", 2: "Безопасность", 3: "Медицина", 4: "Наука", 5: "Инженерия", 6: "Снабжение", 7: "Командование"}
RU = {
    "ACCESS_KITCHEN": "Кухня", "ACCESS_BAR": "Бар", "ACCESS_HYDROPONICS": "Гидропоника", "ACCESS_JANITOR": "Уборщик",
    "ACCESS_CHAPEL_OFFICE": "Кабинет священника", "ACCESS_CREMATORIUM": "Крематорий", "ACCESS_LIBRARY": "Библиотека",
    "ACCESS_THEATRE": "Театр", "ACCESS_LAWYER": "Юрист", "ACCESS_PRODUCTION_SERVICE": "Производство сервиса",
    "ACCESS_SEC_DOORS": "Двери СБ", "ACCESS_WEAPONS": "Оружие", "ACCESS_SECURITY": "Снаряжение СБ", "ACCESS_BRIG": "Бриг и заключённые",
    "ACCESS_ARMORY": "Оружейная", "ACCESS_FORENSICS_LOCKERS": "Криминалистика", "ACCESS_COURT": "Зал суда", "ACCESS_HOS": "Глава СБ",
    "ACCESS_ENTER_GENPOP": "Вход в общую камеру", "ACCESS_LEAVE_GENPOP": "Выход из общей камеры", "ACCESS_BRIGDOC": "Врач брига",
    "ACCESS_PRODUCTION_SECURITY": "Производство СБ", "ACCESS_MEDICAL": "Медотсек", "ACCESS_GENETICS": "Генетика",
    "ACCESS_CLONING": "Клонирование", "ACCESS_MORGUE": "Морг", "ACCESS_CHEMISTRY": "Химлаборатория", "ACCESS_VIROLOGY": "Вирусология",
    "ACCESS_SURGERY": "Операционная", "ACCESS_CMO": "Главный врач", "ACCESS_PSYCH": "Психолог", "ACCESS_PRODUCTION_MEDICAL": "Производство медицины",
    "ACCESS_RESEARCH": "Исследования", "ACCESS_TOX": "Токсины", "ACCESS_TOX_STORAGE": "Склад токсинов", "ACCESS_ROBOTICS": "Робототехника",
    "ACCESS_XENOBIOLOGY": "Ксенобиология", "ACCESS_MINISAT": "Спутник ИИ", "ACCESS_RD": "Директор исследований", "ACCESS_NETWORK": "Сетевой узел",
    "ACCESS_PRODUCTION_SCIENCE": "Производство науки", "ACCESS_CONSTRUCTION": "Стройплощадка", "ACCESS_MAINT_TUNNELS": "Техтоннели",
    "ACCESS_ENGINE": "Инженерный отдел", "ACCESS_ENGINE_EQUIP": "Инженерное снаряжение", "ACCESS_EXTERNAL_AIRLOCKS": "Внешние шлюзы",
    "ACCESS_TECH_STORAGE": "Склад техники", "ACCESS_ATMOSPHERICS": "Атмосферный отдел", "ACCESS_TCOMSAT": "Телекоммуникации",
    "ACCESS_CE": "Старший инженер", "ACCESS_PRODUCTION_ENGINEERING": "Производство инженерии", "ACCESS_MAILSORTING": "Сортировка почты",
    "ACCESS_MINING": "Шахтёрский отдел", "ACCESS_MINING_STATION": "Шахтёрская станция", "ACCESS_MINERAL_STOREROOM": "Склад руды",
    "ACCESS_CARGO": "Карго", "ACCESS_QM": "Квартирмейстер", "ACCESS_VAULT": "Хранилище", "ACCESS_PRODUCTION_CARGO": "Производство карго",
    "ACCESS_HEADS": "Мостик", "ACCESS_RC_ANNOUNCE": "Объявления с консолей", "ACCESS_KEYCARD_AUTH": "Ключ-карты", "ACCESS_CHANGE_IDS": "Изменение ID",
    "ACCESS_AI_UPLOAD": "Загрузка законов ИИ", "ACCESS_TELEPORTER": "Телепорт", "ACCESS_EVA": "EVA", "ACCESS_GATEWAY": "Врата",
    "ACCESS_ALL_PERSONAL_LOCKERS": "Личные шкафчики", "ACCESS_HOP": "Глава персонала", "ACCESS_CAPTAIN": "Капитан",
}

# get_access_desc: "if(ACCESS_A[, ACCESS_B])\n\t\t\treturn \"text\""
body = src[src.index("/proc/get_access_desc(A)"):]
body = body[:body.index("\n/proc/", 10)]
desc = {}
for m in re.finditer(r"if\(([^)]*)\)\s*\n\s*return\s+\"([^\"]*)\"", body):
    for d in re.findall(r"ACCESS_\w+", m.group(1)):
        desc.setdefault(d, m.group(2))

body = src[src.index("/proc/get_region_accesses(code)"):]
body = body[:body.index("\n/proc/", 10)]
regions, seen = [], {}
for m in re.finditer(r"if\((\d)\)[^\n]*\n\s*return list\(([^)]*)\)", body):
    code = int(m.group(1))
    if code < 1 or code > 7:
        continue
    ids = []
    for d in re.findall(r"ACCESS_\w+", m.group(2)):
        n = db.number(d)
        if n is None:
            continue
        n = int(n)
        if n not in ids:
            ids.append(n)
        seen[n] = d
    regions.append({"code": code, "name": "", "ru": REGION_RU[code], "ids": ids})
names = {1: "General", 2: "Security", 3: "Medbay", 4: "Research", 5: "Engineering", 6: "Supply", 7: "Command"}
for r in regions:
    r["name"] = names[r["code"]]

accesses = [{"id": n, "define": d, "desc": desc.get(d, d), "ru": RU.get(d, desc.get(d, d))} for n, d in sorted(seen.items())]
out = os.path.join(RES, "Data", "access.json")
with open(out, "w", encoding="utf-8", newline="\n") as f:
    json.dump({"accesses": accesses, "regions": regions}, f, ensure_ascii=False, indent=1)
print("accesses", len(accesses), "regions", [(r["code"], len(r["ids"])) for r in regions])
missing = [a["define"] for a in accesses if a["define"] not in RU]
print("no Russian name:", missing)
