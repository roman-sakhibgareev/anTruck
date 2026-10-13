# 02. Truck driving: complete specification

Unity sources (read them, this doc is the map and the numbers):
- `Assets/Scripts/CarController.cs` (537 lines) — the per-physics-step driver: pedals, steering, friction per wheel, brakes, anti-roll, downforce, resistance, stability, tracks, wheel visuals, payload.
- `Assets/Scripts/Game/Truck/Drivetrain.cs` (187) — engine + automatic gearbox, pure logic.
- `Assets/Scripts/Game/Truck/DriveTuning.cs` (230) + values in `Assets/Resources/DriveTuning.asset`.
- `Assets/Scripts/Game/Truck/TruckSpecs.cs` — per-truck factory data.
- `Assets/Scripts/Game/Truck/Surfaces.cs` — ground type under a point.
- `Assets/Scripts/Game/Truck/TruckPart.cs` (TireProfile), `TruckFuel.cs`, `TruckEntity.cs` (SlowFactor, commands).
- `Assets/Scripts/Editor/TruckChassisBuilder.cs` — wheel and collider layout.
- Scene values: `Assets/Scenes/SampleScene.unity` (WheelCollider and Rigidbody blocks).
- Design reasoning: `Docs/Design/DRIVING.md`, `TIRES.md`, `FUEL.md`, `CARGO_CAPACITY.md`.

Unity uses PhysX **WheelColliders**. Godot has no equivalent. `VehicleBody3D` is a Bullet-style raycast vehicle with one friction number per wheel and an `engine_force` in newtons; it cannot take torques in Nm, a friction curve, per-wheel brake torque or report slip the way the Unity code needs. **Recommended: write a custom raycast vehicle on a `RigidBody3D`** (section 4) that reproduces WheelCollider behaviour, then port `CarController` and `Drivetrain` on top of it almost line by line. Use Jolt physics and 50 physics ticks per second (Unity `Fixed Timestep` 0.02, gravity -9.81, `ProjectSettings/TimeManager.asset`, `DynamicsManager.asset`).

---

## 1. Body (Rigidbody)
| Field | Value | Source |
|---|---|---|
| mass | `TruckSpec.massKg × massScale(1)` + payload (kg). GAZ-AA 1810, GAZ-53 3250, GAZ-66 3440, ZIL-130 4300, ZIL-131 6135, Ural 8400, KamAZ 7080, KrAZ 11000 | `CarController.ApplyPayload` (scene value 3500 is overwritten at Awake) |
| centre of mass | truck-local **(0, -0.7, 0)** (`centerOfMassY`), held artificially low (below the ground plane of the model origin) for stability; payload pulls it 50 % of the physical way toward the payload centre (`payloadComInfluence` 0.5) | `ApplyPayload` |
| linear damping | 0 | scene |
| angular damping | max(scene 0.05, 0.6) = **0.6** | `Awake` |
| interpolation | on | `Awake` |
| collision detection | discrete | scene |
| origin | on the ground under the middle of the body box (model origin) | models |

Godot: `RigidBody3D`, `center_of_mass_mode = CUSTOM`, `center_of_mass = Vector3(0, -0.7, 0)`, `angular_damp = 0.6` (`angular_damp_mode = REPLACE`), `linear_damp = 0` (REPLACE, or the project default 0.1 will slow the truck). `can_sleep = false` while driven. Godot's `apply_force(force, position)`: **`position` is an offset from the body origin in global orientation, not a world point** — pass `world_point - global_position`.

Body colliders: boxes as children (section 8). No collider on the wheels; wheels are rays.

