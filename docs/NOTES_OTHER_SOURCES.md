# Notes: what is worth taking from WhiteMoon, Celadon (Shiptest) and SierraBay12

A working list for STARFORGE, written 2026-11-20 after a first pass over the three source trees on D:. Each line says
where the thing lives and why it is worth having. The "first" marks are what I would port next.

## WhiteMoon (D:\WhiteMoon-Station-master): tg + Skyrat/Bubberstation modules

- **Liquids** (`modular_skyrat/modules/liquids`, `modular_zubbers/.../liquids/height_floors.dm`): reagents spill as
  liquid that flows tile to tile, pools, floods rooms, can be swum through and drained. First: STARFORGE already has
  reagents and floors with height; a flood after a broken pipe or a burst tank is the kind of chaos the user wants.
- **Wiremod / circuits** (`modular_zubbers/.../wiremod`, `modular_skyrat/modules/additional_circuit`): shells and
  components wired by players into their own machines and drones. First for "build anything you can imagine".
- **Inflatable walls and doors** (`inflatables`): quick airtight barriers from a box; puncture, deflate, repack.
- **Barricades** (`barricades`): wooden and metal barricades and sandbags built from stacks, with integrity.
- **Polarized windows** (`polarized_windows`): a controller dims a group of windows; good with the new light.
- **Window airbags** (`window_airbags`): a broken window seals itself with an airbag once.
- **Mounted machine gun** (`mounted_machine_gun`): a deployable gun you sit behind.
- **Colony fabricator** (`colony_fabricator`) and **primitive production** (`primitive_production`, `primitive_cooking_additions`, `stone`): build a base from raw rock and ore with kilns, looms, anvils.
- **Reagent forging** (`reagent_forging`): forge a blade at an anvil, then imbue it with reagents it injects on hit.
- **Tram** (`modular_zubbers/.../bubber_tram`): a moving tram line through the station.
- **Mold** (`mold`): a blob-like spreading biohazard with structures that fire spores or spawn mobs; a PvE event.
- **CME event** (`cme`): random EMPs across the station.
- **Supermatter emergency stop** (`delam_emergency_stop`): a SCRAM button in the first 30 minutes.
- **APC arcing** (`apc_arcing`): overloaded APCs throw arcs; fits the power simulation.
- **Pixel shift** (`pixel_shift`) and **interaction menu** (`interaction_menu`): small RP quality of life.
- **Shelves** (`modular_zubbers/.../shelves`), **lunchbox**, **nanites**, **bitrunning**: later.
- Not for us: `lewd_machinery`, `mkultra`, and the other adult modules (no 18+ content).

## Celadon / Shiptest (D:\Celadon Ship\Shiptest): ships in an overmap

- **Overmap** (`code/modules/overmap`: ships, planets, star systems, helm, bluespace drive, docking tickets,
  transponder): every crew flies its own ship between generated planets and stations. A big direction: the station's
  shuttles could grow into ships you steer on a sector map.
- **Overmap physics** (`mod_celadon/overmap_physics`): ships with momentum and collisions, ARPA radar, a new overmap
  look. First if we go the ship route; it matches "shuttle flights that look alive".
- **Boarding** (`mod_celadon/boarding`): a telepad to board another ship.
- **Large doors** (`mod_celadon/large_doors`): multi-tile airlocks (we have the 2-tile ones; hangar doors next).
- **Wall painter** (`mod_celadon/wall_painter`): paint walls any colour. First: cheap, fits "customise everything".
- **Outpost consoles** (`mod_celadon/outpost_console`): faction shops instead of cargo on ships.
- **Fishing** (`code/modules/fishing`), **missions** (`code/modules/missions`), **factions**, **chatter** (radio
  chatter between ships): flavour for later.
- **Ship selection rework**, **map expansion**, **pizzamat**, **sauna**: small things.

## SierraBay12 (D:\SierraBay12): Baystation with Sierra modpacks

- **ZAS atmospherics** (`code/modules/ZAS`, `xgm`): zone-based air; our atmos is tile-based, keep ours, borrow their
  explosive decompression feel (people and things sucked out through a breach).
- **Multi-Z and turbolifts** (`code/modules/multiz`, `turbolift`): real stacked decks with stairs, open space you fall
  through, and lifts between decks. First for the levels idea: decks above and below the station instead of bands.
- **Shield generators and point defense** (`shield_generators`, `pointdefense`): a hull shield and turrets that
  shoot down meteors; engineering work with a visible bubble.
- **Holomap** (`holomap`): a wall map of the deck showing where you are and alerts.
- **Vision cone** (`mods/vision_cone`): you see only in front of you; behind is dark. Pairs with the new light.
- **Gliding** (`mods/gliding`): smooth tile-to-tile movement for everything.
- **Weather** (`mods/weather`): rain, storms, ash on planets; fits Lavaland (ash storms) and the xenoarch cave.
- **Advanced landing** (`mods/advanced_landing`): a pilot puts the shuttle down on any free spot, not only on beacons.
  First with the shuttle work: land the mining shuttle where you want on Lavaland.
- **Cardiac overhaul** (`mods/cardiac_overhaul`): heart rhythms (STEMI, V-Fib, PEA, block), a vitals monitor, heart
  attacks. Fits our medicine.
- **Hallucination overhaul**, **lying refactor**, **height system** (tall and short people), **combat mode**,
  **screentips** (hover hints of what a click does): quality of life.
- **Leviathans** (overmap monsters), **impulse cannon**, **colony factions**, **tribe** (a playable primitive tribe
  on exoplanets), **psionics**, **SCP**: content packs for later.
- **Integrated circuits** (`mods/integrated_circuits`, `code/modules/integrated_electronics`): the Bay take on
  player-built devices; compare with WhiteMoon's wiremod before porting one.

## From the video the user sent (a CM-style round)

- Real shadows: light stops at walls, rooms behind are black, emergency red lamps (done: line-of-sight light,
  2 x 2 light map, screens lighting the floor before them).
- A dropship flying over with its shadow, crashing as a bomb: a huge fireball, a smoke cloud that lingers, a white
  flash. Next: a "falling shuttle" event using ShuttleView's lift and shadow and StationSim.Chaos explosions, plus a
  lingering smoke cloud effect.
- Ghost view greyed out; an ERT volunteer popup with a countdown (we have ERT calls; the popup is a UI job).

## Order I would take them

1. Wiremod-style circuits, inflatables, barricades, wall painter (building freedom).
2. Liquids (flooding).
3. Falling-shuttle crash event and lingering smoke (from the video).
4. Multi-Z decks with stairs and lifts.
5. Overmap with ship physics, advanced landing.
6. Weather on Lavaland, vision cone, cardiac rhythms.
