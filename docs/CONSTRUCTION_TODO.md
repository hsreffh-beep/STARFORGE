# Сборка и разборка: чего ещё нет

Генерирует `Tools/construction_todo.py` (сверка с кодом BlueMoon). Уже есть: стены и полы, решётки, окна, столы, каркасы машин и компьютеров с платами, девять стадий укреплённой стены, RCD (пол/стены/разбор), RPD (трубы), разборка 304 типов объектов инструментом BM, 436 рецептов сборки из листов.

## 1. Объекты карты, которые BM разбирает инструментом, а у нас нет (76 типов, 610 штук)

| тип | на карте | инструменты в BM |
|---|---|---|
| `/obj/machinery/button/door` | 183 | wrench, screwdriver |
| `/obj/machinery/requests_console` | 57 | screwdriver, crowbar |
| `/obj/structure/fans/tiny/invisible` | 53 | wrench |
| `/obj/machinery/shower` | 38 | wrench |
| `/obj/structure/dresser` | 29 | wrench |
| `/obj/structure/filingcabinet` | 21 | wrench |
| `/obj/machinery/shieldwallgen` | 20 | wrench |
| `/obj/structure/mirror` | 19 | welder |
| `/obj/machinery/button/flasher` | 13 | wrench, screwdriver |
| `/obj/structure/transmitter/mounted` | 12 | wrench |
| `/obj/machinery/modular_computer/console/preset/id` | 9 | screwdriver |
| `/obj/structure/transmitter/command` | 9 | wrench |
| `/obj/structure/transmitter` | 7 | wrench |
| `/obj/structure/filingcabinet/employment` | 7 | wrench |
| `/obj/structure/tank_dispenser` | 7 | wrench |
| `/obj/structure/tank_dispenser/oxygen` | 7 | wrench |
| `/obj/structure/filingcabinet/chestdrawer` | 6 | wrench |
| `/obj/machinery/button/door/directional/east` | 6 | wrench, screwdriver |
| `/obj/machinery/stasis` | 6 | screwdriver, crowbar |
| `/obj/structure/filingcabinet/filingcabinet` | 5 | wrench |
| `/obj/machinery/button/electrochromatic` | 4 | wrench, screwdriver |
| `/obj/structure/closet/crate/coffin` | 4 | wrench, crowbar |
| `/obj/machinery/button/door/dorms/luxury3` | 4 | wrench, screwdriver |
| `/obj/structure/janitorialcart` | 4 | crowbar |
| `/obj/machinery/flasher/portable` | 4 | wrench |
| `/obj/structure/urinal` | 4 | screwdriver |
| `/obj/machinery/door/morgue` | 4 | crowbar, welder |
| `/obj/machinery/shieldwallgen/xenobiologyaccess` | 3 | wrench |
| `/obj/machinery/button/massdriver` | 2 | wrench, screwdriver |
| `/obj/vehicle/sealed/mecha/medical/odysseus/loaded` | 2 | wrench, screwdriver, crowbar, welder |
| `/obj/vehicle/sealed/mecha/medical/medigax/loaded` | 2 | wrench, screwdriver, crowbar, welder |
| `/obj/machinery/modular_computer/console/preset/curator` | 2 | screwdriver |
| `/obj/vehicle/sealed/mecha/combat/durand/zeus` | 2 | wrench, screwdriver, crowbar, welder |
| `/obj/machinery/jukebox/disco/indestructible` | 2 | wrench |
| `/obj/machinery/sparker` | 2 | screwdriver |
| `/obj/machinery/button/ignition` | 2 | wrench, screwdriver |
| `/obj/structure/transmitter/centcom` | 2 | wrench |
| `/obj/machinery/shieldgen` | 2 | wrench, screwdriver |
| `/obj/structure/fireaxecabinet` | 2 | welder |
| `/obj/machinery/modular_computer/console/preset/command` | 2 | screwdriver |
| `/obj/structure/sign/barsign` | 2 | screwdriver |
| `/obj/vehicle/ridden/wheelchair` | 2 | wrench |
| `/obj/machinery/sparker/toxmix` | 2 | screwdriver |
| `/obj/structure/falsewall` | 2 | screwdriver, welder |
| `/obj/machinery/button` | 2 | wrench, screwdriver |
| `/obj/vehicle/sealed/mecha/combat/gygax/loaded` | 1 | wrench, screwdriver, crowbar, welder |
| `/obj/vehicle/sealed/mecha/combat/durand/loaded` | 1 | wrench, screwdriver, crowbar, welder |
| `/obj/vehicle/sealed/mecha/combat/marauder/loaded` | 1 | wrench, screwdriver, crowbar, welder |
| `/obj/vehicle/sealed/mecha/combat/marauder/seraph` | 1 | wrench, screwdriver, crowbar, welder |
| `/obj/machinery/camera/motion/thunderdome` | 1 | screwdriver, welder, wirecutter |
| `/obj/vehicle/sealed/mecha/combat/honker/dark/loaded` | 1 | wrench, screwdriver, crowbar, welder |
| `/obj/machinery/research_table` | 1 | screwdriver, crowbar |
| `/obj/machinery/gravity_generator/main/station` | 1 | wrench, screwdriver, welder |
| `/obj/structure/sign/poster/contraband/inteq/inteq_vulp` | 1 | wirecutter |
| `/obj/machinery/nuclearbomb/selfdestruct` | 1 | crowbar, screwdriver |
| `/obj/machinery/piratepad/civilian` | 1 | screwdriver, crowbar |
| `/obj/machinery/pdapainter` | 1 | crowbar, welder |
| `/obj/machinery/announcement_system` | 1 | screwdriver |
| `/obj/vehicle/sealed/mecha/combat/marauder/mauler/loaded/ares` | 1 | wrench, screwdriver, crowbar, welder |
| `/obj/machinery/modular_computer/console/preset/engineering` | 1 | screwdriver |
| `/obj/machinery/droneDispenser/preloaded` | 1 | crowbar, welder |
| `/obj/machinery/pool/controller` | 1 | screwdriver |
| `/obj/vehicle/sealed/mecha/combat/marauder/mauler/loaded` | 1 | wrench, screwdriver, crowbar, welder |
| `/obj/machinery/button/door/incinerator_vent_atmos_aux` | 1 | wrench, screwdriver |
| `/obj/machinery/button/door/incinerator_vent_atmos_main` | 1 | wrench, screwdriver |
| `/obj/machinery/food_cart` | 1 | wrench |
| `/obj/machinery/limbgrower` | 1 | wrench |
| `/obj/machinery/button/door/directional/north` | 1 | wrench, screwdriver |
| `/obj/vehicle/ridden/janicart` | 1 | screwdriver |
| `/obj/machinery/aug_manipulator` | 1 | crowbar, welder |
| `/obj/machinery/button/crematorium` | 1 | wrench, screwdriver |
| `/obj/machinery/modular_computer/console/preset/research` | 1 | screwdriver |
| `/obj/machinery/button/door/incinerator_vent_toxmix` | 1 | wrench, screwdriver |
| `/obj/machinery/button/ignition/incinerator/toxmix` | 1 | wrench, screwdriver |
| `/obj/machinery/doppler_array/research/science` | 1 | wrench |
| `/obj/machinery/autodoc` | 1 | screwdriver, crowbar |

