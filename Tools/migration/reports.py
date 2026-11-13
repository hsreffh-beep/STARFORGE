"""The eight reports of the migration, written to STARFORGE/docs/migration/ from what the stages left in the work
folder (nothing is estimated: a stage that did not run is reported as not run)."""
import json, os, time
from collections import Counter, defaultdict
import re
from common import REPORTS, RESOURCES, FORMATS, ported_types

# the union of the STARFORGE importers' 18+ filters (import_anchored, _antag, _containers, _reagents, _surgery, _mail...)
ADULT = re.compile(r"(lewd|arous|aphro|crocin|camphor|genital|breast|penis|vagina|testic|womb|nipple|semen|\bcum|femcum|lactat|"
                   r"dildo|buttplug|vibrator|fleshlight|chastity|condom|kink|bdsm|fetish|bondage|nympho|succubus|incubus|horny|sexual|\bsex|"
                   r"_lust|lust_|interaction|modular_splurt|(?<![a-z])erp(?![a-z])|pregnan|секс|эрот|интим|возбужд)", re.I)

# where each DM system lands in STARFORGE (its existing systems; no parallel architecture)
INTEGRATION = [
    ("items", "Data/items.json (Tools/import_content.py), Simulation/Items.cs", "предметы, их иконки, слоты, вес"),
    ("weapons", "Data/items.json + Simulation/Body.cs (снаряды, урон)", "оружие, боеприпасы, гранаты"),
    ("clothing", "Data/items.json + Resources/Characters (спрайты на теле), Data/inhands.json", "одежда, слои на персонаже"),
    ("mobs", "Data/fauna.json (Tools/import_fauna.py), Simulation/StationSim.Fauna.cs, Data/characters.json", "мобы, фауна, экипаж"),
    ("species", "Data/appearance.json, accessories.json, quirks.json, languages.json", "виды, внешность, причуды, языки"),
    ("medical", "Data/surgery.json, Simulation/Body.cs", "хирургия, органы, болезни"),
    ("chemistry", "Data/reagents.json (Tools/import_reagents.py), Simulation/Chemistry", "реагенты, реакции, взрывы"),
    ("atmos", "Simulation/Atmos.cs, трубы (Tools/import_pipes.py)", "газы, трубы, вентиляция, баллоны"),
    ("power", "Data/power_art.json, Tools/check_power.py, Simulation (APC, кабели, СМЕС)", "энергосеть"),
    ("machinery", "Stations/*/station.json machines, Simulation/Machines", "машины станции"),
    ("production", "Data/research.json (designs), stack_recipes.json, crafting.json", "протолаты, автолат, крафт"),
    ("research", "Data/research.json (techweb), РнД-консоль", "исследования, технологии"),
    ("robotics", "Data/research.json (экзофабрикатор), Tools/import_robotics.py", "киборги, модули"),
    ("mechs", "Data/vehicles.json", "мехи, транспорт"),
    ("circuits", "Data/items.json (платы машин и компьютеров, электроника)", "платы; интегральные схемы игрока — нет"),
    ("consoles", "UI/StationUI.* (консоли)", "компьютеры"),
    ("shuttles", "Simulation/StationSim.Shuttles.cs", "шаттлы, доки"),
    ("jobs", "Data/jobs.json", "профессии, снаряжение"),
    ("departments", "Stations/*/station.json areas", "зоны, отделы"),
    ("structures", "station.json objects, construction.json, deconstruct.json, anchored.json, airlocks.json", "конструкции, сборка, разборка"),
    ("turfs", "station.json turfs (слои пола)", "полы, стены"),
    ("effects", "Resources/FX (Tools/import_fx.py)", "эффекты"),
    ("datums", "—", "служебные типы DM"),
    ("other", "—", "прочее"),
]
HANDLERS = {
    "BYOND Sprite": ("DMI Parser", "каждое состояние → PNG-полоса (кадры по X, направления по Y) + SFSprite JSON"),
    "BYOND Map": ("DMM Parser", "карта → JSON: ключи, переменные, сетка каждой клетки, счётчик типов"),
    "BYOND Source": ("DM Analyzer", "база типов: родитель, переменные, процедуры, система, ссылки"),
    "BYOND Project": ("DM Analyzer", "порядок #include (tgstation.dme)"),
    "Audio": ("Audio Processor", "формат, частота, каналы, длительность"),
    "Image": ("Resource Converter", "декодирование PIL: размер, режим"),
    "Font": ("Resource Converter", "формат по сигнатуре"),
    "JSON Data": ("Resource Converter", "разбор JSON"),
    "XML Data": ("Resource Converter", "разбор XML"),
    "Archive": ("Resource Converter", "только оглавление ZIP и проверка путей — без распаковки"),
}


