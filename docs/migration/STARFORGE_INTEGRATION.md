# Интеграция в STARFORGE

_Создано Tools/migration/migrate.py REPORT, 2026-11-13 18:57. Источник: C:/Users/andre/Documents/GitHub/BlueMoon-Station. Рабочая папка: D:\BM_migration._

Миграция не создаёт параллельной архитектуры: всё совместимое идёт через импортёры STARFORGE (`Tools/import_*.py`, вызываются `Tools/import_all.py`, режим IMPORT) в его собственные данные `Assets/STARFORGE/Resources`, а их читают уже существующие системы игры. Результаты EXTRACT лежат в рабочей папке и служат промежуточным форматом и справочником.

| Система BM | Типов | В данных STARFORGE | Доля | Куда в STARFORGE | Что это |
|---|---|---|---|---|---|
| items | 5677 | 5406 | 95% | Data/items.json (Tools/import_content.py), Simulation/Items.cs | предметы, их иконки, слоты, вес |
| weapons | 1765 | 1187 | 67% | Data/items.json + Simulation/Body.cs (снаряды, урон) | оружие, боеприпасы, гранаты |
| clothing | 3664 | 3547 | 97% | Data/items.json + Resources/Characters (спрайты на теле), Data/inhands.json | одежда, слои на персонаже |
| mobs | 776 | 519 | 67% | Data/fauna.json (Tools/import_fauna.py), Simulation/StationSim.Fauna.cs, Data/characters.json | мобы, фауна, экипаж |
| species | 2391 | 0 | 0% | Data/appearance.json, accessories.json, quirks.json, languages.json | виды, внешность, причуды, языки |
| medical | 684 | 374 | 55% | Data/surgery.json, Simulation/Body.cs | хирургия, органы, болезни |
| chemistry | 2842 | 2133 | 75% | Data/reagents.json (Tools/import_reagents.py), Simulation/Chemistry | реагенты, реакции, взрывы |
| atmos | 423 | 144 | 34% | Simulation/Atmos.cs, трубы (Tools/import_pipes.py) | газы, трубы, вентиляция, баллоны |
| power | 141 | 123 | 87% | Data/power_art.json, Tools/check_power.py, Simulation (APC, кабели, СМЕС) | энергосеть |
| machinery | 957 | 769 | 80% | Stations/*/station.json machines, Simulation/Machines | машины станции |
| production | 2478 | 1380 | 56% | Data/research.json (designs), stack_recipes.json, crafting.json | протолаты, автолат, крафт |
| research | 258 | 218 | 84% | Data/research.json (techweb), РнД-консоль | исследования, технологии |
| robotics | 161 | 127 | 79% | Data/research.json (экзофабрикатор), Tools/import_robotics.py | киборги, модули |
| mechs | 181 | 150 | 83% | Data/vehicles.json | мехи, транспорт |
| circuits | 641 | 636 | 99% | Data/items.json (платы машин и компьютеров, электроника) | платы; интегральные схемы игрока — нет |
| consoles | 298 | 295 | 99% | UI/StationUI.* (консоли) | компьютеры |
| shuttles | 247 | 17 | 7% | Simulation/StationSim.Shuttles.cs | шаттлы, доки |
| jobs | 207 | 36 | 17% | Data/jobs.json | профессии, снаряжение |
| departments | 1160 | 199 | 17% | Stations/*/station.json areas | зоны, отделы |
| structures | 1924 | 1822 | 95% | station.json objects, construction.json, deconstruct.json, anchored.json, airlocks.json | конструкции, сборка, разборка |
| turfs | 735 | 98 | 13% | station.json turfs (слои пола) | полы, стены |
| effects | 2419 | 286 | 12% | Resources/FX (Tools/import_fx.py) | эффекты |
| datums | 11118 | 29 | 0% | — | служебные типы DM |
| other | 512 | 19 | 4% | — | прочее |

«В данных STARFORGE» — тип BM назван в файле `Resources/Data/*.json` или `station.json` (профессии — по id, полы — все типы /turf импортированной карты, которые конвертер переводит в вид и спрайт клетки). Внешность, причёски, языки и причуды хранятся по именам, а не путям типов, поэтому для species доля — нижняя оценка. Служебные /datum (компоненты, элементы, подсистемы BYOND) не переносятся как данные: их роль выполняет код STARFORGE.

## Что уже лежит в STARFORGE (Resources)

| Папка | Файлов |
|---|---|
| Characters | 8197 |
| Data | 37 |
| FX | 36 |
| Items | 4 |
| Shaders | 10 |
| Sounds | 180 |
| Sprites | 2492 |
| Stations | 33 |
| UI | 62 |

## Импорт

`python -E Tools/migration/migrate.py IMPORT --confirm` — запускает `Tools/import_all.py` (все импортёры по порядку) и `Tools/asset_check.py`. Защита: без `--confirm` ничего не меняется; при незакоммиченных изменениях в Resources импорт отказывается (или `--force`). Откат — `git checkout -- Assets/STARFORGE/Resources`.
