# STARFORGE nightly report — 2026-11-25/26

Branches:
- `nightly` (D:\STARFORGE): Unity 5.6, the test bench; every change lands here first.
- `unity7` (D:\STARFORGE_u7): Unity 7.0 alpha 20 with URP; `nightly` is merged into it after each step.

## What was done

### Unity 7: the picture comes back
- Unity 7 has no built-in render pipeline, so cameras drew nothing (an all-black screen).
  - URP 17.7 is added. The project's own pipeline asset lives in `Resources/Rendering/STARFORGE_URP.asset`.
  - `Unity7Boot` switches to that asset before the first scene, so it works whatever ProjectSettings say.
  - `Assets/Editor/StarforgeURP.cs` makes and assigns the asset.
- Under URP, `Sprites/Default` draws nothing from a MeshRenderer. Walls, shadows, decals, items on the floor and smoke had all vanished.
  - Fix: the new `Shaders/SpriteMesh.shader`. `StationRenderer.DefaultSpriteMaterial` uses it under a scriptable pipeline.
- Unity 7 passes a SpriteRenderer's colour through `_RendererColor`, not vertex colour. Glows came out white, and a torch's halo became a white disc in the middle (the user's "свет от фонарей светит в центре слишком ярко").
  - Fix: `Additive` and `SpriteMesh` multiply by `_RendererColor`. The engine sets only one of the two, so 5.6 is unchanged.
  - The torch's light in the light map is a little softer too.
- `PostFX` (bloom, grading, vignette): under a scriptable pipeline it renders through a render target and is put on screen after the cameras. On 5.6 it is still `OnRenderImage`.
- Old compiler errors fixed: `ScreenCapture.CaptureScreenshot`, `BuildReport`, and a C# scope error in the demo.

### Effects
- `View/VfxView.cs`, a particle pool on sprites (both engines), fed by the simulation's effect events:
  - explosions: a flash that lights the room through `StationRenderer.Flash`, a fireball, embers, a dust ring, a smoke column, a scorch mark;
  - fire: embers, smoke, flickering light;
  - shots: a muzzle flash with light, gun smoke, a tracer streak, sparks and dust at the hit.
- Emissive particles draw above the light map; smoke draws below it, so smoke is dark in a dark room.

### Ghosts and roles
- The death screen, the ghost (the body, see-through, wounded) and the observer bar came in v0.80.
- Main menu "Наблюдатель": the whole shift as a ghost. The body the sim needs waits at CentCom. The "to body" and "into body" buttons are off.
- Ghost roles come from every BM spawner on the maps (`collect_ghost_roles` in import_station.py), 14 of them.
- STARFORGE's own roles:
  - Потерпевший крушение (a castaway on the planetoid);
  - Ксеноархеолог-одиночка (a lone xenoarchaeologist in the dig cave);
  - Дрейфующий космонавт (an astronaut adrift on a derelict).

### Worlds
- Day and night (`StationSim.DayNight.cs`): the sky lights every outdoor tile, with a colour per planet type and orange dawns and dusks.
  - Lavaland and lava worlds always have day.
  - The air's temperature follows the sun.
  - Lavaland's surface was dark before; now it is lit.
- Weather: rain and storms, snow and blizzards, dust and sandstorms, ash with embers, fireflies.
- Planetoid terrain:
  - patches of ground;
  - a mountain rim;
  - trees spaced apart;
  - trails out of the home.
  - The home is only its buildings (a wooden floor, daylight inside); the asteroid round it is now planet ground.

### Sound
- Footsteps as in BM: each turf's footstep var (wood, carpet, grass, sand and rock, water, lava, catwalk) decides the sound.
- The planetoid's grounds carry their own footsteps (from Celadon's turfs).
- 27 BM footstep sounds are added.

### Atlas
- `Tools/compact_atlas.py`: the station's sheets are numbered without gaps; 10 stale 2048² sheets that were loaded for nothing are gone.
- `rock_smoothing.py` now numbers its sheet after the station's own.

