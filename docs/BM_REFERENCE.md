# Справочник: как устроены BlueMoon, Barotrauma, RimWorld и Factorio

Собрано чтением исходников (BlueMoon — DM, через `Tools/dm_types.py` и grep; Barotrauma — декомпиляция `Barotrauma.dll` ilspycmd во временную папку вне репозитория; RimWorld — XML-дефы; Factorio — локаль `core.cfg`). Код STARFORGE при этом не менялся.
Список эмоутов, взаимодействий и семейств объектов — в `docs/BM_INVENTORY.md`.

Взрослый контент BM (ERP-эмоуты, 120 из 146 взаимодействий меню, 68 полей «внешности» и 27 полей «контента» в редакторе) здесь только посчитан: в STARFORGE он не переносится.

## 1. BlueMoon: клики (code/_onclick/click.dm, `/mob/proc/ClickOn`)

Порядок разбора модификаторов — первый подошедший выигрывает:

- Shift+СКМ → `ShiftMiddleClickOn` → **указать** (pointed, стрелка над объектом).
- Ctrl+Shift+ЛКМ → `CtrlShiftClick` (у людей пусто, у ИИ — свои действия).
- СКМ → **сменить руку**; Ctrl+СКМ — админам метка (tag) объекта, остальным как Ctrl+клик.
- Shift+ЛКМ (в боевом режиме Shift+ПКМ) → **осмотреть** (examinate).
- Alt+клик → `AltClick`: по умолчанию **список содержимого клетки** (вкладка), у объектов — альтернативное действие (227 обработчиков: открыть хранилище, закатать рукава, вытащить батарею, режим оружия и т. п.).
- Ctrl+ПКМ → **положить предмет из руки точно в точку курсора** (pixel_x/y по клику, ±16 px); пустой рукой — повернуть предмет на 15°.
- Ctrl+ЛКМ → **тащить** (pulled); по человеку — граб через `species.grab`.
- ПКМ → `RightClickOn` — копия ClickOn для правой кнопки (в BM-форке ПКМ даёт действия, а не контекстное меню).

Дальше обычный клик: нельзя, если без сознания; поворот к цели; кулдаун действия (CLICK_CD_MELEE = 8 тиков, CLICK_CD_RANGE = 4, в наручниках CLICK_CD_HANDCUFFED); объект перекрыт сверху (PREVENT_CLICK_UNDER) — клик не проходит; в наручниках — `RestrainedClickOn`; режим броска — бросить; клик по предмету в своей руке — `attack_self` (это и есть Z).
Досягаемость: себя, свою клетку и инвентарь — всегда; остальное — `CanReach` (соседняя клетка или вглубь контейнеров на INVENTORY_DEPTH уровней). Достижимо: с предметом → `melee_attack_chain`, без — `UnarmedAttack` по интенту. Недостижимо: `ranged_attack_chain` (оружие стреляет) или `RangedAttack`.

`melee_attack_chain`: 1) `tool_act` по `tool_behaviour` (отвёртка/ключ/лом/сварка/кусачки/мультитул/анализатор) — если обработано, дальше не идёт; 2) `pre_attack`; 3) `target.attackby`; 4) `afterattack`.
Сколько типов реагирует на инструменты: ключ 92, отвёртка 78, лом 55, мультитул 43, сварка 34, кусачки 24, анализатор 8. Других обработчиков: attackby 909, attack_self 626, examine 687, AltClick 227, CtrlClick 41, ui_interact (TGUI-окна) 291, emag_act 115, MouseDrop_T 42, Bumped 43.

### Перетаскивание (MouseDrop / MouseDrop_T)

- Человека на стул/кровать (`/atom/movable/MouseDrop_T` → `mouse_buckle_handling` → `user_buckle_mob`): пристегнуть, если `can_buckle`.
- **Себя на соседнюю клетку лёжа** (`/turf/open/MouseDrop_T`): переползти, do_after = max(1 c, стамина×0.5).
- Человека на себя (`/mob/living/carbon/human/MouseDrop_T`): нужен **агрессивный граб** и **интент «захват»** → fireman carry (цель лежит или лёгкая); с поясом belly_riding — другой вид переноски.
- **Себя на того, кто держит вас агрессивным грабом** → piggyback (на закорках, цель в сознании).
- Тела в: слипер, криокапсулу, ДНК-сканер, мусоропровод, шкаф/ящик, стасис/имплант-кресло, морг/крематорий (tray), SSU (костюм), фотокопир, транзитную трубу, капсулу криосна, машину/под, МУЛ-бота, стеллаж (предметы).

**Расхождение со STARFORGE v0.12:** у нас на плечи берут при захвате 2 раза в любом интенте — в BM нужен интент «захват». Нет piggyback, нет переползания лёжа, нет затаскивания тел в слиперы, мусоропровод, шкафы, морг.

## 2. BlueMoon: кейбинды по умолчанию (`/datum/keybinding/*`, 87)

