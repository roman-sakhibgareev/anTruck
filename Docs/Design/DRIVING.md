# Driving: gearbox, tuning panel, surfaces, tyre tracks

**Status:** built and smoke-tested by script on the CLI (acceleration, shifts, reverse, brake, handbrake, tracks, HUD). Not yet judged by hand: the *feel* is what the F3 panel is for.

## Where the code is
| What | File |
|---|---|
| Engine + automatic gearbox (pure logic) | `Assets/Scripts/Game/Truck/Drivetrain.cs` |
| All tunable numbers (asset `Assets/Resources/DriveTuning.asset`) | `Assets/Scripts/Game/Truck/DriveTuning.cs` |
| Physics: pedals, brakes, handbrake, per-wheel grip, resistance, hooks | `Assets/Scripts/CarController.cs` |
| Surface under a wheel (splat map → 1 byte/cell) | `Assets/Scripts/Game/Truck/Surfaces.cs` |
| Tyre marks (fade after 2 in-game days) | `Assets/Scripts/Game/Truck/TyreTracks.cs` |
| Tach + speedometer (HUD, lower left) | `Assets/Scripts/Game/UI/DriveGauges.cs`, wired in `GameUI.cs` |
| F3 slider panel | `Assets/Scripts/Game/UI/TuningPanel.cs` (cursor freed in `CameraFollow.HasMouseControl`) |
| Quick start (no menu) | `GameManager.DebugQuickStart`, menu `Tools/Truck Prototype/Quick start`, args `-quickstart` / `-quickcontinue` |
| Scripted pedals for tests | `DebugOptions.manualOverride/manualThrottle/manualSteer/manualBrake`, `CarController.LogDrive` + `driveLog` |

No scene rebuild needed: gauges, panel and tracks create themselves at runtime; tuning loads from Resources.

## How it works
(Gearbox: the shifting, limiter and rev rules in this section and in the 2026-10/11 hill-climb notes below are superseded by "Manual gearbox driver", 2026-11-12.)
- Gear ratios come from "speed reached at the redline in each gear" (`gearSpeedFractions` × top speed × Speed stat), 5 gears + reverse. Engine torque is scaled so wheel torque still grows with the Speed stat as before.
- Engine rpm follows the rear wheels (wheelspin flares the revs). First gear / reverse: clutch slips to `launchRpm`. Shifts cut torque for `shiftTime`, then bring it back over 0.25 s. Rev limiter at the redline. Shift decisions use the road-speed rpm, not the wheel rpm (a spinning wheel must not cause an upshift).
- Pedals: S while moving forward = service brake; from standstill = reverse. Throttle pedal has a 0.3 s rise. **Space is now a handbrake**: locks the rear axle, drops rear side grip (drift), front brakes at half power.
- Grip = tuning × surface multiplier (road / dirt / grass / field) × Grip stat, per wheel, eased over ~0.25 s. Soft ground also has more rolling resistance.
- Tracks: one flat instanced quad per ~0.6 m per wheel on soft ground, kept in 64 m cells, drawn within 170 m of the camera. Slipping wheels leave a darker, wider mark. Marks expire after 2 in-game days (fade over the last 6 h), see log 2026-10-22.

## Per-truck factory data (added 2026-10-09)
Each chassis in `TruckSpecs` carries real numbers; `Drivetrain.Profile` turns them into the drivetrain. Engine torque = real hp converted at the redline × `ArcadePower` (2.2, real trucks are too sluggish for fun). The F3 sliders are now **multipliers** (top speed ×, power ×, mass ×) on the current truck.

| Truck | Curb kg | Top km/h | hp | Gears |
|---|---|---|---|---|
| ГАЗ-АА | 1810 | 70 | 40 | 4 |
| ГАЗ-53 | 3250 | 85 | 115 | 4 |
| ГАЗ-66 | 3440 | 95 | 115 | 4 |
| ЗИЛ-130 | 4300 | 90 | 150 | 5 |
| ЗИЛ-131 | 6135 | 80 | 150 | 5 |
| Урал-4320 | 8400 | 85 | 180 | 5 |
| КамАЗ-5320 | 7080 | 80 | 210 | 5 |
| КрАЗ-255 | 11000 | 71 | 240 | 5 |

