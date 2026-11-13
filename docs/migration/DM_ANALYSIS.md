# Анализ DM

_Создано Tools/migration/migrate.py REPORT, 2026-11-13 12:22. Источник: C:/Users/andre/Documents/GitHub/BlueMoon-Station. Рабочая папка: D:\BM_migration._

Файлов .dm: **6726**, типов: **41659**, процедур, определённых в типах: **46946**. Уже в STARFORGE: **7781** типов.

База — `dm/types.json`: для каждого пути типа родитель, собственные переменные (как в DM), процедуры, система, перенесён ли. Это не построчный перевод: поведение (процедуры) STARFORGE реализует в своих системах на C#, данные берутся из переменных.

## Системы

| Система | Типов | В STARFORGE | Доля | Процедур |
|---|---|---|---|---|
| datums | 11118 | 29 | 0% | 12936 |
| items | 5677 | 1837 | 32% | 6694 |
| clothing | 3664 | 1217 | 33% | 1695 |
| chemistry | 2842 | 1696 | 60% | 1756 |
| production | 2478 | 80 | 3% | 348 |
| effects | 2419 | 260 | 11% | 1689 |
| species | 2391 | 0 | 0% | 617 |
| structures | 1924 | 697 | 36% | 2831 |
| weapons | 1765 | 281 | 16% | 1618 |
| departments | 1160 | 198 | 17% | 20 |
| machinery | 957 | 476 | 50% | 3007 |
| mobs | 776 | 31 | 4% | 4464 |
| turfs | 735 | 98 | 13% | 696 |
| medical | 684 | 145 | 21% | 1228 |
| circuits | 641 | 198 | 31% | 587 |
| other | 512 | 17 | 3% | 2644 |
| atmos | 423 | 108 | 26% | 851 |
| consoles | 298 | 130 | 44% | 980 |
| research | 258 | 15 | 6% | 189 |
| shuttles | 247 | 17 | 7% | 153 |
| jobs | 207 | 36 | 17% | 159 |
| mechs | 181 | 110 | 61% | 367 |
| robotics | 161 | 56 | 35% | 824 |
| power | 141 | 49 | 35% | 593 |

## Производство

Чертежей /datum/design: **1587**, узлов техдерева: **200**, рецептов крафта: **695**.

| build_type (станки) | Чертежей |
|---|---|
| PROTOLATHE | 476 |
| IMPRINTER | 221 |
| MECHFAB | 164 |
| PROTOLATHE \| MECHFAB | 121 |
| TOYLATHE | 106 |
| AUTOLATHE | 105 |
| NANITE_COMPILER | 87 |
| AUTOLATHE \| PROTOLATHE | 60 |
| AUTOBOTTLER | 49 |
| BIOGENERATOR | 41 |
| LIMBGROWER | 33 |
| BIOAEGIS | 31 |
| null | 29 |
| AUTOLATHE \| NO_PUBLIC_LATHE | 26 |
| PROTOLATHE \| AUTOLATHE | 12 |

## Логика, требующая ручного переноса

Типы с наибольшим числом собственных процедур в каждой системе — их поведение задаётся кодом, не данными:

