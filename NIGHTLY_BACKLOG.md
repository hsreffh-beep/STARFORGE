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

- [x] Planetoid look: own rock per world, opaque grounds, animated seas, cloud shadows, doorstep flora, ground edges.
- [x] World ambience and weather sounds.
- [x] Infinite dorms.
- [x] Shuttle spool-up at the dock.

## Next
- [x] Ground edges read weakly (grass to sand still stepped): check which grounds have edge states and the underlay choice.
- [ ] Ghost roles for non-human spawners (golem shells, ash walker eggs, drones): need a non-human player body.
- [ ] Shuttles as physical objects: acceleration and braking on the flight between docks, engine plume per thrust, alarms.
- [ ] Lifts between station decks (Sierra turbolifts).
- [ ] Overmap à la Celadon: fly a shuttle between the station, Lavaland, xenoarch and the planetoid on a sector map.
- [ ] Sound: engine hum by distance, atmosphere ambience per planet (wind, rain, lava), alarms.
- [x] Item physics in zero-g: thrown items keep drifting, bounce off walls.
- [ ] Unity 7: the blueprint bot test is slower than on 5.6 (check the sim's timing under CoreCLR).
- [ ] Unity 7 "trial version" watermark: the editor's licence (the user's Unity account), not the project.

- [x] Falling-shuttle crash event (v0.86)
- [x] Airlock painter (v0.87)
- [ ] Decal painter / tile sprayer (BM airlock_painter/decal)
- [ ] Lifts between decks; Celadon-style overmap
- [ ] Non-human ghost roles (golems, drones)
