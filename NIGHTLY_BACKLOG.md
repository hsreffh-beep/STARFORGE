# STARFORGE nightly backlog

Ordered by priority: crashes and broken visuals first, then what the user asked for, then systems that are half done.

## Done this night
- [x] Unity 7 renders nothing (built-in pipeline removed) → URP 17.7 asset in Resources, switched on at start.
- [x] Unity 7: walls, shadows, decals, items and smoke missing → own SpriteMesh shader instead of Sprites/Default.
- [x] Unity 7: coloured glows came out white, torch light a white hole → sprite colour through _RendererColor.
- [x] Post-processing under URP (bloom, grading, vignette) through a render target.
- [x] Explosion, fire and gunfire particles (VfxView), flashes that light the tiles.
- [x] "Наблюдатель" in the main menu: watch a shift as a ghost from the start.
- [x] Changelog window with every MODLOG entry and its sub-items.
- [x] Day and night on the planetoid and Lavaland's surface; lava worlds always day; night cools the air.
- [x] Planetoid terrain: patches instead of noise, a mountain rim, spaced trees, trails out of the hermit home.
- [x] The hermit home: only what was built is indoors; the asteroid round it becomes the planet.
- [x] Ghost roles from every BM spawner on the maps, plus three of STARFORGE's own.
- [x] Planet weather: rain, storms, snow, blizzards, dust, sandstorms, ash, fireflies.
- [x] Footsteps by ground (BM footstep families), the planetoid's grounds too.
- [x] Atlas sheets compacted; stale sheets removed.

## Next
- [ ] Ghost roles for non-human spawners (golem shells, ash walker eggs, drones): need a non-human player body.
- [ ] Planet rock looks: Celadon bitmask-smoothed walls (jungle, snow, sand rock) instead of grey asteroid rock everywhere.
- [ ] Shuttles as physical objects: acceleration and braking on the flight between docks, engine plume per thrust, alarms.
- [ ] Infinite dorms: rooms stamped on demand in the hotel sector, stored when empty.
- [ ] Lifts between station decks (Sierra turbolifts).
- [ ] Overmap à la Celadon: fly a shuttle between the station, Lavaland, xenoarch and the planetoid on a sector map.
- [ ] Sound: engine hum by distance, atmosphere ambience per planet (wind, rain, lava), alarms.
- [ ] Item physics in zero-g: thrown items keep drifting, bounce off walls.
- [ ] Unity 7: the blueprint bot test is slower than on 5.6 (check the sim's timing under CoreCLR).
- [ ] Unity 7 "trial version" watermark: the editor's licence (the user's Unity account), not the project.