| Система | Неперенесённые типы с процедурами |
|---|---|
| weapons | `/obj/item/gun` (58), `/obj/item/projectile` (44), `/obj/item/gun/energy` (33), `/obj/item/gun/energy/e_gun/hos/dreadmk3/talking` (24), `/obj/item/gun/ballistic` (18) |
| clothing | `/obj/item/clothing/underwear/briefs/panties/portalpanties` (52), `/obj/item/clothing` (34), `/obj/item/clothing/suit/space/space_ninja` (24), `/obj/item/clothing/under` (23), `/obj/item/clothing/suit/space/hardsuit/nano` (23) |
| mobs | `/mob/living` (660), `/mob/living/carbon/human` (350), `/mob/living/carbon` (349), `/mob/living/simple_animal` (106), `/mob/living/simple_animal/slime` (79) |
| species | `/datum/species` (66), `/datum/language_holder` (17), `/datum/species/ethereal` (13), `/datum/quirk` (13), `/datum/species/golem/bananium` (10) |
| chemistry | `/datum/reagents` (48), `/datum/reagent` (29), `/obj/item/reagent_containers/food/snacks` (23), `/obj/item/reagent_containers` (21), `/obj/item/reagent_containers/food/snacks/grown` (14) |
| atmos | `/datum/gas_mixture` (74), `/obj/machinery/atmospherics` (49), `/obj/machinery/atmospherics/components/unary/hypertorus/core` (44), `/obj/machinery/atmospherics/pipe` (27), `/obj/machinery/atmospherics/components/trinary/nuclear_reactor` (27) |
| power | `/obj/machinery/power/supermatter_crystal` (42), `/obj/structure/cable` (30), `/obj/machinery/gravity_generator/main` (22), `/obj/machinery/power/rad_collector` (20), `/obj/machinery/power/generator` (17) |
| machinery | `/obj/machinery/ipc_constructor` (75), `/obj/machinery` (69), `/obj/machinery/vending` (61), `/obj/machinery/door` (48), `/obj/machinery/porta_turret` (37) |
| production | `/obj/machinery/mineral/bluespace_miner` (30), `/obj/machinery/rnd/production` (27), `/obj/machinery/mineral` (6), `/obj/item/stack/sheet/rglass/cyborg` (4), `/obj/item/stack/sheet/plasteel/cyborg` (4) |
| research | `/datum/techweb` (41), `/obj/machinery/computer/rdconsole` (19), `/obj/machinery/rnd` (10), `/datum/techweb_node` (10), `/datum/techweb/specialized/autounlocking` (2) |
| robotics | `/mob/living/silicon/robot` (187), `/mob/living/silicon/ai` (140), `/mob/living/silicon` (100), `/mob/living/silicon/pai` (79), `/obj/item/robot_module` (21) |
| mechs | `/obj/vehicle/sealed/mecha` (117), `/obj/item/mecha_parts/mecha_equipment` (17), `/obj/vehicle/sealed/mecha/combat/durand` (14), `/obj/vehicle/sealed/mecha/working/ripley` (11), `/obj/vehicle/sealed/mecha/combat/neovgre` (9) |
| circuits | `/obj/item/integrated_circuit` (74), `/obj/item/electronic_assembly` (56), `/obj/item/integrated_circuit/output/video_camera` (9), `/obj/item/integrated_circuit/input/tcomm_interceptor` (9), `/obj/item/integrated_circuit/input/quick_button` (8) |
| consoles | `/obj/item/modular_computer` (59), `/obj/machinery/modular_computer` (21), `/obj/machinery/computer/telescience` (16), `/obj/machinery/computer/camera_advanced/shuttle_docker` (16), `/obj/machinery/computer/piratepad_control` (13) |
| shuttles | `/obj/docking_port/mobile` (50), `/obj/docking_port/mobile/arrivals` (17), `/obj/docking_port` (16), `/obj/docking_port/mobile/emergency` (15), `/obj/docking_port/mobile/supply` (9) |
| jobs | `/datum/job` (30), `/datum/job/ai` (7), `/datum/job_report_menu` (6), `/obj/effect/landmark/start/hangover` (5), `/datum/job/cyborg` (4) |
| departments | `/area/holodeck` (5), `/area/hilbertshotel` (5), `/area/ai_monitored` (3), `/area/centcom/supplypod/loading` (1), `/area/asteroid/artifactroom` (1) |
| structures | `/obj/structure/closet/supplypod` (30), `/obj/structure/blob` (30), `/obj/structure/chair/milking_machine` (27), `/obj/structure/destructible/clockwork/massive/celestial_gateway` (21), `/obj/structure/deployable_barricade` (21) |
| turfs | `/turf` (114), `/turf/open` (57), `/turf/open/floor` (30), `/turf/open/lava` (23), `/turf/closed/mineral` (15) |
| effects | `/obj/effect/proc_holder/spell` (23), `/obj/effect/portal` (15), `/obj/effect/clockwork/spatial_gateway` (14), `/obj/effect/sliding_puzzle` (13), `/obj/effect/proc_holder` (13) |
| datums | `/datum/admins` (132), `/datum/antagonist/bloodsucker` (104), `/datum` (104), `/datum/ai_controller` (97), `/datum/controller/subsystem/director` (96) |
| other | `/client` (526), `/mob` (467), `/atom` (286), `/atom/movable` (162), `/obj` (116) |


_Строк с контентом 18+ скрыто: 2 (STARFORGE его не переносит; полные данные — в рабочей папке)._