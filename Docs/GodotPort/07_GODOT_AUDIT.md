# 07. Audit of the current Godot port (2026-10-13)

Godot repo `F:\projects\goDotGames\truck-ants`, last commit `ce9386e`. Checked by reading the code and by headless probes (Godot 4.7.2 `--headless --script` / `--no-window --shot`). **Confirmed** = measured in this session; **suspect** = read in the code, not yet proven.

## A. Import facts measured in Godot (good news: the assets import correctly)
- `01_GAZ_AA.fbx`: wheels are direct children of node `GAZ_AA`, positions `Wheel_1L (-0.7025, 0.42, 1.67)`, `1R (0.7025, 0.42, 1.67)`, `2L (-0.8, 0.42, -1.67)`, `2R (0.8, 0.42, -1.67)`. Front at +Z. Nested mounts show the Blender-axes quirk: `GAZ_AA_WeaponMount` local pos (0, 1.32, 1.04) rot (90, 0, 0) → real position (0, 1.04, −1.32) after (x, z, −y).
- `Hangar.fbx`: `Hangar_Door_L` at x = **−3.05** in Godot, Unity manifest says **+3.05** → confirmed Godot X = −Unity X.
- So the truck wheel named `_L` sits on the truck's physical **right** in both engines (Godot +X is the model's left). Truck `L/R` names are mirrored relative to the ants' bones. Never use the truck wheel names for sides; use positions.
- `A01_Worker.fbx`: `A01_Worker (Node3D, rot −90° X) > Skeleton3D > Worker_LOD0/1/2`, `AnimationPlayer` with all 25 clips. Bones in world space at rest: Head (0, 0.81, 0.72), Gaster (0, 0.68, −0.36), Leg_L1_Tarsus (+0.93, 0.18, 1.22): upright, front +Z, model's left at +X. `Walk` moves the legs; `Death` ends on the back (Root at 1.31 m, legs up). **The FBX import and the clips are fine.**

