# FPS stress polygon

**Status (2026-10-17):** BUILT and run in Play Mode on the polygon (10 ticks, 600 light soldiers). Only spawning/chasing/cleanup was checked; no controlled FPS benchmark yet.

## What it does
F1 overlay, tab with the truck buttons: "→ полигон: нагрузка (FPS)". Teleports the truck to the polygon centre, then every 5 s ("tick") spawns 6 directions x 10 light soldiers (A10_SoldierLight, `AntRoleType.Light`) = 60 per tick, 60-80 m from the truck (random 0-60 deg start per tick, +-6 m sideways scatter), made feral so they chase the truck. Same button again = stop: clears all ants, orbs/loot piles, restores the debug flags. HUD (top left, red): alive ants, FPS, tick, total spawned.

## Where the code is
- `Assets/Scripts/Game/FpsStress.cs` (static; driven from `DebugOverlay.Update`, which also owns the HUD `stressText`).
- `DebugOverlay.cs`: button under the polygon button, `stressText`.
- `AntManager.GroundHeight/GroundNormal`: return the polygon height/up when the point is on the slab (`TestPolygon.Contains`).

## Decisions and deviations
| Choice | Why |
|---|---|
| Ground height fix in `AntManager` | Found: ants spawned at y=600 were put on the terrain (~y=0) by `GroundHeight`, 600 m below the truck, and feral ants despawn by 3D distance. So the existing "+N ants (attack)" debug buttons never worked on the polygon. Now they do. Base ants (y~0) never match `Contains` (needs y>595). |
| Feral ants (`MakeFeral`), not group/raid ants | Chase the truck at once, no group logic, not touched by the materializer (only feral despawn at materializeRadius 280 + hysteresis, spawn ring 60-80 m is far inside). |
| No cap in this mode | Requested. Global `maxMaterializedAnts` (800) only limits group ants (`AnthillSystem` budget = 800 - feral count, and its spawn loop), NOT `DebugSpawn`, so feral spawns are never refused; the budget just shrinks for group ants (none on the polygon). |
| Truck: NOT invulnerable (changed on request); infinite fuel/ammo and no level-ups while active, Bessmertie forced off, antsIgnorePlayer off | Ants should really hurt the truck; level-up panels would pause the game. Previous values saved and restored on stop. |
| Base defense ignores anything at slab height (`BaseDefense.IsInside/NearBase/LineBlocked`, `AntManager` base-circle avoidance) | Found: the base's walls/hangar footprint and its avoid-circle work in x/z only and the slab sits over the base, so ants stopped at the invisible hangar footprint (~22 m) and then at a ~55 m circle; weapon line-of-sight also saw base walls. |
| `AntManager.NoGiveUp` while active | Ants never quit a futile chase and never form the blocking arc, so they all close in. |
| Mode ends itself if the truck leaves the slab | Avoids spawning on terrain after death/teleport. |

## Known gaps
- No FPS numbers recorded. Observed (editor, background, Game view hidden, unreliable): ~178 FPS at 120 ants, ~100 at 240, ~117 at 300, ~68 at 600. Not a benchmark; use a build.
- With walls fixed the ants reach the truck and kill it within about 2 ticks (stationary truck, 100 HP). The mode keeps spawning after the truck dies (FPS still measurable). In my probes no ant ever died (alive grew by exactly 60/tick): the turret was not firing in my eval-driven run (no input/aim); not investigated.
- Editor FPS numbers above were from the first run (before the walls fix, ants were held at ~20 m).
- Light soldiers only; other types are not mixed in.
- Ring is 60-80 m; edge clamp keeps spawns on the 800 m slab.

## Process notes
Tested with Play Mode on a temporary save slot 2 (deleted afterwards). Unity lock label `fps-stress`.

## Implementation log
- 2026-10-17 (later): user: no invincibility, ants must get close. Removed invulnerability; found and fixed invisible base walls on the slab; added NoGiveUp.
- 2026-10-17: created; ground-height fix for ants on the polygon; verified spawn/chase/stop-cleanup in Play Mode.

