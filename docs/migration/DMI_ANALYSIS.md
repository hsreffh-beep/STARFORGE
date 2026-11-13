# Анализ DMI

_Создано Tools/migration/migrate.py REPORT, 2026-11-13 18:57. Источник: C:/Users/andre/Documents/GitHub/BlueMoon-Station. Рабочая папка: D:\BM_migration._

Файлов .dmi: **2620**, обработано **2620**, ошибок **0**. Состояний: **83306** (анимированных 9457).

Каждое состояние сохранено отдельным PNG (кадры слева направо, направления сверху вниз: S N E W, затем SE SW NE NW) в `extract/Sprites/<Категория>/<путь dmi>/<состояние>.png`; метаданные (размер, направления, кадры, задержки, loop, rewind, movement, hotspot) — в `dmi/<путь>.json` (SFSprite v1). Одноимённые состояния не сливаются (`имя__2`).

## По категориям

| Категория | Файлов |
|---|---|
| Objects | 959 |
| Clothing | 564 |
| Mobs | 445 |
| Other | 275 |
| Turfs | 147 |
| Effects | 138 |
| Interface | 92 |

## Размер кадра

| Кадр | Файлов |
|---|---|
| 32x32 | 2140 |
| 64x64 | 118 |
| 64x32 | 69 |
| 32x64 | 47 |
| 96x96 | 38 |
| 32x48 | 20 |
| 480x480 | 13 |
| 40x40 | 12 |
| 32x34 | 12 |
| 16x16 | 10 |
| 48x48 | 7 |
| 45x34 | 6 |
| 48x32 | 6 |
| 96x64 | 4 |
| 42x32 | 4 |
| 160x160 | 3 |
| 128x128 | 3 |
| 224x224 | 3 |
| 32x96 | 3 |
| 512x512 | 3 |

## Проблемы в файлах (159)

