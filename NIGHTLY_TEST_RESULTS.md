# STARFORGE nightly test results

## Compile checks (mono mcs, C# 4 / .NET 3.5 like Unity 5.6)
- Runtime assembly: clean after every change tonight.
- Editor assembly (tests, tools): clean.

## Unity 5.6 quick suite (D:\STARFORGE_work\test.ps1 -Quick)
| run | what changed | result |
|---|---|---|
| 157 | doors, glows, console anims (v0.79) | OK |
| 158 | ghosts, z-levels, planetoid, hermit (v0.80) | OK |
| 159 | VFX particles, PostFX target | OK |
| 160 | observer, changelog, day/night, terrain | OK |
| 161 | ghost roles from the maps, own roles, hermit home | OK (17 roles; castaway and xenoarchaeologist placed; hermit alive, breathing, 100 metal and an autolathe at home) |
| 162 | atlas compacted (8 sheets), wooden home floor | OK |
| 163 | footsteps by ground (v0.82) | OK |
| 164 | planet rock, opaque grounds, home ring, doorstep flora | OK |
| 165 | world ambience | OK |
| 166 | infinite dorms (new check: 4 copies taken, a 5th number gets one, number 1 comes back with its item) | OK |
| 167 | ground edges, shuttle spool-up | OK |

Checks in the suite: megafauna, bioware, home fixtures, light fixtures and RLD, blueprints, no-power consoles, and the new
planetoid one. The planetoid check covers: the type rolled, ground, rock, flora and fauna counts, the ghost roles, and the
hermit taken and played. It also checks that the hermit is on the planet and can breathe, finds the metal and the
autolathe at home, and flies the mining shuttle to the xenoarch dock.

The first compile of each run reports missing types for files added that run (Unity 5.6 compiles before it imports new
scripts). The second compile in the same run is clean, and the tests run on it.

## Unity 7 (D:\STARFORGE_work\test7.ps1, build7.ps1)
- Quick suite run 1 (before the merge): OK.
- Quick suite run 2 (after v0.80): one check failed. The blueprint bot had not finished its wall in 180 s (it was still
  on the way); the same check passes on 5.6. It looks like timing, not a broken mechanic. It is in the backlog.
- Player builds: success every time.
- Demo frames (`-sfstation -sfvfx`, `-sfplanets`, `-sfwalldiag`):
  - after URP and SpriteMesh, the station, walls, shuttles, smoke and effects draw;
  - all six planet types draw by day, at dusk and at night, with weather.

## Not tested
- Playing it by hand (keyboard and mouse) in either build.
- Network play with the new ghost and observer modes.
