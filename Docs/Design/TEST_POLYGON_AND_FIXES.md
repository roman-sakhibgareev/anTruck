# Test polygon, camera yaw, anthill footing

**Status:** code written; compiles (2026-10-10). Anthill roots (Blender request #8) now in use; test polygon and footing not play-tested.

Polygon relocation and slab shadow fix implemented and compiled on 2026-11-15; no new console errors after recompile. Relocated driving, ramps, stress mode and daytime appearance have not been play-tested.

## Where the code is
- `Assets/Scripts/Game/TestPolygon.cs`: 800x800 m flat grid slab centred at (2400, 600, 0), with shadow casting disabled (1 m lines, bold 10 m lines), built on first use; counts as Road for grip (`Surfaces.At`). F1 overlay button "→ полигон (плоская сетка)". `DebugOptions.TeleportTruck(pos, exactHeight)`.
- `Assets/Scripts/Game/FpsStress.cs` and `Assets/Scripts/Game/RampTest.cs`: spawn bounds, ramps and driving starts use `TestPolygon.Centre`.
- `CameraFollow.cs`: yaw wrapped with `Mathf.Repeat`.
- `Drivetrain.Step`: rev limiter judged on road-speed revs.
- `AnthillSystem.CreateAnthill`: view sunk to the lowest ground on an 8-point ring.

## Decisions and deviations
| Choice | Why |
|---|---|
| Polygon is a raised slab teleported to, not a new start mode/terrain | No scene/start-flow changes; ants, GroundHeight, saves stay untouched. Plan said runtime Terrain + menu mode; simplified. |
| Polygon at y=600 | Above all terrain so the terrain never pokes through. |
| Polygon at x=2400; slab shadow casting off | Away from the base, within the map's ±3200 m bounds; cannot shade gameplay terrain at any sun angle. Receives shadows as before. |
| Anthill: only the view sinks, logic position unchanged | Holes/spawn logic use the centre height. |
| Footprint radius = 5*1.8^(level-1) m (hive 22) | Estimate from manifest sizes; level indexing assumed 1-based. |

## Known gaps
- Camera 360° bug: no yaw clamp exists in the code, so the wrap is likely NOT the real fix. Suspects: `HasMouseControl` dropping, `WeaponClearance` raising the barrel, ground clamp. Needs a repro with a readout; unresolved.
- Speed stall fix is unverified; heavy-truck hp/t (KrAZ, Ural, GAZ-AA) is still low and the friction curve is unchanged.
- Polygon ignores map-bounds/out-of-world checks (unchecked); no per-truck automated speed test yet.
- Real anthill fix needs the Blender skirt (REQUESTS.md row 8).

## Process notes
No scene rebuild needed. Blender MCP failed to connect this session.

## Implementation log
- 2026-10-09: first pass of all four items.
- 2026-10-09: camera 360 cause found by the user: in the built .exe (also alt+enter full screen) the cursor lock is ignored, the pointer hits the screen edge and the mouse delta dies. Fix: `CameraFollow.Update` warps the cursor to the centre when it enters the outer 20% band (skips that frame's delta). Not tested; the real reason the lock fails is unknown (the yaw wrap earlier was not the fix).
- 2026-10-10: Anthill roots (request #8): `Assets/Models/Ants/H01-H04_Anthill_L*.fbx` replaced by the agent's versions with a 3-6 m dirt skirt (visual only, markers/colliders unchanged per the agent). Imported and scene rebuilt without errors. NOT checked: appearance on a slope, whether `AnthillSystem.CreateAnthill`'s sink-to-lowest-ground is now too deep (left unchanged on purpose until seen), the AntModelCheck of markers.

- 2026-10-17: ants on the polygon: `AntManager.GroundHeight/GroundNormal` now use the slab (before, debug-spawned ants fell to terrain y~0 and despawned). FPS stress mode: `FPS_STRESS_POLYGON.md`.

- 2026-10-28: E opens the garage on the test polygon (GameManager.ProcessActions, GarageUI.Update, GameUI hint use TestPolygon.Contains). Untested in Play Mode.
- 2026-11-01: F5 toggles a truck world-coordinates readout (X/Y/Z + heading) under the speed label (`DebugOverlay.coordsText`), for reporting map bugs like invisible colliders. Listed in pause Help.
- 2026-11-01: base and hangar area checks now have a height limit: the truck on the polygon is no longer InGarage/AtBase (guns refused ants outside the hangar footprint, cargo unloaded, free repair). See RELEASE_AUDIT.md.

- 2026-11-04: F1 "+ Болванка-муравей (бессмертный)" spawns a standing soldier 15 m ahead that never loses health (`Ant.dummy`, `DebugOptions.SpawnDummyAnt`); "Убрать болванки" removes it too.
- 2026-11-15: Moved the polygon centre from (0, 600, 0) to (2400, 600, 0), disabled slab shadow casting, and updated containment, FPS spawn bounds and ramp coordinates to follow the centre. Confirmed terrain bounds ±3200 m in the live Editor; compiled successfully with no new console errors. No scene rebuild needed; Play Mode and daytime appearance remain unverified.
