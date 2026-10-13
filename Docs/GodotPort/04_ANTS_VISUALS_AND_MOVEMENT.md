# 04. Ants: data, movement, ground placement, animation, rendering

Unity sources:
- `Assets/Scripts/Game/AntManager.cs` (3042 lines) + partials `AntManager.Blocking.cs`, `AntManager.Shield.cs` — every **materialized** ant: pool, per-frame update, steering, contact, animation, death, corpses, weapon queries, spatial grid. Section headers in the file (`// ---------- ... ----------`) match the sections below.
- `Assets/Scripts/Game/Ants/AnthillSystem*.cs` (7 partial files, ~3800 lines) — the **abstract** simulation (groups as numbers) and the materializer.
- `Assets/Scripts/Game/Ants/AntRole.cs` + `Assets/Prototype/Ants/Role_*.asset` — per-role numbers.
- `Assets/Scripts/Game/Ants/AntGroups.cs`, `AnthillSystem.Tactics.cs` — group tactics.
- `Assets/Scripts/Editor/AntAssetBuilder.cs` — how the Animator graph is built (what clip plays when).
- `Assets/Scripts/Game/Ants/AntLimbRig.cs`, `Elites.cs`, `Evolution.cs`.
- Design docs: `ANT_MOVEMENT.md`, `ANT_BLOCKING.md`, `ANT_HEALING.md`, `WORKER_COURAGE.md`, `ANT_BASE_JUDGMENT.md`, `ANT_ENCIRCLEMENT.md`, `ENEMIES_ELITES_AND_NEW_TYPES.md`, `SHIELD_ANT.md`, `NIGHT_ANTS.md`, `RUINED_TOWNS_AND_MOUNDS.md`.

## 1. Architecture (keep it)
- **Abstract layer** (`AnthillSystem`): anthills, raids, forager columns, expeditions, hunters are `AntGroup` data objects with counts (`workers`, `soldiers`, queen), a position (anchor), a tier, a tactic. Simulated over the whole 6400 m map every `simTickInterval` = 0.5 s. No visuals.
- **Materializer**: every frame compares each group with all player trucks; groups within `materializeRadius` **280 m** get real ants (closest groups first) up to `maxMaterializedAnts` **800**, at most 20 spawns and 40 despawns per frame; despawn beyond 280 + 25 m hysteresis. Despawned ants go back to being numbers (`Despawn` vs `Kill`). Anthill ants come out of the entrances one by one (`entranceSpawnInterval` 0.35 s).
- **Materialized ants** (`AntManager.Ant`): plain C# objects with a pooled visual. **No collider, no rigidbody, no NavMesh, no per-ant MonoBehaviour.** Position, heading and everything else is integrated by code; collisions are code (separation, truck hull push, wall blocking, circle avoidance); weapons hit them by segment-vs-capsule tests (`ProjectileSystem`, `AntManager` "Queries used by weapons").
- A spatial hash grid (`RebuildGrid` each frame, `Cell`, `Key`) for neighbour queries.

The current Godot port keeps ants as arrays and draws them with MultiMesh. That is fine for the simulation; the **visual** side is what is broken (section 7).

## 2. Per-ant state that matters for movement and visuals
From `class Ant` (AntManager.cs:23-134):
- `position` — **on the ground, under the body centre** (y = terrain height every frame).
- `heading` — flat unit vector (y = 0), the direction the body faces; movement is always **along the heading** (ants do not strafe; sideways motion comes only from pushes).
- `up` — smoothed terrain normal.
- `moveSpeed` — commanded forward speed (steering); `speed` — real forward speed for the animation (smoothed); `angularSpeed` — °/s, > 0 turning right (Unity sign).
- `actionTimer` — an attack / alert clip is playing: the ant stands still.
- `yOffset` — extra height: emerging from a hole (above ground, sliding down), jumping (parabola), sinking corpses / burrowing (negative).
- `condition` 0 whole / 1 hurt (1–3 legs lost) / 2 dying (HP < 20 % or 4+ legs lost); `cripple` 0..4 which cripple walk.
- `animState` — current animator state key (avoids re-triggering crossfades).

