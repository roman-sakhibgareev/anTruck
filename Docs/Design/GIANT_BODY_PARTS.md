# Giants: x10 HP, more hives, shedding body parts

**Status:** written without compiling or play-testing (2026-10-28). The lead must compile and reimport the three `A0[678]_*_Rig.fbx`.

## Where the code is
- `Assets/Scripts/Game/Ants/GiantBodyParts.cs` - runtime cutting of the giant `*_Rig` skinned meshes into 8 chunks.
- `Assets/Scripts/Game/AntManager.GiantParts.cs` - HP thresholds (`UpdateGiantParts`, called from `AntManager.Damage`).
- `AntLimbRig.BodyParts` / `ResetLimbs` (pooled visuals regrow their parts on reuse).
- `Editor/AntModelPostprocessor.cs` + the three `*_Rig.fbx.meta`: giant rig meshes are readable (`isReadable: 1`).
- Balance: `Editor/AntAssetBuilder.cs` role specs + `Assets/Prototype/Ants/Role_Giant*.asset`, `AnthillSettings.cs` / `Assets/Prototype/AnthillSettings.asset`.

## Decisions and deviations
| Choice | Why |
|---|---|
| HP x10: Brute 26000, Titan 36000, Horror 22000 (builder + asset yaml) | Request. HP is only read from `role.health` (x `Evolution.HpMult`); damage of weapons untouched. The builder only writes `health` when it creates the asset, so the yaml was edited too. |
| Limb-loss chance of giants uses damage / (maxHealth / 10) | Otherwise legs would almost never come off after the x10. |
| Parts cut at runtime, no Blender split | Works without the editor/Blender. Triangles not on `Leg_/Antenna_/Mandible_/Carry_` bones (those are AntLimbRig limbs) are split by a kd tree of their rest-pose centroids into 8 equal-size compact chunks, built once per model from its biggest mesh and applied to all LOD meshes. |
| Order: outermost chunks first, core last | n-th chunk comes off at HP <= 1 - n/9 (89%, 78% ... 11%). |
| Body loses a chunk by swapping the SMR mesh to a cached copy without those triangles (`Variant`) | No per-ant mesh allocation; 9 variants per mesh per kind. |
| Thrown chunk is cut from the CURRENT pose (`BakeMesh`) and thrown as a `GibPool.ThrowPiece` (mass 60-800, falls with gravity, shrinks after `GibPool.Lifetime`), blood + dust splash | Reuses the gib pool; gibs ignore trucks. |
| The ant is switched to its `_Rig` visual on the first chunk (as for limbs) | Cutting needs the full skeleton. |
| Hive rule loosened: `abominationMinHills` 3 -> 2, `hiveCoverHills` 3 -> 2, `hiveCoverArc` 40 -> 60, `maxAbominations` 4 -> 8 | The 80-min game saw ~2 raids: hives need the outer band + 3 covering hills + 3-hill town, and only 4 could exist. |
| Hive: `soldierCap` 7 -> 10, `raidSoldiers` 3 -> 4, new `hiveLayMult` 4 (was hard-coded 8: giant lay interval x8) | More giants per raid, laid twice as fast. |

Why so few giants: (1) hives only in the outermost band and only towns with 3 hills and 3 hills of the next band inside within 40 degrees; (2) max 4 hives, each needs a young queen of the town plus a slow build (x0.3); (3) one giant every 8 x queenSpawnInterval and raid size 3. The variant (Brute/Titan/Horror) is `HiveVariantAt(pos)`, a position hash, so all three kinds do get laid (each hive lays one kind for life); with 8 hives all kinds should appear.

## Known gaps
- Caps are a centroid fan per boundary loop (flat, flesh coloured); a very concave cut loop can poke through. Hand-authored Blender parts were NOT made (see log).
- Parts do not grow back when a giant heals; no speed/weakness penalty from lost parts.
- If a rig mesh is not readable a warning is logged once and no parts are shed.
- Untested: bone names assumed `Leg_*`, `Antenna_*`, `Mandible_*` (as in `AntLimbRig`/postprocessor); impulse/mass numbers are guesses.

## Implementation log
- 2026-10-28: x10 giant HP, hive frequency/size tuning, runtime body parts (8 per kind). Optional Blender request: hand-split capped parts (see `Docs/Blender/REQUESTS.md`).
- 2026-10-28 (b): Runtime flesh caps instead of Blender parts. Chunk/body boundary edges (welded by position) are grouped into loops and closed with a fan to the loop centroid: the thrown chunk gets a cap submesh, each cached body variant gets extra skinned vertices (skin weights of the boundary vertex) plus one extra submesh, so the body shows a flesh surface where a chunk was. The flesh material is a clone of material 0 with colour (0.5,0.07,0.05) and no texture; the SMR materials array gets it appended while chunks are missing (restored on pool reuse). Chose this over authored `*_Parts.fbx` because mapping hand-made meshes onto the rig mesh is fragile; needs no reimport. Untested (not compiled).
- 2026-10-31: Explosion gore (`AntManager.Gore.cs`): ants killed while `ExplosiveDamage` is set (shell, mine, nuke, exploder blast; origin in `AntManager.BlastOrigin`) lose all limbs in random outward directions (`AntLimbRig.Explode`), giants also all 8 chunks, plus `Blood.Burst`. Budgets: only within 110 m of camera (giant chunks 70 m, 1 giant/frame), 10 ants/frame, 2 limbs only when `GibPool.Crowded` (>75% of 160), 160 blood particles/frame; otherwise the normal killing-blow limb loss. Uncompiled, untested.
- 2026-11-06: chunk order is anatomical when the rig has `Gaster` + `Head` bones (`BodyAxis`, from bind poses): rear of the gaster comes off first, then the head, then alternately next-from-rear / next-from-front, thorax middle last. Cut shapes unchanged (kd chunks); falls back to the old outermost-first order without the bones. Not compiled or play-tested.
- 2026-11-06: pieces, not sections. The body is cut into 28 small kd leaves (`LeafCount`); only the 14 farthest from the Gaster-Head axis (outer shell) can come off (`PartCount` 8 -> 14, one per ~6.7% HP), the inner 14 never do, so a giant is chipped away and keeps its core (head/thorax/gaster stump) to the end. Order: rear first, then alternately front/rear. Explosion gore still sheds all 14. Hit-location-based picking is not done (variants are cached per count). Not compiled or play-tested; replaces the 2026-11-06 anatomical-order note's 8-chunk assumption.
- 2026-11-08: shedding starts at 50% HP and is even: part n of N comes off at 50% - (n-1) x 50%/N (14 parts: every ~3.6%), at most one part per hit (`ShedDue` in `AntManager.GiantParts.cs`). Limbs of ALL ants follow the same rule (11 limbs, from 50% HP, one per hit, `AntLimbRig.LimbTotal`) instead of a random chance on every hit; `limbBaseChance`/`limbDamageFactor`/`limbChanceScale` are now unused. Killing-blow limb loss and explosion gore unchanged. Compiles offline, not play-tested.

- 2026-11-12: Giants: HP plates (GiantHpPlates, setting ui.giantHp); bite interval x1.6/2.3/3.2 and attack clip slowed x1.4/1.9/2.5 (Brute/Titan/Horror); turret range counts to the body edge.
