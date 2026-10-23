# Godot port: specification pack (read this first)

**Status:** spec pack written 2026-10-13 from the Unity source, scene and settings assets. Covers the three systems that are broken in the Godot port (truck driving, ant visuals/animation, base gate) in full detail, the rest as a map into the Unity code.

This folder is for the agent that fixes the Godot port at `F:\projects\goDotGames\truck-ants` (Godot 4.7.2, GDScript, PS1 look). The Unity project at `F:\unity\My project` is the **reference implementation**: when this pack and the Unity code disagree, the Unity code wins, and you fix this pack.

## Why this pack exists
The first port (Sonnet 5.5) re-invented most systems instead of porting them. Result, as reported by the user on 2026-10-13:
- ants float, are upside down and have no visible animation;
- the truck does not steer and barely drives;
- the base gate never closes;
- in general "barely resembles" the Unity game; unplayable.

The fix is not more features. It is **a faithful port of the core loop, verified by measurements**, before anything else.

## Files
| File | What |
|---|---|
| `00_README.md` | this file: rules, order of work |
| `01_ASSETS_AND_AXES.md` | coordinate systems, Unity vs Godot axes, FBX import, every model family, sockets, clips, scales. Read before touching any model. |
| `02_TRUCK_DRIVING.md` | full truck physics: WheelCollider semantics, suspension, tyre curves, drivetrain, steering, stability, all numbers, a Godot raycast-vehicle design |
| `03_CAMERA_AND_INPUT.md` | orbit camera, manual aim, key bindings, command layer |
| `04_ANTS_VISUALS_AND_MOVEMENT.md` | per-ant data, steering, ground placement, animation selection, role tables, LOD, the rendering plan for Godot |
| `05_BASE_GATE_WALLS.md` | base layout, gate logic, walls, HQ, towers, hangar spawn |
| `06_SYSTEMS_MAP.md` | every other system: Unity file, design doc, settings asset, key numbers; full C# file index |
| `07_GODOT_AUDIT.md` | what is wrong in the current Godot code (seen in the source on 2026-10-13), with hypotheses to verify |
| `08_ACCEPTANCE_TESTS.md` | the measurable checks each system must pass before it counts as done |
| `09_UNITY_CHANGES_2026-10-16_to_10-23.md` | digest of every Unity change of that week (weather, lights/NVG, ants/food, base, ammo belt, cards, skills...) with numbers and Godot port tags |
| `10_ANT_SPAWN_RATES.md` | exact ant spawn / laying / food / band / raid / hunter / night numbers with file:line (asset values), for the port |

Older summary: `Docs/GAME_FEATURES_FOR_GODOT.md` (feature list with numbers, one level less detailed). Per-feature reasoning: `Docs/Design/*.md` (35 docs). Model facts: `blenderAgentDirectory/*/…README.md` and `*_manifest.json`.

