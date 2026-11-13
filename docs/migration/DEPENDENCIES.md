# Зависимости

_Создано Tools/migration/migrate.py REPORT, 2026-11-13 18:57. Источник: C:/Users/andre/Documents/GitHub/BlueMoon-Station. Рабочая папка: D:\BM_migration._

| Связь | Итог |
|---|---|
| Типов с иконкой (/obj /mob /turf /area) | 21156 |
| Иконка указывает на несуществующий .dmi | 0 файлов |
| icon_state, которого нет в своём .dmi | 227 |
| .dmi, на которые не ссылается ни один тип и ни один .dm | 412 из 2620 |
| Разных типов на картах / размещений | 10361 / 8519095 |
| Типы на картах, которых нет в коде | 362 |
| Звуки, названные в .dm, но отсутствующие | 27 |
| Иконки, названные в .dm, но отсутствующие | 26 |
| Чертежи с несуществующим build_path | 6 |
| Узлы техдерева ссылаются на несуществующий чертёж | 0 |
| Рецепты крафта с несуществующим результатом | 1 |

## Отсутствующие .dmi (тип → icon) (0)

Нет.

## Отсутствующие звуки (27)

- `growl.ogg`
- `sound/ambience/antag/creepalert.ogg`
- `sound/ambience/aurora_caelus_short.ogg`
- `sound/effects/alert.ogg`
- `sound/machines/gravgen/gravgen_mid1.ogg`
- `sound/machines/gravgen/gravgen_mid2.ogg`
- `sound/machines/gravgen/gravgen_mid3.ogg`
- `sound/machines/gravgen/gravgen_mid4.ogg`
- `sound/machines/pda_button1.ogg`
- `sound/machines/roulettejackpot.ogg`
- `sound/machines/slowclap.ogg`
- `sound/machines/tcomms/tcomms_mid1.ogg`
- `sound/machines/tcomms/tcomms_mid2.ogg`
- `sound/machines/tcomms/tcomms_mid3.ogg`
- `sound/machines/tcomms/tcomms_mid4.ogg`
- `sound/machines/tcomms/tcomms_mid5.ogg`
- `sound/machines/tcomms/tcomms_mid6.ogg`
- `sound/machines/tcomms/tcomms_mid7.ogg`
- `sound/misc/ghosty_wind.ogg`
- `sound/voice/human/laugh_male.ogg`
- `sound/voice/human/laugh_nonbinary.ogg`
- `sound/voice/human/laugh_object.ogg`
- `sound/weapons/gun/general/dry_fire.ogg`
- `sound1.ogg`
- `sound2.ogg`
- `sound3.ogg`
- `synthesizer/e2.ogg`

## Отсутствующие иконки (.dm) (26)

- `_flat_demoIcons2.dmi`
- `icon_file.dmi`
- `iconfile.dmi`
- `icons/hud/radial.dmi`
- `icons/hud/screen_bci.dmi`
- `icons/hud/screen_gen.dmi`
- `icons/inventory/suit/mob_teshari.dmi`
- `icons/mob/carp.dmi`
- `icons/obj/machines/bci_implanter.dmi`
- `icons/obj/machines/scangate.dmi`
- `icons/obj/wiremod.dmi`
- `icons/obj/wiremod_fab.dmi`
- `icons/path_to/an_icon.dmi`
- `modular_nostra/icons/obj/flora/plants.dmi`
- `modular_sand/icons/effects/160x160.dmi`
- `modular_sand/icons/effects/224x224.dmi`
- `modular_sand/icons/effects/288x288.dmi`
- `modular_sand/icons/effects/352x352.dmi`
- `modular_sand/icons/effects/96x96.dmi`
- `modular_sand/icons/obj/singularity.dmi`
- `old_or_unused.dmi`
- `smooth_wall.dmi`
- `the_boring_skin.dmi`
- `very_cool_icon.dmi`
- `white/valtos/icons/lefthand.dmi`
- `white/valtos/icons/righthand.dmi`

## Типы на картах без определения в коде (362)

