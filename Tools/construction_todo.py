"""What BlueMoon lets you build or take apart that STARFORGE does not yet.

Usage: python -E Tools/construction_todo.py <BlueMoon root>   (writes docs/CONSTRUCTION_TODO.md)

1. Map objects BM takes apart with a tool (a tool proc or a tool check in attackby along the parent chain) that have no
   step here: not in Data/deconstruct.json and not one of the kinds the simulation handles itself.
2. The systems kept out of the one-click deconstruction because they need BM's multi-step chains (airlocks, firelocks,
   windoors, APCs, lights, solars, canisters, disposals, shuttle parts, atmos devices, conveyors), with their counts.
3. BM stack recipes for structures that cannot be built here (no template of the result on the map or in templates).
4. Tool modes BM has and we do not (RCD, RPD).
5. Things a wrench only anchors / unanchors in BM (no deconstruction): anchoring is not in yet.
"""
import json, os, re, sys
from collections import Counter, defaultdict

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)
RES = os.path.join(ROOT, "Assets", "STARFORGE", "Resources")
sys.path.insert(0, HERE)
from dm_types import DMTypes
import import_deconstruct as idc

HANDLED_PREFIX = ("/obj/structure/window", "/obj/structure/grille", "/obj/structure/table", "/obj/structure/girder", "/obj/structure/lattice",
                  "/obj/structure/cable", "/obj/structure/frame", "/obj/machinery/computer", "/obj/effect", "/obj/item")
DONE = [   # done since v0.66 (StationSim.Airlocks.cs, StationSim.Firelocks.cs, Data/airlocks.json)
    ("Шлюзы (airlock: сварка, обесточить, панель → лом вынимает электронику → каркас door_assembly и обратно; каркас из листов; RCD-шлюз)", ("/obj/machinery/door/airlock",)),
    ("Пожарные шлюзы (firelock: сварка, болты отвёрткой, ключ → firelock_frame; каркас из 3 листов)", ("/obj/machinery/door/firedoor",)),
]
SYSTEMS = [
    ("Стеклянные двери-окна (windoor: отвёртка, лом → windoor_assembly)", ("/obj/machinery/door/window",)),
    ("Прочие двери и ставни (poddoor, shutters, blast doors)", ("/obj/machinery/door/poddoor", "/obj/machinery/door/password", "/obj/machinery/door/airlock/external")),
    ("APC (лом снимает крышку, вынимается батарея и плата, сварка снимает корпус → рамка APC)", ("/obj/machinery/power/apc",)),
    ("Солнечные панели и трекеры (стекло и каркас)", ("/obj/machinery/power/solar", "/obj/machinery/power/tracker")),
    ("Прочая энергетика (SMES, генераторы, терминалы, эмиттеры)", ("/obj/machinery/power",)),
    ("Лампы (лампа вынимается рукой, отвёртка → каркас светильника)", ("/obj/machinery/light",)),
    ("Канистры и портативные насосы/скрубберы (сварка, только пустые)", ("/obj/machinery/portable_atmospherics",)),
    ("Мусоропровод и утилизация (сварка труб, ключ на мусорках)", ("/obj/structure/disposalpipe", "/obj/machinery/disposal", "/obj/structure/disposaloutlet")),
    ("Атмос-устройства (насосы, фильтры, вентиляция, скрубберы: ключ, газ под давлением бьёт)", ("/obj/machinery/atmospherics",)),
    ("Части шаттлов (двигатели, нагреватели)", ("/obj/structure/shuttle",)),
    ("Конвейеры и переключатели", ("/obj/machinery/conveyor",)),
]


