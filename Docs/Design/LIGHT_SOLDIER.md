# Light soldier ("Лёгкий солдат")

**Status (2026-10-17):** BUILT and seen in Play Mode (a pack of 12 swarming a truck, see `img/light_soldier_pack.png`). Roll, role, model, counts and stats screen are wired. Balance is NOT play-tested over a real session. The scene file was patched in the working tree (not committed): rebuild the scene or keep the working copy.

Builds on: `AnthillSystem.RollVariant` (variant system of `ENEMIES_ELITES_AND_NEW_TYPES.md`), `SHIELD_ANT.md` (second model that is a soldier for its group), `ANT_MOVEMENT.md`.

## Idea

A new soldier: low HP, fast, weak bite, thin spindly body, comes in swarms. The old soldier stays exactly as it was (stats, model). The plain soldier slot is rolled 80% light / 20% old; all soldier counts are doubled to compensate.

## Stats against the old soldier (role assets in `Assets/Prototype/Ants/`)

| | Soldier (`Role_Soldier`) | Light soldier (`Role_SoldierLight`) | Ratio |
|---|---|---|---|
| Health | 180 | 63 | 0.35 |
| Bite to trucks | 10 | 5 | 0.5 |
| Bite to structures | 5 | 2.5 | 0.5 |
| Bite interval | 1.2 s | 1.2 s | 1 |
| Walk / run (m/s) | 5.04 / 10.92 | 7.06 / 15.29 | 1.4 |
| Turn rate | native 49 deg/s | native 56 deg/s (x2 global as for all) | 1.15 |
| XP / biomass per kill | 3 / 2 | 1 / 1 | lower |
| Hit capsule r / half length | 0.6 / 1.65 | 0.42 / 1.55 | thinner |
| Collision radius | 1.7 | 1.45 | smaller |
| Native clip speeds | 1.6 / 4.0 / 10.95 sprint | same (same skeleton, same clips) | - |

The tuning table is `LightVsSoldier` in `AntAssetBuilder.cs` (hp 0.35, speed 1.4, damage 0.5, bite 1, xp 1, bio 1). It is applied to the soldier's *live asset values* only when `Role_SoldierLight.asset` is created; edit the asset afterwards (or delete it and run Build Ant Assets to re-derive). Evolution tier multipliers (`Evolution.HpMult`) and elite affixes apply to it like to any soldier.

Threat per head (HP x DPS to trucks): old 180 x 8.3 = 1500, light 63 x 4.2 = 262 = 17%. With doubled counts a group is ~0.34 of the old threat by that measure if all were light; the 70/18/12 mix (below) gives ~0.55-0.6. The speed (+40%) and the swarm (more bodies surround and block) are what is supposed to make up the rest. Not measured.

## Spawn mix

Every soldier-class spawn goes through `AnthillSystem.SpawnAnt` -> `RollVariant` (colony garrisons, anthill guards, raids, expeditions/escorts, wandering/forager groups, front-line steps, night raids all use it). Order of the roll: shield quota, shield raids, hopper, [hunters stop here], exploder, leafcutter, burrower, spitter, then **plain soldier: light with probability `lightSoldierShare` (0.8)**.

Measured with 4000 rolls of `RollVariant` (an ordinary hill):

| Evolution tier | Light | Old soldier | Hopper | Exploder | Leafcutter | Burrower | Spitter |
|---|---|---|---|---|---|---|---|
| 0 | 70% | 18% | 12% | 0 | 0 | 0 | 0 |
| 3 | 18% | 4% | 40% | 15% | 8% | 8% | 7% |

So it is 80/20 of the plain soldiers; mutants keep their own shares (the user said not to touch them), which means the light share of ALL soldier-class ants falls as the ants evolve. Untouched: giants and hive ants (`g.giants`), shield ants (own roll), lone hunters (`g.hunter` returns before the light roll), workers, exploders, spitters.

## Group sizes