Figures are from memory of factory data (approximate, not re-checked against a source). The chassis `speedBonus` was dropped (the real top speed replaces it); health/capacity/grip bonuses stay. The tuning asset's old absolute fields (top speed, torque, mass) were replaced by the scales, so any previously locked values were reset.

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

## Anti spin-out stability layer (2026-10-11)
Problem: a fast, hard turn could spin the truck round several times (steering lock only shrank linearly with speed, nothing limited yaw once the tail stepped out).
- **Grip-limited steer lock** (`CarController.GripLimitedLock`): lock <= atan(wheelbase * lateralG * g * grip / v^2), never below 12% of full lock. `steerLateralG` 1.8 by default (was 1.1, which made turning heavy), and the lock never drops below `minLockFraction` 0.35 of full lock.
- **Stabiliser** (`ApplyStability`): a counter-torque against yaw above the bicycle-model rate for the steering angle, a torque turning the nose toward the velocity when the body slip angle passes `slipAngleLimitDeg` (12 deg), and +25% rear side grip while it acts. Faded out by the handbrake and below ~4-8 m/s, and off with fewer than 2 wheels on the ground.
- **Yaw cap** `maxYawRate` 3 rad/s (soft above 85%, 1.5x with the handbrake).
- F3 "Устойчивость" sliders; `Report()` shows yaw and `esc`.
- Retune 2026-10-11 after "turning is too hard": full lock at 30-90 km/h on the flat polygon (GAZ-AA, `gripRoad` set to 1.0 and 0.52 to imitate road / field). Layer off: spins from ~50 km/h on field (body slip 47-55 deg) and 60 km/h on road. First defaults (1.1 g): turns sustained only 0.5-0.6 g on field at 50 km/h, radius ~2x too wide. New defaults: 0.7-0.9 g on field, 0.8-1.1 g on road, body slip stays under ~15 deg, no spin; stabiliser rarely acts (tolerance raised to 0.6 rad/s). Test is a velocity-injected full-lock transient, noisy (some runs briefly stall); the human feel is not yet judged.
- Tested earlier: GAZ-AA full lock at ~60 km/h on the polygon holds a steady turn (yaw ~0.5 rad/s, stabiliser idle). **Not tested:** hard flicks at top speed with fast trucks on field/rain, handbrake drifts, reverse. The lock is now smaller at mid speed than before, so turns are wider: raise `steerLateralG` if it feels sluggish.
- `DriveTuningDefaults.json` (read-only) was not regenerated, so "СБРОС К УМОЛЧАНИЯМ" leaves the new fields as they are.

## Speed check (2026-10-11)
User: the speedometer shows 40 km/h but the truck feels faster. The gauge is `|dot(rb.linearVelocity, forward)| * 3.6` (`CarController.SpeedKmh`). Measured on the polygon (GAZ-AA, two samples 3.3 s apart): distance travelled / time = 18.4 km/h vs the gauge average 18.3 km/h, and 12.3 vs 10.7 km/h while accelerating nonlinearly (so within sampling error); `rb.linearVelocity.magnitude` equals the gauge. The truck model is real size (GAZ-AA 5.2 m), `timeScale` 1: the gauge tells the truth, 40 km/h = 11 m/s ~ 2 truck lengths per second.
Likely reason it feels fast: the orbit camera is 8 m behind with 60 deg FOV and the map has few near landmarks. Added a physics-neutral camera effect (`CameraFollow.speedPullBack` 2.5 m and `speedFov` 7 deg at 100 km/h, smoothed, off when scoped or aiming). Judge by feel; set both to 0 to switch it off. If it still feels too fast, options are lowering `topSpeedScale` or scaling the gauge (not done).

## Known gaps
- Per-truck feel only smoke-tested (all eight accelerate, shift and top out at their own numbers); the KrAZ/Ural launch on grass is slow and spins the wheels, tyres/wheel size are the same for all trucks.
- Feel not judged by a human yet; all defaults (engine torque 380, 5 gear speeds, grips) are first guesses. Use F3.
- Tracks are saved per slot in `save_slotN.json.marks` (gzip, ~20 B/quad, see `WorldMarks.cs`, blood included); a missing file means clean ground; cap 150 000 quads, then the cell farthest from the camera is dropped. Transparent quads sit 5 cm above the terrain: far terrain LOD may clip them slightly (not checked at distance).
- Only the four collider wheels leave marks (6-wheel trucks: the extra axle shares the rear marks).
- No limited-slip differential: torque is split equally between the rear wheels.
- Handbrake slide with full steer at speed was only checked for the stopping distance (it stops fast), not for the exact drift character.
- Roads are rare on the map (<1% of cells); gradient and grass drag dominate normal driving.
- Gear 1 on grass still touches the rev limiter for a moment at launch.

