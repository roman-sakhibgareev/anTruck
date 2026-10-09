# Driving: gearbox, tuning panel, surfaces, tyre tracks

**Status:** built and smoke-tested by script on the CLI (acceleration, shifts, reverse, brake, handbrake, tracks, HUD). Not yet judged by hand: the *feel* is what the F3 panel is for.

## Where the code is
| What | File |
|---|---|
| Engine + automatic gearbox (pure logic) | `Assets/Scripts/Game/Truck/Drivetrain.cs` |
| All tunable numbers (asset `Assets/Resources/DriveTuning.asset`) | `Assets/Scripts/Game/Truck/DriveTuning.cs` |
| Physics: pedals, brakes, handbrake, per-wheel grip, resistance, hooks | `Assets/Scripts/CarController.cs` |
| Surface under a wheel (splat map → 1 byte/cell) | `Assets/Scripts/Game/Truck/Surfaces.cs` |
| Persistent tyre marks | `Assets/Scripts/Game/Truck/TyreTracks.cs` |
| Tach + speedometer (HUD, lower left) | `Assets/Scripts/Game/UI/DriveGauges.cs`, wired in `GameUI.cs` |
| F3 slider panel | `Assets/Scripts/Game/UI/TuningPanel.cs` (cursor freed in `CameraFollow.HasMouseControl`) |
| Quick start (no menu) | `GameManager.DebugQuickStart`, menu `Tools/Truck Prototype/Quick start`, args `-quickstart` / `-quickcontinue` |
| Scripted pedals for tests | `DebugOptions.manualOverride/manualThrottle/manualSteer/manualBrake`, `CarController.LogDrive` + `driveLog` |

No scene rebuild needed: gauges, panel and tracks create themselves at runtime; tuning loads from Resources.

## How it works
- Gear ratios come from "speed reached at the redline in each gear" (`gearSpeedFractions` × top speed × Speed stat), 5 gears + reverse. Engine torque is scaled so wheel torque still grows with the Speed stat as before.
- Engine rpm follows the rear wheels (wheelspin flares the revs). First gear / reverse: clutch slips to `launchRpm`. Shifts cut torque for `shiftTime`, then bring it back over 0.25 s. Rev limiter at the redline. Shift decisions use the road-speed rpm, not the wheel rpm (a spinning wheel must not cause an upshift).
- Pedals: S while moving forward = service brake; from standstill = reverse. Throttle pedal has a 0.3 s rise. **Space is now a handbrake**: locks the rear axle, drops rear side grip (drift), front brakes at half power.
- Grip = tuning × surface multiplier (road / dirt / grass / field) × Grip stat, per wheel, eased over ~0.25 s. Soft ground also has more rolling resistance.
- Tracks: one flat instanced quad per ~0.6 m per wheel on soft ground, kept in 64 m cells, drawn within 170 m of the camera. Slipping wheels leave a darker, wider mark.

## Decisions and deviations
| Decision | Why |
|---|---|
| Base wheel friction stiffness 2.5 kept; multipliers `gripForward 0.65`, `gripSideways 0.55` | At 2.5 (μ≈2.5) tyres never slipped; ~1.4 on road lets the truck slide before it rolls over. |
| Wheel collider mass raised 80 → 120 kg in code | At 80 kg the tyre model rang (slip flipping ±0.5 every step) under 3000+ Nm. |
| Wheel rpm low-passed, never below road speed | Same ringing confused the gearbox into hunting. |
| Old CarController fields (`maxMotorTorque`, `maxSpeed`, steer…) removed, replaced by DriveTuning | One source of truth; old serialized values in the scene are ignored. |
| Spring stiffness/damper and anti-roll scale with `truckMass / 3500` | Keeps ride height when the bare mass slider moves. |
| Tracks drawn as instanced quads, not painted into the terrain alphamap | Painting would edit the TerrainData asset (it persists in the editor) and costs texture uploads. Quads cost memory only: 64 B each. |
| Traction control default 0.6 | Full-throttle launch on grass otherwise sat on the rev limiter with 90% wheelspin. Slider to 0 for burnouts. |
| Quick start is an EditorPref (default off) | So it never surprises a normal play session. |

## Known gaps
- Feel not judged by a human yet; all defaults (engine torque 380, 5 gear speeds, grips) are first guesses. Use F3.
- Tracks are **not saved** with the game and not shown on roads; cap 150 000 quads, then the cell farthest from the camera is dropped. Transparent quads sit 5 cm above the terrain: far terrain LOD may clip them slightly (not checked at distance).
- Only the four collider wheels leave marks (6-wheel trucks: the extra axle shares the rear marks).
- No limited-slip differential: torque is split equally between the rear wheels.
- Handbrake slide with full steer at speed was only checked for the stopping distance (it stops fast), not for the exact drift character.
- Roads are rare on the map (<1% of cells); gradient and grass drag dominate normal driving.
- Gear 1 on grass still touches the rev limiter for a moment at launch.

## Process notes
- F3 → sliders act live; **ЗАФИКСИРОВАТЬ** writes `Assets/Resources/DriveTuning.asset` (editor only). Commit that asset to keep the values. «Вернуть» restores the last locked set.
- After changing defaults in `DriveTuning.cs` an existing asset keeps its old values: delete it or edit in F3.
- Test recipe: `Quick start > New game`, then drive with `DebugOptions.manualOverride` and read `CarController.driveLog` via `unity command eval_file`.
- Files deliberately not committed: Chunk/Solid scenery assets and other pre-existing modifications.

## Implementation log
- 2026-10-09: gearbox, gauges, F3 panel, surface grip, handbrake, tyre tracks, quick start.
