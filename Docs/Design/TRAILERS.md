# Gun trailers (EXPERIMENTAL)

**Status:** built and compiles; played in the editor (drive, turn, fire, save/load, death, gate, garage page). Feel and balance not judged by a human; model seen only in small in-game captures.

Why: a single truck with a pyramid of big guns on the bed looked unrealistic. Gun trailers carry additional guns instead. User sketch: small flat single-axle trailer, drawbar on the left, tail light at the rear, the turret on top of the bed.

## Where the code is
| What | File |
|---|---|
| Trailers, hitch kinematics, force on the truck, placeholder boxes | `Assets/Scripts/Game/Truck/TruckTrailers.cs` (component added to the truck in `TruckEntity.Awake`, `entity.Trailers`) |
| Trailer gun sockets as extra mounts after the truck's own | `TruckWeapons`: `TruckMountCount`, `IsTrailerMount`, `TrailerOfMount`, `SetTrailerMounts`, `ChooseTrailerSpacers` / `AnalyzeTrailer` |
| Trailer count, trailer guns, preview, save/restore, death | `TruckLoadout` (`TrailerCount`, `SetTrailerCount`, `trailerParts`, `Restore(..., trailerCount, trailerIds)`) |
| Purchase | `WorldActions.TryBuyTrailer`, `TrailerPrice` |
| Garage page "Прицепы", mount buttons "Прицеп N", hotspots | `GarageView` (`Place.Trailers`) |
| Save fields | `TruckState.trailers`, `TruckState.trailerWeapons` (old saves: 0 / null) |
| Tunables (F3 panel, third column "Прицепы (опыт)") | `DriveTuning`: `trailerMassScale`, `trailerDragScale`, `trailerSteerPenalty`, `trailerMaxAngle`; steering penalty applied in `CarController` |
| Gate stays open while a trailer is in it | `BaseController.GateTrailerOverlap` |
| Model | `Assets/Resources/Trailer/TR_Gun_Trailer.fbx` (+ copy `blenderAgentDirectory/Trucks/Trailer/`); Blender request row 23 |