### Day 2 (2026-11-26): the planetoid made playable
The user's complaints and what was done:
- Gaps to space: nothing was open to space. The black jagged edges came from see-through shore and smoothing sprites. All ground sprites are now opaque.
- Wooden floor: a one-tile ring of floor round the hermit's buildings. Gone; only the built tiles are indoors.
- Trees over the shuttle: no trees within 5 tiles of the home; the doorstep gets grass, flowers and stones.
- Dead and empty: each world's own rock (Celadon bitmask walls), the game's ground icons, seas animated, cloud shadows, more flora, ground edges over neighbours.
- Sound: world ambience and weather sounds.
- Infinite dorms; shuttle engines spool up visibly and audibly at the dock.

### UI
- The changelog window "Список изменений" in the main menu: all 182 entries of MODLOG, with sub-items and a search.

## Files
- New:
  - `Assets/STARFORGE/Scripts/Station/View/VfxView.cs`
  - `Assets/STARFORGE/Scripts/Station/Simulation/StationSim.DayNight.cs`
  - `Assets/STARFORGE/Scripts/Station/UI/StationUI.Changelog.cs`
  - `Assets/STARFORGE/Resources/Shaders/SpriteMesh.shader`
  - `Assets/STARFORGE/Resources/Data/changelog.json`
  - `Tools/build_changelog.py`
  - on unity7 only: `Assets/Editor/StarforgeURP.cs`, `Assets/STARFORGE/Scripts/Unity7/Unity7Boot.cs`, the URP assets.
- Changed:
  - `StationRenderer.cs` (flashes, sky light, sprite material, fire glow)
  - `PostFX.cs`
  - `Additive.shader`
  - `StationSim.GhostRoles.cs` (rewritten)
  - `StationSim.Planetoid.cs`
  - `StationGame.Observer.cs`
  - `StationUI.Death.cs`
  - `StationUI.MainMenu.cs`
  - `GhostView.cs`
  - `StationData.cs`
  - `StationDemo.cs` (`-sfvfx`, `-sfplanets`)
  - `Tools/import_station.py` (ghost roles, the hermit home)
  - `Assets/Editor/StarforgeStationTools.cs` (the planetoid and roles check)

## Bugs found and fixed
1. Unity 7 drew nothing (no pipeline).
2. Unity 7 lost walls, shadows, decals, items and smoke (`Sprites/Default` on meshes).
3. Unity 7 drew white glows and a blown-out torch centre (sprite colour lost).
4. Lavaland and the planetoid were dark: no sky light.
5. The hermit home sat in a dark 50×50 blob: the whole asteroid had become indoors.
6. A burning floor was saturated yellow (overlapping glows and flashes).
7. The importer crashed on a spawner with no text field.

## Tests
See NIGHTLY_TEST_RESULTS.md.

## Not finished
- Non-human ghost roles (golem shells, ash walker eggs).
- Planet rock in each world's own look: Celadon uses bitmask smoothing, which is not supported yet.
- Infinite dorms; lifts between decks; a Celadon-style overmap.
- Shuttle and planet sound design.
- The Unity 7 editor's "trial version" watermark comes from the editor's licence, not from the project.

## Next
1. Planet rock looks from Celadon (bitmask smoothing).
2. Sound: footsteps by floor type, ambience per world, engine hum.
3. Infinite dorms on demand.
4. Shuttle feel: plume by thrust, launch alarm, camera kick.

## 2026-11-26
- Shuttle crash event (v0.86): a falling hull with a fire-and-smoke trail, its shadow closing in, then a blast, lingering smoke and wreckage. Admin event plus a rare random one.
- Airlock painter (v0.87, BM): repaints airlocks with BM's paint jobs, uses toner charges.
- Archives: D:\STARFORGE_work\STARFORGE_v0.86_win64.zip (Unity 5.6), STARFORGE_v0.86_u7_win64.zip (Unity 7), STARFORGE_v0.86_source.zip.
- Quick tests: runs 170 and 172 OK. Run 171 failed: the new painter test wrongly assumed a public door exists on the map; fixed in run 172.