## 2. Системы с многошаговой разборкой BM (не сделаны)

- **Шлюзы и двери (BM airlock: панель отвёрткой → провода кусачками → плата ломом → каркас airlock_assembly)** — 55 типов, 828 штук на карте
- **Пожарные шлюзы (firelock: сварка, ключ, лом → firelock_frame)** — 3 типов, 439 штук на карте
- **Стеклянные двери-окна (windoor: отвёртка, лом → windoor_assembly)** — 13 типов, 121 штук на карте
- **Прочие двери и ставни (poddoor, shutters, blast doors)** — 11 типов, 503 штук на карте
- **APC (лом снимает крышку, вынимается батарея и плата, сварка снимает корпус → рамка APC)** — 9 типов, 156 штук на карте
- **Солнечные панели и трекеры (стекло и каркас)** — 4 типов, 341 штук на карте
- **Прочая энергетика (SMES, генераторы, терминалы, эмиттеры)** — 12 типов, 57 штук на карте
- **Лампы (лампа вынимается рукой, отвёртка → каркас светильника)** — 17 типов, 1434 штук на карте
- **Канистры и портативные насосы/скрубберы (сварка, только пустые)** — 13 типов, 107 штук на карте
- **Мусоропровод и утилизация (сварка труб, ключ на мусорках)** — 3 типов, 95 штук на карте
- **Атмос-устройства (насосы, фильтры, вентиляция, скрубберы: ключ, газ под давлением бьёт)** — 65 типов, 895 штук на карте
- **Части шаттлов (двигатели, нагреватели)** — 7 типов, 164 штук на карте
- **Конвейеры и переключатели** — 3 типов, 86 штук на карте

