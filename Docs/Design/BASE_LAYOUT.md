# Base layout: rectangle, two gates, drive-through garage as the objective

**Status:** built, compiled and checked in Play Mode with the debug harness (see log). The HQ building is gone; the garage (hangar) is the ants' main objective. Visuals not looked at; balance untested.

## What changed
| Before | Now |
|---|---|
| Square base, 80 m inner (6400 m2) | **64 x 128 m inner rectangle** (8192 m2, 1:2), `BaseController.innerHalfSize = (32, 64)` |
| One gate in the north wall | **Two gates**, one in each short end (north +Z, south -Z), 10 m wide, independent (own open state, enemy lock, E key) |
| HQ building (10x10 m) in the middle, 8000 HP, loses the base | **No HQ.** The garage is a `BaseStructure` (`StructureKind.Garage`) with the hangar footprint and `garageHealth` 8000; destroying it loses the base (old game-over path) |
| Hangar 24 x 30 m at (-22,-22), one door north | Hangar **28 x 38 m** in the middle of the base, **door in each short wall** (14 m wide), drive-through in line with the gates; turntable in the middle |
| 4 corner towers | **6 towers**: 4 corners + the middle of the east and west walls (the 128 m walls were out of the corner guns' reach) |
| Fuel station (24, -8) | (22.5, -30), east yard, south of the garage |

## Where the code is
- `Game/Base/BaseDefense.cs`: `halfX/halfZ`, `AddGatedRun`, `GateUnit` / `Gates`, per-side `sidePassable`, the garage structure (`Headquarters` / `Garage` property), `IsInside` / `NearBase` / `LineBlocked` use the rectangle.
- `Game/Base/BaseController.cs`: `GateRun` per gate (open, hold, manual E timer, enemy lock); `GatePromptFor`, `TryOpenGate`, `GateOpen` (max), `GateOpenAt(i)`.
- `Game/Base/Hangar.cs`: `Door` list (+Z and -Z), `AdaptModel` (stretches the old Blender model, mirrors front wall + doors + rail to the rear), placeholder with both doors, wall colliders from `outerSize`, `modelSize`.
- `Game/Base/BaseTowers.cs`: 6 tower positions. `Game/Environment/BaseLights.cs`: floodlights on both gates, yard posts, garage floodlight.
- `Game/Ants/AnthillSystem.cs`: `SiegePoint` is now the ray from the base centre to the rectangle grown by 16 m. `Game/Ants/MinimapUI.cs`: rectangular base marker.
- `Game/Base/BaseDefenseSettings.cs`: `garageHealth` (replaces `hqSize` / `hqHealth`), `layoutV3Migrated`.
- `Editor/PrototypeSceneBuilder.cs` (`BaseInnerX/Z`, `HangarCenter`, `FuelStationCenter`, flat terrain rectangle), `Editor/CountrysideBuilder.cs` (north road node at z=84, extra road from the south gate to the nearest southern village, grass keep-out rectangle).
- UI text: "Гараж" in the HUD bar, defeat text and the base repair window (`GameUI`, `GarageUI`).

## Decisions and deviations
| Decision | Why |
|---|---|
| API names `Headquarters`, `HeadquartersLost`, `HeadquartersDestroyed` kept on `BaseDefense` (they now mean the garage); enum member renamed `StructureKind.Garage` | `AntManager`, `GameManager`, `GameUI` and the ant tactics all call them; they are being edited by other sessions in parallel, so renaming would have produced conflicts for no behaviour gain. `Garage` is an alias property. Rename later when the files are quiet. |
| The garage needs little new ant code | The raid siege already sends workers/soldiers to `bd.Headquarters` (through a breach) and `AbstractBites` damages it; pointing that structure at the hangar makes the garage the objective. Added: inside the walls a soldier only turns on a tower within 30 m (before: any tower first), else the garage; the abstract siege splits soldier bites half tower / half garage. Raids gather at `SiegePoint` and the base centre is the garage centre. Base judgment (`BaseVerdict`) only counts live towers, so with 6 towers raids break off a little earlier than before (`baseJudgeStrengthPerTower` x6). |
| Garage footprint is a structure without a model or collider | The hangar draws itself and has its own colliders for the truck; the structure only holds health and the box ants bite. Bullets: `BaseDefense.Raycast` skips it (no collider), `ProjectileSystem` already hits the hangar colliders. No damaged look yet (HUD bar and "BASE ATTACKED" alert show the damage). |
| Rectangle 64 x 128 (8192 m2) rather than 57 x 113 (same area) | Hangar 28 m wide + 18 m yard strip each side for the fuel station (apron 15 m); same order of magnitude as 6400 m2. |
| Gates in the short ends, hangar doors in line | Truck can drive gate -> garage -> gate. Both gates and both doors lock separately when ants are within 45 m / 40 m. |
| Old Hangar.fbx stretched at runtime instead of waiting for Blender | Blender MCP is running but the open scene is a different project; rebuilding the hall there is a bigger job. Request row 25 + brief logged. The stretch scales hall parts (x 1.17, z 1.27), widens the front wall group and mirrors it; props and windows look stretched. |
| Old saves load | `structureHealth` is ignored when its length differs from the new structure count (it always does: 64 vs. new wall count); tiers and storage still restore. Rebuilt structures start at full health. |
| Roads: north node moved to (0, 84); south gate gets a road to the nearest village south of z=-150 | Otherwise the south gate leads nowhere. The map must be rebuilt to see it (Build Scene). |
| `SampleScene.unity` not committed | The base is built at runtime from code; the scene only holds the component values the builder writes. Rebuild via `Tools/Truck Prototype/Build Scene`. |

## Known gaps
- Not looked at in the editor (no screenshots): the stretched hangar model, door leaves at both ends, wall/gate look, tower positions, lamps.
- Checked only with the debug siege (24 ants), not through the real raid cycle; the abstract (unseen) siege only ran for a few seconds.
- HQ models (`Assets/Models/Base/HQ/*`) are unused now, left in the project.
- Ants chasing a truck inside the hangar still pile up at its walls (doors are solid for ants, as before).
- Breach logic assumes at most one gap per run; with two gates a raid may open both. Not played.
- Tower coverage of the 128 m walls and the new tower count (6) vs. `baseJudgeStrengthPerTower` is unbalanced.
- `Hangar.modelSize` = (24, 30): when the Blender two-exit hangar arrives set it to the new size so the stretch becomes a no-op.

## Process notes
- Rebuild the scene (Build Scene) after pulling: new base size, hangar position, roads, terrain flat zone.
- Existing scenes serialize `Hangar.outerSize`, `doorWidth`, `spotLocal`, `BaseController.innerHalfSize`; the builder sets them explicitly.
- `blenderAgentDirectory/` is not tracked by git; the mirror row and agent brief were written there but cannot be committed.

## Implementation log
- 2026-10-17: rectangle base, two gates, HQ removed, garage as objective, drive-through hangar (stretched model), 6 towers, lights, minimap, roads, docs.
- Verified (Play Mode, new game in slot 9, removed afterwards; Build Scene rebuilt without errors): 87 structures (2 gates, 6 towers, garage 8000 HP, footprint 28 x 38 at the origin); truck driven by the autopilot north outside -> gate N opened -> garage door N opened -> through the hall -> door S -> gate S -> out, no damage, `AtBase` / `InGarage` flags right, gates N and S opened independently. Debug siege (towers on hold fire): 17 ants inside, garage HP 8000 -> 0, `HeadquartersLost` true (game over path); with towers firing the 20 ants died before reaching the garage. With the truck far away the abstract siege destroyed towers and a wall.
- Not verified: the E-key lock at the second gate, hangar door lock at the rear door, old-save load, Help page (no binding changed), minimap rectangle, base lights at night, fuel station at the new place (not driven to), slot machine in the longer hall, garage camera in the longer hall.
- 2026-11-04: model COL_Prop_* colliders inside a door lane (|x| < door half width, within 9 m of an end wall) are dropped in Hangar so nothing blocks the doorway. Compiled offline, not play-tested.
- 2026-11-04: wedge ramps (SillRampFront/Rear, 1.4 m long, 0.11 m high, door width + 2 m) in front of both door sills: the floor slab ends in a 0.08-0.10 m vertical lip that could snag the truck. Checked: raycast profile 0 -> 0.094 -> 0.08 m, a GAZ-AA autopilot drove straight through both doors. No loose colliders found in the door lanes (fresh game) or near the user's reported spots (3.0, -16.9), (-2.9, -17.8) in slot 1.