def main():
    bm = sys.argv[1]
    db = DMTypes.load(bm)
    P = idc.procs(bm)
    st = json.load(open(os.path.join(RES, "Stations", "BoxStation", "station.json"), encoding="utf-8-sig"))
    on_map = Counter(o["type"] for o in st["objects"] if o.get("type"))
    on_map.update(d["type"] for d in st.get("doors", []) if d.get("type"))   # doors are kept apart in station.json
    adult = re.compile(r"(lewd|arous|aphro|crocin|succubus|incubus|lust|dildo|buttplug|bdsm|vore|horny)", re.I)
    for t in [t for t in on_map if adult.search(t)]:
        del on_map[t]   # 18+ is not ported
    decon = {d["type"]: d for d in json.load(open(os.path.join(RES, "Data", "deconstruct.json"), encoding="utf-8"))["objects"]}
    machines = {m.get("type"): m for m in st.get("machines", [])}

    def chain(t):
        while t and t.startswith("/obj"):
            yield t
            t = db.parent(t)

    def bm_tools(t):
        found = []
        for tl in idc.TOOLS:
            for a in chain(t):
                if (a, tl + "_act") in P:
                    found.append(tl)
                    break
        for a in chain(t):
            body = P.get((a, "attackby"))
            if body:
                for tl in idc.TOOLS:
                    b = "TOOL_" + ("WELDER" if tl == "welder" else tl.upper())
                    if (b in body or "/obj/item/" + tl in body) and tl not in found:
                        found.append(tl)
                break
        return found

    # 1. single objects BM takes apart, not here
    missing = []
    sys_counts = defaultdict(Counter)
    for t, n in on_map.items():
        if any(t.startswith(pre) for _, pre in DONE):
            continue
        sysname = next((name for name, pre in SYSTEMS if t.startswith(pre)), None)
        if sysname:
            sys_counts[sysname][t] += n
            continue
        if t in decon and (decon[t]["tool"] or decon[t].get("unanchor")):
            continue   # taken apart already, or a wrench only (un)anchors it in BM: section 5
        if t.startswith(HANDLED_PREFIX):
            continue
        if t in machines and (db.var(t, "circuit") or "null").strip() not in ("null", ""):
            continue   # boards: screwdriver + crowbar (TakeApart)
        tools = bm_tools(t)
        if tools:
            missing.append((t, n, tools))
    missing.sort(key=lambda x: -x[1])

    # 3. stack recipes for structures with nothing to build from
    templates = {o["type"] for o in st["objects"]} | {x["type"] for x in st.get("templates", [])}
    sr = json.load(open(os.path.join(RES, "Data", "stack_recipes.json"), encoding="utf-8-sig"))
    unbuildable = []
    for s in sr.get("stacks", []):
        for r in s.get("recipes", []):
            res = r.get("result", "")
            if r.get("item") or not res.startswith("/obj/") or res.startswith("/obj/item"):
                continue
            if res not in templates:
                unbuildable.append((s["type"].rsplit("/", 1)[-1], r.get("name", ""), res))

    unanchor = sorted(t for t, d in decon.items() if not d["tool"] and d.get("unanchor") and not adult.search(t))

    L = ["# Сборка и разборка: чего ещё нет", "",
         "Генерирует `Tools/construction_todo.py` (сверка с кодом BlueMoon). Уже есть: стены и полы, решётки, окна, столы, "
         "каркасы машин и компьютеров с платами, девять стадий укреплённой стены, RCD (пол/стены/разбор), RPD (трубы), "
         "разборка %d типов объектов инструментом BM, %d рецептов сборки из листов." % (sum(1 for d in decon.values() if d["tool"]),
                                                                                       sum(len(s.get("recipes", [])) for s in sr.get("stacks", []))), "",
         "## 1. Объекты карты, которые BM разбирает инструментом, а у нас нет (%d типов, %d штук)" % (len(missing), sum(n for _, n, _ in missing)), "",
         "| тип | на карте | инструменты в BM |", "|---|---|---|"]
    for t, n, tools in missing:
        L.append("| `%s` | %d | %s |" % (t, n, ", ".join(tools)))
    L += ["", "## 2. Системы с многошаговой разборкой BM (не сделаны)", ""]
    for name, _ in SYSTEMS:
        c = sys_counts.get(name, Counter())
        L.append("- **%s** — %d типов, %d штук на карте" % (name, len(c), sum(c.values())))
    L += ["", "Сделано (v0.66):", ""]
    for name, _ in DONE:
        L.append("- ~~%s~~" % name)
    L += ["", "## 3. Рецепты из листов BM, которые у нас не построить (%d)" % len(unbuildable), "",
          "Нет шаблона результата: такой вещи нет на карте, а без неё нечем её нарисовать и запустить.", ""]
    for stack, name, res in unbuildable:
        L.append("- %s — %s (`%s`)" % (stack, name, res))
    L += ["", "## 4. Режимы инструментов BM, которых нет", "",
          "- RCD: выбор типа шлюза и доступа (сам шлюз и его разбор сделаны в v0.66), окно с решёткой (RCD_WINDOWGRILLE), "
          "каркас машины (RCD_MACHINE), каркас компьютера (RCD_COMPUTER), разбор окон/решёток, укреплённые стены (canRturf)",
          "- RPD: атмос-устройства (коннектор, насосы, клапаны, фильтр, смеситель, инжектор, вентиляция, скруббер, переходник слоёв), "
          "мусоропровод (трубы, бункер, выход, развилки), транзитные трубы, режим покраски труб",
          "",
          "## 5. Закрепить/открепить ключом (без разборки, %d типов)" % len(unanchor), ""]
    for t in unanchor:
        L.append("- `%s`" % t)
    os.makedirs(os.path.join(ROOT, "docs"), exist_ok=True)
    open(os.path.join(ROOT, "docs", "CONSTRUCTION_TODO.md"), "w", encoding="utf-8").write("\n".join(L) + "\n")
    print("missing single %d types; systems %d; unbuildable recipes %d; unanchor %d" % (len(missing), len(SYSTEMS), len(unbuildable), len(unanchor)))


if __name__ == "__main__":
    main()