## 3. Рецепты из листов BM, которые у нас не построить (1)

Нет шаблона результата: такой вещи нет на карте, а без неё нечем её нарисовать и запустить.

- metal — modular console (`/obj/machinery/modular_computer/console/buildable`)

## 4. Режимы инструментов BM, которых нет

- RCD: шлюз (RCD_AIRLOCK: 50 дс, 16/20 материи, выбор типа шлюза и доступа), окно с решёткой (RCD_WINDOWGRILLE), каркас машины (RCD_MACHINE), каркас компьютера (RCD_COMPUTER), разбор шлюзов/окон/решёток, укреплённые стены (canRturf)
- RPD: атмос-устройства (коннектор, насосы, клапаны, фильтр, смеситель, инжектор, вентиляция, скруббер, переходник слоёв), мусоропровод (трубы, бункер, выход, развилки), транзитные трубы, режим покраски труб
- Шлюзы и двери, построенные во время смены (каркас airlock_assembly → проводка → плата → готовая дверь)

## 5. Закрепить/открепить ключом (без разборки, 30 типов)

- `/obj/machinery/biogenerator`
- `/obj/machinery/bloodbankgen`
- `/obj/machinery/electrolyzer`
- `/obj/machinery/fax`
- `/obj/machinery/field/generator`
- `/obj/machinery/grill`
- `/obj/machinery/jukebox`
- `/obj/machinery/jukebox/disco`
- `/obj/machinery/photocopier`
- `/obj/machinery/pipedispenser`
- `/obj/machinery/pipedispenser/disposal`
- `/obj/machinery/pipedispenser/disposal/transit_tube`
- `/obj/structure/musician/piano`
- `/obj/structure/reagent_dispensers/beerkeg`
- `/obj/structure/reagent_dispensers/foamtank`
- `/obj/structure/reagent_dispensers/fueltank`
- `/obj/structure/reagent_dispensers/fueltank/high`
- `/obj/structure/reagent_dispensers/fueltank/limitka`
- `/obj/structure/reagent_dispensers/keg/catnip`
- `/obj/structure/reagent_dispensers/keg/gargle`
- `/obj/structure/reagent_dispensers/keg/hearty_punch`
- `/obj/structure/reagent_dispensers/keg/mead`
- `/obj/structure/reagent_dispensers/keg/semen`
- `/obj/structure/reagent_dispensers/peppertank`
- `/obj/structure/reagent_dispensers/servingdish`
- `/obj/structure/reagent_dispensers/spacecleanertank`
- `/obj/structure/reagent_dispensers/virusfood`
- `/obj/structure/reagent_dispensers/water_cooler`
- `/obj/structure/reagent_dispensers/watertank`
- `/obj/structure/reagent_dispensers/watertank/high`