- Tracks inside the hangar are suppressed (see log 2026-10-17). Verified by calling `AddSegment` in Play Mode (inside: 0 quads, outside: 1); not verified by actually driving in and out, and the purge of old quads was not exercised in play.

## Process notes
- F3 → sliders act live; **ЗАФИКСИРОВАТЬ** writes `Assets/Resources/DriveTuning.asset` (editor only). Commit that asset to keep the values. «Вернуть» restores the last locked set.
- After changing defaults in `DriveTuning.cs` an existing asset keeps its old values: delete it or edit in F3.
- Test recipe: `Quick start > New game`, then drive with `DebugOptions.manualOverride` and read `CarController.driveLog` via `unity command eval_file`.
- Files deliberately not committed: Chunk/Solid scenery assets and other pre-existing modifications.

## Sharing settings with testers
- F3 → **ЭКСПОРТ (в буфер)** copies the current values (a short JSON with the truck name and time) to the clipboard and writes `drive_tuning_export.json` in the game's persistent data folder (Windows: `%USERPROFILE%\AppData\LocalLow\DefaultCompany\My project\`). The tester pastes it into a message.
- **ИМПОРТ (из буфера)** loads such text back (updates the sliders): that is how the developer tries a tester's values.
- In a built game **ЗАФИКСИРОВАТЬ** writes `drive_tuning.json` there; it is read at startup and overrides the shipped defaults. In the editor it writes `Assets/Resources/DriveTuning.asset` instead.
- **СБРОС К УМОЛЧАНИЯМ** loads `Assets/Resources/DriveTuningDefaults.json`, the factory values (the code defaults, generated once). It is marked read-only on disk and no game code writes it; to change the factory values deliberately, clear the read-only flag, edit/regenerate it, and tell the user. Git does not keep the read-only flag across checkouts, so that is a guard against accidents, not protection.
- Not tried in a player build (only the editor path was run); the Import reads whatever JSON follows the first `{` in the text.

## Manual gearbox driver (2026-11-12, replaces the shift logic described above)
**Status:** built, measured by script in Play Mode (flat runs and ramps, numbers below). Feel not judged by hand.

Complaint: after many passes the shifting still felt bad. Measured causes in the old code: (1) the upshift waited 0.7 s "reaction" while the engine was already on a hard fuel-cut limiter, so most of a low gear was spent at zero torque; (2) the limiter was a full cut with 250 rpm hysteresis, so top speed sawtoothed (4 s cut, 1 s pull); (3) the needle was a rate-limited estimate, not the wheels' speed through the gear; (4) the crawler 1st gear was over in ~0.5 s; (5) the reaction timers used `Time.time`, so the off-screen garage estimate (`EstimatePerformance`) never left 1st gear.

How it works now (`Drivetrain.Step` / `Decide`):
| Part | Rule |
|---|---|
| Revs | Clutch engaged: rpm = driven wheel speed x ratio (50 ms smoothing only). Below the launch revs (`launchRpm` x pedal) the clutch slips, in any gear. `revRate` only matters while the engine is free (shift, slip). |
| Shift | One sequence over `shiftTime` x truck feel: 0-20% lift + clutch in (torque fades), 20-60% neutral (revs fall towards the next gear on an upshift, blipped up on a downshift), lever in at 50% (the HUD number changes), 60-100% clutch out (revs pulled to the gear, torque eases to 70%, the rest over 0.2 s). |
| Governor | Torque fades from full at 98% to zero at 102% of the redline. No cut, no hysteresis: top speed and a held gear are steady. `Limiting` (red needle) = governor holding. |
| Engine inertia | Wheel torque / (1 + I x (ratio / radius)^2 / mass), I = 0.0011 x engine torque x `engineInertia` (F3 "Маховик"). Low gears lose most of it, so they last. Not applied while the clutch slips. |
| Upshift | At `upshiftRpmFull` (light pedal: `upshiftRpmLight`), no reaction delay, only if the next gear lands above `downshiftRpm` + 60 at the speed left after the shift and its pull beats the load x1.25 + 0.25 m/s^2. Otherwise the gear is held against the governor. Boxes with more than 6 speeds go by two under a heavy foot. |
| Downshift | Lugging (below `downshiftRpm`), cannot hold the speed (pull < load, not accelerating), or kickdown (pedal stamped within 1.2 s, revs under 50%): straight to the gear that fits, never over 93% (kickdown 80%) of the redline. 0.3 s reaction (kickdown 0.15 s); after a forced downshift no upshift for 2.5 s. |
| Pull-away gear | Tallest gear up to 26% of top speed (34% for 4-speed boxes) with 5 N/kg of pull to spare: light petrol trucks start in 2nd, a KamAZ in 4th of 10; heavy / loaded / uphill in 1st. |
| Load | `CarController` passes the hauled mass (truck + payload + trailers) and the rolling resistance under the rear wheels; grade from `transform.forward.y`; plus air drag. |

