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
| Truck: invulnerable, infinite fuel/ammo, no level-ups while active | Truck must survive long enough to measure; level-up panels would pause the game. Previous values saved and restored on stop. |
| Mode ends itself if the truck leaves the slab | Avoids spawning on terrain after death/teleport. |

## Known gaps
- No FPS numbers recorded. Observed (editor, background, Game view hidden, unreliable): ~178 FPS at 120 ants, ~100 at 240, ~117 at 300, ~68 at 600. Not a benchmark; use a build.
- In the test no ant died in ~50 s (truck stationary, 600 alive): did not check why the turret did not thin them (possibly aim/engagement; not investigated).
- Light soldiers only; other types are not mixed in.
- Ring is 60-80 m; edge clamp keeps spawns on the 800 m slab.

## Process notes
Tested with Play Mode on a temporary save slot 2 (deleted afterwards). Unity lock label `fps-stress`.

## Implementation log
- 2026-10-17: created; ground-height fix for ants on the polygon; verified spawn/chase/stop-cleanup in Play Mode.