## Rules
- Price: first trailer **600** bio, second **1100** (racks cost 200/450/800; a trailer is a platform that also costs speed and steering). Max **2**; the second hangs behind the first. No selling / unhitching.
- A trailer carries **one gun** on `Sock_TrailerGun`. Mount indices: truck mounts first, then trailer 1, trailer 2 (e.g. single platform + 2 trailers = mounts 0, 1, 2). Everything that works per mount (weapon list, ammo selector Q/X, manual fire switches, range ring, target switching) sees them as normal mounts.
- Weapon rules on trailer mounts: same purchase / inventory / storage rules as the truck (GARAGE_WEAPONS.md). The **chassis weight gate (NEW_GUNS.md) does not apply** to a trailer gun (the weight is on the trailer's axle).
- Truck death: trailers are lost with the truck (like platforms, cards and chassis). Guns installed on trailers are lost like installed truck guns; stored ones stay. Base lost: everything wiped as before.
- Save/load: trailer count and trailer gun ids are saved; after load the train is straight behind the truck.
- Preview: choosing "Прицеп" in the garage puts it on the truck for a look (the buy button pays); cancel removes it. Previewing trailer 2 with none owned shows both, but buying needs the first.
- Gate and hangar: the train drives through; trailers have no colliders, so walls and the closing gate do not stop them, and the gate stays open while a trailer is in the opening. They are not folded or unhitched in the hangar (garage view shows them straight behind the truck, camera orbit is unchanged).
- Ants: trailers cannot be hit (ants do not target or bite them, no own HP). Decision: keeps the first version simple; ants only hurt the truck.

## How the trailer moves
Not a rigid body. Each frame (in `LateUpdate`, from the interpolated truck pose, so it never jitters against the truck) the pose is solved from the hitch point: rigid drawbar of length L (hitch to axle) and an axle that only rolls along the trailer's heading (`roll distance s = d_along - sqrt(L² - d_perp²)`), so it cuts corners and swings out behind like a real one and also jack-knifes in reverse. The angle to what pulls it is clamped to `trailerMaxAngle` (75°). Height / pitch / roll come from raycasts under the axle and both wheels (smoothed). Wheels roll with the axle's distance. Teleports (>6 m in a frame, respawn, count change) put the train straight behind the truck.
Force on the truck (`UpdateHitchForce`, applied at the hook every physics step): trailers' mass × their smoothed acceleration along the drawbar (pulls back when the truck accelerates, pushes forward when it brakes), rolling resistance (`DriveTuning.RollOf(surface)` × `trailerDragScale`), 30% of the lateral inertia; capped at 0.3 g of trailer mass and low-passed. Mass: 450 kg frame + 220 kg when a gun is on it, × `trailerMassScale`. Turning penalty: steering lock −8% per trailer (`trailerSteerPenalty`).

## Decisions and deviations
| Decision | Why |
|---|---|
| Kinematic follow instead of rigid bodies + joints | Stable by construction (cannot flip or jitter); WheelCollider trailers on this truck setup would be a tuning project of its own. Cost: no collisions, no wheel physics of its own. |
| Pose in `LateUpdate`, forces in `FixedUpdate` | Trailer moves with the truck's interpolated pose; forces use smoothed values from the last frame. |
| Trailer guns use the lowest spacer stack, clearance against the deck and the truck body (straight pose) | The cab-roof rule (axis ≥ cab roof + 0.35 m) of `ChooseSpacers` would put the gun on a 3 m tower on a low trailer. |
| Trailer sockets appended to `TruckWeapons.mounts`, trailer guns kept apart in `TruckLoadout.trailerParts` | Truck mount count changes with platform / chassis; keeping the trailer guns separate stops them shifting index when the platform changes; they are reinstalled after every refit. |
| Truck death loses trailers | Same as platforms and chassis (all reset); no separate rule to remember. |
| Force caps, accel clamp (8 m/s²), lateral 30% | First version pulled the truck down from 30 to 4 km/h in a full-lock turn (jack-knife clamp jumps counted as acceleration). |
| Model in `Resources/Trailer/` | Loaded at runtime like the turret lamp; no scene rebuild needed. |
| Model built by Claude through the Blender MCP | Scene collection `Trailer_Build` in the live Blender, FBX exported with the project exporter (`Props/common.py export_fbx`); not saved to a .blend. |

## Known gaps
- No collisions: trailers pass through scenery, walls and the gate leaves (the truck is still stopped by them), so a train can swing through a wall in a tight turn.
- Not tested: reverse driving with trailers, very steep slopes / water, driving with the second trailer in a village, ants on top of the trailer, multiplayer, big trucks (only the GAZ-AA was driven; trailers are 1340 kg with guns, nearly the GAZ-AA's own weight, so it is slow: ~45 km/h on grass with 2 trailers). Balance of the prices untested.
- Clearance of trailer guns is computed with the trailer straight; in a turn the barrel can clip the truck.
- Turret headlight is only on mount 0. The F3 mass slider reaches the trailer every 30 frames.
- Garage camera framing is unchanged; with two trailers the far one is at the edge of the orbit view. Hotspot labels overlap (already true with many mounts).
- The trailer model is a first, simple version (≈200 polys); the Blender agent may restyle it (keep names/sockets/origin).
- Tail lights are plain meshes (no emission), no brake light logic.
- `DriveTuningDefaults.json` was not regenerated: "reset to defaults" leaves the four new trailer values as they are.

## Process notes
- No scene rebuild needed (trailers and their component are created at runtime).
- Test: `NewGame(slot)`, `baseController.State.storage = 9000`, `WorldActions.TryBuyTrailer(playerId)` twice, `WorldActions.TryPurchasePart(pid, "weapon_spas12", truck.Weapons.TruckMountCount)` for trailer 1, `+1` for trailer 2; `truck.Trailers.Report()` prints angles / forces. Drive with `DebugOptions.manualOverride` as in DRIVING.md.
- Files deliberately left out of the commit: `SampleScene.unity` and the many other uncommitted changes of parallel sessions.

## Implementation log
- 2026-10-17: Blender model `TR_Gun_Trailer` via the MCP; `TruckTrailers`, extra mounts, loadout / save / preview / death handling, garage "Прицепы" page, F3 sliders, gate hold-open. Play-tested: drive (straight, circle at 30 km/h, trailer angles 14-20°, clamp at 75° when stuck against a wall), guns on all three mounts fired at ants, platform / chassis preview refits keep trailer guns, save round trip, death, gate with a 2-trailer train.