- 2026-11-11: `RocketStressTest.Run()` (eval in a running game): 400 feral light ants, quad Fagot, phases idle / manual fire / auto fire, writes persistentDataPath/rocket_stress.txt, restores flags itself (`WeaponController.TestTrigger` holds the manual trigger). Editor result: 400 ants alone ~28 ms/frame; firing added nothing measurable, but the quad Fagot only keeps 1-3 rockets in flight.
- 2026-11-11: perf pass at 600 ants. `PoiBuilding.TopAt` broad-phase cache (idle 22->16 ms, the real win). Smoke puffs: cap 450, wider spacing, tint set per 1/12 of life (no measurable gain). Merged blast gore: after 5 bodies per blast (`AntManager.BlastFullGore`) the rest throw 1 limb and no per-body blood; one big cloud/burst per blast. Gib shadows/probes off (no gain). `RocketStressTest` now mutes audio and disables the mouse device while running. Editor result: manual fire 22-25 ms vs idle 16 ms; remaining cost is mostly rendering and rocket count (editor numbers, +3-6 ms editor UI).
- 2026-11-11 (later): `PoiBuilding.TopAt` coarse 48 m grid, Animate camera position read once per frame. 600 ants: idle 16.1 -> 14.6 ms (68 fps), manual fire 22-24 -> 20-23 ms.
- 2026-11-11 (later): rocket smoke drawn with Graphics.RenderMeshInstanced (24 pre-tinted shared materials, puffs are structs, cap 1200, original density back). Frame time unchanged within noise at 1000 ants (firing 25-28 ms vs idle 19 ms in the editor): smoke was never the bottleneck. Remaining firing delta is BehaviourUpdate +2.5, RenderLoop/BuildDrawLists +3.5, editor UI +2.5; needs a dev build to split editor from game. 1000 ants idle = 19 ms editor, UpdateAnts only 6.6 ms, so a GPU-crowd rewrite is not justified yet.
- 2026-11-11 (later): dev build measurement. `PlayerBuild.RunPerf()` -> `Builds/perf/anTruck.exe` (Development, never zipped); run with `-rocketstress -ants 1000` (`RocketStressAuto`: new game slot 3, test, quit; result in persistentDataPath). 1000 ants, 1080p window, Mono dev build: idle 16.0 ms (62 fps, CPU main 16, GPU 2.8); manual seeker-on 16.7 (60); seeker-off 19.2 (52); no gibs 20.2 (50); auto 23.7 (42). CPU bound, GPU idle. Editor numbers overstated by ~3 ms idle and ~8 ms firing.
- 2026-11-11 (later): ant renderers get lightProbeUsage/reflectionProbeUsage Off (scene has no LightProbeGroup, shader SampleSH = ambient either way); no measurable frame gain. Auto-aim phase stays ~2-7 ms above manual (more kills and explosions per second, no single hot marker found). IL2CPP: Windows IL2CPP module is NOT installed (only *_mono variations), Mono build only.
- 2026-11-11 (later): IL2CPP dev build (`PlayerBuild.RunPerfIl2cpp()` -> `Builds/perf_il2cpp`, 5.8 min, 2.9 GB dev). 1000 ants, 1080p: idle 12.3 ms (81 fps) vs Mono 16.0; manual seeker-on 12.7 (79) vs 16.7; seeker-off 14.7 (68) vs 19.2; no gibs 15.9 (63) vs 20.2; auto 17.8 (56) vs 23.7. About 25% faster everywhere, CPU bound still. Project setting still Mono.
- 2026-11-11 (later): far-ant think throttle (`AntManager.ThinkThrottle`, SkipThink/Coast): calm ants >60 m from every truck and >100 m from the base think every 2nd frame (by id) with the summed dt, coasting on the last velocity in between; elites, giants, queens, hurt, fighting, jumping, status ants always think. 1000 ants all 85-110 m away (x2 lane, editor): idle 21.6 -> 11.8 ms. No gain while firing (killed/hurt ants are exempt, rockets dominate). Not checked visually for stutter.