def load(p, default=None):
    return json.load(open(p, encoding="utf-8")) if os.path.exists(p) else default


def table(rows, head):
    out = ["| " + " | ".join(head) + " |", "|" + "---|" * len(head)]
    for r in rows:
        out.append("| " + " | ".join(str(c).replace("|", "\\|") for c in r) + " |")
    return "\n".join(out)


def write(work, bm):
    os.makedirs(REPORTS, exist_ok=True)
    root = work.root
    man = load(os.path.join(root, "manifest.json"))
    st = work.state["stages"]
    val = load(os.path.join(root, "validation.json"))
    dm = load(os.path.join(root, "dm", "summary.json"))
    deps = load(os.path.join(root, "deps", "dependencies.json"))
    types = load(os.path.join(root, "dm", "types.json"), {})
    prod = load(os.path.join(root, "dm", "production.json"))
    in_game = ported_types(root)      # recomputed now: STARFORGE may have gained types since EXTRACT
    for t_, v_ in types.items():
        v_["ported"] = t_ in in_game
    now = time.strftime("%Y-%m-%d %H:%M")
    head = "_Создано Tools/migration/migrate.py REPORT, %s. Источник: %s. Рабочая папка: %s._\n\n" % (now, bm, root)
    files = {}

    def stage_line(name):
        s = st.get(name)
        if not s:
            return [name, "не запускался", 0, 0]
        return [name, "выполнен" if not s["failed"] else "с ошибками", len(s["done"]), len(s["failed"])]

    cats = Counter(f["category"] for f in man["files"]) if man else Counter()
    sizes = Counter()
    if man:
        for f in man["files"]:
            sizes[f["category"]] += f["size"]

    # ---------- SUPPORTED_FORMATS ----------
    rows = []
    for c, n in cats.most_common():
        h = HANDLERS.get(c)
        if h is None:
            if c in ("JavaScript", "TypeScript", "CSS", "HTML", "Text", "Documentation", "YAML", "Python Source", "C# Source", "Script", "TOML", "CSV", "SQL"):
                h = ("Resource Converter", "текст: проверка чтения, число строк (код/конфиги BM-сервера, в игру не идут)")
            else:
                h = ("—", "не поддерживается (см. UNSUPPORTED_RESOURCES.md)")
        exts = sorted({e for e, k in FORMATS.items() if k == c}) or ["(прочие расширения)"]
        rows.append([c, ", ".join(exts), n, "%.1f МБ" % (sizes[c] / 1e6), h[0], h[1]])
    files["SUPPORTED_FORMATS.md"] = "# Поддерживаемые форматы\n\n" + head + table(rows, ["Категория", "Расширения", "Файлов", "Объём", "Обработчик", "Что делается"]) + \
        "\n\nКатегории совпадают с предварительным манифестом (bluemoon_manifest.json); «Unknown» — расширения, которых нет в таблице.\n"

    # ---------- DMI_ANALYSIS ----------
    d = st.get("dmi", {"done": {}, "failed": {}})
    by_cat, states, anim, sz, probs = Counter(), 0, 0, Counter(), []
    for r, rec in d["done"].items():
        by_cat[rec["category"]] += 1
        states += rec["states"]
        anim += rec["animated"]
        sz["%dx%d" % tuple(rec["size"])] += 1
        for p in rec["problems"]:
            probs.append([r, p])
    txt = "# Анализ DMI\n\n" + head
    txt += "Файлов .dmi: **%d**, обработано **%d**, ошибок **%d**. Состояний: **%d** (анимированных %d).\n\n" % (cats["BYOND Sprite"], len(d["done"]), len(d["failed"]), states, anim)
    txt += "Каждое состояние сохранено отдельным PNG (кадры слева направо, направления сверху вниз: S N E W, затем SE SW NE NW) в `extract/Sprites/<Категория>/<путь dmi>/<состояние>.png`; " \
           "метаданные (размер, направления, кадры, задержки, loop, rewind, movement, hotspot) — в `dmi/<путь>.json` (SFSprite v1). Одноимённые состояния не сливаются (`имя__2`).\n\n"
    txt += "## По категориям\n\n" + table(by_cat.most_common(), ["Категория", "Файлов"]) + "\n\n## Размер кадра\n\n" + table(sz.most_common(20), ["Кадр", "Файлов"]) + "\n\n"
    txt += "## Проблемы в файлах (%d)\n\n" % len(probs) + (table(probs[:300], ["Файл", "Проблема"]) if probs else "Нет.") + "\n\n"
    txt += "## Не прочитаны (%d)\n\n" % len(d["failed"]) + (table(sorted(d["failed"].items())[:300], ["Файл", "Ошибка"]) if d["failed"] else "Нет.") + "\n"
    files["DMI_ANALYSIS.md"] = txt

    # ---------- DMM_ANALYSIS ----------
    m = st.get("dmm", {"done": {}, "failed": {}})
    main = ("BoxStation", "CogStation", "DeltaStation", "MetaStation", "Lavaland", "IceMoon", "KiloStation", "PubbyStation", "Snaxi")
    rows = []
    for r, rec in sorted(m["done"].items(), key=lambda kv: ("/map_files/" not in kv[0], kv[0])):
        mt = load(os.path.join(root, "dmm", r + ".json"), {"types": {}})["types"]
        unsup = sum(1 for t_ in mt if t_ not in in_game and not t_.startswith(("/area", "/turf")))
        rows.append([r, "%dx%dx%d" % tuple(rec["size"]), rec["keys"], rec["types"], rec["objects"], rec["unknown_count"], unsup, len(rec["missing_keys"])])
    txt = "# Анализ DMM\n\n" + head
    txt += "Карт: **%d**, обработано **%d**, ошибок **%d**.\n\n" % (cats["BYOND Map"], len(m["done"]), len(m["failed"]))
    txt += "Для каждой карты в `dmm/<путь>.json` сохранены все ключи с переопределёнными переменными и вся сетка (каждая клетка, каждый z, нижняя строка первой). " \
           "Объекты не подменяются: тип без аналога в STARFORGE остаётся под своим идентификатором и попадает в столбец «нет в STARFORGE» и в UNSUPPORTED_RESOURCES.md.\n\n"
    txt += "Столбцы: типов — разных типов на карте; объектов — размещений (кроме /turf и /area); нет в DM — типы, которых нет в коде BM; нет в STARFORGE — типы без аналога в игре; пропущенных ключей — клетки с ключом без описания.\n\n"
    txt += table(rows, ["Карта", "Размер", "Ключей", "Типов", "Объектов", "Нет в DM", "Нет в STARFORGE", "Пропущенных ключей"]) + "\n\n"
    txt += "## Не прочитаны (%d)\n\n" % len(m["failed"]) + (table(sorted(m["failed"].items()), ["Карта", "Ошибка"]) if m["failed"] else "Нет.") + "\n"
    files["DMM_ANALYSIS.md"] = txt

    # ---------- DM_ANALYSIS ----------
    txt = "# Анализ DM\n\n" + head
    if dm:
        procs = sum(len(t["procs"]) for t in types.values())
        txt += "Файлов .dm: **%d**, типов: **%d**, процедур, определённых в типах: **%d**. Уже в STARFORGE: **%d** типов.\n\n" % (dm["dm_files"], dm["type_count"], procs, sum(1 for t in types.values() if t["ported"]))
        txt += "База — `dm/types.json`: для каждого пути типа родитель, собственные переменные (как в DM), процедуры, система, перенесён ли. " \
               "Это не построчный перевод: поведение (процедуры) STARFORGE реализует в своих системах на C#, данные берутся из переменных.\n\n"
        by = defaultdict(lambda: [0, 0, 0])
        for t, v in types.items():
            b = by[v["system"]]
            b[0] += 1
            b[1] += v["ported"]
            b[2] += len(v["procs"])
        rows = [[s, n, p, "%.0f%%" % (100.0 * p / n if n else 0), pr] for s, (n, p, pr) in sorted(by.items(), key=lambda kv: -kv[1][0])]
        txt += "## Системы\n\n" + table(rows, ["Система", "Типов", "В STARFORGE", "Доля", "Процедур"]) + "\n\n"
        if prod:
            bt = Counter(x["build_type"] or "—" for x in prod["designs"])
            txt += "## Производство\n\nЧертежей /datum/design: **%d**, узлов техдерева: **%d**, рецептов крафта: **%d**.\n\n" % (len(prod["designs"]), len(prod["techweb"]), len(prod["crafting"]))
            txt += table(bt.most_common(15), ["build_type (станки)", "Чертежей"]) + "\n\n"
        txt += "## Логика, требующая ручного переноса\n\nТипы с наибольшим числом собственных процедур в каждой системе — их поведение задаётся кодом, не данными:\n\n"
        rows = []
        for s in [x[0] for x in INTEGRATION]:
            top = sorted(((len(v["procs"]), t) for t, v in types.items() if v["system"] == s and not v["ported"]), reverse=True)[:5]
            if top:
                rows.append([s, ", ".join("`%s` (%d)" % (t, n) for n, t in top)])
        txt += table(rows, ["Система", "Неперенесённые типы с процедурами"]) + "\n"
    else:
        txt += "Этап dm не запускался.\n"
    files["DM_ANALYSIS.md"] = txt

    # ---------- DEPENDENCIES ----------
    txt = "# Зависимости\n\n" + head
    if deps:
        txt += table([
            ["Типов с иконкой (/obj /mob /turf /area)", deps["types_with_icon"]],
            ["Иконка указывает на несуществующий .dmi", "%d файлов" % len(deps["missing_icon_files"])],
            ["icon_state, которого нет в своём .dmi", deps["missing_icon_state_count"]],
            [".dmi, на которые не ссылается ни один тип и ни один .dm", "%d из %d" % (len(deps["unused_dmi"]), deps["dmi_count"])],
            ["Разных типов на картах / размещений", "%d / %d" % (deps["map_type_count"], deps["map_placements"])],
            ["Типы на картах, которых нет в коде", len(deps["unknown_map_types"])],
            ["Звуки, названные в .dm, но отсутствующие", len(deps["sounds_missing"])],
            ["Иконки, названные в .dm, но отсутствующие", len(deps["icons_missing"])],
            ["Чертежи с несуществующим build_path", len(deps["designs_bad_path"])],
            ["Узлы техдерева ссылаются на несуществующий чертёж", len(deps["techweb_missing_designs"])],
            ["Рецепты крафта с несуществующим результатом", len(deps["crafting_bad_result"])],
        ], ["Связь", "Итог"]) + "\n\n"
        for title, key in (("Отсутствующие .dmi (тип → icon)", "missing_icon_files"), ("Отсутствующие звуки", "sounds_missing"), ("Отсутствующие иконки (.dm)", "icons_missing"),
                           ("Типы на картах без определения в коде", "unknown_map_types"), ("Чертежи: build_path не найден", "designs_bad_path"),
                           ("Техдерево: чертёж не найден", "techweb_missing_designs"), ("Крафт: результат не найден", "crafting_bad_result")):
            v = deps[key]
            items = list(v.items()) if isinstance(v, dict) else v
            txt += "## %s (%d)\n\n" % (title, len(items))
            txt += ("\n".join(("- `%s` — %d типов" % x) if isinstance(x, tuple) else ("- `%s`" % x) for x in items[:200]) if items else "Нет.") + "\n\n"
        txt += "## Отсутствующие состояния по файлам\n\n" + "\n".join("- `%s`: %s" % (k, ", ".join("`%s`" % s for s in v[:15]) + (" …" if len(v) > 15 else "")) for k, v in list(deps["missing_icon_states"].items())[:200]) + "\n"
        txt += "\nПолный список — `deps/dependencies.json`; тип → (icon, icon_state) — `deps/icon_of.json`.\n"
    else:
        txt += "Анализ зависимостей не запускался.\n"
    files["DEPENDENCIES.md"] = txt

    # ---------- UNSUPPORTED_RESOURCES ----------
    txt = "# Неподдерживаемые ресурсы\n\n" + head
    o = st.get("other", {"done": {}, "failed": {}})
    if man:
        for c, why in (("Archive", "архивы не распаковываются: снято только оглавление ZIP и проверены пути (`..`, абсолютные)"),
                       ("Executable", "исполняемые файлы не запускаются и не переносятся"), ("Library", "библиотеки не загружаются"),
                       ("Debug Symbols", "отладочные символы не нужны игре"), ("Photoshop", "PSD не разбирается (исходники художников)"),
                       ("Vector Image", "SVG не конвертируется (интерфейс веб-панелей BM)"), ("Unknown", "расширение не распознано"),
                       ("BYOND Interface", ".dmf — интерфейс клиента BYOND, у STARFORGE свой UI"), ("BYOND Resource", ".rsc — собранные ресурсы BYOND")):
            fs = [f for f in man["files"] if f["category"] == c]
            if not fs:
                continue
            txt += "## %s — %d файлов\n\n%s.\n\n" % (c, len(fs), why)
            if c == "Archive":
                unsafe = [(r, x.get("unsafe_paths")) for r, x in o["done"].items() if x.get("unsafe_paths")]
                notzip = sum(1 for r, x in o["done"].items() if x.get("archive", "").startswith("not a zip"))
                txt += "Из них не ZIP: %d; с небезопасными путями: %d.\n\n" % (notzip, len(unsafe))
                dirs = Counter(os.path.dirname(f["path"]) for f in fs)
                txt += table(dirs.most_common(10), ["Папка", "Архивов"]) + "\n\n"
            else:
                txt += "\n".join("- `%s` (%d Б)" % (f["path"], f["size"]) for f in fs[:120]) + ("\n- …" if len(fs) > 120 else "") + "\n\n"
    fails = [(s, r, e) for s in ("dmi", "dmm", "audio", "other") for r, e in st.get(s, {}).get("failed", {}).items()]
    txt += "## Файлы, которые не удалось обработать (%d)\n\n" % len(fails) + (table(fails[:400], ["Этап", "Файл", "Ошибка"]) if fails else "Нет.") + "\n\n"
    # map objects without a STARFORGE counterpart, by identifier
    ported = set(t for t, v in types.items() if v.get("ported"))
    miss = Counter()
    for r in m["done"]:
        jp = os.path.join(root, "dmm", r + ".json")
        if os.path.exists(jp):
            for t, n in load(jp)["types"].items():
                if t not in ported and not t.startswith(("/area", "/turf")):
                    miss[t] += n
    txt += "## Объекты карт без аналога в STARFORGE (%d типов)\n\nОни сохранены в JSON карт под своими идентификаторами (не заменены). Первые 400 по числу размещений на всех картах:\n\n" % len(miss)
    txt += table(miss.most_common(400), ["Тип", "Размещений"]) + "\n"
    work.write_json("reports/unsupported_map_types.json", dict(miss.most_common()))
    files["UNSUPPORTED_RESOURCES.md"] = txt

    # ---------- STARFORGE_INTEGRATION ----------
    txt = "# Интеграция в STARFORGE\n\n" + head
    txt += "Миграция не создаёт параллельной архитектуры: всё совместимое идёт через импортёры STARFORGE (`Tools/import_*.py`, вызываются `Tools/import_all.py`, режим IMPORT) " \
           "в его собственные данные `Assets/STARFORGE/Resources`, а их читают уже существующие системы игры. Результаты EXTRACT лежат в рабочей папке и служат промежуточным форматом и справочником.\n\n"
    by = defaultdict(lambda: [0, 0])
    for t, v in types.items():
        by[v["system"]][0] += 1
        by[v["system"]][1] += v["ported"]
    rows = [[s, by[s][0], by[s][1], "%.0f%%" % (100.0 * by[s][1] / by[s][0] if by[s][0] else 0), tgt, what] for s, tgt, what in INTEGRATION]
    txt += table(rows, ["Система BM", "Типов", "В данных STARFORGE", "Доля", "Куда в STARFORGE", "Что это"]) + "\n\n"
    txt += "«В данных STARFORGE» — тип BM назван в файле `Resources/Data/*.json` или `station.json` (профессии — по id, полы — все типы /turf импортированной карты, " \
           "которые конвертер переводит в вид и спрайт клетки). Внешность, причёски, языки и причуды хранятся по именам, а не путям типов, поэтому для species доля — нижняя оценка. " \
           "Служебные /datum (компоненты, элементы, подсистемы BYOND) не переносятся как данные: их роль выполняет код STARFORGE.\n\n"
    have = []
    for d_ in sorted(os.listdir(RESOURCES)):
        p = os.path.join(RESOURCES, d_)
        if os.path.isdir(p):
            n = sum(1 for r, _, fs in os.walk(p) for f in fs if not f.endswith(".meta"))
            have.append([d_, n])
    txt += "## Что уже лежит в STARFORGE (Resources)\n\n" + table(have, ["Папка", "Файлов"]) + "\n\n"
    txt += "## Импорт\n\n`python -E Tools/migration/migrate.py IMPORT --confirm` — запускает `Tools/import_all.py` (все импортёры по порядку) и `Tools/asset_check.py`. " \
           "Защита: без `--confirm` ничего не меняется; при незакоммиченных изменениях в Resources импорт отказывается (или `--force`). Откат — `git checkout -- Assets/STARFORGE/Resources`.\n"
    files["STARFORGE_INTEGRATION.md"] = txt

    # ---------- MIGRATION_REPORT ----------
    rows = [stage_line(s) for s in ("dmi", "dmm", "dm", "audio", "other", "import")]
    a = st.get("audio", {"done": {}})
    dur = sum((x.get("duration") or 0) for x in a["done"].values())
    codecs = Counter(x.get("codec") for x in a["done"].values())
    txt = "# Отчёт о миграции BlueMoon → STARFORGE\n\n" + head
    if man:
        c = man.get("compare") or {}
        txt += "## Сканирование\n\nФайлов: **%d**, объём **%.2f ГБ**, групп дубликатов по содержимому: **%d**, ошибок чтения: **%d**.\n\n" % (man["file_count"], man["total_size"] / 1024 ** 3, len(man["duplicates"]), len(man["errors"]))
        if c:
            txt += "Сверка с предварительным манифестом (%d файлов): добавлено %d, пропало %d, изменилось %d.\n\n" % (c["prior_count"], len(c["added"]), len(c["gone"]), len(c["changed"]))
    txt += "## Этапы\n\n" + table(rows, ["Этап", "Состояние", "Обработано", "Ошибок"]) + "\n\n"
    if a["done"]:
        txt += "Аудио: %d файлов, %.1f ч звука; кодеки: %s.\n\n" % (len(a["done"]), dur / 3600.0, ", ".join("%s %d" % kv for kv in codecs.most_common()))
    if val:
        txt += "## Проверка (VALIDATE)\n\n" + table([
            ["Выходных файлов с контрольной суммой", val["checked"]], ["Несовпадение суммы", len(val["bad_checksum"])], ["Пропавшие выходные файлы", len(val["missing_outputs"])],
            ["PNG состояний декодировано", val["png_verified"]], ["Битые PNG", len(val["bad_png"])], ["Состояния без PNG", len(val["missing_state_png"])],
            ["Исходники, пропавшие после сканирования", len(val["lost_sources"])]], ["Проверка", "Итог"]) + "\n\nИтог проверки: **%s**.\n\n" % ("пройдена" if val["ok"] else "есть проблемы")
    else:
        txt += "## Проверка\n\nVALIDATE не запускался — миграция не может считаться завершённой.\n\n"
    defects = [(s, r) for s in ("dmi", "dmm", "audio", "other") for r, e in st.get(s, {}).get("failed", {}).items() if e.startswith("ValueError: source defect")]
    real_fail = sum(len(st.get(s, {}).get("failed", {})) for s in ("dmi", "dmm", "dm", "audio", "other")) - len(defects)
    if defects:
        txt += "## Дефекты исходников BM (%d)\n\nФайлы, повреждённые в самом репозитории BlueMoon (пустые) — переносить нечего, они перечислены и пропущены:\n\n" % len(defects)
        txt += "\n".join("- `%s` (%s)" % (r, s) for s, r in defects) + "\n\n"
    extracted_ok = all(st.get(s) for s in ("dmi", "dmm", "dm", "audio", "other")) and real_fail == 0 and val and val["ok"]
    txt += "## Вывод\n\n"
    if extracted_ok:
        txt += "Извлечение и анализ всех ресурсов BM завершены и проверены. Перенос в игру — по таблице STARFORGE_INTEGRATION.md: доля типов, уже работающих в игре, указана по системам; " \
               "остальное доступно в промежуточном формате и перечислено в UNSUPPORTED_RESOURCES.md под своими идентификаторами.\n"
    else:
        txt += "Миграция **не завершена**: не все этапы прошли без ошибок или проверка не пройдена (см. таблицы выше).\n"
    txt += "\nОтчёты: [SUPPORTED_FORMATS](SUPPORTED_FORMATS.md) · [UNSUPPORTED_RESOURCES](UNSUPPORTED_RESOURCES.md) · [DM_ANALYSIS](DM_ANALYSIS.md) · [DMI_ANALYSIS](DMI_ANALYSIS.md) · " \
           "[DMM_ANALYSIS](DMM_ANALYSIS.md) · [DEPENDENCIES](DEPENDENCIES.md) · [STARFORGE_INTEGRATION](STARFORGE_INTEGRATION.md). Журнал операций — `log.txt` в рабочей папке.\n"
    files["MIGRATION_REPORT.md"] = txt

    hidden_total = 0
    for name, body in files.items():
        # 18+ content never ships with STARFORGE: lines naming it (types, files, maps) stay out of the reports;
        # the totals above still count them, and the work folder keeps the full data
        kept, hidden = [], 0
        for line in body.split("\n"):
            if line.startswith(("| ", "- ")) and ADULT.search(line):
                hidden += 1
                continue
            kept.append(line)
        if hidden:
            kept.append("\n_Строк с контентом 18+ скрыто: %d (STARFORGE его не переносит; полные данные — в рабочей папке)._" % hidden)
        hidden_total += hidden
        with open(os.path.join(REPORTS, name), "w", encoding="utf-8", newline="\n") as f:
            f.write("\n".join(kept))
    work.save()
    print("reports: " + ", ".join(sorted(files)) + " (18+ lines hidden: %d)" % hidden_total)