## 2. Wheels (WheelCollider values from the scene, GAZ-AA)
| Field | Value |
|---|---|
| count | 4 physics wheels: FL, FR, RL, RR (index 0..3). 6-wheel trucks: rear L/R collider at the mean of the two rear axles, the 4th/5th/6th wheel meshes follow it with a fixed offset |
| position (attach point) | wheel mesh centre + 0.15 m up (truck-local). GAZ-AA: x ±0.80, z +1.67 front / -1.67 rear, y = 0.43 + 0.15 = 0.58 |
| radius | wheel mesh bounds extents.y (GAZ-AA 0.425; per truck `trucks_dims.json` `wheel_r`: GAZ-53 0.48, GAZ-66 0.55, ZIL ~0.5, KrAZ 0.68...) |
| suspensionDistance | **0.3 m** |
| spring | **70000 N/m**, damper **6000 N·s/m**, targetPosition **0.5** — then scaled by `baseMass / 3500` (spring and damper), damper also × sqrt(total/base) with payload (`ApplyPayload`). GAZ-AA: spring 36 200, damper 3 100 |
| wheel mass | max(scene 80, 120) = **120 kg** (+ tire `massAdd`) |
| wheelDampingRate | 0.25 |
| forceAppPointDistance | 0 (forces act at the base of the resting wheel, i.e. near the ground contact) |
| forward friction curve | extremum slip 0.4 → value 1.0, asymptote slip 0.8 → value 0.5, **stiffness 2.5** (base, before tuning scales) |
| sideways friction curve | extremum slip 0.2 → value 1.0, asymptote slip 0.5 → value 0.75, **stiffness 2.5** |
| motor | rear wheels only (RL, RR), front motor torque 0 |
| steering | front wheels only |

Wheel visuals: each wheel mesh pivot is placed at the wheel's world pose every physics step (`UpdateWheelVisual`): position = attach − up·(current extension), rotation = steer yaw × spin about the axle. Spin angle integrates `ω·dt`.

## 3. What a PhysX WheelCollider does (the behaviour to reproduce)
Per wheel per physics step:
1. **Suspension ray** from the attach point straight down the truck's −up, length = suspensionDistance + radius.
2. **Spring force** along the truck's up at the wheel. Important Unity property (the comment at `CarController.cs:47`): *WheelColliders balance any mass at their target position*, i.e. the sprung weight is carried at the target position automatically, the spring rate only governs how stiff it is around that point. So with targetPosition 0.5 every wheel rests at half travel (wheel centre 0.15 m below the attach point = exactly where the modelled wheel is) regardless of mass. Model it as
   `N = sprung_mass·g·(up·world_up) + k·(c − c_rest) + d·dc/dt`, clamped to ≥ 0,
   where c = compression (0 = fully extended … suspensionDistance = fully compressed), c_rest = 0.5·suspensionDistance, sprung_mass = the share of the body mass this wheel carries in static balance (front/rear split from the CoM z between the axles, left/right half each).