Removed: reaction delay on upshifts, hard limiter and its road-speed rule, the flat-ground "shift on spin revs" rule, `CanPullNext`, the 6 s upshift lock, the 75%-redline launch slip.

Tooling: the drivetrain is pure logic, so it was tuned in an offline console harness (stub `Mathf`/`DriveTuning`/`TruckSpec`, point mass, traction cap, slope and pedal profiles) built with Unity's bundled Roslyn; the Play Mode runs matched it within a few percent. The harness lived in the session scratchpad and is not in the repo.

Play Mode, test polygon, full throttle (`RampTest`):
| Run | Result |
|---|---|
| ZIL-130 flat | 2>3 @20.6, 3>4 @34.2, 4>5 @52 km/h; 0-60 about 6.9 s; steady 89.3 km/h at the top |
| GAZ-AA flat | 1>2 @11, 2>3 @20.8, 3>4 @35.5 km/h (0.96 s crash-box shifts) |
| KamAZ flat | pulls away in 4th, 4>6>8>10 |
| KrAZ flat | 1>2>3>4>5 @9.9/17.8/28.9/43.4 km/h, steady 71 km/h |
| ZIL-130, 40 m run-up, 12 / 18 deg | an upshift to 5th that lands on the ramp foot is taken back once (5>4), then 4th is held to the top; no hunting |
| GAZ-53 standing start 10 / 18 deg | 10 deg: 1>2>3, top in 7.7 s. 18 deg: 1st held, 18 s |
| GAZ-AA standing start 10 deg | 1st held, 19.3 s |

Known gaps:
- Acceleration is somewhat quicker than before (no dead time on the limiter): simulator 0-60 GAZ-AA 11.1, GAZ-53 5.7, ZIL-130 6.0, ZIL-131 9.3, Ural 10.6, KamAZ 6.5, KrAZ 10.7 s. Raise `engineInertia` or lower `enginePowerScale` in F3 if it is too lively.
- The driver does not see a hill coming: a shift started on the flat can land on the ramp foot (one corrective downshift).
- Not tested in Play Mode: reverse, nitro (no governor), tracked vehicles, trailers, coasting / braking downshifts and kickdown (simulator only), wheelspin launches on mud (the gear is held at the governor until the road speed fits the next gear).
- `DriveTuningDefaults.json` has no `engineInertia` (reset leaves it as it is).