## 3. Per-frame update order (AntManager.Update → UpdateAnt)
1. Build target list (alive trucks not ignored), update blocking planner, commanders list.
2. For each alive ant (iterate backwards, swap-remove on death):
   1. inside hill (healing) → `UpdateInside`, skip.
   2. emerging from an entrance → follow the entrance path (`HoleIn → Hole → Spawn → Ground` markers), y from the path.
   3. pick nearest target truck; burrower special case.
   4. **Intent** `{ move (desired flat velocity), attack (truck), structure (base part) }` from `GroupIntent` (group ants), `Chase` / `Wander` (feral), or elite / special behaviours.
   5. Avoid the base circle (radius `OuterHalf·1.42 + r`) unless storming; avoid the own hill dome circle.
   6. **`Steer(a, intent, dt)`** (section 4).
   7. Separation from neighbours (within 100 m of a truck): `position += Separation · 4 · dt`, Separation = sum over overlapping neighbours of `dir · (r_a + r_o − dist)·0.5`.
   8. Truck contact within 20 m: `HandleTruckContact` (section 6).
   9. Wall blocking (`BaseDefense.Block`), structure bite, keep out of the own hill, clamp to the map.
   10. **`position.y = GroundHeight(position)`** (terrain height).
   11. `velocity = Δposition / dt`; `speed = lerp(speed, clamp(dot(flat velocity, heading), 0, RunSpeed·1.3), min(1, 15·dt))`.
   12. **`PlaceVisual`** (section 5), **`Animate`** (section 8), flash.
3. Splits, corpses, loot piles.

## 4. Steering (`Steer`, AntManager.cs:770)
Settings: `turnInPlaceAngle` 50°, `movingTurnFactor` 2, `acceleration` 12 m/s², role `TurnSpeed` (°/s; role asset value, 0 = native turn speed from the table in `01` §3.3; Giant asset has 35).
```
want = flat(intent.move); wantSpeed = |want|; targetSpeed = 0
if actionTimer > 0:  actionTimer -= dt; face intent.attack (turn at TurnSpeed)
elif wantSpeed > 0.05:
    dir = want / wantSpeed; angle = SignedAngle(heading, dir, up)          # Unity: + = right
    if |angle| > 50°: turn toward dir at TurnSpeed·dt (in place, speed 0)
    else:             turn at TurnSpeed·2·dt; targetSpeed = wantSpeed·cos(angle)
elif intent.attack:    face the truck
elif intent.structure: face the closest point of the structure
if condition > 0: targetSpeed = min(targetSpeed, CrawlSpeed)
× elite speed mult, × night raid speed
accel = targetSpeed < moveSpeed ? 36 : 12          # stop fast, start gently
moveSpeed = MoveTowards(moveSpeed, targetSpeed, accel·dt)
position += heading · moveSpeed · dt
angularSpeed = DeltaAngle(prevYaw, yaw) / dt
```
`TurnTowards` rotates the heading about world up by `clamp(angle, ±maxDegrees)`. In Godot: `heading = heading.rotated(Vector3.UP, -deg_to_rad(step_unity))` if you keep Unity's sign for angles, or compute angles natively in Godot (`atan2` of the cross/dot with the Godot sign) — but then `angularSpeed > 0` means **left**, and `Animate` must pick `Turn_L` for positive values. Test it (`08`).

Speeds: the role's `WalkSpeed` / `RunSpeed` from the **role asset** (tuned): worker 4.62 / 9.66, soldier 5.04 / 10.92, queen 3.36 / 6.72 (scale 0.7), hopper 5.46 / 12.6, giant Brute 3.5 / 8, Titan 3 / 7, Horror 3.8 / 8.5, shield 1.5 / 3.4, exploder 3 / 7, spitter 3 / 6, leafcutter 3.4 / 7, burrower 3.2 / 7. Chase: run when farther than 2× reach, walk when closer, stop inside 0.9× reach. Wander: walk × 0.8 to random points in a radius, new point every 4–9 s.

## 5. Ground placement (`PlaceVisual`, AntManager.cs:1293)
```
n = GroundNormal(position)                              # terrain interpolated normal
up = Slerp(up, n, min(1, 8·dt))
fwd = ProjectOnPlane(heading, up)  (fallback heading)
transform.position = position + Vector3.up · yOffset
transform.rotation = LookRotation(fwd, up)               # model +Z along fwd, +Y along up
```
So the model origin (between the feet, on the ground in the bind pose) sits **exactly on the terrain** and the body tilts with the slope. No extra "foot offset" is added: the clips keep the feet at y = 0 (verified in Blender, IK error 0).

Godot equivalent (model front = +Z):
```gdscript
var z := (heading - up * heading.dot(up)).normalized()
var x := up.cross(z).normalized()        # Godot right-handed: this is the model's LEFT, correct for +Z-front models
var y := z.cross(x)
var basis := Basis(x, y, z).scaled(Vector3.ONE * role_scale * elite_scale)
xform = Transform3D(basis, position + Vector3.UP * y_offset)
```
`position.y` must come from the same terrain height function the truck drives on. If ants "float", either the height function differs from the rendered terrain, or a per-mesh offset (e.g. a baked AABB "foot" correction) is being added on top. Do not add any offset: assert in a test that the lowest foot bone (`Leg_*_Tarsus`) in world space is within 0.1 m of the terrain height under it.