| категория | действие | клавиши | что делает |
|---|---|---|---|
| admin | Aghost | F5 | Go ghost |
| admin | Admin say | F3 | Talk with other admins. |
| admin | Deadmin | Unbound | Shed your admin powers |
| admin | deadsay | F10 | Allows you to send a message to dead chat |
| admin | Admin invisibility | F8 | Toggles ghost-like invisibility (Don't abuse this) |
| admin | Player Panel New | F6 | Opens up the new player panel |
| admin | Readmin | Unbound | Regain your admin powers |
| admin | Stealth mode | CtrlF8 | Enters stealth mode |
| admin | Toggle Buildmode Self | F7 | Toggles buildmode |
| admin | View Tags | F9 | Open the View-Tags menu |
| carbon | Give item | CtrlG | Give the item you're currently holding |
| carbon | Select disarm intent | 2 |  |
| carbon | Select grab intent | 3 |  |
| carbon | Select harm intent | 4 |  |
| carbon | Select help intent | 1 |  |
| carbon | Show your held item | ShiftG |  |
| carbon | Toggle throw mode | R, Southwest | Toggle throwing the current item or not. |
| client | Admin Help | F1 | Ask an admin for help. |
| client | Fullscreen | F11 | Разворачивает игру на весь экран, либо сворачивает обратно в нормальное положение. |
| client | Minimal HUD | F12 | Hide most HUD features |
| client | Screenshot | F2 | Take a screenshot. |
| combat | Block (Hold) | Northwest, F | Hold down to actively block with your currently in-hand object. |
| combat | Block (Toggle) | Unbound | Toggles active blocking system using currenet in hand object, or any found object if appli |
| combat | Parry | Insert, G | Press to initiate a parry sequence with your currently in-hand object. |
| combat | Toggle combat mode | C | Toggles whether or not you're in combat mode. |
| communication | Set Activity | ShiftM |  |
| communication | Local Out of Character chat | L |  |
| communication | Me (emote) | CtrlM |  |
| communication | Me (emote) with Typing Indicator | M |  |
| communication | Out Of Character Say (OOC) | O |  |
| communication | IC Say | CtrlT |  |
| communication | Say with Typing Indicator | T |  |
| communication | Subtle Emote | Ctrl5 |  |
| communication | Subtle Emote (with indicator) | 5 |  |
| communication | Subtler Anti-Ghost Emote | 6 |  |
| communication | Subtler Anti-Ghost Emote (with indicator) | Unbound |  |
| communication | Subtler Target Emote | Unbound |  |
| communication | Subtler Target Emote (with indicator) | Unbound |  |
| communication | Whisper | CtrlY |  |
| communication | Whisper with Typing Indicator | Y |  |
| human | Bag equip | ShiftB | Put held thing in backpack or take out most recent thing from backpack |
| human | Quick left pocket | Unbound | Put held thing in left pocket or take the item from it |
| human | Quick right pocket | Unbound | Put held thing in right pocket or take the item from it |
| human | Quick suit storage | ShiftQ | Put held thing in suit storage or take the item from it |
| human | Quick equip belt | ShiftE | Put held thing in belt or take out most recent thing from belt |
| human | Cancel Action | Unbound | Cancel the current action. |
| human | Jump | Space | Jumps, if your mob is capable of doing so. |
| human | Quick Equip | E | Quickly puts an item in the best slot available |
| human | Resist | B | Break free of your current state. Handcuffed? on fire? Resist! |
| human | Toggle Resting | V | Toggles whether or not you are intentionally laying down. |
| human | Activate in-hand | Z, Southeast | Uses whatever item you have inhand |
| human | Cycle Action Intent Left | Unbound |  |
| human | Cycle Action Intent Right | Unbound |  |
| human | Drop Item | Q |  |
| human | Examine (Immediate) | — | Immediately examine anything you're hovering your mouse over. |
| human | Stop pulling | H, Delete |  |
| human | Swap hands | X, Northeast |  |
| movement | Sprint (hold down) | — | Hold down to sprint |
| movement | Sprint (toggle) | Shift | Press to toggle sprint |
| movement | Face East | CtrlD, CtrlEast |  |
| movement | Face North | CtrlW, CtrlNorth |  |
| movement | Face South | CtrlS, CtrlSouth |  |
| movement | Face West | CtrlA, CtrlWest |  |
| movement | Pixel Shift | B | Shift your characters offset. |
| movement | Pixel Tilt | N | Hold to rotate with movement keys. |
| movement | Pixel Shift East | CtrlShiftD, CtrlShiftEast |  |
| movement | Pixel Shift North | CtrlShiftW, CtrlShiftNorth |  |
| movement | Pixel Shift South | CtrlShiftS, CtrlShiftSouth |  |
| movement | Pixel Shift West | CtrlShiftA, CtrlShiftWest |  |
| movement | Hold to toggle move intent | Alt | Held down to cycle to the other move intent, release to cycle back |
| movement | press to cycle move intent | Unbound | Pressing this cycle to the opposite move intent, does not cycle back |
| movement | Move East | D, East | Moves your character east |
| movement | Move North | W, North | Moves your character north |
| movement | Move South | S, South | Moves your character south |
| movement | Move West | A, West | Moves your character left |
| robot | Cycle intent left | 4 | Cycles the intent left |
| robot | Toggle module 1 | 1 | Equips or unequips the first module |
| robot | Toggle module 3 | 3 | Equips or unequips the third module |
| robot | Toggle module 2 | 2 | Equips or unequips the second module |
| robot | Unequip module | Q | Unequips the active module |
| targeting | Target: Body | Numpad5 |  |
| targeting | Target: Groin | Numpad2 |  |
| targeting | Target: Cycle head | Numpad8 |  |
| targeting | Target: left arm | Numpad6 |  |
| targeting | Target: left leg | Numpad3 |  |
| targeting | Target: right arm | Numpad4 |  |
| targeting | Target: Right leg | Numpad1 |  |

Заметные отличия от STARFORGE: R — режим броска (у нас G), B — сопротивление (у нас R), V — лечь (у нас B), E — быстро надеть в лучший слот (у нас «действие рядом»), Shift+E/Shift+Q/Shift+B — пояс/хранилище костюма/рюкзак, Ctrl+G — передать предмет, Shift+G — показать предмет, F — блок (удерживать), G — парирование, Space — прыжок, H/Delete — перестать тащить, Ctrl+WASD — повернуться, Ctrl+Shift+WASD и N — сдвиг/наклон пикселей, Numpad — выбор части тела, T/Y/M/L/O — сказать/шёпот/эмоут/LOOC/OOC, 5/6 — тонкие эмоуты, F1 — админхелп, F2 — скриншот, F11/F12 — полный экран/минимальный HUD.

## 3. BlueMoon: речь, рация, эмоуты

- Префикс канала: `;` — общий; `:` или `.` + ключ: h — свой отдел, c командование, s СБ, e инженерия, m мед, n наука, u снабжение, v сервис, l юр. (закон), t синдикат, y ЦентКом, o приватный ИИ, b бинарный (киборги), r/l — рация в правой/левой руке, i — интерком, p/d — админ/деадмин-чат, g — генокрады. Русская раскладка тоже: к = правая рука, л = левая, ш = интерком, р = отдел.
- `*ключ` в строке — эмоут (`/datum/emote`, ключи в BM_INVENTORY.md); `me` — свободный эмоут; subtle/subtler — эмоуты, видимые только рядом / без призраков.
- Шёпот (MODE_WHISPER) слышен на 1 клетку, дальше — искажённо; в крите — whispercrit (последние слова).
- Автокапитализация первой буквы и после .!? (say.dm, строки 80–140).
- Голос: speech_verb, язык, «bark»-звуки (barksound/speed/pitch/vary) — в редакторе, вкладка «Речь».

## 4. BlueMoon: редактор персонажа (code/modules/client/preferences.dm, 6729 строк, HTML-окно)

Верхние вкладки: **Character Settings / Game Preferences / Keybindings**. Внутри персонажа — вкладки Общее, Прошлое, Внешность, Отметки, Речь, Снаряжение, Квирки. Превью: в форме профессии / в снаряжении / без одежды.

- **Общее** (17 полей): job, character_tab, trait, name, hide_ckey, nameless, hardsuit_with_tail, age, toggle_custom_blood_color, blood_color, sec_dept, ai_core_icon, pda_color, pda_style, pda_skin, pda_ringtone, silicon_lawset
- **Прошлое** (12 полей, +4 взрослых не переносятся): flavor_text, custom_deathgasp, custom_deathsound, deathsoundpreview, silicon_flavor_text, custom_species_lore, ooc_notes, headshot, security_records, medical_records, headshot1, headshot2
- **Внешность** (51 полей, +68 взрослых не переносятся): gender, body_model, color_scheme, mismatched_markings, modify_limbs, species, custom_species, all, cycle_bg, s_tone, mutant_color, mutant_color2, mutant_color3, body_size, normalized_size, toggle_fuzzy, body_weight, eye_type, toggle_split_eyes, eyes, eye_left, eye_right, hair_style, previous_hair_style, next_hair_style, hair, facial_hair_style, previous_facehair_style, next_facehair_style, facial, grad_style, previous_grad_style, next_grad_style, grad_color, previous_, next_, bodysprite, puddle_slime_task, bag, suit, persistent_scars, clear_scars, uplink_loc, has_anus, anus_color, anus_shape, anus_visibility, anus_accessible, anus_stuffing, has_neckfire, has_neckfire_color
- **Отметки (тату, окрас конечностей)** (10 полей): open_tattoo_manager, marking_add, markings_clear_limb, marking_color_specific, marking_top, marking_up, marking_down, marking_bottom, marking_remove, markings_remove
- **Речь** (12 полей): speech_verb, tongue, laugh, laughpreview, language, enable_personal_chat_color, personal_chat_color, barksound, barkspeed, barkpitch, barkvary, barkpreview
- **Снаряжение** (1 полей): gear
- **Игра (настройки)** (24 полей): charcreation_set, ui, outline_enabled, outline_color, screentip_pref, screentip_color, screentip_images, tgui_lock, tgui_fancy, chat_on_map, max_chat_length, see_chat_non_mob, see_chat_emotes, view_pixelshift, ghost_ears, ghost_radio, ghost_sight, ghost_whispers, ghost_pda, auto_capitalize_enabled, preferred_chaos_level, disable_antag, be_special, allow_midround_antag
- **OOC (настройки клиента)** (41 полей, +2 взрослых не переносятся): winflash, winnoise, hear_midis, lobby_music, pull_requests, publicity, ooccolor, aooccolor, hear_adminhelps, announce_login, combohud_lighting, toggle_deadmin_always, toggle_deadmin_antag, toggle_deadmin_head, toggle_deadmin_security, toggle_deadmin_silicon, widescreenpref, fullscreen, long_strip_menu, charcreation_accent, autostand, auto_ooc, no_tetris_storage, screenshake, damagescreenshake, recoil_screenshake, be_victim, disable_combat_cursor, ghostform, ghostorbit, ghostaccs, ghostothers, clientfps, income_pings, parallaxdown, parallaxup, ambientocclusion, auto_fit_viewport, hud_toggle_flash, hud_toggle_color, preferred_map
- **Контент** (9 полей, +27 взрослых не переносятся): verb_consent, ranged_verb_consent, hound_sleeper, toggleeatingnoise, toggledigestionnoise, toggleforcefeedtrash, auto_wag, disco_dance, tattoo_pref

Снаряжение (`/datum/gear`): 1774 предмета по слотам — форма 265, одежда 229, верх 148, рюкзаки 109, головные уборы 100, аксессуары 90, шея 76, обувь 38, очки 30, в руки 29, маски 24, перчатки 14, запястья 14 (+605 донатных). Расходуются очки снаряжения (cost).

## 5. BlueMoon: админка

Клавиши: F5 — админ-призрак, F6 — новая панель игроков, F7 — buildmode, F8 — невидимость, Ctrl+F8 — стелс, F9 — метки, F3 — админ-чат, F10 — чат мёртвых.

**Панель игрока** (`show_player_panel`): Heal, VV, TP, Skills, BP, PM, SM (subtle message), FLW (следовать), Logs, Kick, Ban, Jobban, OOC/Emote/Pacifist-бан, заметки, прислать в лобби, Get/Send To (телепорт), Traitor panel, Narrate, Play sound, языки, цели, превращения (человек, обезьяна, корги, ИИ, киборг, слайм, ксеноморфы…), Forcesay, Thunderdome 1/2/Admin/Observer.

**Наказания (smites)**: aikofication, berforate, bloodless, boneless, bonk, bookify, brain_damage, bread, bsa, cluwne, custompie, dock_pay, fake_bwoink, finalmessage, fireball, fry, gib, immerse, knot_shoes, lightning, nugget, pickle, pie, puzzle, rod, scarify, shoes, skibidi, smite, supply_pod, supply_pod_quick, tabletide.

**Buildmode** (F7), режимы: basic (строить/ломать турфы и стены), advanced (спавн выбранного типа), fill (залить область), copy, area_edit, boom (взрыв), throwing, variable_edit, mapgen, save_area, smite.

**Админ-вербы** (195, по категориям):

- **Debug** (48): Advanced ProcCall, Atom ProcCall, Check Bomb Impact, Clear Dynamic Turf Reservations, Create Custom Outfit, Create or modify area, Debug HUDs, Debug Mob Lists, Debug Stat Panel, Debug verbs - Disable, Debug verbs - Enable, Debug-Game, Del-All, Delete Discord Nulls, Display Initialize() Log, Display del() Log, Display overlay Log, Fix Infinite Air, Generate Wikichems, Get DynEx Power, Get DynEx Range, Jump to Ruin, Make Powernets, Map Template - Upload, Map template - Place, Mark Object, Migrate Player Ranks, Podspawn, Populate World, Pump Random Event, Rejuvenate, Reload Configuration, Restart Controller, Run Dynamic Simulations, SDQL2_query, Set DynEx Scale, Spawn, Spawn Cargo, Spawn Movable UI Object, Spawn Snap UI Object, Spawn object-mob, Start Singularity, Stop All Playing Sounds, Tag Datum, Test Nature Map Generator, Toggle Medal Disable, View Runtimes, View Variables
- **Admin.Events** (28): Access Newscaster Network, Add Custom AI law, Call Shuttle, Cancel Shuttle, Change Command Name, Config/Launch Supplypod, Create Antagonist, Create Command Report, Direct Narrate, Disable Shuttle, Enable Shuttle, End shift, Global Narrate, Hostile Environment, Load Away Mission / Virtual Reality, Local Narrate, Make Priority Announcement, Modify Station Traits, OSay, Run Weather, Select equipment, Set Security Level, Shuttle Manipulator, Start Thunderome, Station Goals, Toggle Build Mode Self, Toggle Nuke, Trigger Event
- **Admin.Game** (27): Aghost, Change View Range, Check Antagonists, Deadmin, Dsay, Fax Panel, Game Panel, Get Key, Get Mob, Investigate, Invisimin, Jump to Area, Jump to Coordinate, Jump to Key, Jump to Mob, Jump to Turf, Manage Job Slots, Respawn Character, Secrets, Send Mob, Show Admin tickets Stats, Show Borg Panel, Show Player Panel, Toggle Admin AI Interact, Toggle Combo HUD, View Tags, ✉️ Почтовая Панель
- **Admin.Fun** (23): Drop Bomb, Drop DynEx Bomb, Enable/Disable Field of Vision, Gibself, Give Disease, Give Spell, Make Everyone Random, Manual Play Internet Sound, Mass Zombie Cure, Mass Zombie Infection, Play Global Sound, Play Internet Sound, Play Local Sound, Polymorph All, Remove Spell, Reset Player OOC Color, Roll Dice, Set Player OOC Color, Set Round End Sound, Smite, Toggle SM delam, Unleash Floor Cluwne, cinematic
- **Admin** (22): Admin PM, Adminverbs - Hide All, Adminverbs - Hide Most, Adminverbs - Show, Banning Panel, Deadmin, Delete, Fix Air, Get Current Logs, Get Server Logs, Manage Player Ranks, Permissions Panel, Player Playtime, Readmin, Reload Admins, Remove Respawn Timer for Player, Respawn Player (Unrestricted), Show Tip, Show Traitor Panel, Stealth Mode, Sticky Ban Panel, Unbanning Panel
- **Server** (21): Change Map, Delay Pre-Game, End Round, Reboot World, Start Now, Toggle AI, Toggle Antag OOC, Toggle CDN, Toggle Dead OOC, Toggle Discord Bunker, Toggle Entering, Toggle Hub, Toggle Local OOC, Toggle Multicam, Toggle OOC, Toggle Panic Bunker, Toggle Respawn, Toggle VPN Blocker, Toggle guests, Toggle random events on/off, Trigger Random Map Rotation
- **Special Verbs** (16): Add Discord Bypass, Add PB Bypass, Add VPN Bypass, Announce, Asay, Check Contents, Create Poll, Drop Wave Explosion, Man Up, Man Up Global, Reestablish DB Connection, Revoke Discord Bypass, Revoke PB Bypass, Revoke VPN Bypass, Set Admin Notice, Subtle Message
- **—** (5): Admin PM Mob, add_admin_verbs, createStealthKey, findStealthKey, remove_admin_verbs
- **Preferences.Admin** (4): Hear/Silence Adminhelps, Show/Hide Deadchat, Show/Hide Prayers, Show/Hide Radio Chatter
- **Admin.Player Interaction** (1): Change Silicon Laws

## 6. Объекты BoxStation и что они умеют в BM

851 типов на карте (без декалей). Колонка «BM» — обработчики самого типа и его предков (attackby — реагирует на предмет в руке, *_act — на инструмент, AltClick, MouseDrop_T, ui_interact — своё окно). «STARFORGE» — класс машины или вид объекта у нас.

| шт. | тип | STARFORGE | BM |
|---|---|---|---|
| 1665 | /obj/structure/grille | grille | Bumped, attackby |
| 1507 | /obj/structure/lattice | lattice | attackby |
| 1004 | /obj/structure/window/reinforced/fulltile | window | attackby |
| 560 | /obj/machinery/power/solar | machine:solar | attackby, crowbar, crowbar_act |
| 540 | /obj/machinery/atmospherics/components/unary/vent_pump/on/layer1 | machine:vent | AltClick, analyzer, attack_ghost, attackby, welder, wrench |
| 536 | /obj/machinery/atmospherics/components/unary/vent_scrubber/on/layer3 | machine:scrubber | AltClick, analyzer, attack_ghost, attackby, welder, wrench |
| 456 | /obj/machinery/camera | machine:camera | attackby, multitool, screwdriver, welder, wirecutter |
| 406 | /obj/machinery/light | machine | attackby |
| 373 | /obj/structure/lattice/catwalk | lattice | attackby |
| 302 | /obj/structure/table | table | attackby |
| 274 | /obj/machinery/airalarm | machine:air_alarm | AltClick, attackby, emag_act, ui_interact |
| 240 | /obj/machinery/button/door | machine:door_button | attackby, emag_act |
| 240 | /obj/structure/rack | machine:rack | MouseDrop_T, attackby |
| 215 | /obj/structure/window/reinforced | window | attackby |
| 200 | /obj/machinery/light/small | machine | attackby |
| 190 | /obj/machinery/firealarm | machine:fire_alarm | attackby, emag_act |
| 166 | /obj/machinery/power/apc | machine:apc | AltClick, attackby, crowbar, crowbar_act, emag_act, screwdriver, ui_interact, welder, wirecutter, wrench |
| 149 | /obj/structure/table/wood | table | attackby |
| 130 | /obj/structure/extinguisher_cabinet | machine:ext_cabinet | AltClick, attackby |
| 126 | /obj/machinery/light_switch | machine:light_switch | screwdriver |
| 124 | /obj/machinery/disposal/bin | machine:disposal | MouseDrop_T, attackby, ui_interact |
| 119 | /obj/structure/table/reinforced | table | attackby |
| 118 | /obj/structure/chair | seat | attackby |
| 112 | /obj/machinery/meter | machine:meter | wrench |
| 100 | /obj/machinery/requests_console | machine:requests | attackby, ui_interact |
| 98 | /obj/machinery/atmospherics/components/unary/portables_connector/visible | machine:connector | AltClick, analyzer, attack_ghost, attackby, wrench |
| 96 | /obj/structure/closet/emcloset | machine:closet | AltClick, MouseDrop_T, attackby, emag_act |
| 86 | /obj/machinery/conveyor | machine:conveyor | attackby |
| 82 | /obj/structure/window/fulltile | window | attackby |
| 80 | /obj/machinery/holopad | machine:holopad | attackby, ui_interact |
| 78 | /obj/machinery/atmospherics/components/binary/pump | machine:pump | AltClick, CtrlClick, analyzer, attack_ghost, attackby, ui_interact, wrench |
| 70 | /obj/structure/fans/tiny | fan | wrench |
| 68 | /obj/machinery/hydroponics/constructable | machine:hydro_tray | AltClick, CtrlClick, attack_hand, attackby |
| 66 | /obj/structure/reagent_dispensers/fueltank | machine:fueltank | attackby, wrench |
| 66 | /obj/structure/reagent_dispensers/watertank | machine:watertank | attackby, wrench |
| 66 | /obj/structure/closet/crate | machine:closet | AltClick, MouseDrop_T, attackby, emag_act |
| 61 | /obj/structure/chair/stool | seat | attackby |
| 58 | /obj/structure/closet/firecloset | machine:closet | AltClick, MouseDrop_T, attackby, emag_act |
| 56 | /obj/structure/closet | machine:closet | AltClick, MouseDrop_T, attackby, emag_act |
| 56 | /obj/machinery/shower | machine:shower | attackby, wrench |
| 53 | /obj/structure/chair/comfy/black | seat | attackby |
| 51 | /obj/structure/table/glass | table | attackby |
| 48 | /obj/machinery/status_display/ai | machine:status_display | emag_act, welder, wrench |
| 47 | /obj/structure/sign/warning/securearea | object | attack_hand, attackby |
| 46 | /obj/machinery/status_display/evac | machine:status_display | emag_act, welder, wrench |
| 46 | /obj/machinery/space_heater | machine:heater | attackby, ui_interact, wrench |
| 46 | /obj/machinery/camera/autoname | machine:camera | attackby, multitool, screwdriver, welder, wirecutter |
| 42 | /obj/machinery/newscaster | machine:newscaster | attack_ghost, attackby, ui_interact |
| 42 | /obj/machinery/recharger | machine:recharger | attackby |
| 42 | /obj/structure/sink | machine:sink | attackby |
| 42 | /obj/structure/closet/secure_closet/personal | machine:closet | AltClick, MouseDrop_T, attackby, emag_act |
| 42 | /obj/machinery/atmospherics/components/binary/pump/on | machine:pump | AltClick, CtrlClick, analyzer, attack_ghost, attackby, ui_interact, wrench |
| 36 | /obj/machinery/airalarm/directional/north | machine:air_alarm | AltClick, attackby, emag_act, ui_interact |
| 36 | /obj/structure/window/plasma/reinforced/fulltile | window | attackby |
| 35 | /obj/structure/sign/warning/vacuum/external | object | attack_hand, attackby |
| 35 | /obj/structure/sign/warning/electricshock | object | attack_hand, attackby |
| 33 | /obj/structure/chair/office/dark | seat | attackby |
| 32 | /obj/machinery/vending/coffee | machine:vending | attackby, crowbar, crowbar_act, emag_act, screwdriver, ui_interact, wrench |
| 32 | /obj/machinery/holopad/secure | machine:holopad | attackby, ui_interact |
| 30 | /obj/machinery/vending/snack/random | machine:vending | attackby, crowbar, crowbar_act, emag_act, screwdriver, ui_interact, wrench |
| 30 | /obj/structure/disposaloutlet | machine:disposal_out | welder |
| 30 | /obj/machinery/vending/cigarette | machine:vending | attackby, crowbar, crowbar_act, emag_act, screwdriver, ui_interact, wrench |
| 30 | /obj/structure/grille/broken | grille | Bumped, attackby |
| 30 | /obj/machinery/portable_atmospherics/canister/air | machine:canister | AltClick, analyzer, attack_ghost, attackby, ui_interact, welder |
| 30 | /obj/machinery/power/apc/auto_name/north | machine:apc | AltClick, attackby, crowbar, crowbar_act, emag_act, screwdriver, ui_interact, welder, wirecutter, wrench |
| 30 | /obj/machinery/power/apc/auto_name/east | machine:apc | AltClick, attackby, crowbar, crowbar_act, emag_act, screwdriver, ui_interact, welder, wirecutter, wrench |
| 30 | /obj/machinery/cell_charger | machine:cell_charger | attack_hand, attackby, wrench |
| 28 | /obj/machinery/photocopier | machine | MouseDrop_T, attackby, ui_interact, wrench |
| 28 | /obj/machinery/portable_atmospherics/canister/oxygen | machine:canister | AltClick, analyzer, attack_ghost, attackby, ui_interact, welder |
| 26 | /obj/structure/chair/sofa/right/brown | seat | attackby |
| 26 | /obj/structure/chair/sofa/left/brown | seat | attackby |
| 26 | /obj/structure/bed | bed | attackby |
| 26 | /obj/structure/bodycontainer/morgue | machine:morgue | AltClick, attackby |
| 26 | /obj/machinery/suit_storage_unit/standard_unit | machine:suit_storage | MouseDrop_T, attackby |
| 26 | /obj/machinery/hydroponics/soil | machine:hydro_tray | AltClick, CtrlClick, attack_hand, attackby |
| 24 | /obj/structure/loot_pile/maint | object |  |
| 24 | /obj/structure/chair/office/light | seat | attackby |
| 24 | /obj/machinery/computer/secure_data | machine:security_records | AltClick, attack_hand, attackby, screwdriver, ui_interact |
| 24 | /obj/machinery/atmospherics/components/binary/valve | machine:valve | AltClick, analyzer, attack_ghost, attackby, wrench |
| 24 | /obj/machinery/portable_atmospherics/canister | machine:canister | AltClick, analyzer, attack_ghost, attackby, ui_interact, welder |
| 22 | /obj/machinery/power/smes | machine:smes | attackby, ui_interact, wirecutter |
| 21 | /obj/structure/sign/warning/nosmoking | object | attack_hand, attackby |
| 21 | /obj/structure/flora/grass/jungle/b | object |  |
| 20 | /obj/structure/filingcabinet | object | attackby, ui_interact |
| 20 | /obj/structure/closet/secure_closet/security/sec | machine:closet | AltClick, MouseDrop_T, attackby, emag_act |
| 19 | /obj/structure/window/reinforced/tinted | window | attackby |
| 18 | /obj/machinery/airalarm/directional/west | machine:air_alarm | AltClick, attackby, emag_act, ui_interact |
| 18 | /obj/structure/dresser | object | attackby |
| 18 | /obj/machinery/camera/motion | machine:camera | attackby, multitool, screwdriver, welder, wirecutter |
| 18 | /obj/structure/closet/radiation | machine:closet | AltClick, MouseDrop_T, attackby, emag_act |
| 18 | /obj/machinery/firealarm/directional/south | machine:fire_alarm | attackby, emag_act |
| 18 | /obj/structure/window/reinforced/spawner/north | window | attackby |
| 18 | /obj/structure/window/reinforced/spawner/east | window | attackby |
| 18 | /obj/structure/window/reinforced/spawner/west | window | attackby |
| 17 | /obj/machinery/light/floor | machine | attackby |
| 17 | /obj/structure/curtain | object | attackby, wirecutter, wrench |
| 17 | /obj/structure/table/wood/poker | table | attackby |
| 17 | /obj/structure/chair/pew/left | seat | attackby |
| 17 | /obj/structure/chair/pew/right | seat | attackby |
| 16 | /obj/machinery/power/apc/auto_name/south | machine:apc | AltClick, attackby, crowbar, crowbar_act, emag_act, screwdriver, ui_interact, welder, wirecutter, wrench |
| 16 | /obj/machinery/vending/cola/random | machine:vending | attackby, crowbar, crowbar_act, emag_act, screwdriver, ui_interact, wrench |
| 16 | /obj/machinery/atmospherics/components/unary/outlet_injector/on | machine:injector | AltClick, CtrlClick, analyzer, attack_ghost, attackby, ui_interact, wrench |
| 16 | /obj/machinery/microwave | machine:microwave | attackby, crowbar, crowbar_act, screwdriver, ui_interact, wrench |
| 16 | /obj/machinery/porta_turret/ai | machine | attackby, emag_act, ui_interact, welder |
| 16 | /obj/structure/closet/secure_closet/genpop | machine:closet | AltClick, MouseDrop_T, attackby, emag_act |
| 16 | /obj/machinery/atmospherics/components/unary/vent_pump/on | machine:vent | AltClick, analyzer, attack_ghost, attackby, welder, wrench |
| 16 | /obj/structure/closet/secure_closet/personal/cabinet | machine:closet | AltClick, MouseDrop_T, attackby, emag_act |
| 15 | /obj/structure/mirror | object | welder |
| 15 | /obj/structure/flora/grass/jungle | object |  |
| 15 | /obj/structure/sign/warning/fire | object | attack_hand, attackby |
| 14 | /obj/structure/closet/l3closet/scientist | machine:closet | AltClick, MouseDrop_T, attackby, emag_act |
| 14 | /obj/structure/extinguisher_cabinet/directional/south | machine:ext_cabinet | AltClick, attackby |
| 14 | /obj/structure/chair/pew | seat | attackby |
| 14 | /obj/structure/reagent_dispensers/watertank/high | machine:watertank | attackby, wrench |
| 14 | /obj/machinery/portable_atmospherics/canister/toxins | machine:canister | AltClick, analyzer, attack_ghost, attackby, ui_interact, welder |
| 14 | /obj/structure/extinguisher_cabinet/directional/east | machine:ext_cabinet | AltClick, attackby |
| 14 | /obj/machinery/power/apc/auto_name/west | machine:apc | AltClick, attackby, crowbar, crowbar_act, emag_act, screwdriver, ui_interact, welder, wirecutter, wrench |
| 14 | /obj/machinery/airalarm/directional/east | machine:air_alarm | AltClick, attackby, emag_act, ui_interact |
| 14 | /obj/structure/sink/kitchen | machine:sink | attackby |
| 14 | /obj/machinery/recharge_station | machine:recharge_station | attackby |
| 14 | /obj/machinery/firealarm/directional/west | machine:fire_alarm | attackby, emag_act |
| 14 | /obj/machinery/atmospherics/components/unary/vent_scrubber/on | machine:scrubber | AltClick, analyzer, attack_ghost, attackby, welder, wrench |
| 14 | /obj/machinery/atmospherics/components/unary/thermomachine/freezer | machine:thermo | AltClick, CtrlClick, analyzer, attack_ghost, attackby, ui_interact, wrench |
| 14 | /obj/structure/transit_tube/horizontal | object | attackby |
| 14 | /obj/machinery/light/directional/south | machine | attackby |
| 13 | /obj/structure/girder | object | attackby, screwdriver, wirecutter, wrench |
| 13 | /obj/structure/barricade/wooden | object | attackby |
| 13 | /obj/structure/sign/poster/official/random | object | attack_hand, attackby |
| 13 | /obj/structure/transmitter/mounted | object | attack_hand, attackby, ui_interact |
| 13 | /obj/structure/flora/ausbushes/ywflowers | object |  |
| 12 | /obj/machinery/conveyor_switch/oneway | machine:lever | crowbar, crowbar_act, screwdriver, wrench |
| 12 | /obj/structure/chair/comfy/brown | seat | attackby |
| 12 | /obj/machinery/vending/wardrobe/sec_wardrobe | machine:vending | attackby, crowbar, crowbar_act, emag_act, screwdriver, ui_interact, wrench |
| 12 | /obj/machinery/computer/med_data | machine:med_records | AltClick, attack_hand, attackby, screwdriver, ui_interact |
| 12 | /obj/machinery/light/directional/east | machine | attackby |
| 12 | /obj/machinery/status_display/supply | machine:status_display | emag_act, welder, wrench |
| 12 | /obj/structure/railing | object | attackby, wirecutter, wrench |
| 12 | /obj/structure/rack/shelf | machine:rack | MouseDrop_T, attackby |
| 12 | /obj/structure/closet/secure_closet/miner | machine:closet | AltClick, MouseDrop_T, attackby, emag_act |
| 12 | /obj/machinery/airalarm/directional/south | machine:air_alarm | AltClick, attackby, emag_act, ui_interact |
| 12 | /obj/machinery/vending/wallmed | machine:vending | attackby, crowbar, crowbar_act, emag_act, screwdriver, ui_interact, wrench |
| 12 | /obj/structure/closet/secure_closet/evidence | machine:closet | AltClick, MouseDrop_T, attackby, emag_act |
| 12 | /obj/machinery/power/rad_collector/anchored | machine:collector | analyzer, attackby, crowbar, crowbar_act, multitool, screwdriver, wrench |
| 12 | /obj/machinery/firealarm/directional/north | machine:fire_alarm | attackby, emag_act |
| 12 | /obj/structure/chair/stool/bar | seat | attackby |
| 12 | /obj/structure/alien/weeds | object |  |
| 11 | /obj/structure/plasticflaps/opaque | flaps | screwdriver, wirecutter |
| 11 | /obj/machinery/reagentgrinder | machine | AltClick, attackby, ui_interact |
| 11 | /obj/structure/bed/double | bed | attackby |
| 11 | /obj/structure/flora/ausbushes/brflowers | object |  |
| 11 | /obj/structure/flora/ausbushes/sparsegrass | object |  |
| 11 | /obj/structure/chair/wood/normal | seat | attackby |
| 10 | /obj/structure/closet/toolcloset | machine:closet | AltClick, MouseDrop_T, attackby, emag_act |
| 10 | /obj/machinery/computer/security | machine:camera_console | AltClick, screwdriver, ui_interact |
| 10 | /obj/structure/chair/office | seat | attackby |
| 10 | /obj/machinery/portable_atmospherics/scrubber | machine | AltClick, analyzer, attack_ghost, attackby, ui_interact |
| 10 | /obj/structure/flora/rock/pile | object | attackby |
| 10 | /obj/machinery/power/apc/highcap/five_k | machine:apc | AltClick, attackby, crowbar, crowbar_act, emag_act, screwdriver, ui_interact, welder, wirecutter, wrench |
| 10 | /obj/machinery/portable_atmospherics/canister/nitrous_oxide | machine:canister | AltClick, analyzer, attack_ghost, attackby, ui_interact, welder |
| 10 | /obj/machinery/computer/crew | machine:crew_monitor | AltClick, screwdriver |
| 10 | /obj/machinery/atmospherics/components/trinary/filter/flipped/critical | machine:filter | AltClick, CtrlClick, analyzer, attack_ghost, attackby, ui_interact, wrench |
| 10 | /obj/machinery/vending/medical | machine:vending | attackby, crowbar, crowbar_act, emag_act, screwdriver, ui_interact, wrench |
| 9 | /obj/structure/chair/comfy/beige | seat | attackby |
| 9 | /obj/structure/reagent_dispensers/peppertank | object | attackby, wrench |
| 9 | /obj/structure/window | window | attackby |
| 9 | /obj/structure/flora/ausbushes/ppflowers | object |  |
| 9 | /obj/machinery/portable_atmospherics/pump | machine | AltClick, analyzer, attack_ghost, attackby, ui_interact |
| 9 | /obj/machinery/keycard_auth | machine | ui_interact |
| 9 | /obj/machinery/flasher | machine | attackby |
| 9 | /obj/structure/flora/ausbushes/fernybush | object |  |
| 9 | /obj/structure/window/reinforced/tinted/fulltile | window | attackby |
| 9 | /obj/machinery/light/directional/north | machine | attackby |
| 8 | /obj/structure/sign/warning/docking | object | attack_hand, attackby |
| 8 | /obj/machinery/power/tracker | machine:solar | attackby, crowbar, crowbar_act |
| 8 | /obj/structure/sign/poster/contraband/random | object | attack_hand, attackby |
| 8 | /obj/structure/closet/crate/coffin | machine:closet | AltClick, MouseDrop_T, attackby, emag_act |
| 8 | /obj/machinery/power/solar_control | machine:solar_control | attackby, ui_interact |
| 8 | /obj/structure/flora/junglebush/large | object |  |
| 8 | /obj/machinery/atmospherics/components/unary/tank/air | machine:gas_tank | AltClick, analyzer, attack_ghost, attackby, wrench |
| 8 | /obj/structure/closet/crate/hydroponics | machine:closet | AltClick, MouseDrop_T, attackby, emag_act |
| 8 | /obj/machinery/atmospherics/components/unary/portables_connector/visible/layer1 | machine:connector | AltClick, analyzer, attack_ghost, attackby, wrench |
| 8 | /obj/structure/transmitter/command | object | attack_hand, attackby, ui_interact |
| 8 | /obj/structure/flora/ausbushes/fullgrass | object |  |
| 8 | /obj/machinery/power/smes/engineering | machine:smes | attackby, ui_interact, wirecutter |
| 8 | /obj/machinery/vending/games | machine:vending | attackby, crowbar, crowbar_act, emag_act, screwdriver, ui_interact, wrench |
| 8 | /obj/structure/closet/crate/freezer/blood | machine:closet | AltClick, MouseDrop_T, attackby, emag_act |
| 8 | /obj/machinery/sleeper | machine:sleeper | AltClick, MouseDrop_T, crowbar, crowbar_act, emag_act, screwdriver, ui_interact, wrench |
| 8 | /obj/machinery/power/emitter | machine:emitter | attackby, crowbar, crowbar_act, emag_act, screwdriver, welder, wrench |
| 8 | /obj/machinery/newscaster/security_unit | machine:newscaster | attack_ghost, attackby, ui_interact |
| 8 | /obj/machinery/computer/security/telescreen/prison | machine:camera_console | AltClick, screwdriver, ui_interact |
| 8 | /obj/structure/sign/warning/biohazard | object | attack_hand, attackby |
| 8 | /obj/machinery/atmospherics/components/binary/pump/on/layer1 | machine:pump | AltClick, CtrlClick, analyzer, attack_ghost, attackby, ui_interact, wrench |
| 8 | /obj/structure/closet/secure_closet/engineering_personal | machine:closet | AltClick, MouseDrop_T, attackby, emag_act |
| 8 | /obj/machinery/portable_atmospherics/canister/nitrogen | machine:canister | AltClick, analyzer, attack_ghost, attackby, ui_interact, welder |
| 7 | /obj/structure/transmitter | object | attack_hand, attackby, ui_interact |
| 7 | /obj/structure/reagent_dispensers/water_cooler | object | attackby, wrench |
| 7 | /obj/machinery/fax | machine | attack_hand, attackby, emag_act, multitool, screwdriver, ui_interact, wrench |
| 7 | /obj/structure/flora/ausbushes/grassybush | object |  |
| 7 | /obj/structure/toilet | object | AltClick, attackby |
| 7 | /obj/machinery/vr_sleeper | machine | MouseDrop_T, attackby, emag_act, ui_interact |
| 7 | /obj/machinery/light/directional/west | machine | attackby |
| 7 | /obj/structure/streetdecor/lamp | object |  |
| 7 | /obj/machinery/ai_slipper | machine |  |
| 6 | /obj/machinery/conveyor/inverted | machine:conveyor | attackby |
| 6 | /obj/structure/filingcabinet/chestdrawer | object | attackby, ui_interact |
| 6 | /obj/structure/toilet/secret/low_loot | object | AltClick, attackby |
| 6 | /obj/structure/flora/tree/jungle/small | object | attackby |
| 6 | /obj/structure/closet/secure_closet/freezer/fridge | machine:closet | AltClick, MouseDrop_T, attackby, emag_act |
| 6 | /obj/machinery/computer/cargo | machine:cargo | AltClick, emag_act, screwdriver, ui_interact |
| 6 | /obj/machinery/atmospherics/components/unary/portables_connector/visible/layer3 | machine:connector | AltClick, analyzer, attack_ghost, attackby, wrench |
| 6 | /obj/structure/closet/wardrobe/black | machine:closet | AltClick, MouseDrop_T, attackby, emag_act |
| 6 | /obj/structure/closet/wardrobe/mixed | machine:closet | AltClick, MouseDrop_T, attackby, emag_act |
| 6 | /obj/machinery/turretid | machine | attackby, emag_act, ui_interact |
| 6 | /obj/structure/bedsheetbin/towel | bed | attackby |
| 6 | /obj/structure/chair/sofa/middle/brown | seat | attackby |
| 6 | /obj/machinery/computer/security/mining | machine:camera_console | AltClick, screwdriver, ui_interact |
| 6 | /obj/machinery/atmospherics/components/unary/outlet_injector/on/layer3 | machine:injector | AltClick, CtrlClick, analyzer, attack_ghost, attackby, ui_interact, wrench |
| 6 | /obj/structure/closet/crate/freezer | machine:closet | AltClick, MouseDrop_T, attackby, emag_act |
| 6 | /obj/machinery/portable_atmospherics/canister/carbon_dioxide | machine:canister | AltClick, analyzer, attack_ghost, attackby, ui_interact, welder |
| 6 | /obj/structure/displaycase | object | attackby |

## 7. Barotrauma

Клавиши (GameSettings.KeyMapping.DefaultsQwerty): WASD — движение, Shift — бег, Ctrl — присесть, E — использовать, ЛКМ — выбрать/стрелять, ПКМ — прицелиться/отменить, R — атака и переключение режима чата, G — схватить, H — окно здоровья, Space — обмякнуть (ragdoll), Q — инвентарь, Tab — инфо, T — активный чат, B — окно чата, C — приказы экипажу, СКМ — командовать, Shift — контекстный приказ, V — голос, Z/X — след./пред. персонаж, колесо — режим огня, Shift/Ctrl по слоту — взять половину/один.

Редакторы (команды консоли): editsubs (подлодки), editcharacters (рэгдоллы и анимации), editparticles, editlevels, editsprites, editevents.

Консоль отладки — 222 команд: adjustprice, alpha, ambientlight, analyzeitem, autohull, autoitemplacerdebug, autorestart, autorestartinterval, autorestarttimer, ballastflora, ban, banaddress, banid, bindkey, botcount, botspawnmode, calculatehashes, campaigndestination, campaigninfo, checkcrafting, checkcraftingexploits, checkduplicateloca, checkmissingloca, cleansub, clientlist, color, comparelocafiles, control, converttowreck, copyitemnames, debugai, debugdraw, debugdrawlocalization, debugdrawlos, debugevent, debugjobassignment, debugwiring, deconstructvalue, despawnnow, devmode, difficulty, disablecrewai, disableenemyai, dumpentitytexts, dumpeventtexts, dumpids, dumptexts, dumptofile, editcharacters, editevents, editlevels, editparticles, editserversettings, editsprites, editsubs, enablecheats, enablecrewai, enableenemyai, eosLoginEpicViaSteam, eosStat, eosUnlink, eventmanager, eventstats, explosion, findentityids, fire, fixhulls, fixitems, flipx, followsub, forcebeaconstation, forcewreck, fpscounter, freecamera, freeze, game, give, giveaffliction, givecommandperm, giveexperience, giveperm, giverank, givetalent, godmode, godmode_mainsub, growthdelay, head, heal, healme, help, hidemonsters, hudlayoutdebugdraw, interactdebugdraw, itemassemblies, itemcomponentdocumentation, items, jointscale, kick, kickid, kill, killall, killdisconnectedtimer, killmonsters, lighting, limbscale, listcloudfiles, listcoroutines, listlocations, listsuitabletreatments, listtasks, loadanimation, loadtexts, loadwearable, lock, lockx, locky, los, loslightingfreecam, mainmenu, maxupgrades, messagebox, money, monstersignoreplayer, monstersignoresub, monstersrestoretargets, monstertargetingrestrictions, msg, multiplylights, mute, netstats, oxygen, pause, power, quickstart, ragdoll, ragdollscale, readycheck, recreateragdoll, reloadcontentfile, reloadcorepackage, reloadpackage, reloadsprite, reloadwearables, removefromcloud, resetall, resetentitiesbyidentifier, resetgameanalyticsconsent, resetkarma, resetragdoll, resetselected, respawnnow, revive, revokecommandperm, revokeperm, savebinds, say, setcampaignmetadata, setclientcharacter, setdifficulty, setentityproperties, setfreecamspeed, setkarma, setlocationreputation, setmaxplayers, setpassword, setreputation, setsalary, setskill, setsteamtimelinegamemode, settainted, shake, showitemxml, showkarma, showmoney, showmonsters, showperf, showperm, showreputation, showseed, showsolditems, simulatedduplicateschance, simulatedlatency, simulatedloss, skipeventcooldown, spawn, spawnitem, spawnnpc, spawnsub, spreadsheetexport, startdedicatedserver, startitems, startlocalmptestsession, startwhenclientsready, steamnetdebug, steamtimelinetest, teleportcharacter, teleportsub, toggleaitargets, togglecampaignteleport, togglecharacternames, togglegrid, togglehud, toggleitemhighlights, togglekarma, togglekarmatestmode, togglespoofeventmanagerid, toggleupperhud, togglevoicechatfilters, traitorlist, triggerevent, triggertraitorevent, unban, unbanaddress, unbindkey, unlockmission, unlocktalents, unmute, updatetextfile, verboselogging, water, wikiimage_character, wikiimage_sub.

Полезное для STARFORGE: spawn/give/spawnitem, heal/revive/kill/godmode, freecam, control (вселиться), water/fire (рисовать воду и огонь), explosion, oxygen, power, fixitems/fixhulls, eventmanager/triggerevent, setskill, debugdraw/debugai/aitargets, lighting/los, togglehud, enablecrewai/disablecrewai, teleport, giveaffliction.

## 8. RimWorld (Data/Core/Defs)

Клавиши: WASD/стрелки — камера, PageUp/PageDown — зум, Space — пауза, 1–4 — скорость (4 — только в дебаге), Home/End — быстрее/медленнее, ,/. — пред./след. колонист, G — статистика комнаты, T — красота, Z — поиск, Alt — инспектор клетки, Ctrl — пипетка, R — призвать (драфт), F — запретить предмет, V — питание, C — отмена, X — разобрать, Q/E — повернуть, Ctrl/Shift — ×10/×100 и очередь приказов, B H Y N J U M K I L O P — 12 «Misc» для кнопок выбранного объекта.
Вкладки внизу (MainButtonDef): Архитектор (Tab), Работа F1, Расписание F2, Назначения F3, Животные F4, Дикие F5, Исследования F6, Задания F7, Мир F8, История F9, Фракции, Меню.
Режим разработчика: ; — режим бога, ` — лог, / — меню отладочных действий, ' — инспектор, ] — настройки отладки, [ — палитра, Insert — меню логов, Numpad+ — один тик. Вкладки отладки: Действия/инструменты, Настройки, Вывод.

## 9. Factorio (data/core/locale/en/core.cfg, [controls] — 147 действий)

Ключевое: WASD, R/Shift+R — поворот, Q — пипетка, Z — выбросить, F — подобрать с земли, E — инвентарь, T — технологии, M — карта, ПКМ — добывать/разобрать, ЛКМ — строить, Shift+ЛКМ — строить призрак, Shift+ПКМ/ЛКМ — копировать и вставить настройки, Ctrl+клик — быстрый перенос, Ctrl+C/X/V — чертежи, Ctrl+Z — отмена, 1–0 — панель быстрого доступа, ~ — чат и Lua-консоль (`/c`, `/editor` — редактор карты, `/cheat`), Alt — режим подробной информации, Ctrl+F5/F4 — отладочные оверлеи, Tick once/Pause/скорость — для отладки.

## 10. Что из этого брать в STARFORGE (по приоритету)

- Раскладку и модификаторы BM один в один: Shift+СКМ — указать, СКМ — сменить руку, Ctrl+ПКМ — положить в точку, Alt+клик — список клетки, Ctrl+WASD — повернуться, Numpad — части тела, H — перестать тащить, V — лечь, B — сопротивляться, R — бросок, E — быстро надеть, Shift+E/Q/B — пояс/хранилище костюма/рюкзак, Ctrl+G — передать, F/G — блок/парирование.
- MouseDrop как в BM: переноска только в интенте «захват», piggyback, переползание лёжа, тела в слипер, криокапсулу, мусоропровод, шкаф, морг; предметы на стеллаж.
- Редактор: недостающие безопасные поля — flavor text, медицинские и охранные записи, отметки по конечностям, голос (bark), группа крови, PDA, отдел СБ, снаряжение со слотами и очками.
- Админка: панель игрока (heal, TP, get/send, VV, PM, narrate, превращения, forcesay), buildmode (строить/ломать/заливать область, спавн), smites, админ-призрак F5. Из Barotrauma — консоль: spawn/give/heal/revive/kill/godmode/freecam/control/fire/water/explosion/oxygen/power/fixitems/triggerevent/debugai.
- Объекты из таблицы раздела 6, у которых в BM есть ui_interact или *_act, а у нас нет класса машины, — следующий список работ.