## Implementation log
- 2026-11-12: gearbox rewritten as a manual box with a driver (section "Manual gearbox driver"): clutch sequence, soft governor, wheel-locked revs, load-aware up / down shifts, pull-away in 2nd, engine inertia, `engineInertia` slider; `Drivetrain` uses its own clock (garage estimate was stuck in 1st). Measured in Play Mode.
- 2026-10-09: pedal feel: gas 0→100% in 0.5 s (falls in 0.25 s), brake and steering input ramps, engine inertia (2600 rpm/s) — all sliders in F3 ("Педали и руль"). Panel now 3 columns. The read-only defaults file was regenerated to include the new fields.
- 2026-10-09: F3 export / import of tuning for testers.
- 2026-10-09: tracks and blood saved with each slot (`WorldMarks`); round trip checked: 556 quads + 4 splats → 7.6 KB, identical counts after a reload.
- 2026-10-09: road marks added (faint dark trace, darker when skidding; 8 mark kinds now).
- 2026-10-09: gearbox, gauges, F3 panel, surface grip, handbrake, tyre tracks, quick start.
- 2026-10-09: KrAZ stalled near 22 km/h: wheelspin inflated engine revs and tripped the rev limiter while the gearbox (road-speed based) never upshifted. The limiter now uses road-speed revs +15% +150 rpm (`Drivetrain.Step`). **Not play-tested**; test on the polygon (`TEST_POLYGON_AND_FIXES.md`).
- 2026-10-11: anti spin-out layer (grip-limited steer lock, yaw stabiliser, yaw cap); tires: see `TIRES.md`.
- 2026-10-11: stability layer retuned (turning was heavy: `steerLateralG` 1.8, `minLockFraction`, yaw tolerance 0.6, cap 3); speed check + speed-based camera.
- 2026-10-17: no tyre tracks on the hangar floor. `Hangar.Awake` registers its `InteriorBounds` (+0.6 m on X/Z) via `TyreTracks.RegisterNoTrackZone`; `AddSegment` drops (and consumes) pieces with either end in a zone, and `Purge()` removes already stored quads inside zones on registration and after `Read` (old saves). Chosen over a floor-surface check because `Surfaces` treats the whole base as Road, which outside the hangar must keep its faint trace. Zones are static and not removed on hangar destroy (hangar is fixed in the scene).

- 2026-10-17: gear shifts twice as long: `shiftTime` 0.3 -> 0.6 (code default, `DriveTuning.asset`, factory `DriveTuningDefaults.json`; F3 slider 'Время переключения' range widened to 0.05-1.5 s). The minimum gap between shifts was a fixed 0.8 s; it is now `shiftDuration + 0.5 s` (`ShiftRecovery`) so a longer shift never leaves the gearbox hunting before torque is back (0.3 s shift: same 0.8 s as before). Test, ГАЗ-АА flat out on a road from standstill: 0-45 km/h in 5.9 s with 0.3 s shifts vs 6.5 s with 0.6 s (about +10%, two shifts), all five gears still reached. **Trade-off:** acceleration is slightly slower; lower `shiftTime` in F3 if it feels sluggish. Not driven by hand. Engine sound follows the gearbox: see `ENGINE_AUDIO.md`. Nitro untouched (`NoLimiter`, power factor) and not re-tested.
- 2026-10-22: tyre tracks expire after `TyreTracks.LifetimeDays` = 2 in-game days (clock = `GameManager.GameTime / (dayLengthMinutes*60)`, the one `DayNightCycle` uses; the debug hour offset does not age them), fading out (smoothstep) over the last `FadeDays` = 0.25 day. Quads in a cell are grouped into time slices of 0.05 day (1 real min at a 20 min day); a slice is drawn with one alpha via a `MaterialPropertyBlock` (`_BaseColor`) and dropped whole by a sweep once a second, so its arrays are freed (no per-quad timestamps, no extra bytes per quad). Save format 2 (`-2`, slices: born day + quads); old saves (format 1) load as born now and live a full 2 days. Expired slices are also dropped right after a load. Tested via eval by advancing `GameTime` (100 quads at t0, 50 at t+1.8 d: counts 150 -> 150 at 1.95 d -> 50 at 2.01 d -> 0 cells at 3.81 d; save/reload mid-fade and after expiry consistent; old format stream reads and stays aligned for blood). `TyreTracks.DebugAge(days)` ages all marks for tests.

- 2026-10-28: tyre tracks on dirt/grass/field now look like pressed-in ruts (relief texture: dark groove with tread blocks between lighter raised edges, tinted per ground colour; road keeps the faint flat trace). Still a decal: the terrain is not displaced. `FadeDays` = 2 = `LifetimeDays`, linear fade over the whole life instead of the last 0.25 day. Not yet checked in Play Mode.

## Per-truck drivetrains (2026-10-30)
Each chassis has its own engine in `TruckSpecs` (`cylinders`, `diesel`, `redlineRpm`, `gears`, `axles`, `allWheelDrive`):

| Truck | Engine | Redline | Gears | Drive |
|---|---|---|---|---|
| GAZ-AA | 4 cyl petrol | 2600 | 4 | 4x2 |
| GAZ-53 | V8 petrol | 3400 | 4 | 4x2 |
| GAZ-66 | V8 petrol | 3400 | 4 | 4x4 |
| ZIL-130 | V8 petrol | 3400 | 5 | 4x2 |
| ZIL-131 | V8 petrol | 3400 | 5 | 6x6 |
| Ural-4320 | 6 cyl diesel | 2300 | 5 | 6x6 |
| KamAZ-5320 | V8 diesel | 2800 | 10 (splitter) | 6x4 |
| KrAZ-255 | V8 diesel | 2300 | 5 | 6x6 |