## Rules for the porting agent
1. **Port, don't redesign.** Open the Unity C# file named in each section and translate its logic. Keep names of variables and functions recognisable (`Drivetrain.Step`, `ApplyStability`, `UpdateGate`...) so the two code bases can be compared side by side.
2. **Real values live in assets, not in C# defaults.** Unity serializes inspector values into `.asset` / `.unity` YAML files and those override the defaults in code. Before using a number, check:
   - `Assets/Resources/DriveTuning.asset` (driving),
   - `Assets/Prototype/*.asset` (AnthillSettings, BaseDefenseSettings, EconomySettings, PartCatalog, SpacerCatalog, TruckDefinition),
   - `Assets/Prototype/Ants/Role_*.asset` (ant roles: speeds and health were tuned, e.g. worker 50 HP / walk 4.62 m/s, not the builder's 25 HP / 2.2),
   - `Assets/Scenes/SampleScene.unity` (component values: WheelCollider, Rigidbody, BaseController, AntManager...). Search it with grep for the field name.
   The numbers quoted in this pack were read from those files on 2026-10-13.
3. **One system at a time, in this order:** axes + model import → truck driving → camera/input → base + gate → ants (visuals, movement, one group attacking) → weapons/projectiles → anthills/colony sim → economy/cards → everything else. Do not start the next one before the current one passes its tests in `08_ACCEPTANCE_TESTS.md`.
4. **Measure, don't eyeball.** Every system has numeric checks (top speed, 0-50 km/h time, turning circle, ant foot height, gate open time...). Add a headless test flag for each (the Godot project already has `--shot`, `--frames`, `--drive`, `--log`) and paste the measured numbers into the port's status doc. "Looks fine in one screenshot" is not a pass.
5. **Never trust a single screenshot for orientation.** Use a numeric probe: e.g. print the world position of the ant's `Head` bone and its `Leg_*_Tarsus` bones; head must be in front (+heading) and above, feet at ground height ±0.05 m.
6. **Run Godot without a window** (user's rule): `Godot_v4.7.2-stable_win64_console.exe --no-window --path . -- <flags>`; screenshots via `--shot`. Godot exe: `F:\projects\goDotGames\3dTrauma\Godot_v4.7.2-stable_win64_console.exe`.
7. **Document as you go** in the Godot repo (`Docs/Design/PORT_STATUS.md` there): what was ported from which Unity file, deviations and why, what is measured, what is not. Same discipline as the Unity project's `CLAUDE.md`.
8. If something in this pack is wrong, correct it here (Unity repo `Docs/GodotPort/`) and say so.

## What "done" means for the first milestone (playable core)
- Truck GAZ-AA drives, steers, brakes, shifts gears, handbrake-drifts, on terrain with surfaces; numbers within 10 % of the Unity reference table in `08`.
- Orbit camera as in Unity.
- Base with walls, a gate that sinks open for the truck and rises closed behind it, HQ, hangar spawn.
- Ants (worker, soldier) walk on the ground, upright, facing their heading, feet on the ground, walk/run/attack/idle/death clips playing at the right speed (no foot sliding), materialized around the truck from at least one anthill; they chase and bite the truck; the truck kills them with the HMG.
Everything else comes after this works.

## Prompt to start the fixing agent (paste into a session opened in the Godot repo)
> Fix the Godot port in this repo so it plays like the Unity original. Read `F:\unity\My project\Docs\GodotPort\00_README.md` first and follow its rules and order of work; the Unity project at `F:\unity\My project` is the reference (C# code + `.asset`/`.unity` values), open its files whenever a section names them. Start with `07_GODOT_AUDIT.md` (confirmed bugs), then axes/import (`01`), truck (`02`, replace the VehicleBody3D model with a ported CarController + Drivetrain on a custom raycast vehicle), camera (`03`), base gate (`05`), ants (`04`, real animated instances first). After each system run its tests from `08_ACCEPTANCE_TESTS.md` headless and record the numbers in `Docs/Design/PORT_STATUS.md`. Run Godot only with `--no-window` or `--headless`. Do not add new features until milestone 1 passes.

## Known gaps of this pack
- Unity reference numbers for driving (0→50 time, turning radius) are computed from the formulas, not measured in Unity (no editor was running). §10 of `02` says how to measure.
- Systems outside the milestone (colony sim, economy, cards, UI, saves, weather...) are covered only as a map (`06`) plus `Docs/GAME_FEATURES_FOR_GODOT.md`; the C# files are the spec.
- "Ants upside down" was not reproduced in the headless check of the current port (`07` B3).
- WheelCollider internals (exact slip definitions, sub-stepping) are PhysX implementation details; `02` §3 gives the standard model to calibrate.

## Implementation log
- 2026-10-13: pack written (files 00–08) from Unity source/assets; Godot port probed headless (import facts, bake offsets, gate leaf AABB, scripted driving).
- 2026-10-13 (porting agent): corrected 08 C2 (0→50 6–8 s from the formulas), 08 C5 (radius uses the speed-faded lock), 03 / 08 D1 (camera 28 m / 50° from the scene, invert on by default).
- 2026-10-15 (porting agent): 08 A5 tolerance scales with body length for the giants. Milestone 1 ported in the Godot repo; measured numbers in its Docs/Design/PORT_STATUS.md.
- 2026-10-15 (porting agent): weapons / projectiles ported (`WeaponController`, `TruckWeapons`, `WeaponClearance`, `ProjectileSystem`, `BaseTowers`); 08 gets section W. The first-pass weapon table was far off the assets (HMG range 70 vs 30 m, spread, speeds, tower levels); details in the Godot repo's `Docs/Design/PORT_STATUS.md` section F.
- 2026-10-23: added 10_ANT_SPAWN_RATES.md.