| Файл | Проблема |
|---|---|
| icons/effects/32x64.dmi | state 'halo1': 73 delays for 61 frames |
| icons/effects/32x64.dmi | state 'halo2': 73 delays for 61 frames |
| icons/effects/32x64.dmi | state 'halo3': 73 delays for 61 frames |
| icons/effects/32x64.dmi | state 'halo4': 73 delays for 61 frames |
| icons/effects/32x64.dmi | state 'halo5': 73 delays for 61 frames |
| icons/effects/32x64.dmi | state 'halo6': 73 delays for 61 frames |
| icons/effects/blood.dmi | state 'hitsplatter1': 44 delays for 11 frames |
| icons/effects/blood.dmi | state 'hitsplatter2': 44 delays for 11 frames |
| icons/effects/blood.dmi | state 'hitsplatter3': 44 delays for 11 frames |
| icons/effects/cult_effects.dmi | state 'space': 7 delays for 4 frames |
| icons/effects/cult_effects.dmi | state 'lava': 6 delays for 2 frames |
| icons/effects/spacevines.dmi | state 'flower_bud': 12 delays for 2 frames |
| icons/effects/station_explosion.dmi | state 'station_corrupted': 63 delays for 54 frames |
| icons/misc/pic_in_pic.dmi | state 'room_background': 20 delays for 17 frames |
| icons/mob/drone.dmi | state 'drone_inteq': 5 delays for 2 frames |
| icons/mob/inhands/equipment/tools_lefthand.dmi | state 'miniwelder1': 3 delays for 2 frames |
| icons/mob/map_backgrounds.dmi | state 'scanline2': 7 delays for 4 frames |
| icons/mob/nest.dmi | state 'nether': 12 delays for 10 frames |
| icons/mob/robots.dmi | state 'spider_medical_e': 4 delays for 3 frames |
| icons/mob/robots.dmi | state 'spider_medical_l': 4 delays for 3 frames |
| icons/mob/secbot_accessories.dmi | state 'cake': 3 delays for 2 frames |
| icons/mob/telegraphing/telegraph_holographic.dmi | state 'target_box': 24 delays for 8 frames |
| icons/obj/assemblies.dmi | state 'radio-multitool': 5 delays for 4 frames |
| icons/obj/atmospherics/pipes/bluespace.dmi | state 'pipe': 24 delays for 6 frames |
| icons/obj/chronos.dmi | state 'erasing': 23 delays for 22 frames |
| icons/obj/chronos.dmi | state 'erasing_other': 22 delays for 21 frames |
| icons/obj/clothing/modsuit/mod_modules.dmi | state 'pai': 4 delays for 3 frames |
| icons/obj/contractor_tablet.dmi | state 'extracted': 12 delays for 7 frames |
| icons/obj/doors/airlocks/external/external.dmi | state 'opening': 7 delays for 6 frames |
| icons/obj/doors/airlocks/external/external.dmi | state 'fill_opening': 7 delays for 6 frames |
| icons/obj/doors/airlocks/external/external.dmi | state 'fill_closing': 7 delays for 6 frames |
| icons/obj/doors/airlocks/station/securitysoul.dmi | state 'opening': 7 delays for 6 frames |
| icons/obj/machines/dominator.dmi | state 'dominator-blue': 6 delays for 4 frames |
| icons/obj/machines/fax.dmi | state 'send_pbiscuit': 9 delays for 8 frames |
| icons/obj/machines/fax.dmi | state 'receive_pbiscuit': 11 delays for 10 frames |
| icons/obj/machines/nuke.dmi | state 'nuclearbombc': 20 delays for 4 frames |
| icons/obj/machines/research.dmi | state 'nanite_programmer': 33 delays for 32 frames |
| icons/obj/machines/research.dmi | state 'nanite_programmer_on': 32 delays for 9 frames |
| icons/obj/machines/selfdestruct.dmi | state 'nuclearbomb3': 4 delays for 3 frames |
| icons/obj/machines/shuttle_manipulator.dmi | state 'hologram_turnon': 48 delays for 6 frames |
| icons/obj/machines/shuttle_manipulator.dmi | state 'hologram_ship2': 64 delays for 16 frames |
| icons/obj/machines/shuttle_manipulator.dmi | state 'hologram_whiteship': 16 delays for 12 frames |
| icons/obj/modular_tablet.dmi | state 'signal': 5 delays for 4 frames |
| icons/obj/nuke_tools.dmi | state 'supermatter_tongs_loaded': 3 delays for 2 frames |
| icons/obj/pet_carrier.dmi | state 'bluespace_jar': 13 delays for 12 frames |
| icons/obj/tcg/pack_nuclear.dmi | state 'rpg': 22 delays for 20 frames |
| icons/obj/tcg/pack_nuclear.dmi | state 'holoparasite': 22 delays for 20 frames |
| icons/obj/tcg/pack_star.dmi | state 'cardback': 50 delays for 49 frames |
| icons/obj/tcg/pack_star.dmi | state 'exodia_singularity': 23 delays for 20 frames |
| icons/obj/tcg/pack_star.dmi | state 'exodia_tesla': 23 delays for 20 frames |
| icons/obj/tcg/pack_star.dmi | state 'exodia_narsie': 23 delays for 20 frames |
| icons/obj/tcg/pack_star.dmi | state 'exodia_ratvar': 23 delays for 20 frames |
| icons/obj/tcg/pack_star.dmi | state 'exodia_eldritch': 23 delays for 20 frames |
| icons/obj/terminals.dmi | state 'newscaster_wanted': 10 delays for 9 frames |
| icons/obj/terminals.dmi | state 'newscaster_normal': 20 delays for 19 frames |
| icons/obj/terminals.dmi | state 'newscaster_bounty': 22 delays for 20 frames |
| icons/obj/turnstile.dmi | state 'operate': 10 delays for 9 frames |
| icons/obj/turnstile.dmi | state 'deny': 15 delays for 6 frames |
| icons/turf/walls/diamond_wall.dmi | state 'fwall_closing': 12 delays for 5 frames |
| icons/turf/walls/gold_wall.dmi | state 'fwall_closing': 11 delays for 5 frames |
| icons/turf/walls/hierophant_wall.dmi | state '1-i': 22 delays for 11 frames |
| icons/turf/walls/hierophant_wall.dmi | state '2-i': 22 delays for 11 frames |
| icons/turf/walls/hierophant_wall.dmi | state '3-i': 22 delays for 11 frames |
| icons/turf/walls/hierophant_wall.dmi | state '4-i': 22 delays for 11 frames |
| icons/turf/walls/hierophant_wall.dmi | state '1-f': 24 delays for 22 frames |
| icons/turf/walls/hierophant_wall.dmi | state '2-f': 24 delays for 22 frames |
| icons/turf/walls/hierophant_wall.dmi | state '3-f': 24 delays for 22 frames |
| icons/turf/walls/hierophant_wall.dmi | state '4-f': 24 delays for 22 frames |
| icons/turf/walls/hierophant_wall.dmi | state 'wall': 17 delays for 11 frames |
| icons/turf/walls/iron_wall.dmi | state 'fwall_closing': 9 delays for 5 frames |
| icons/turf/walls/sandstone_wall.dmi | state 'fwall_closing': 9 delays for 5 frames |
| icons/turf/walls/silver_wall.dmi | state 'fwall_closing': 9 delays for 5 frames |
| icons/turf/walls/uranium_wall.dmi | state 'fwall_closing': 9 delays for 5 frames |
| icons/turf/walls/wood_wall.dmi | state 'fwall_closing': 10 delays for 5 frames |
| icons/Xeno/castes/baneling.dmi | state 'alien_fire': 15 delays for 5 frames |
| icons/Xeno/castes/baneling.dmi | state 'alien_fire_lying': 6 delays for 5 frames |
| icons/Xeno/castes/behemoth.dmi | state 'alien_fire': 7 delays for 5 frames |
| icons/Xeno/castes/behemoth.dmi | state 'alien_fire_lying': 6 delays for 5 frames |
| icons/Xeno/castes/hunter.dmi | state 'alien_fire': 7 delays for 5 frames |
| icons/Xeno/castes/hunter.dmi | state 'alien_fire_lying': 6 delays for 5 frames |
| icons/Xeno/castes/larva.dmi | state 'alien_fire': 7 delays for 5 frames |
| icons/Xeno/castes/larva.dmi | state 'alien_fire_lying': 6 delays for 5 frames |
| icons/Xeno/castes/puppet.dmi | state 'alien_fire': 7 delays for 5 frames |
| icons/Xeno/castes/puppet.dmi | state 'alien_fire_lying': 6 delays for 5 frames |
| icons/Xeno/castes/puppeteer.dmi | state 'alien_fire': 7 delays for 5 frames |
| icons/Xeno/castes/puppeteer.dmi | state 'alien_fire_lying': 6 delays for 5 frames |
| icons/Xeno/castes/widow.dmi | state 'alien_fire': 7 delays for 5 frames |
| icons/Xeno/castes/widow.dmi | state 'alien_fire_lying': 7 delays for 5 frames |
| icons/Xeno/castes/wraith.dmi | state 'alien_fire': 7 delays for 5 frames |
| icons/Xeno/castes/wraith.dmi | state 'alien_fire_lying': 7 delays for 5 frames |
| modular_bluemoon/code/modules/modular_laser_rifle/zealstar/icons/zealstar_obj.dmi | state 'zealstar_spear': 4 delays for 3 frames |
| modular_bluemoon/code/modules/modular_laser_rifle/zealstar/icons/zealstar_obj.dmi | state 'zealstar_spear_empty': 3 delays for 2 frames |
| modular_bluemoon/code/modules/modular_laser_rifle/zealstar/icons/zealstar_obj.dmi | state 'zealstar_thunder_empty': 3 delays for 2 frames |
| modular_bluemoon/code/modules/modular_laser_rifle/zealstar/icons/zealstar_obj.dmi | state 'zealstar_hammer_empty': 3 delays for 2 frames |
| modular_bluemoon/code/modules/modular_laser_rifle/zealstar/icons/zealstar_obj.dmi | state 'zealstar_squall_empty': 3 delays for 2 frames |
| modular_bluemoon/code/modules/modular_laser_rifle/zealstar/icons/zealstar_obj.dmi | state 'zealstar_phoenix_empty': 3 delays for 2 frames |
| modular_bluemoon/fluffs/code/modules/catcrin/icons/weapons/icons/yernela.dmi | state 'yernela-sawn': 6 delays for 5 frames |
| modular_bluemoon/icons/effects/heroin_phrases.dmi | state 'dose3': 6 delays for 5 frames |
| modular_bluemoon/icons/effects/heroin_phrases.dmi | state 'need2': 5 delays for 4 frames |
| modular_bluemoon/icons/effects/heroin_phrases.dmi | state 'vmaz': 5 delays for 4 frames |
| modular_bluemoon/icons/effects/heroin_phrases.dmi | state 'proshu': 7 delays for 5 frames |
| modular_bluemoon/icons/effects/stars.dmi | state 'star3': 20 delays for 18 frames |
| modular_bluemoon/icons/effects/stink.dmi | state 'steam_double': 9 delays for 8 frames |
| modular_bluemoon/icons/mob/beast_spirit.dmi | state 'aiko_h_male': 19 delays for 17 frames |
| modular_bluemoon/icons/mob/beast_spirit.dmi | state 'aiko_h_female': 19 delays for 17 frames |
| modular_bluemoon/icons/mob/beast_spirit.dmi | state 'aiko_h_futa': 19 delays for 17 frames |
| modular_bluemoon/icons/mob/beast_spirit.dmi | state 'aiko_male-crouch': 19 delays for 17 frames |
| modular_bluemoon/icons/mob/beast_spirit.dmi | state 'aiko_female-crouch': 19 delays for 17 frames |
| modular_bluemoon/icons/mob/beast_spirit.dmi | state 'aiko_futa-crouch': 19 delays for 17 frames |
| modular_bluemoon/icons/mob/beast_spirit.dmi | state 'aiko_h_male-crouch': 19 delays for 17 frames |
| modular_bluemoon/icons/mob/beast_spirit.dmi | state 'aiko_h_female-crouch': 19 delays for 17 frames |
| modular_bluemoon/icons/mob/beast_spirit.dmi | state 'aiko_h_futa-crouch': 19 delays for 17 frames |
| modular_bluemoon/icons/mob/radar.dmi | state 'radar': 26 delays for 23 frames |
| modular_bluemoon/icons/mob/robot/dragonborg/dragon_ninja.dmi | state 'dragon-ninja_c': 5 delays for 4 frames |
| modular_bluemoon/icons/obj/aesthetics/airlock/airlocks/external/external.dmi | state 'opening': 7 delays for 6 frames |
| modular_bluemoon/icons/obj/aesthetics/airlock/airlocks/external/external.dmi | state 'fill_opening': 7 delays for 6 frames |
| modular_bluemoon/icons/obj/aesthetics/airlock/airlocks/external/external.dmi | state 'fill_closing': 7 delays for 6 frames |
| modular_bluemoon/icons/obj/aesthetics/airlock/airlocks/shuttle/wagon.dmi | state 'opening': 17 delays for 8 frames |
| modular_bluemoon/icons/obj/aesthetics/airlock/airlocks/shuttle/wagon.dmi | state 'closing': 17 delays for 8 frames |
| modular_bluemoon/icons/obj/aesthetics/airlock/airlocks/station/securitysoul.dmi | state 'opening': 7 delays for 6 frames |
| modular_bluemoon/icons/obj/aesthetics/large_doors/metal/multi_tile.dmi | state 'opening': 11 delays for 6 frames |
| modular_bluemoon/icons/obj/aesthetics/large_doors/metal/multi_tile.dmi | state 'closing': 11 delays for 6 frames |
| modular_bluemoon/icons/obj/aesthetics/large_doors/metal/overlays.dmi | state 'lights_opening': 11 delays for 5 frames |
| modular_bluemoon/icons/obj/aesthetics/large_doors/metal/overlays.dmi | state 'lights_closing': 11 delays for 6 frames |
| modular_bluemoon/icons/obj/aesthetics/sauna/sauna_oven.dmi | state 'sauna_oven_on': 4 delays for 3 frames |
| modular_bluemoon/icons/obj/broom.dmi | state 'broomgun_shoot': 4 delays for 3 frames |
| modular_bluemoon/icons/obj/stock_parts.dmi | state 'unilatera_triphasic_scan_module': 5 delays for 4 frames |
| modular_bluemoon/icons/screen/drug_fullscreen.dmi | state 'wake_up1': 9 delays for 8 frames |
| modular_bluemoon/icons/screen/heroin_fullscreen.dmi | state '5': 61 delays for 31 frames |
| modular_bluemoon/icons/turf/mapping/obj/fluff.dmi | state 'ai_node': 7 delays for 6 frames |
| modular_bluemoon/krashly/icons/turf/walls/shuttles/shuttle_doors.dmi | state 'doorc0': 32 delays for 8 frames |
| modular_bluemoon/krashly/icons/turf/walls/shuttles/shuttle_doors.dmi | state 'doorc1': 32 delays for 8 frames |
| modular_citadel/code/modules/eventmaps/Spookystation/iconfile64.dmi | state 'try1': 7 delays for 5 frames |
| modular_citadel/code/modules/eventmaps/Spookystation/iconfile64.dmi | state 'edit2': 7 delays for 5 frames |
| modular_sand/icons/mob/lavaland/Sand.dmi | state 'sand': 9 delays for 6 frames |
| modular_sand/icons/mob/lavaland/sif.dmi | state 'Great_Brown_Wolf_Spin': 7 delays for 2 frames |
| modular_sand/icons/obj/janitor.dmi | state 'cleaneradv': 5 delays for 4 frames |
| modular_sand/icons/obj/machines/cent-tele.dmi | state 'cryopod': 96 delays for 12 frames |
| modular_sand/icons/obj/machines/mining_machines.dmi | state 'overlay-instability-work': 18 delays for 9 frames |
| modular_bluemoon/kovac_shitcode/icons/rus/actions_nri.dmi | plain PNG without DMI metadata: one state "" of the whole image |

## Не прочитаны (0)

Нет.


_Строк с контентом 18+ скрыто: 19 (STARFORGE его не переносит; полные данные — в рабочей папке)._