- `Drivetrain.Profile` carries `redline`, `idle` and `rpmScale = redline / 3800`. Every tuned rpm (launch, shift points, limiter margins, rev rate) is scaled by it, so the F3 tuning still means the same thing on every truck. Tach scale, HUD and engine sound read `CarController.RedlineRpm/IdleRpm`.
- Gear fractions: the old tables for 4-5 gears, geometric above (first gear 0.165). Shift time x sqrt(5/gears). With more than 6 gears and throttle > 0.7, the box skips a gear when gear+2 still pulls (KamAZ 0-60 went from 11.6 to 8.7 s).
- 2026-11-09 hill-climb pass (untested): real-box gear fractions (4-speed .155/.325/.585/1, 5-speed .135/.245/.44/.68/1, splitter first .09); upshift/downshift rpm 2600/1100 and next-gear margin 150; 1st-gear clutch slip rises to 75% redline with the pedal down; no upshift while the truck is not gaining speed at pedal >70% (lugging), downshift when it is slowing. Cause of stalling: 1st gear was too tall and the box upshifted into a gear that could not pull the slope.
- 2026-11-09: upshift also checks the slope (`CarController` passes `transform.forward.y`): above ~3% grade the box shifts up only if the next gear's wheel force at the resulting revs beats grade + rolling + drag by 25% (`Drivetrain.CanPullNext`). Untested.
- AWD: motor torque is split front/rear (`frontDriveShare` 0.5 for 4x4 and tracks, 1/3 for 6x6). Traction control counts the front wheels too. Three-axle trucks get rear forward grip x1.2 (`TandemForwardGrip`).
- **Root cause of "БУКСУЕТ" at 20-40 km/h on heavy trucks:** rear-drive only, plus WheelCollider instability under 25-30 kN wheel loads with 120 kg wheels (wheel rpm flipped sign every step). Fix: AWD, `ConfigureVehicleSubsteps(5, 12, 15)`, and wheel mass = max(120, truck mass x 0.025).
- Wheelspin effects depend on the surface (`EmitWheelSpin`):
  - road: pale rubber smoke
  - dirt: brown dust and gravel (mud when raining)
  - grass: light dust, green clippings and clods
  - field: low heavy cloud and big clods
  - All use `ImpactFx.Spray` / dust.
- Exhaust: `EmitExhaust` puffs from the left rear of the cab; the rate follows rpm, and the soot follows load (darker on diesels).

Test, road 0-60 km/h at full throttle (almost no spin): GAZ-AA 12.0 s, GAZ-53 8.0, GAZ-66 7.1, ZIL-130 7.7, ZIL-131 10.0, Ural 10.1, KamAZ 8.7, KrAZ 10.3 (before the fix it could not reach 40). On a field, AWD trucks reach 0-60 in about 14 s with little spin; rear-drive trucks spin somewhat (intended). Spin particles were counted in Play Mode (dust and chips emit on grass). They are small from the chase camera, so the size is to be judged by eye.

## Truck character (2026-11-02)
Complaint: "all trucks have the same speed and acceleration". The factory numbers already differed, but power-to-weight is only 21-35 hp/t across the range and everything else (torque curve, rev rate, shift time, pedal, steering) was shared, so they drove alike. Now:
- **Power spread:** torque x (hp per tonne / 28)^0.5 in `Drivetrain.Profile.Of`, so light petrol trucks pull clearly harder than heavy 6x6 diesels.
- **Torque curves:** petrol (weak low end, wants revs) vs diesel (pulls from idle, flat, falls at the governor), chosen by `TruckSpec.diesel` (`Drivetrain.PetrolY/DieselY`, replaced the one shared curve).
- **`TruckSpec.DriveFeel`** (per-id table, multipliers of DriveTuning): `rev` engine inertia, `shift` shift duration (GAZ-AA crash box 1.6, KrAZ 1.5, KamAZ 1.0), `throttle` pedal rise (diesel lag, KrAZ 0.6), `steerRate` (KrAZ 0.7 ... GAZ-66 1.15), `steerLock` (GAZ-66 1.08 ... KrAZ 0.85). Applied in `Drivetrain.Step` and `CarController.FixedUpdate`.
- Unchanged: real top speeds (70-95 km/h), brakes (one fixed torque, so heavy trucks already stop longer), wheel positions per chassis (wheelbase / turning circle).