- `/area/awaymission/challenge`
- `/area/medical/medbay`
- `/area/ruin/space/bluemoon`
- `/mob/living/simple_animal/hostile/asteroid/basilisk/watcher/random`
- `/mob/living/simple_animal/hostile/asteroid/goliath/beast/random`
- `/mob/living/simple_animal/hostile/megafauna/blood_drunk_miner/hunter`
- `/mob/living/simple_animal/hostile/syndicate/melee/space/anthro`
- `/mob/living/simple_animal/hostile/syndicate/ranged/shotgun/space/stormtrooper/anthro`
- `/mob/living/simple_animal/hostile/syndicate/ranged/space/anthro`
- `/mob/living/simple_animal/pet/dog/corgi/chef`
- `/mob/living/simple_animal/pet/dog/corgi/seccie`
- `/mob/living/simple_animal/slime/random`
- `/obj/docking_port/mobile/emergency/shuttle_build`
- `/obj/effect/decal/cleanable/robot_debris/gib`
- `/obj/effect/holodeck_effect/sparks`
- `/obj/effect/mapping_helpers/airlock/access/all/command/captain`
- `/obj/effect/mapping_helpers/airlock/access/all/command/gateway`
- `/obj/effect/mapping_helpers/airlock/access/all/command/general`
- `/obj/effect/mapping_helpers/airlock/access/all/command/hop`
- `/obj/effect/mapping_helpers/airlock/access/all/command/teleporter`
- `/obj/effect/mapping_helpers/airlock/access/all/engineering/atmos`
- `/obj/effect/mapping_helpers/airlock/access/all/engineering/general`
- `/obj/effect/mapping_helpers/airlock/access/all/engineering/tech_storage`
- `/obj/effect/mapping_helpers/airlock/access/all/medical/chemistry`
- `/obj/effect/mapping_helpers/airlock/access/all/medical/general`
- `/obj/effect/mapping_helpers/airlock/access/all/medical/morgue`
- `/obj/effect/mapping_helpers/airlock/access/all/medical/psychology`
- `/obj/effect/mapping_helpers/airlock/access/all/medical/surgery`
- `/obj/effect/mapping_helpers/airlock/access/all/medical/virology`
- `/obj/effect/mapping_helpers/airlock/access/all/science/general`
- `/obj/effect/mapping_helpers/airlock/access/all/science/genetics`
- `/obj/effect/mapping_helpers/airlock/access/all/science/rd`
- `/obj/effect/mapping_helpers/airlock/access/all/science/robotics`
- `/obj/effect/mapping_helpers/airlock/access/all/security/armory`
- `/obj/effect/mapping_helpers/airlock/access/all/security/brig`
- `/obj/effect/mapping_helpers/airlock/access/all/security/general`
- `/obj/effect/mapping_helpers/airlock/access/all/security/hos`
- `/obj/effect/mapping_helpers/airlock/access/all/service/bar`
- `/obj/effect/mapping_helpers/airlock/access/all/service/hydroponics`
- `/obj/effect/mapping_helpers/airlock/access/all/service/janitor`
- `/obj/effect/mapping_helpers/airlock/access/all/service/kitchen`
- `/obj/effect/mapping_helpers/airlock/access/all/service/theatre`
- `/obj/effect/mapping_helpers/airlock/access/all/supply/general`
- `/obj/effect/mapping_helpers/airlock/access/all/supply/mining`
- `/obj/effect/mapping_helpers/airlock/access/all/supply/qm`
- `/obj/effect/mapping_helpers/airlock/access/all/supply/shipping`
- `/obj/effect/mapping_helpers/airlock/access/all/syndicate/general`
- `/obj/effect/mapping_helpers/airlock/access/any/command/ai_upload`
- `/obj/effect/mapping_helpers/airlock/access/any/command/captain`
- `/obj/effect/mapping_helpers/airlock/access/any/command/general`
- `/obj/effect/mapping_helpers/airlock/access/any/command/minisat`
- `/obj/effect/mapping_helpers/airlock/access/any/engineering/general`
- `/obj/effect/mapping_helpers/airlock/access/any/engineering/tcoms`
- `/obj/effect/mapping_helpers/airlock/access/any/medical/chemistry`
- `/obj/effect/mapping_helpers/airlock/access/any/medical/cmo`
- `/obj/effect/mapping_helpers/airlock/access/any/medical/general`
- `/obj/effect/mapping_helpers/airlock/access/any/medical/morgue`
- `/obj/effect/mapping_helpers/airlock/access/any/medical/surgery`
- `/obj/effect/mapping_helpers/airlock/access/any/medical/virology`
- `/obj/effect/mapping_helpers/airlock/access/any/science/general`
- `/obj/effect/mapping_helpers/airlock/access/any/science/ordnance`
- `/obj/effect/mapping_helpers/airlock/access/any/science/ordnance_storage`
- `/obj/effect/mapping_helpers/airlock/access/any/science/rd`
- `/obj/effect/mapping_helpers/airlock/access/any/science/research`
- `/obj/effect/mapping_helpers/airlock/access/any/science/xenobio`
- `/obj/effect/mapping_helpers/airlock/access/any/security/brig`
- `/obj/effect/mapping_helpers/airlock/access/any/service/bar`
- `/obj/effect/mapping_helpers/airlock/access/any/service/hydroponics`
- `/obj/effect/mapping_helpers/airlock/access/any/service/janitor`
- `/obj/effect/mapping_helpers/airlock/access/any/service/kitchen`
- `/obj/effect/mapping_helpers/airlock/access/any/supply/general`
- `/obj/effect/mapping_helpers/airlock/access/any/supply/mining`
- `/obj/effect/mapping_helpers/network_builder/atmos_pipe/cyan/visible`
- `/obj/effect/mapping_helpers/network_builder/atmos_pipe/green/visible`
- `/obj/effect/mapping_helpers/network_builder/atmos_pipe/orange/visible/layer1`
- `/obj/effect/mapping_helpers/network_builder/atmos_pipe/scrubbers/hidden`
- `/obj/effect/mapping_helpers/network_builder/atmos_pipe/scrubbers/hidden/layer3`
- `/obj/effect/mapping_helpers/network_builder/atmos_pipe/scrubbers/visible`
- `/obj/effect/mapping_helpers/network_builder/atmos_pipe/supply/hidden`
- `/obj/effect/mapping_helpers/network_builder/atmos_pipe/supply/hidden/layer1`
- `/obj/effect/mapping_helpers/network_builder/atmos_pipe/supply/visible`
- `/obj/effect/mapping_helpers/network_builder/atmos_pipe/yellow/visible`
- `/obj/effect/mob_spawn/human/corpse/damaged/legioninfested`
- `/obj/effect/mob_spawn/human/corpse/nanotrasen`
- `/obj/effect/mob_spawn/human/syndicatesoldier`
- `/obj/effect/spawner/lootdrop/random`
- `/obj/effect/turf_decal/box/yellow`
- `/obj/effect/turf_decal/stripes`
- `/obj/effect/turf_decal/stripes/yellow`
- `/obj/item/borg/upgrade/defib`
- `/obj/item/circuitboard/computer/arcade`
- `/obj/item/circuitboard/mecha/ripley`
- `/obj/item/clothing/accessory/pocketprotector/cosmetology`
- `/obj/item/clothing/glasses/hud/health/prescription`
- `/obj/item/clothing/gloves/chameleon/broken`
- `/obj/item/clothing/head/wig/random`
- `/obj/item/clothing/mask/chameleon/broken`
- `/obj/item/clothing/mask/gas/explorer/folded`
- `/obj/item/clothing/shoes/chameleon/noslip/broken`
- `/obj/item/clothing/under/rank/captain/utility`
- `/obj/item/disk/design_disk/adv/ammo`
- `/obj/item/folder/syndicate/mining`
- `/obj/item/gun/ballistic/shotgun/automatic`
- `/obj/item/gun/ballistic/shotgun/doublebarrel`
- `/obj/item/holo/esword/green`
- `/obj/item/holo/esword/red`
- `/obj/item/laser_pointer/upgraded`
- `/obj/item/melee/transforming/energy/sword/saber/green`
- `/obj/item/melee/transforming/energy/sword/saber/red`
- `/obj/item/modular_computer/laptop/preset`
- `/obj/item/modular_computer/pda/chameleon/broken`
- `/obj/item/modular_computer/pda/chameleon/syndicate`
- `/obj/item/modular_computer/tablet/preset/advanced/command`
- `/obj/item/paper/crumpled/bloody/fluff`
- `/obj/item/paper/fluff`
- `/obj/item/paper/fluff/awaymissions/wildwest`
- `/obj/item/paper/fluff/jobs`
- `/obj/item/paper/fluff/ruins/elephant_graveyard`
- `/obj/item/paper/fluff/traid_ship/old`
- `/obj/item/pen/sleepy`
- `/obj/item/pizzabox/bomb`
- `/obj/item/pizzabox/margherita`
- `/obj/item/pizzabox/meat`
- `/obj/item/pizzabox/mushroom`
- `/obj/item/pizzabox/pineapple`
- `/obj/item/pizzabox/vegetable`
- `/obj/item/queen_bee/bought`
- `/obj/item/rcl/pre_loaded`
- `/obj/item/reagent_containers/spray/pepper/empty`
- `/obj/item/robot_suit/prebuilt`
- `/obj/item/stack/wrapping_paper/xmas`
- `/obj/item/storage/backpack/duffelbag/mining`
- `/obj/item/storage/backpack/duffelbag/syndie/c4`
- `/obj/item/storage/backpack/duffelbag/syndie/inteq/c4`
- `/obj/item/storage/backpack/duffelbag/syndie/x4`
- `/obj/item/storage/backpack/guitarbag/loaded`
- `/obj/item/storage/backpack/old`
- `/obj/item/storage/backpack/satchel/leather/withwallet`
- `/obj/item/storage/bag/money/c5000`
- `/obj/item/storage/bag/money/vault`
- `/obj/item/storage/belt/medolier/full`
- `/obj/item/storage/belt/military/abductor/full`
- `/obj/item/storage/belt/military/assault/hecu/black/blackops`
- `/obj/item/storage/belt/security/full`
- `/obj/item/storage/belt/utility/atmostech`
- `/obj/item/storage/belt/utility/chief/full`
- `/obj/item/storage/belt/utility/full`
- `/obj/item/storage/belt/utility/full/engi`
- `/obj/item/storage/belt/xenoarch/full`
- `/obj/item/storage/box/hug/medical`
- `/obj/item/storage/box/hug/reverse_revolver`
- `/obj/item/storage/box/lights/bulbs`
- `/obj/item/storage/box/stockparts`
- `/obj/item/storage/box/syndie_kit/mimery`
- `/obj/item/storage/garment_case/captain`
- `/obj/item/storage/pill_bottle/floorpill/full`
- `/obj/item/storage/toolbox/brass/prefilled`
- `/obj/item/storage/toolbox/inteq/cooler`
- `/obj/item/tank/internals/emergency_nitrogen/empty`
- `/obj/item/tank/internals/emergency_oxygen/empty`
- `/obj/item/tank/internals/emergency_oxygen/engi/empty`
- `/obj/item/tank/internals/oxygen/empty`
- `/obj/item/tank/internals/plasma/empty`
- `/obj/item/tank/internals/plasma/full`
- `/obj/item/tank/internals/plasmaman/belt/empty`
- `/obj/item/tank/internals/plasmaman/belt/full`
- `/obj/item/tank/internals/plasmaman/full`
- `/obj/item/tcgcard_binder/full`
- `/obj/machinery/atmospherics/components/binary/pump/off/general/hidden/layer1`
- `/obj/machinery/atmospherics/components/binary/pump/off/general/hidden/layer3`
- `/obj/machinery/atmospherics/components/binary/pump/on/general/visible/layer1`
- `/obj/machinery/atmospherics/components/binary/pump/on/general/visible/layer3`
- `/obj/machinery/atmospherics/pipe/manifold/brown/hidden`
- `/obj/machinery/atmospherics/pipe/manifold/brown/visible`
- `/obj/machinery/atmospherics/pipe/manifold/cyan/hidden`
- `/obj/machinery/atmospherics/pipe/manifold/cyan/hidden/layer1`
- `/obj/machinery/atmospherics/pipe/manifold/cyan/visible`
- `/obj/machinery/atmospherics/pipe/manifold/dark`
- `/obj/machinery/atmospherics/pipe/manifold/dark/hidden`
- `/obj/machinery/atmospherics/pipe/manifold/dark/visible`
- `/obj/machinery/atmospherics/pipe/manifold/general`
- `/obj/machinery/atmospherics/pipe/manifold/general/hidden`
- `/obj/machinery/atmospherics/pipe/manifold/general/hidden/layer3`
- `/obj/machinery/atmospherics/pipe/manifold/general/visible`
- `/obj/machinery/atmospherics/pipe/manifold/general/visible/layer1`
- `/obj/machinery/atmospherics/pipe/manifold/general/visible/layer3`
- `/obj/machinery/atmospherics/pipe/manifold/green/hidden`
- `/obj/machinery/atmospherics/pipe/manifold/green/visible`
- `/obj/machinery/atmospherics/pipe/manifold/orange`
- `/obj/machinery/atmospherics/pipe/manifold/orange/hidden`
- `/obj/machinery/atmospherics/pipe/manifold/orange/hidden/layer1`
- `/obj/machinery/atmospherics/pipe/manifold/orange/visible`
- `/obj/machinery/atmospherics/pipe/manifold/purple`
- `/obj/machinery/atmospherics/pipe/manifold/purple/hidden`
- `/obj/machinery/atmospherics/pipe/manifold/purple/visible`
- `/obj/machinery/atmospherics/pipe/manifold/scrubbers/hidden`
- `/obj/machinery/atmospherics/pipe/manifold/scrubbers/hidden/layer1`
- `/obj/machinery/atmospherics/pipe/manifold/scrubbers/hidden/layer3`
- `/obj/machinery/atmospherics/pipe/manifold/scrubbers/visible`
- `/obj/machinery/atmospherics/pipe/manifold/scrubbers/visible/layer3`