`AnthillSettings` "Light soldier": `lightSoldierCountMult` = 2. Applied through getters, the stored tables are not edited:
- `GetLevel(n)` returns `soldierCap`, `guardLimit`, `raidSoldiers` x2 (so L1 soldier cap 32 -> 64, raid 18 -> 36, guard 6 -> 12; L4 cap 105 -> 210, raid 50 -> 100 in the current scene values). The abomination hives use `Hive()` and are NOT scaled.
- `StartSoldiers(rng)` (colony start garrisons), `EscortSoldiers` (expeditions), `SurroundSoldiers` x2.
- `SoldierStrength` = 1 / mult: a soldier counts 0.5 in group fighting strength (`Strength`, `AlliedStrength`), so retreat/engage/morale thresholds mean what they meant before.
- The number of ants on the scene is still capped by `maxMaterializedAnts`, so the extra counts cost more at the abstract level, not necessarily more bodies.

## Where the code is

| Thing | File |
|---|---|
| `AntRoleType.Light = 12`, `AntVariant.Light`, `AntRole.Count = 13`, `GroupRole` (counts as Soldier) | `Game/Ants/AntRole.cs` |
| Roll, counts | `Game/Ants/AnthillSystem.cs` (`RollVariant`), `AnthillSettings.cs`, `AnthillSystem.Colonies.cs`, `AnthillSystem.Tactics.cs` |
| Spawn mapping, heal, roles array growth | `Game/AntManager.cs` (`SpawnForGroup`, `CanHeal`, `Awake`, `Role()`), `AntManager.Blocking.cs` (`CanBlock`) |
| Role asset, prefabs, override controller, `_Rig` copy | `Editor/AntAssetBuilder.cs` (`LightModel`, `BuildLightRole`, `LightVsSoldier`) |
| Importer accepts `A1x_` file names | `Editor/AntModelPostprocessor.cs` |
| Kill row on the Stats screen (separate "Лёгкий солдат") | `Game/GameManager.cs` (`OnAntKilled`), `Game/UI/MenuUI.cs` loops all roles |
| Debug button "+ 12 лёгких солдат" | `Game/Ants/DebugOverlay.cs` (F1) |
| Model | `Assets/Models/Ants/A10_SoldierLight.fbx`, `_Limbs.fbx`, `_Rig.fbx` (copy made by the builder); source `blenderAgentDirectory/Ants/Blend/A10_SoldierLight.blend` |
| Prefabs / role | `Assets/Prototype/Ants/Ant_SoldierLight(.Rig).prefab`, `Role_SoldierLight.asset`, `AntAnimator_SoldierLight.overrideController` |

## The model

Blender MCP: the Unity `A02_Soldier.fbx` imported, each LOD mesh deformed per bone group: thorax x0.70, petiole x0.6, gaster x0.66 radially around the mesh's own centre line (a cross-section centre per bone slice, so the legs stay connected), femur/tibia/tarsus x0.55/0.5/0.55, head + mandibles + antennae uniformly x0.78 about the head bone. Skeleton, weights, 19 clips (re-added as NLA strips with the original names, exported as takes), `Carry_Socket` untouched. Limbs cut from the new LOD0 like the original generator (`SoldierLight_Limb_<name>`, `A_Wound`). Materials lightened (ochre-red) so the two soldiers read apart. Export = the shared `export_fbx` settings (Forward -Z, Up Y, FBX_SCALE_ALL, apply transform, face smoothing, no leaf bones). Blender request row 18 in `Docs/Blender/REQUESTS.md` (+ mirror).

## Decisions and deviations