## B. Ants
| # | Finding | Status | Where |
|---|---|---|---|
| B1 | **Floating**: every ant instance is lifted by `foot = −(lowest y over all baked frames)` × scale. The lowest point comes from the Attack frames (mandibles / body dipping below 0), not the stance. Measured `foot`: worker 0.14–0.23, soldier 0.56, queen 0.36, hopper 0.16, Brute **6.18**, Titan 1.07, Horror **5.83** (model units, then × the type's scale). Unity adds no offset at all (feet are at y = 0 in every clip). | confirmed | `ps1.gd::make_anim` (`low`, returned as `foot`), `ants.gd::_upload` (`pos + (0, f*es - sink + lift, 0)`) |
| B2 | Only 15 frames baked (Walk 8, Attack 6, Idle 1); no Run / Sprint / Turn / Alert / Death / Hurt / Crawl / Carry; the walk frame advances by distance moved, attack loops by time; no crossfade. Death: the ant just disappears. | confirmed | `ants.gd:171`, `_upload` |
| B3 | The bake itself is upright and animated (frame 0 world AABB 3.02 × 1.36 × 3.32 for the worker, vertices move 0.2–0.3 m between walk frames). Upside-down ants were **not** reproduced in this headless check; they may come from an older build (before `ce9386e` the raw bind pose of all three LODs was drawn) or from a model other than the worker: check each mesh with the probe in `08` §B. | not reproduced | |
| B4 | `A09_Shield`: the bake keeps only `Shield_Disc*` meshes (filter in `make_anim`), so the shield ant's **body is not drawn** (baked AABB is just the 3.4 m disc). | confirmed | `ps1.gd::make_anim` filter `begins_with("Shield_Disc")` |
| B5 | `len` returned by `make_anim` is the AABB **width** (size.x), not the length (size.z) — used for stride. | confirmed | `ps1.gd::make_anim` |
| B6 | Ant types are invented, not ported: scales worker 0.55 (Unity 1.0), soldier 0.5 (1.0), queen 0.26 (0.7), giants 0.17–0.2 (1.0: a Brute is 35 m long in Unity, ~6 m here); HP worker 10 (Unity 50), soldier 32 (180), queen 220 (400), Brute 240 (2600)...; speeds, damage, XP, bio all differ from `Role_*.asset`. | confirmed | `ants.gd:16-28 TYPES` |
| B7 | Movement is not Unity's: no turn-in-place, no heading-only motion, no terrain-normal tilt (basis is `Basis(UP, yaw)` only), no separation radius per role from Unity, no hull push / roadkill rules as in Unity. | confirmed by reading | `ants.gd::_physics_process`, `_upload` |

Fix: follow `04_ANTS_VISUALS_AND_MOVEMENT.md` §9 Step 1 (real instances with AnimationTree), port `Steer`/`PlaceVisual`/`Animate` from Unity, take role numbers from `Role_*.asset`.

## C. Truck
| # | Finding | Status | Where |
|---|---|---|---|
| C1 | Under scripted input (`--drive=1`) the truck **does** accelerate (GAZ-AA reaches 19 m/s in ~14 s on the road from the base) and with `--drive=left` it turns. So the user's "doesn't steer and doesn't drive" is not a dead control path in the physics; reproduce through the real flow (menu → New game → keyboard) with `--menu --clicks=...` and the `--log` line. Suspects: `truck.freeze` / `controls_enabled` toggles (`game.gd:181, 239, 312, 986, 1029-1040, 1174-1191`), the garage / hangar state at start, the truck spawning half inside something. | confirmed (headless numbers), cause in play unknown | |
| C2 | Driving model is invented: `VehicleBody3D` with `BASE_ACCEL 4.4`, `SPEED_K`, `MASS_K 1.15`, `REDLINE_UP 0.84`, a `pow(...,0.35)` gear "ratio", `wheel_friction_slip` 3.2, brake numbers 2.5–25. None of Unity's Drivetrain, torque curve, gear ratios from redline speeds, Nm brakes, traction control, ESC formulas, anti-roll, downforce or rolling resistance. Expect it to feel nothing like Unity even when it works. | confirmed by reading | `truck.gd` |
| C3 | Truck origin sits at y ≈ −0.13 while driving on flat ground (wheel rest length 0.14 under the wheel mesh centre): the body rides 0.13 m low compared with Unity, where the wheel centre at rest is exactly the modelled wheel position. | confirmed (log) | `truck.gd::_build_wheels` |
| C4 | Spawn: the truck starts at about (0, 0, 15–20) in the yard, not on the hangar turntable (Godot (+22, 0.12, −25)), facing +Z. | confirmed (log) | `game.gd` |
| C5 | Godot `steering` sign is correct for +Z-front models (positive = left), so A/D work; the stability torque `apply_torque(UP * -sign(slip)...)` and `atan2(vloc.x, ...)` signs were not checked against Unity's convention. | suspect | `truck.gd:395-403` |
| C6 | Camera: own design (distance 12 / 5 near, height 6, auto-return after 2.5 s), not Unity's orbit (distance 8, pitch 23°, mouse orbit, 10 s follow delay, speed pull-back). | confirmed by reading | `game.gd` camera func (~line 1700) |

Fix: `02_TRUCK_DRIVING.md` (custom raycast vehicle + verbatim Drivetrain), `03_CAMERA_AND_INPUT.md`.

## D. Base gate
| # | Finding | Status | Where |
|---|---|---|---|
| D1 | **The gate can never look closed**: `Gate_Leaf_Intact` spans x −2.5..+2.5 around its origin (measured AABB), but the leaves are placed at x = ±5 when closed, so they cover only 2.5 ≤ |x| ≤ 7.5 (overlapping the posts and walls) and leave a **5 m hole in the middle**. When "open" they slide to ±9.6 into the walls. | confirmed | `base.gd::_gate` (`l.position = (-5,0,0)`, `r = (5,0,0)`) and `_process` (`gate.l.position.x = -5.0 - off`) |
| D2 | The colliders are placed correctly (centres ±2.5, size 5 × 6 × 0.8) but move independently of the models (`bl.position.x = -off`), and are switched off by `collision_layer` above 85 % open. Result: an **invisible wall** in the visible hole while "closed", and a visible leaf with no collision elsewhere. | confirmed by reading | same |
| D3 | Behaviour differs from Unity: Unity sinks the whole gate root vertically (6.1 m in 0.6 s, `gateSpeed` 10), zone 8 m half width × (13 m + 2 s × speed) depth on both sides of the wall + hull overlap check; Godot slides leaves sideways with a 10 m + speed radius circle. | confirmed by reading | |
| D4 | Ants: Unity lets ants through only above 70 % open and blocks them with the closed gate; check the Godot ant code uses the gate state at all. | suspect | `ants.gd` |

Fix: `05_BASE_GATE_WALLS.md` §2 (one `Gate` root containing both leaves at x = ±2.5 and their colliders as an `AnimatableBody3D`, moved down by `(6 + 0.1) · open`).

## E. General
- Most gameplay tables in the port (`TYPES`, `TRUCKS` partly, `Parts`, `Weapons`) were re-typed by hand; several are re-designed. Re-derive each from the Unity asset or C# file named in `06_SYSTEMS_MAP.md` and keep a comment with the Unity source path next to each table.
- The port's own docs (`Docs/Design/PORT_STATUS.md`, `FEATURE_GAPS.md`) claim "feature-complete"; treat that as unverified.