## 6. Truck contact (`HandleTruckContact`, AntManager.cs:1167)
- `closest = truck.ClosestHullPoint(ant)` (hull box, `TruckSpec` sizes); `dist` flat.
- dist < ant radius:
  - **Roadkill** if truck speed ≥ 10 m/s, ant not queen / giant, `rammedTimer` ≤ 0: damage `40 · truckSpeed/10 · RamMultiplier`, cooldown 0.5 s, blood + squash sound; Spiked elites hurt the truck.
  - soft push out along the hull normal: `push = max(depth · min(1, 10·dt), depth − r/2)`.
- Bite: if this truck is the attack target and dist ≤ `AttackRange` (= (collisionRadius + attackReach)·scale): `biteTimer -= dt`; when ≤ 0 and not in an action: `biteTimer = biteInterval`, `PlayAttack` (stand still for the clip: 1.0 s whole, 1.67 s hurt), damage `damageToUnits · Evolution.DamageMult(tier) · eliteMult` to the truck, bite FX/sound. Thieves steal instead.
- Collision radius per role (scale 1): worker 1.05, soldier 1.7, queen 3.65 (×0.7), hopper 1.3, Brute 10.5, Titan 9.5, Horror 10, shield 1.5. Hit capsule (projectiles): radius / half length worker 0.38 / 1.05, soldier 0.6 / 1.65, queen 1.2 / 3.9, hopper 0.5 / 1.3, giants 3.6–4 / 6.5–10.5, shield 1.0 / 1.7; capsule along the heading through `AimPoint = position + up·CenterHeight` (centre height worker 0.65, soldier 1.0, queen 1.7, hopper 0.9, giants 5–7.5, shield 1.4).

## 7. Group behaviour in one screen (`GroupIntent`, AntManager.cs:834)
- A group gets **aggro** on a truck when any of its ants sees it within `aggroRadius` 70 m (× night 1.25; enraged groups 150 m) and the truck is inside the group's leash (`leashRadius` 130, raids 120, escorts 60). A retreating group sees nothing.
- Queen, shield ants, healing (hurt hill ants go inside, `ANT_HEALING.md`) have their own intents first.
- Storming raids: siege intent (walls / towers / HQ), but turn on a truck within 60 m outside the walls; soldiers on one within 20 m.
- Retreating: only bite what is right on top of them (soldiers within 10 m as rear guard).
- Aggroed: who joins is per tactic (`AntGroups.cs`: Defend / AllHands / Escort / Attack / Surround / Retreat); `Chase` (section 4) with lead targeting (`maxLeadTime` 2.5 s), flank spread (±20°, ±70° when surrounding), dodging incoming rounds (only alerted ants with the reflex, `dodgeChance` 0.5), and blocking slots ahead of the truck (`ANT_BLOCKING.md`).
- Travelling groups: formation slots + the wavy march (`waveAmp` 3.5 m, `waveFreq` 0.8, `slotDrift` 0.3); forager columns in a line.
- Idle: guard / wander around the anchor (`guardRadius` 18 m for anthills), run home when beyond `guard·sqrt(1.3)`.
- Alert: when a group notices a truck, the nearest ant and up to 2 more play `Alert` on the spot facing the truck before running (`AlertGroup`).