## Чертежи: build_path не найден (6)

- `/obj/item/reagent_containers/spray/pepper/empty`
- `/obj/item/tank/internals/emergency_oxygen/empty`
- `/obj/item/tank/internals/emergency_oxygen/engi/empty`
- `/obj/item/tank/internals/oxygen/empty`
- `/obj/item/tank/internals/plasma/empty`
- `/obj/item/tank/internals/plasmaman/belt/empty`

## Техдерево: чертёж не найден (0)

Нет.

## Крафт: результат не найден (1)

- `/obj/item/tank/internals/emergency_oxygen/double/empty`

## Отсутствующие состояния по файлам

- `icons/Xeno/Effects.dmi`: `weednode`, `weeds`
- `icons/Xeno/castes/queen.dmi`: `alien_s`
- `icons/effects/alphacolors.dmi`: `white`
- `icons/effects/beam_splash.dmi`: `beam_splash_l`
- `icons/effects/bubblegum.dmi`: `nothing`
- `icons/effects/clockwork_effects.dmi`: `geisbinding`, `geisbinding_top`
- `icons/effects/cult_effects.dmi`: `nothing`
- `icons/effects/effects.dmi`: ``, `corpseengineer`, `corpsescientist`, `cursehand`
- `icons/effects/effects_rcd.dmi`: ``
- `icons/effects/landmarks_static.dmi`: `dice_bag`, `portal_exit`, `random_tanks`
- `icons/effects/mapping_helpers.dmi`: `airlocknoteplacer`, `bdayhelper`, `component`, `iansbdayhelper`, `iansnewyrshelper`, `trait`
- `icons/effects/ore_visuals.dmi`: `nothing`
- `icons/effects/turf_fire.dmi`: `fire_small`
- `icons/mecha/mecha.dmi`: `fuckyou`
- `icons/mecha/mecha_equipment.dmi`: `mecha_disabler`, `mecha_weapon_bay`
- `icons/mob/Easter.dmi`: `b_rabbit`
- `icons/mob/actions/actions_clockcult.dmi`: `eminence`
- `icons/mob/aibots.dmi`: `firebot`
- `icons/mob/alien.dmi`: `alien_medal`
- `icons/mob/animal.dmi`: `hole`, `nothing`
- `icons/mob/bees.dmi`: ``
- `icons/mob/human.dmi`: `caucasian_m`
- `icons/mob/landmarks.dmi`: `hangover_spawn`, `hangover_spawn_closet`
- `icons/mob/mob.dmi`: `nothing`
- `icons/mob/monkey.dmi`: ``
- `icons/mob/robot_items.dmi`: `material`
- `icons/mob/robots.dmi`: `mekainteq`
- `icons/mob/swarmer.dmi`: `nothing`
- `icons/obj/2x2.dmi`: `multiduct`
- `icons/obj/ammo.dmi`: `bountyshell`, `chronobolt`, `enforcer`, `hard_hook`, `hook`, `kaijubox`, `tentacle_end`
- `icons/obj/assemblies/new_assemblies.dmi`: ``
- `icons/obj/atmos.dmi`: `proto`
- `icons/obj/atmospherics/components/binary_devices.dmi`: `volpump_on_map`
- `icons/obj/atmospherics/components/trinary_devices.dmi`: `mixer_on_f_map-3`
- `icons/obj/atmospherics/components/unary_devices.dmi`: `map_vent-3`
- `icons/obj/bureaucracy.dmi`: `scrap_mud`
- `icons/obj/bus.dmi`: `minibar`
- `icons/obj/chemical.dmi`: `bandaid`, `blob`
- `icons/obj/closet.dmi`: `ecase`
- `icons/obj/clothing/cloaks.dmi`: `sencloak`
- `icons/obj/clothing/glasses.dmi`: `circle_glasses`
- `icons/obj/clothing/gloves.dmi`: `maagloves`
- `icons/obj/clothing/hats.dmi`: `bee`, `beekeeper_hat`, `blueshieldhelm`, `christmashoodrg`, `cowboyhat_poly`, `hardsuit0-fire`, `hardsuit0-knight_cydonia`, `hasturhood`, `hood_bar`, `hood_christmas`, `hood_christmas_green`, `hood_syndie`, `jester_hat2`, `paper`, `policecap_families` …
- `icons/obj/clothing/masks.dmi`: `cowmask`, `death_commando_mask`
- `icons/obj/clothing/suits.dmi`: `blueshieldcoat`, `hastur`, `lingarmor`, `thermal`, `undershirt`
- `icons/obj/clothing/uniforms.dmi`: `russian_green_uniform`, `spacepolice_families`
- `icons/obj/computer.dmi`: `laptop-open`
- `icons/obj/custom.dmi`: `coin`
- `icons/obj/device.dmi`: `shield`
- `icons/obj/doors/doorint.dmi`: `door1`
- `icons/obj/drinks.dmi`: `tea_cup`
- `icons/obj/eldritch.dmi`: `trap`
- `icons/obj/food/containers.dmi`: `condi_chocolate`
- `icons/obj/food/donut.dmi`: `jelly_choc`
- `icons/obj/food/food.dmi`: `goliathcalamari`
- `icons/obj/food/snowcones.dmi`: `pwrgame_sc`
- `icons/obj/gang/tags.dmi`: `rune1`
- `icons/obj/glassworks.dmi`: `laser_case`
- `icons/obj/grenade.dmi`: `grenade`
- `icons/obj/guns/projectile.dmi`: `ashenbow`, `bow`, `pipebow`
- `icons/obj/hand_of_god_structures.dmi`: `minibar`
- `icons/obj/hydroponics/harvest.dmi`: `holymelon`
- `icons/obj/implants.dmi`: `auth`, `generic`
- `icons/obj/items_and_weapons.dmi`: ``, `implanter1`, `strangepresent`, `tonguespike`, `tonguespikechem`
- `icons/obj/items_cyborg.dmi`: `claymore_cyborg`, `knife`
- `icons/obj/janitor.dmi`: `plate1`
- `icons/obj/lavaland/ash_flora.dmi`: `cactus`, `l_mushroom`, `r_mushroom`, `s_mushroom`, `t_mushroom`
- `icons/obj/lavaland/cannon.dmi`: `orbital_cannon1`
- `icons/obj/library.dmi`: `tailers_art1`
- `icons/obj/lighting.dmi`: `glowcap`, `glowshroom`
- `icons/obj/machines/gateway.dmi`: `toffcenter`
- `icons/obj/machines/particle_accelerator.dmi`: `none`
- `icons/obj/magic_terror.dmi`: `singularity_s1`
- `icons/obj/narsie.dmi`: `singularity_s1`
- `icons/obj/objects.dmi`: `tank_stationairy`, `water_stationairy`
- `icons/obj/pda_alt.dmi`: `pda-syndicate`
- `icons/obj/projectiles.dmi`: ``, `84mm-heap`, `candy_corn`, `magjectile-toy`, `missile_broken`, `nothing`
- `icons/obj/projectiles_impact.dmi`: `nothing`
- `icons/obj/projectiles_muzzle.dmi`: `muzzle_laser_blue`, `nothing`
- `icons/obj/projectiles_tracer.dmi`: `nothing`
- `icons/obj/smooth_structures/reinforced_girder.dmi`: `reinforced`
- `icons/obj/smooth_structures/table_greyscale.dmi`: `table`
- `icons/obj/stack_objects.dmi`: `sheet-wax`
- `icons/obj/statue.dmi`: ``
- `icons/obj/structures_spawners.dmi`: `shrwindow_spawner`, `shwindow_spawner`
- `icons/obj/supplypods.dmi`: `pod_engineglow`
- `icons/obj/surgery.dmi`: `anus`, `electrotongue`, `xgibmid2`
- `icons/obj/toys/balloons.dmi`: ``, `disintegrate`, `fleshtostone`, `necrohand`, `zapper`
- `icons/obj/vehicles.dmi`: `fuckyou`
- `icons/obj/vending_restock.dmi`: `refill_soviet`
- `icons/obj/wallcloset.dmi`: `generic`
- `icons/turf/areas.dmi`: `Bridge`, `Sleep`, `Syndicate Elite Squad`, `auxstorage`, `emergencystorage`, `maintbar`, `medresearch`, `solarsS`
- `icons/turf/decals.dmi`: `snowyfloor`
- `icons/turf/floors.dmi`: `asteroidplating`
- `icons/turf/floors/carpet_monochrome.dmi`: `tile-carpet-monochrome`
- `icons/turf/floors/ice_turf.dmi`: `ice_turf-0`
- `icons/turf/mining.dmi`: `icerock_Gibtonite`
- `icons/turf/space.dmi`: `transparent`
- `icons/turf/walls/icerock_wall.dmi`: `icerock`
- `icons/turf/walls/materialwall.dmi`: `wall`
- `icons/turf/walls/wall.dmi`: ``
- `modular_bluemoon/Ren/Icons/Mob/Mobs.dmi`: `skeleton`
- `modular_bluemoon/Ren/Icons/Obj/Guns.dmi`: `m240`, `mag-aa`, `mag-aa-small`
- `modular_bluemoon/Ren/Icons/Obj/decale.dmi`: `ftu_display`
- `modular_bluemoon/Ren/Icons/Obj/misc.dmi`: `nothing`
- `modular_bluemoon/fluffs/code/modules/catcrin/icons/weapons/icons/csfrontline.dmi`: `csfrontline`
- `modular_bluemoon/fluffs/icons/obj/clothing/head.dmi`: `hos_beret_white`, `top_hat`
- `modular_bluemoon/fluffs/icons/obj/clothing/under.dmi`: `poly_maniac`
- `modular_bluemoon/fluffs/icons/obj/guns.dmi`: `enforcer`
- `modular_bluemoon/icons/mob/clothing/underwear.dmi`: `socks`
- `modular_bluemoon/icons/obj/clothing/hats.dmi`: `top_hat`
- `modular_bluemoon/icons/obj/clothing/modsuit/mod_clothing.dmi`: `boots`, `chestplate`, `gauntlets`, `helmet`
- `modular_bluemoon/icons/obj/clothing/modsuit/mod_construction.dmi`: `standard-control`
- `modular_bluemoon/icons/obj/clothing/poly_cape.dmi`: `poly_cape`
- `modular_bluemoon/icons/obj/effect/projectiles/effect.dmi`: `impact_bullet`
- `modular_bluemoon/icons/obj/permits.dmi`: `permit`
- `modular_bluemoon/icons/obj/statue.dmi`: ``
- `modular_bluemoon/icons/obj/statue_big.dmi`: ``
- `modular_bluemoon/icons/obj/toys/love_cards.dmi`: `deck_nanotrasen_full`
- `modular_bluemoon/icons/turf/floors/beach.dmi`: `plating`
- `modular_bluemoon/icons/turf/lifeweb_no_smooth_floors.dmi`: `coding_by_sanecman`
- `modular_bluemoon/krashly/icons/obj/structures.dmi`: `protolathe`
- `modular_bluemoon/modular_skyrat/modules/space_vines/icons/items_and_weapons.dmi`: `scythe0`
- `modular_citadel/code/modules/eventmaps/Spookystation/areas.dmi`: `unknown`
- `modular_citadel/code/modules/festive/red_brick_wall.dmi`: `redrock`
- `modular_citadel/icons/obj/guns/cit_guns.dmi`: `9x19pS`, `flechettemag`, `shreddermag`, `toy9magazine`
- `modular_sand/icons/obj/clothing/uniforms.dmi`: `cog`, `cog_skirt`
- `modular_sand/icons/turf/areas.dmi`: `ship_maint`

Полный список — `deps/dependencies.json`; тип → (icon, icon_state) — `deps/icon_of.json`.


_Строк с контентом 18+ скрыто: 8 (STARFORGE его не переносит; полные данные — в рабочей папке)._