| Decision | Why |
|---|---|
| A new `AntRoleType.Light` with `GroupRole = Soldier`, rolled as an `AntVariant` | Everything keyed on `a.Role == Soldier` (elites, towers' targeting class, group counts, evolution kill tracking) keeps working with no edits; same mechanism as the hopper/shield. |
| Light share applies to the plain soldier only, after the mutant rolls | "Do not touch" the other types. Consequence: overall light share is 70% at tier 0 and drops with evolution (table above). If the user wants 80% of ALL soldier-class ants, the mutants' shares must shrink. |
| Counts x2 via getters, `SoldierStrength` 0.5 | Keeps the stored tables and saves valid (old saves fill up by production), and keeps strength thresholds equal. Group fighting strength still equals the old by count x weight; the real threat is lower (see above). |
| Light kills are a separate row on the Stats screen; `Evolution.RegisterKill` still gets `ant.Role` (Soldier) | The Stats row asked for; evolution counts soldier-class kills as before. |
| Balance derived from the soldier asset at creation (180 HP -> 63) | The soldier asset was tuned (180 HP, walk 5.04), not the builder's defaults (90, 2.4); ratios follow the asked 35% / 140% / 50%. |
| Deformed copy of A02 instead of a new hand-modelled ant | Guarantees identical skeleton/clips/sockets; legs not lengthened (foot planting depends on bone lengths and every clip). Legs just look longer because the body is thinner. |
| `A1x_` accepted by `AntModelPostprocessor` | The importer keyed on names starting `A0`. |
| `AntManager.Awake` grows an old scene's `roles` array | A scene saved before this change has 12 roles; the new one is null until the scene is rebuilt (the spawn code skips a missing role and falls back to the plain soldier). |

## Known gaps

- Balance untested over a session: 2x counts, hp 35%, speed 140% are the numbers from the brief; raids of 100 light soldiers at L4 and their effect on frame time were not measured (materialized cap `maxMaterializedAnts` limits bodies).
- Raid cadence: a bigger raid takes longer to gather at the same production interval (`productionInterval`), so raids may leave less often; not tuned.
- Light soldiers reuse the soldier's Role-level behaviours (rearguard, siege, dodge, +15% dodge skill) since they are `Role == Soldier`; they do not have their own AI.
- Not verified: natural spawns near a hill in Play Mode (the test truck was dead/in the hangar by then; spawn mix verified by calling `RollVariant` 4000x by reflection instead), limb loss and cripple clips on the light model, hurt/dying sets, elite look on it, night raids.
- Kill-streak/XP: light ants give 1 XP / 1 bio (stats table), so a streak of lights pays less per head; unchecked.
- The model has not had the PS1 low-poly pass (it inherited the soldier's already reduced LODs, ~3200 / 1700 / 800 verts).
- The pale material colours are my pick; the tint pipeline (evolution tiers) multiplies them like the soldier's.

## Process notes

- `Assets/Scenes/SampleScene.unity` has the Light role patched in (roles array 13) in the working tree but it is **not committed** (it carries other sessions' uncommitted changes); a scene rebuild (`Tools > Truck Prototype > Build Scene`) produces the same wiring.
- Run `Tools > Truck Prototype > Build Ant Assets` after changing the model or `LightVsSoldier`; a changed tuning table does not touch an existing `Role_SoldierLight.asset`.
- `blenderAgentDirectory/` is untracked in git; the FBX copy and `.blend` there are not in the commit (the Unity copies are).
- The save slots were backed up and restored around the Play Mode test (NewGame wipes the slot).

## Implementation log

- 2026-10-17: model built in Blender (A10_SoldierLight + Limbs), role/variant/counts/strength/stats/debug wiring, compile OK, Play Mode capture of a pack, 4000-roll spawn check.
- 2026-10-17 (fix): the light soldiers showed no animation. Cause: `A10_SoldierLight.fbx` was first imported before the compiled `AntModelPostprocessor` knew `A1x_` names, so its meta got avatarSetup 0 (no avatar), optimizeGameObjects 0 and no loop flags; the prefab's Animator had `avatar = null` and played nothing (the `_Rig` copy, imported later, was fine). Fix: re-import the FBX (avatar `A10_SoldierLightAvatar` valid, optimize on, loop clips) and rebuild prefabs. Check: Animator has controller + avatar, 19 clips resolve (17 null override slots are the worker/hopper/shield-only clips, same as the soldier), Gait/MoveSpeed follow speed (run 15.3 m/s -> Sprint clip x1.4). Play Mode at the test polygon: baked mesh changes with speed like the soldier's; no visual capture of the pack at the polygon (ants out of frame). Lesson: after adding a model whose name the importer script does not know yet, recompile first, then import (or force re-import).
- 2026-10-28: Light soldier HP x0.5 (31.5), speed x1.25; hopper HP 70; hoppers lead the truck (LeadHull) with shorter windup/landing. Ants hunt trucks below 30% HP within 300 m (AnthillSystem.Hunting, same as Enraged). Uncompiled.

- 2026-11-12: `soldierCountBoost` / `workerCountBoost` = 1.5 (AnthillSettings): applied in `ScaleSoldiers` / `ScaleWorkers` (level caps, guard, raids, start garrisons, escorts, squads). `SoldierStrength` and `WorkerStrength` divide by the boost, so every strength threshold stays as tuned; giant hives (`Hive()`) and shield counts are not scaled. Laying rate unchanged, so hills refill 1.5x slower; `maxMaterializedAnts` still 800. Not play-tested.