3. **Tyre forces** at the contact point, in the wheel frame (forward = truck forward rotated by the steer angle about truck up; side = perpendicular in the ground plane):
   - forward slip `s = (ω·r − v_long) / max(|v_long|, ε)` (sign: positive when the wheel spins faster than the ground → driving; Unity reports it with the opposite sign but code only uses |slip|);
   - sideways slip ≈ slip angle `α = atan2(v_lat, |v_long|)` in radians (Unity's sideways curve extremum 0.2 ≈ 11°);
   - force = curve(|slip|) · stiffness · N, opposing the slip; the curve rises smoothly from 0 to (extremumSlip, extremumValue), falls to (asymptoteSlip, asymptoteValue), stays flat after (use a cubic Hermite between the points, Unity does);
   - **effective stiffness** each step (set by `CarController.ApplyFriction`):
     - forward: `2.5 × gripStat × gripForward(0.65) × surfaceGrip[i]` (min 0.05)
     - sideways: `2.5 × gripStat × gripSideways(0.55) × surfaceGrip[i] × axle` (min 0.05), where axle = 1 for the front, and for the rear `lerp(rearSideGripBias 0.92, handbrakeRearGrip 0.45, handbrakeBlend) × (1 + 0.25·stabilityActive·(1 − handbrakeBlend))`.
4. **Wheel spin** ω (rad/s) integrated with inertia `I = 0.5·m·r²` (120 kg, r 0.425 → 10.8 kg·m²): `I·dω/dt = motorTorque − F_long·r − brake − 0.25·ω`. Brake torque opposes ω and can stop it but never reverses it (a locked wheel has ω = 0 → full slip → braking force from the curve). Sub-step the wheel spin (4–8 sub-steps per physics tick) or the stiff tyre oscillates; Unity's WheelCollider sub-steps internally.
5. Reported per wheel: grounded, hit point/normal, forwardSlip, sidewaysSlip, rpm (= ω·30/π). `CarController` reads these.

Low-speed stability tip: at |v_long| < ~1 m/s compute the lateral impulse that would cancel the lateral contact velocity this step (`m_eff·v_lat`) and clamp it by the curve force, instead of using the slip angle; otherwise a parked truck jitters and creeps.

## 4. Godot raycast vehicle: structure
```gdscript
class_name TruckBody extends RigidBody3D
const DT_SUB := 4
var wheels := []   # per wheel: {attach: Vector3 (local), radius, susp=0.3, k, d, mass=120.0, steer=0.0,
                    #  motor=0.0, brake=0.0, omega=0.0, comp=0.0, comp_prev=0.0, grounded=false,
                    #  hit=Vector3(), normal=Vector3.UP, slip_f=0.0, slip_s=0.0, stiff_f=1.625, stiff_s=1.375, sprung=0.0}
func _physics_process(dt):
    CarController.step(self, dt)     # port of CarController.FixedUpdate: sets steer/motor/brake/stiffness per wheel
    for w in wheels: _wheel_step(w, dt)
func _wheel_step(w, dt):
    var up := global_basis.y
    var a := global_transform * w.attach
    var q := PhysicsRayQueryParameters3D.create(a, a - up * (w.susp + w.radius), TERRAIN_AND_SCENERY_MASK, [get_rid()])
    var hit := get_world_3d().direct_space_state.intersect_ray(q)
    w.grounded = not hit.is_empty()
    if not w.grounded: w.comp = 0.0; spin freely with motor/brake; return
    w.comp = clamp(w.susp + w.radius - a.distance_to(hit.position), 0.0, w.susp)
    var N := max(0.0, w.sprung * 9.81 * up.dot(Vector3.UP) + w.k * (w.comp - 0.5 * w.susp) + w.d * (w.comp - w.comp_prev) / dt)
    w.comp_prev = w.comp
    var fwd := (global_basis * Basis(Vector3.UP, steer_godot(w.steer)) * Vector3(0, 0, 1))   # +Z is the truck front
    fwd = (fwd - hit.normal * fwd.dot(hit.normal)).normalized()
    var side := hit.normal.cross(fwd).normalized()     # Godot: points to the truck's LEFT; keep signs consistent
    var p := hit.position
    var v := linear_velocity + angular_velocity.cross(p - global_transform * center_of_mass)
    var vl := v.dot(fwd); var vs := v.dot(side)
    # sub-step the wheel spin against the longitudinal force, compute F_long, F_lat from the curves (section 3)
    apply_force(hit.normal * N + fwd * F_long + side * F_lat, p - global_position)
```
- `steer_godot(deg)`: Unity steer angle is positive = **right** turn. In Godot with +Z front, a positive rotation about +Y turns the wheel to the **left**, so use `deg_to_rad(-unity_steer)`. Keep the Unity sign convention in the ported CarController code and convert only here.
- Ray mask: terrain + scenery + base structures + mounds; exclude the truck itself, ants (ants have no physics bodies in Unity), projectiles, pickups.
- Expose the same telemetry Unity has (`ForwardSpeed`, `SpeedKmh`, `Rpm`, `Gear`, `GearLabel`, slip per wheel, surface per wheel, `Report()` string). The HUD gauges and the tests read them.

If you insist on `VehicleBody3D` instead: map motor torque → `engine_force = torque / radius`, brake torque → `brake` (Godot's `brake` is an impulse-ish number, needs calibration), friction stiffness → `wheel_friction_slip`, and read rpm from `VehicleWheel3D.get_rpm()`. It will not reproduce slip-dependent behaviour (traction control, tracks, handbrake drift) faithfully. The current port does this and does not drive; see `07_GODOT_AUDIT.md`.

## 5. CarController.FixedUpdate, step by step (port this)
Inputs (`TruckCommands`): `throttle` −1..1 (W +1, S −1), `steer` −1..1 (D +1 = right, A −1 = left), `brake` bool (Space = handbrake). `inputEnabled` false while dead / garage open → no throttle, full service brake.

1. `profile = Drivetrain.Profile.Of(spec, tuning)`; re-apply payload if mass or CoM tuning changed.
2. `power = powerMultiplier(Speed stat) × cardTopSpeed × entity.SlowFactor`; tire `roadSpeedMul` (chains 0.9) blends in by the share of rear wheels on Road.
3. `forwardSpeed = dot(velocity, truck forward)`.
4. **Pedals** (`pedal` = throttle command):
   - pedal > 0.01: if forwardSpeed < −1 → service brake = pedal, else throttle = pedal; reverse = false.
   - pedal < −0.01: if forwardSpeed > 1 → service brake = −pedal, else throttle = −pedal, reverse = true.
   - pedal 0: reverse stays as the gearbox has it (`Gear < 0`).
   - out of fuel or input disabled → throttle 0.
   - ramps (per second): throttle up 2 / down 4, brake up 3 / down 6, steering input up 3 / down 5 (full travel per second).
5. **Wheel speed for the engine**: `wheelNow = (|rpm_RL| + |rpm_RR|)/2 · π/30`; low-passed `wheelOmega = lerp(wheelOmega, wheelNow, 1 − exp(−dt/0.15))`; `groundOmega = |forwardSpeed| / radius`; `drivenOmega = max(groundOmega, wheelOmega)`.
6. `drive = drivetrain.Step(dt, tuning, profile, power, radius, throttle, reverse, forwardSpeed, drivenOmega, groundOmega, cardTorque, cardShift)` (section 6).
7. **Motor torque per rear wheel** = `drive.wheelTorque × 0.5`, then traction control: `spin = max(|slipF_RL|, |slipF_RR|)`; `motor *= lerp(1, clamp01(1 − (spin − 0.45)·2.5)·0.65 + 0.35·clamp01(1 − (spin − 0.45)), tractionControl 0.6)`. Speed cap: if |forwardSpeed| > topSpeed·power·1.03 and pushing the same way → motor 0.
8. **Steering**: `speedFactor = clamp01(|v| / max(1, topSpeed·power))`; `lock = lerp(30°, 30°·0.3, speedFactor)`; grip-limited: `lock = min(lock, max(atan(wheelbase · max(0.5, 1.8·9.81·grip) / max(1, v²)) in degrees, 30°·0.35))` with grip = mean front surfaceGrip × gripStat; wheelbase = |front z − rear z| of the colliders (min 1.5; GAZ-AA 3.34). Target = steerInput × lock; the actual angle moves toward it at 60 °/s (100 °/s when the input is released). Both front wheels get the same angle (no Ackermann).
9. `handbrakeBlend` moves toward 1/0 at 8 per second. `ApplyFriction` (section 3, stiffness) and per-wheel surface grip easing: `surfaceGrip[i] = MoveTowards(surfaceGrip[i], tuning.GripOf(surface, tire), dt·4·tire.easeMul)`.
10. **Brakes** (Nm per wheel): `brakeAll = inputEnabled ? service·3000 : 3000`; `hold = (no throttle, no service, no handbrake) ? 700·clamp01(1.5 − |v|) : 0`; front = brakeAll + hold + (handbrake ? 1500 : 0); rear = brakeAll + hold + (handbrake ? 6000 : 0) + drive.engineBrake.
11. **Anti-roll** per axle: travel = (−(ground point in wheel space).y − radius) / suspensionDistance for each grounded wheel (1 if airborne); `force = (travelL − travelR) · 9000 · (mass − payload)/3500`; push left wheel position by −force·up, right by +force·up (only grounded wheels).
12. **Downforce**: `−up · 40 · |forwardSpeed|` N at the CoM.
13. **Resistance**: air `2·v²` + rolling `mass·9.81·mean(roll of grounded wheels)·clamp01(speed)`, against the velocity. Roll per surface: road 0.012, dirt 0.03, grass 0.045, field 0.065; tire mastery pulls it toward road.
14. **Stability layer** (`ApplyStability`), only with ≥ 2 wheels grounded:
    - `yaw = dot(angularVelocity, up)`; `fade = clamp01((|v| − 4)/4)·(1 − handbrakeBlend)`.
    - body slip `β = atan2(v_local.x, max(0.1, |v_local.z|))`; excess over 12° → `accel += sign(β)·sign(v)·excess·14`.
    - expected yaw (bicycle) `= v·tan(steer)/wheelbase`; if |yaw − expected| > 0.6 and same sign as yaw → `accel −= sign(excess)·(|excess| − 0.6)·6`.
    - `accel *= stabilityStrength(1)·fade`; `stabilityActive = clamp01(|accel|/3)`.
    - yaw cap `3·(1 + 0.5·handbrakeBlend)` rad/s, soft above 85 %: `accel −= sign(yaw)·(|yaw| − 0.85·cap)·25`.
    - apply as angular **acceleration** about up (`ForceMode.Acceleration` → in Godot multiply by the inertia about up, or set `angular_velocity` directly); hard clamp yaw to the cap afterwards.
    - **Sign warning**: β, yaw and steer signs all flip between Unity and Godot (handedness). Port in Unity convention in a helper that converts at the boundary, or flip all three consistently, and test with the turning tests in `08`.
15. Tracks (`StampTrack`), drive log, wheel visuals.

## 6. Drivetrain.Step (port verbatim)
Constants: torque curve over rpm/redline `x = {0, 0.2, 0.4, 0.6, 0.8, 1}` → `y = {0.45, 0.8, 1.0, 0.95, 0.78, 0.5}` (linear between); transmission efficiency 0.92; min time between shifts 0.8 s.
Tuning (DriveTuning.asset): idle 900, redline 3800, launch 1800, upshift light 2200 / full 3400, downshift 1200, shift time 0.3 s, reverse fraction 0.3, engine brake 160 Nm, rev rate 2600 rpm/s.

- **Profile**: `topSpeed = kmh/3.6`; `torque = hp·735.5 / (ω_redline·0.83) · 2.2` (ArcadePower) where ω_redline = 3800·π/30 = 397.9 rad/s; GAZ-AA: top 19.44 m/s, torque 196 (game units).
- **Gear ratios** (total, engine→wheel): `ratio = ω_redline·r / (topSpeed·power · fraction)`; fractions 4-speed {0.27, 0.52, 0.77, 1.0}, 5-speed {0.22, 0.4, 0.6, 0.8, 1.0}; reverse 0.3, negative. GAZ-AA, r 0.425: 1st 32.2, 2nd 16.7, 3rd 11.3, 4th 8.70, R −29.0.
- Direction change only below 0.8 m/s: reverse requested and Gear > 0 and speedAlong < 0.8 → Gear −1; forward requested and Gear < 0 and speedAlong > −0.8 → Gear 1.
- Revs: `mechRpm = drivenOmega·|ratio|·30/π`, `groundRpm` the same from groundOmega. `slipRpm = lerp(idle, launch, throttle)`; launching = |Gear| == 1 and mechRpm < slipRpm → target slipRpm, else max(idle, mechRpm). Rpm moves toward target at 2600 rpm/s (×1.3 when falling, ×0.8 during a shift), clamped [0.7·idle, 1.08·redline].
- Rev limiter on `min(Rpm, max(groundRpm·1.15 + 150, idle))`: cut at ≥ redline, release below redline − 250.
- AutoShift (forward only, not during a shift, ≥ 0.8 s since the last): `up = lerp(2200, 3400, clamp01(throttle·1.2))`, `down = 1200 + 300·throttle`, decided on **groundRpm**; upshift if groundRpm > up and the next gear's rpm (`groundRpm·next/cur`) > down + 300; downshift if groundRpm < down and the lower gear's rpm < 0.85·redline. A shift cuts torque for `shiftTime / max(0.2, cardShift)` s.
- Neutral (display only): throttle < 0.02 and |v| < 0.3.
- Torque: zero while shifting or limiter cut; else `p.torque · power² · cardTorque · curve(Rpm/redline) · throttle · clutch · lerp(0.3, 1, comeback)`, comeback = clamp01((sinceShift − shiftDuration)/0.25), clutch = launching ? lerp(0.55, 1, mechRpm/slipRpm) : 1.
- Output `wheelTorque = torque · ratio · 0.92` (signed, total for the axle, CarController halves it per wheel); `engineBrake` (closed throttle, not shifting, not neutral) `= 160 · clamp(|ratio|/topRatio, 1, 6) · clamp01(Rpm/redline + 0.2)` Nm per driven wheel.

## 7. Surfaces and tires
- `Surface { Road, Dirt, Grass, Field }` from the terrain splat map: dominant layer per cell (layers Ground, Dirt, Road, Wheat, Sunflower; see `Surfaces.cs`, `MapLayers.cs`). **Inside the base and on the test polygon = Road.**
- Grip multipliers: road 1.0, dirt 0.78, grass 0.62, field 0.52; × weather (rain 0.78; `WeatherSystem.GripMultiplier`).
- Tire ladder (TireProfile, garage Wheels slot; `PrototypeSceneBuilder` lines ~545-555): tier, `mastery` (grip → lerp toward road grip; roll → toward road roll), `slowResist`, `wetKeep` (rain loss cancelled), `easeMul` (grip easing speed), `fuelMul`, `roadSpeedMul` (chains 0.9), `massAdd` per wheel (+0/…/+45 kg). See `Docs/Design/TIRES.md`.

## 8. Body colliders
GAZ-AA (truck-local Unity coordinates, centre / size; negate X of centres for Godot, all of these have x = 0 or are symmetric pairs):
| Box | Centre | Size |
|---|---|---|
| Cab | (0, 1.25, 0.15) | (1.8, 1.4, 1.2) |
| Hood | (0, 0.95, 1.5) | (1.8, 0.8, 1.5) |
| BedFloor | (0, 0.8, −1.68) | (2, 0.26, 2.54) |
| BedSideL / R | (∓0.96, 1.1, −1.68) | (0.08, 0.36, 2.54) |
| BedFront | (0, 1.2, −0.5) | (2, 0.56, 0.2) |
| BedTail | (0, 1.1, −2.87) | (2, 0.36, 0.16) |
| Frame | (0, 0.62, −0.35) | (1.2, 0.3, 5.2) |
Other trucks: `TruckChassisBuilder.GeneratedColliders(spec)` formulas. The lowest box bottom is 0.47 m above the origin, wheels reach the ground at 0: the body never touches flat ground. Hull bounds for gameplay checks (gate, ants): GAZ-AA centre (0, 1.25, −0.35) size (2, 1.4, 5.2).

## 9. Other things that act on the truck
- `SlowFactor` (`TruckEntity`): ant blocking, acid; lowers `power` (top speed and torque²); tire `slowResist` reduces it.
- Payload (`SetPayload(source, kg, centre)`): upgrade pieces, cargo (10 kg per biomass unit, at the bed centre), fuel 0.75 kg/L, ammo packs. Adds mass, shifts CoM 50 %, sags wheels (`sagPerKg` 0.0003, max 0.08 m; see the gap note below).
- Fuel: `TruckFuel.cs`, burn = hp·0.27 L/h·throttle·x20 game factor; empty → throttle 0.
- Flip (F) and respawn (R/Enter) actions: `TruckEntity`/`GameManager`.

## 10. Expected numbers (GAZ-AA, flat road, no cards) for the tests
Computed from the formulas above (no measured Unity run exists yet, see "Known gaps"):
- Top speed: **70 km/h** (gear 4 at redline = 19.44 m/s; motor cut at 1.03×).
- Launch: 1st gear wheel torque at peak ≈ 196·32.2·0.92 ≈ 5 800 Nm → ≈ 13 600 N at the contact, limited by rear grip (≈ 1.63·N_rear ≈ 14 000 N): **≈ 6–7 m/s² first second**, 0→50 km/h in roughly **4–6 s** with shifts.
- Gears used: 1→2 at ~2200–3400 rpm depending on pedal; all 4 gears reached before 70 km/h.
- Turning circle at walking pace (3 m/s), full lock 30°: radius ≈ wheelbase / tan 30° = 3.34/0.577 ≈ **5.8 m** (centre of the rear axle).
- At 15 m/s: lock ≈ 13.8° (speed fade) → geometric radius ≈ 13.6 m; with real grip it drifts wider; body slip must stay < ~15° and the truck must not spin (stability layer).
- Handbrake at 40 km/h with full lock: the tail steps out (rear side grip × 0.45), yaw rate cap 4.5 rad/s, no full spin unless held.
- Parked on a 15 % slope with no input: does not roll (hold brake 700 Nm/wheel below 1.5 m/s).

## Known gaps (Unity side)
- No recorded Unity measurement of acceleration times or turning radius; numbers above are computed. To measure in Unity: open the project, F1 → test polygon, script pedals with `DebugOptions.manualOverride`, set `CarController.LogDrive = true` and read `driveLog` (see memory note *unity-cli-recipes*).
- The payload sag adds to `targetPosition`; Unity's manual describes targetPosition 1 as fully extended, so the sag direction in Unity may actually raise the wheel. Harmless at the default payloads; do not copy blindly, make a loaded bed squat.
- Unity's exact slip definitions inside PhysX are not documented; the formulas in section 3 are the standard ones and must be calibrated against section 10.