## 8. Animation (`Animate`, `SetState`; graph built by `AntAssetBuilder.BuildController`)
Unity Animator graph (one controller, per-role override with the model's own clips), parameters `Gait` (float), `MoveSpeed` (state speed multiplier), `TurnSpeed`:
| State | Motion | Speed param | Leaves to |
|---|---|---|---|
| Locomotion | 1D blend on Gait: Idle 0, Walk 1, Run 2, Sprint 3 | MoveSpeed | (code) |
| Locomotion_Hurt | Idle_Hurt 0, Crawl_Hurt 1 | MoveSpeed | |
| Locomotion_Dying | Idle_Dying 0, Crawl_Dying 1 | MoveSpeed | |
| Carry | Carry_Idle 0, Carry_Walk 1, Carry_Run 2, Carry_Sprint 3 | MoveSpeed | |
| Cripple_NoLeg_L / _R / _NoFront / _NoHind | Idle_Hurt 0, Crawl_No* 1 | MoveSpeed | |
| Turn_L, Turn_R | clip | TurnSpeed | (code) |
| Attack / Attack_Hurt / Attack_Dying | clip once | 1 | back to Locomotion / _Hurt / _Dying at 95 % (0.1 s blend) |
| Alert, Drop, Jump_Land, Leap_Attack, Shield_Lower, Climb_Down, Shield_Break | once | | → Locomotion |
| Grab | once | | → Carry |
| Shield_Raise → Shield_Hold_Low (loop); Climb_Up → Shield_Hold_High (loop) | | | |
| Death, Jump_Windup, Jump_Air | once / loop | | (code) |
All state changes from code use `CrossFadeInFixedTime(state, 0.15 s)`. No root motion.

`Animate(a)` each frame (skipped while `actionTimer > 0`):
```
v = speed (real forward m/s), w = angularSpeed (°/s, + = right)
turning = v < 0.1 and |w| > 4
if turning and whole and not carrying: state Turn_R if w > 0 else Turn_L; TurnSpeed = |w| / nativeTurnSpeed; return
state = Locomotion set for the condition (whole / hurt / dying / carry / cripple)
walk = NativeWalk, run = NativeRun (native = clip speeds × role scale, table in 01 §3.3)
sprint = whole ? NativeSprint : 0;  if hurt/dying: walk = run = NativeCrawl
NativeCrawl = cripple ? NativeCripple : NativeWalk × (hurt 0.7 | dying 0.4)
if turning:                gait 1,  mul 0.5
elif v < 0.05:             gait 0,  mul 1
elif v < 0.3·walk:         gait v/(0.3·walk), mul 0.3
elif v <= walk:            gait 1,  mul v/walk
elif v < run:              gait 1 + (v−walk)/(run−walk), mul 1
elif sprint <= run:        gait (hurt ? 1 : 2), mul v/run
elif v < sprint:           gait 2 + (v−run)/(sprint−run), mul 1
else:                      gait 3,  mul v/sprint
```
Because the tuned run speeds (e.g. worker 9.66 m/s) are far above the native Run (3.5), a running worker blends Run→Sprint; this is intended (feet don't slide).

Far ants (screen height < 7 % of the screen): animator disabled and advanced by hand every 3 frames with the accumulated time, staggered by id; off-screen ones not at all (`UpdateAnimatorRate`). LOD transitions 0.18 / 0.07 / 0.004 of screen height.

Death: state `Death` once, the corpse lies for `corpseLifetime` 5 s and sinks over 2 s (`yOffset` down to −DeathRestHeight·…). Limb loss: hits may cut limbs (`limbBaseChance` 0.12 + 1.5·damage/maxHP, cooldown 0.25 s), the killing blow 1–3 limbs; a cut limb's bone is scaled to ~0 and a gib from `_Limbs.fbx` flies off (`AntLimbRig`).

Tint: evolution tier colour (tiers 0..3: normal / green / blue / red) or elite colour multiplies the model colour; white flash on hit. Elite icons over the head.

## 9. Rendering plan for Godot (what to build)
The current approach (CPU-skin 15 frames into static meshes, MultiMesh per frame) produced wrong results (upside-down, floating, no visible animation; see `07_GODOT_AUDIT.md`) and can never show Turn, Alert, Death, Hurt, Carry, Cripple, Sprint or blending. Replace it:

**Step 1 (correctness, do this first): real instances.** One pooled scene instance per materialized ant: the imported FBX scene with its `Skeleton3D` and an `AnimationTree` (or `AnimationPlayer` + manual blending) that reproduces the graph in §8: a `BlendSpace1D` "Locomotion" on Gait (Idle 0, Walk 1, Run 2, Sprint 3) with a `TimeScale` node driven by MoveSpeed, plus one-shot states via `AnimationNodeStateMachine` with 0.15 s crossfades. Only LOD0 mesh visible (or swap by distance). Pool size = the live cap. Godot 4 skins on the GPU; the CPU cost is the animation evaluation (30 bones). Measure with 200, 400, 800 ants in the test polygon (Unity has a `PerfTest.cs` benchmark with the same idea).

**Step 2 (performance, only if Step 1 measures too slow):** copy Unity's trick: set `AnimationMixer.callback_mode_process = MANUAL` for far ants and call `advance(accumulated)` every 3 frames, staggered by id; skip off-screen ants. If still too slow, add a far-crowd path with **vertex animation textures** (bake each clip at 30 fps from the real skeleton into a texture, a shader reads the frame per instance in a MultiMesh). The bake must be validated against Step 1 (same pose at the same time ±1 cm) — that check is what the current bake lacks.

**Do not** draw all three LOD meshes, **do not** derive the ground offset from a baked AABB, **do not** use `look_at` for orientation.

## 10. Anthill visuals (`AnthillView.cs`)
Level model `Anthill_L<n>` with Intact / Damaged / Ruins by HP (`damagedThreshold`), dome collider (hidden convex mesh), entrance markers for spawning, queen seat, construction progress for new hills (scale/height rising). Abominations: same structure, LOD1/2 on Intact.