Test, test-polygon slab, full throttle (0-40 / 0-60 s): GAZ-AA 7.4/14.9, GAZ-53 3.9/7.0, GAZ-66 3.4/6.6, ZIL-130 3.7/6.6, ZIL-131 5.9/11.1, Ural 7.1/12.3, KamAZ 4.8/8.0, KrAZ 8.5/13.6 (old 0-60 spread 7.1-12.0). Known gap: the starting GAZ-AA got slower (12.0 to 14.9 s); if the early game drags, raise its row in `DriveFeel` / exempt it from the spread. Steering/throttle feel not judged by hand.

- 2026-11-02: truck character (section above): power-to-weight spread, petrol/diesel curves, per-truck rev/shift/throttle/steer. Compiled, acceleration measured by script.
- 2026-10-30: per-truck engines, AWD/6x6 torque split, wheel substeps and mass, KamAZ skip-shift, surface wheelspin effects, exhaust (see the section above). Compiled and tested by script in Play Mode.
- 2026-11-02: tyre tracks were black at night (unlit colour x0.2). Now multiply-blended (`_SrcBlend=DstColor`, `_DstBlend=OneMinusSrcAlpha`, URP Unlit, no extra keyword): a mark scales the lit ground under it (groove ~0.62, raised edges 1.12, road trace 0.3), so it matches day, night and headlights; texture stores alpha*light/2, colour = (2*strength*tint, strength), fade scales both. No night shading any more. Compiles, not looked at in Play Mode.
- 2026-11-02: garage truck stats showed the old Speed stat (TruckDefinition.speed x chassis speedBonus, which no truck sets) = same speed for every truck, and no acceleration. Now `CarController.EstimatePerformance` runs the real Drivetrain off-screen (flat road, full throttle, air drag + road roll, payload; no trailers/wheelspin) for the top speed actually reached and 0-60 km/h time; GarageView shows both (before -> after on preview), engine page uses it too. `TruckStats.TopSpeed` (HUD) now uses the truck's factory top speed. Not play-tested.
- 2026-11-07: loose ground / heavy rain keeps only 40% of the traction control (looseTractionControl) and the wheelspin effect works up to 18 m/s (wheelSpinMaxSpeed), so tyres can spin while rolling off-road. Compiles, not driven.
- 2026-11-09: ramp climb gearbox fixes. Test rig `RampTest.cs` (ramps of chosen grades on the polygon, scripted full-throttle climb, trace of speed/gear/rpm). Found: (1) a stopped truck kept its gear and launched in 3rd/4th, stepping down one gear per second: now back in 1st below 1.5 m/s; (2) on a grade with spinning wheels the box shifted on the spin revs (engine revs, not road speed) and `CanPullNext` believed them, so a standing start on a 14-26 deg ramp upshifted at ~7 km/h and hunted 1-2-1-2 up the whole ramp (GAZ-53 18 deg: 24.6 s, now 9.0 s): the spin rule now applies on flat ground only (`curSlope < 0.03`). Later the same day: the launch reset applies only below 0.6 m/s (1.5 was 5.4 km/h and dropped a slow 2nd to 1st on every ramp), `CanPullNext` judges the next gear at the speed left after the shift (grade braking x0.35), and a downshift on a grade blocks upshifts for 6 s. Standing starts on 10/18/24 deg: GAZ-53 10 deg 6.6 s with a single 1>2, no hunting; GAZ-AA (weak) still shifts once per 6 s on 10 deg.
- 2026-11-10: `Drivetrain.AutoShift` rewritten as one driver decision: wanted gear from revs (upshift/downshift rpm), slope (`CanPullNext` on a grade, 6 s no-upshift after a downshift on a grade, drop a gear when slowing on a climb), and a reaction delay (0.7 s up, 0.35 s down) before the shift (then the usual clutch torque cut). Removed the lugging/accel hold rules. Ramp test Killdozer: 18/24 deg stay in 1st (no 1-2-1-2), 14 deg 23 s (was 25). `Drivetrain.DebugLockGear` forces a gear in tests.
