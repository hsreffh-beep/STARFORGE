# Покрытие предметов BM

_Создано Tools/item_coverage.py. Строгий замер по коду BM: процедуры поведения каждого предмета и его предков._

| | есть | всего | доля |
|---|---|---|---|
| картинка предмета | 13266 | 13266 | 100 % |
| вид в руке (полоска BM; иначе иконка в руке) | 5563 свои + 7703 иконкой | 13266 | 100 % |
| вид на теле (одежда со слотом) | 3186 | 3342 | 95 % |
| своё поведение BM перенесено | 6627 | 8163 | 81 % |

Предметы без своего поведения в BM (только взять, надеть, ударить) в последнюю строку не входят: у них всё уже есть.

## Семейства, чьё поведение ещё не перенесено (по числу предметов)

| семейство BM | предметов | процедуры BM |
|---|---|---|
| `/obj/item/integrated_circuit` | 253 | attack_hand, interact, ui_act, ui_interact |
| `/obj/item/modkit` | 103 | afterattack |
| `/obj/item/dnainjector` | 92 | attack, attack_self |
| `/obj/item/choice_beacon` | 46 | attack_self |
| `/obj/item/ai_module` | 43 | attack_self |
| `/obj/item/nullrod` | 40 | attack_self |
| `/obj/item/electronic_assembly` | 38 | afterattack, attack_self, interact, process, ui_act, ui_interact |
| `/obj/item/autosurgeon` | 31 | attack_self |
| `/obj/item/sign` | 30 | afterattack |
| `/obj/item/export/bottle` | 27 | attack_self |
| `/obj/item/lipstick` | 21 | attack, attack_self |
| `/obj/item/tcg_card` | 20 | attack_hand, attack_self |
| `/obj/item/banner` | 19 | attack_self |
| `/obj/item/firing_pin` | 19 | afterattack |
| `/obj/item/decoration` | 15 | afterattack, attack_hand |
| `/obj/item/clockwork/component` | 14 | attack_self |
| `/obj/item/implant` | 14 | activate |
| `/obj/item/instrument` | 14 | attack_self, interact, process, ui_interact |
| `/obj/item/pinpointer` | 12 | attack_self, process |
| `/obj/item/slimepotion` | 12 | afterattack |
| `/obj/item/clockwork/slab` | 11 | AltClick, attack_self, process, ui_act, ui_interact |
| `/obj/item/guardiancreator` | 11 | attack_self |
| `/obj/item/survivalcapsule` | 11 | attack_self |
| `/obj/item/armorkit` | 10 | afterattack |
| `/obj/item/dualsaber` | 10 | attack, process |
| `/obj/item/paint` | 10 | afterattack |
| `/obj/item/dyespray` | 9 | attack_self, pre_attack |
| `/obj/item/inducer` | 9 | afterattack, attack, attack_obj, attack_self |
| `/obj/item/kinetic_crusher` | 9 | afterattack, attack |
| `/obj/item/nailpolish` | 9 | attack |
| `/obj/item/pipe` | 9 | attack_self |
| `/obj/item/holosign_creator` | 8 | afterattack, attack, attack_self |
| `/obj/item/mecha_ammo` | 8 | attack_self |
| `/obj/item/melee/baseball_bat` | 8 | AltClick, attack, attack_self |
| `/obj/item/melee/blood_magic` | 7 | attack, attack_self |
| `/obj/item/modular_computer` | 7 | AltClick, interact, process, ui_act, ui_interact |
| `/obj/item/restraints/legcuffs/beartrap` | 7 | attack_self |
| `/obj/item/spear` | 7 | AltClick, afterattack |
| `/obj/item/antag_spawner/nuke_ops` | 6 | attack_self |
| `/obj/item/device/cooler` | 6 | afterattack, attack_obj, attack_self, process |
| `/obj/item/laser_pointer` | 6 | afterattack, process |
| `/obj/item/melee/touch_attack` | 6 | afterattack, attack |
| `/obj/item/pneumatic_cannon` | 6 | afterattack, process |
| `/obj/item/computer_hardware/recharger` | 5 | process |
| `/obj/item/electropack` | 5 | ui_act, ui_interact |
| `/obj/item/melee/bokken` | 5 | AltClick, attack_self |
| `/obj/item/melee/sickly_blade` | 5 | afterattack, attack, attack_self |
| `/obj/item/melee/skateboard` | 5 | attack_self |
| `/obj/item/scythe` | 5 | pre_attack |
| `/obj/item/antag_spawner/synd_borg` | 4 | attack_self |
| `/obj/item/areaeditor` | 4 | attack_self |
| `/obj/item/assault_pod` | 4 | attack_self |
| `/obj/item/candle` | 4 | attack_self, process |
| `/obj/item/clockwork/replica_fabricator` | 4 | attack_self, pre_attack |
| `/obj/item/dogborg/sleeper` | 4 | afterattack, attack_self, ui_act, ui_interact |
| `/obj/item/flamethrower` | 4 | AltClick, afterattack, attack_self, process |
| `/obj/item/fuel_rod` | 4 | process |
| `/obj/item/gripper` | 4 | AltClick, CtrlClick, attack_self, pre_attack |
| `/obj/item/hot_potato` | 4 | activate, afterattack, attack_self, process |
| `/obj/item/integrated_circuit_printer` | 4 | attack_self, ui_act, ui_interact |
| `/obj/item/light` | 4 | attack, attack_obj |
| `/obj/item/pool/pool_noodle` | 4 | attack |
| `/obj/item/razor` | 4 | attack |
| `/obj/item/sbeacondrop` | 4 | attack_self |
| `/obj/item/stake` | 4 | afterattack, attack |
| `/atom` | 4 | AltClick, CtrlClick, attack_hand, interact |
| `/obj/item/a_gift` | 3 | attack_self |
| `/obj/item/aicard` | 3 | afterattack, ui_act, ui_interact |
| `/obj/item/borg/cyborghug` | 3 | attack, attack_self |
| `/obj/item/cardpack` | 3 | attack_self |
| `/obj/item/computermath` | 3 | ui_act, ui_interact |
| `/obj/item/ctf` | 3 | process |
| `/obj/item/eldritch_potion` | 3 | attack_self |
| `/obj/item/godstaff` | 3 | afterattack |
| `/obj/item/inteq/uplink` | 3 | AltClick |
| `/obj/item/melee/classic_baton` | 3 | attack |
| `/obj/item/melee/cultblade` | 3 | attack |
| `/obj/item/melee/rapier` | 3 | attack |
| `/obj/item/pet_carrier` | 3 | AltClick, attack, attack_self |
| `/obj/item/pitchfork/demonic` | 3 | attack |
| `/obj/item/pizzabox` | 3 | attack, attack_self, process |
| `/obj/item/shield/riot/tele` | 3 | attack_self |
| `/obj/item/shuttle_route_optimisation` | 3 | attack_obj |
| `/obj/item/slimepotion/slime/sentience` | 3 | attack |
| `/obj/item/soulstone` | 3 | attack, attack_self, pre_attack |
| `/obj/item/station_charter` | 3 | attack_self |
| `/obj/item/surgical_drapes` | 3 | AltClick, attack |
| `/obj/item/surgical_processor` | 3 | afterattack |
| `/obj/item/veilrender` | 3 | attack_self |
| `/obj/item/abductor_machine_beacon` | 2 | attack_self |
| `/obj/item/antag_spawner/slaughter_demon` | 2 | attack_self |
| `/obj/item/antag_spawner/slaver_borg` | 2 | attack_self |
| `/obj/item/aspergillum` | 2 | afterattack, attack_self |
| `/obj/item/borg/lollipop` | 2 | afterattack, attack_self |
| `/obj/item/borg_shapeshifter` | 2 | activate, attack_self, process |
| `/obj/item/cardboard_cutout` | 2 | attack_self |
| `/obj/item/codespeak_manual` | 2 | attack, attack_self |
| `/obj/item/device/traitor_announcer` | 2 | attack_self |
| `/obj/item/dogborg/jaws` | 2 | attack |
| `/obj/item/extendohand` | 2 | attack |
| `/obj/item/fastcodes_guide` | 2 | attack, attack_self |
| `/obj/item/forbidden_book` | 2 | afterattack, ui_act, ui_interact |
| `/obj/item/garrote` | 2 | attack, process |
| `/obj/item/geiger_counter` | 2 | AltClick, afterattack, attack_self, process |
| `/obj/item/greentext` | 2 | process |
| `/obj/item/handmirror` | 2 | attack_self |
| `/obj/item/hierophant_club` | 2 | afterattack |
| `/obj/item/inteq_sledgehammer` | 2 | afterattack, attack, pre_attack |
| `/obj/item/kitchen/fork` | 2 | attack |
| `/obj/item/magicwand` | 2 | AltClick, attack, attack_self, process |
| `/obj/item/melee/sizetool` | 2 | attack, attack_self |
| `/obj/item/mine_bot_upgrade` | 2 | afterattack |
| `/obj/item/nanite_remote` | 2 | AltClick, afterattack, ui_act, ui_interact |
| `/obj/item/necromantic_stone` | 2 | attack |
| `/obj/item/nuclear_challenge` | 2 | attack_self |
| `/obj/item/nuke_core` | 2 | process |
| `/obj/item/paicard` | 2 | attack_self, ui_act, ui_interact |
| `/obj/item/pet_capsule` | 2 | attack_self |
| `/obj/item/picket_sign` | 2 | attack_self |
| `/obj/item/plasmascythe` | 2 | attack |
