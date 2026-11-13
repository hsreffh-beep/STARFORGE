# Покрытие предметов BM

_Создано Tools/item_coverage.py. Строгий замер по коду BM: процедуры поведения каждого предмета и его предков._

| | есть | всего | доля |
|---|---|---|---|
| картинка предмета | 13272 | 13272 | 100 % |
| вид в руке (полоска BM; иначе иконка в руке) | 5566 свои + 7706 иконкой | 13272 | 100 % |
| вид на теле (одежда со слотом) | 2977 | 3126 | 95 % |
| своё поведение BM перенесено | 5786 | 8171 | 70 % |

Предметы без своего поведения в BM (только взять, надеть, ударить) в последнюю строку не входят: у них всё уже есть.

## Семейства, чьё поведение ещё не перенесено (по числу предметов)

| семейство BM | предметов | процедуры BM |
|---|---|---|
| `/obj/item/integrated_circuit` | 253 | attack_hand, interact, ui_act, ui_interact |
| `/obj/item/modkit` | 103 | afterattack |
| `/obj/item/dnainjector` | 92 | attack, attack_self |
| `/obj/item/radio` | 82 | AltClick, CtrlClick, interact, ui_act, ui_interact |
| `/obj/item/book` | 79 | attack_self |
| `/obj/item/bedsheet` | 74 | attack, attack_self |
| `/obj/item/choice_beacon` | 46 | attack_self |
| `/obj/item/ai_module` | 43 | attack_self |
| `/obj/item/nullrod` | 41 | attack_self |
| `/obj/item/reagent_containers` | 39 | AltClick, attack, attack_self, process |
| `/obj/item/electronic_assembly` | 38 | afterattack, attack_self, interact, process, ui_act, ui_interact |
| `/obj/item/autosurgeon` | 31 | attack_self |
| `/obj/item/sign` | 30 | afterattack |
| `/obj/item/implanter` | 28 | attack |
| `/obj/item/export/bottle` | 27 | attack_self |
| `/obj/item/implant` | 27 | activate |
| `/obj/item/assembly` | 24 | activate, attack_self, interact |
| `/obj/item/implantcase` | 23 | attack_self |
| `/obj/item/slimecross/burning` | 23 | attack_self |
| `/obj/item/slimecross/charged` | 23 | attack_self |
| `/obj/item/slimecross/chilling` | 23 | attack_self |
| `/obj/item/slimecross/industrial` | 23 | process |
| `/obj/item/slimecross/prismatic` | 23 | afterattack |
| `/obj/item/slimecross/recurring` | 23 | process |
| `/obj/item/slimecross/regenerative` | 23 | afterattack, pre_attack |
| `/obj/item/slimecross/stabilized` | 23 | process |
| `/obj/item/slime_cookie` | 22 | attack |
| `/obj/item/lipstick` | 21 | attack, attack_self |
| `/obj/item/toy/mecha` | 21 | attack, attack_hand, attack_self |
| `/obj/item/tcg_card` | 20 | attack_hand, attack_self |
| `/obj/item/banner` | 19 | attack_self |
| `/obj/item/firing_pin` | 19 | afterattack |
| `/obj/item/instrument` | 17 | attack_self, interact, process, ui_interact |
| `/obj/item/decoration` | 15 | afterattack, attack_hand |
| `/obj/item/pinpointer` | 15 | attack_self, process |
| `/obj/item/clockwork/component` | 14 | attack_self |
| `/obj/item/toy/prize` | 14 | attack_self |
| `/obj/item/toy/crayon` | 13 | CtrlClick, afterattack, attack, ui_act, ui_interact |
| `/obj/item/slimepotion` | 12 | afterattack |
| `/obj/item/tank` | 12 | process, ui_act, ui_interact |
| `/obj/item/clockwork/slab` | 11 | AltClick, attack_self, process, ui_act, ui_interact |
| `/obj/item/door_remote` | 11 | afterattack, attack_self |
| `/obj/item/gps` | 11 | attack_self |
| `/obj/item/guardiancreator` | 11 | attack_self |
| `/obj/item/hypospray/mkii` | 11 | AltClick, CtrlClick, afterattack, attack, attack_self |
| `/obj/item/survivalcapsule` | 11 | attack_self |
| `/obj/item/armorkit` | 10 | afterattack |
| `/obj/item/camera` | 10 | AltClick, afterattack, attack, attack_self |
| `/obj/item/dualsaber` | 10 | attack, process |
| `/obj/item/paint` | 10 | afterattack |
| `/obj/item/toy/cards/deck` | 10 | AltClick, CtrlClick, afterattack, pre_attack |
| `/obj/item/dyespray` | 9 | attack_self, pre_attack |
| `/obj/item/inducer` | 9 | afterattack, attack, attack_obj, attack_self |
| `/obj/item/kinetic_crusher` | 9 | afterattack, attack |
| `/obj/item/nailpolish` | 9 | attack |
| `/obj/item/pipe` | 9 | attack_self |
| `/obj/item/slimecrossbeaker` | 9 | process |
| `/obj/item/canvas` | 8 | attack_self, ui_act, ui_interact |
| `/obj/item/holosign_creator` | 8 | afterattack, attack, attack_self |
| `/obj/item/mecha_ammo` | 8 | attack_self |
| `/obj/item/melee/baseball_bat` | 8 | AltClick, attack, attack_self |
| `/obj/item/bikehorn` | 7 | attack |
| `/obj/item/melee/blood_magic` | 7 | attack, attack_self |
| `/obj/item/modular_computer` | 7 | AltClick, interact, process, ui_act, ui_interact |
| `/obj/item/restraints/legcuffs/beartrap` | 7 | attack_self |
| `/obj/item/spear` | 7 | AltClick, afterattack |
| `/obj/item/antag_spawner/nuke_ops` | 6 | attack_self |
| `/obj/item/bodybag` | 6 | afterattack, attack_self |
| `/obj/item/device/cooler` | 6 | afterattack, attack_obj, attack_self, process |
| `/obj/item/healthanalyzer` | 6 | AltClick, CtrlClick, attack, attack_self, toggle_mode |
| `/obj/item/laser_pointer` | 6 | afterattack, process |
| `/obj/item/melee/touch_attack` | 6 | afterattack, attack |
| `/obj/item/pneumatic_cannon` | 6 | afterattack, process |
| `/obj/item/card/emag` | 5 | afterattack, attack |
| `/obj/item/computer_hardware/recharger` | 5 | process |
| `/obj/item/electropack` | 5 | ui_act, ui_interact |
| `/obj/item/melee/bokken` | 5 | AltClick, attack_self |
| `/obj/item/melee/sickly_blade` | 5 | afterattack, attack, attack_self |
| `/obj/item/melee/skateboard` | 5 | attack_self |
| `/obj/item/mop` | 5 | afterattack |
| `/obj/item/scythe` | 5 | pre_attack |
| `/obj/item/toy/carvingstone` | 5 | attack, attack_self |
| `/obj/item/toy/talking` | 5 | attack_self |
| `/obj/item/airlock_painter` | 4 | AltClick |
| `/obj/item/antag_spawner/synd_borg` | 4 | attack_self |
| `/obj/item/areaeditor` | 4 | attack_self |
| `/obj/item/assault_pod` | 4 | attack_self |
| `/obj/item/candle` | 4 | attack_self, process |
| `/obj/item/clockwork/replica_fabricator` | 4 | attack_self, pre_attack |
| `/obj/item/construction` | 4 | activate, attack_self |
| `/obj/item/disk/nuclear` | 4 | process |
| `/obj/item/dogborg/sleeper` | 4 | afterattack, attack_self, ui_act, ui_interact |
| `/obj/item/flamethrower` | 4 | AltClick, afterattack, attack_self, process |
| `/obj/item/fuel_rod` | 4 | process |
| `/obj/item/gripper` | 4 | AltClick, CtrlClick, attack_self, pre_attack |
| `/obj/item/hot_potato` | 4 | activate, afterattack, attack_self, process |
| `/obj/item/integrated_circuit_printer` | 4 | attack_self, ui_act, ui_interact |
| `/obj/item/light` | 4 | attack, attack_obj |
| `/obj/item/pool/pool_noodle` | 4 | attack |
| `/obj/item/razor` | 4 | attack |
| `/obj/item/roller` | 4 | afterattack, attack_self |
| `/obj/item/sbeacondrop` | 4 | attack_self |
| `/obj/item/stake` | 4 | afterattack, attack |
| `/obj/item/toy/beach_ball` | 4 | afterattack, attack_self, process |
| `/obj/item/toy/desk` | 4 | AltClick, attack_self |
| `/obj/item/toy/eightball` | 4 | attack_self |
| `/atom` | 4 | AltClick, CtrlClick, attack_hand, interact |
| `/obj/item/a_gift` | 3 | attack_self |
| `/obj/item/aicard` | 3 | afterattack, ui_act, ui_interact |
| `/obj/item/borg/cyborghug` | 3 | attack, attack_self |
| `/obj/item/broom` | 3 | afterattack |
| `/obj/item/buttplug` | 3 | process |
| `/obj/item/cardpack` | 3 | attack_self |
| `/obj/item/computermath` | 3 | ui_act, ui_interact |
| `/obj/item/ctf` | 3 | process |
| `/obj/item/eldritch_potion` | 3 | attack_self |
| `/obj/item/godstaff` | 3 | afterattack |
| `/obj/item/hand_labeler` | 3 | afterattack, attack_self |
| `/obj/item/inteq/uplink` | 3 | AltClick |
| `/obj/item/melee/classic_baton` | 3 | attack |
