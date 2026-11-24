# Boss models: grounded insects (v3)

**Status:** six v3 models exported and inspected in Blender and Unity on 2026-11-15. Procedural pose checks and focused live brood checks passed. Replaces the v1/v2 visual requirements. Subsequent colony/world integration is implemented and focused-tested; see `Docs/Design/BOSSES.md`.

## Sources and code

- Editable source: `blenderStuff/Bosses/Bosses_v3.blend`, six independent scenes.
- Builder: `Docs/Blender/scripts/boss_models_v3.py`, using mesh primitives from `boss_models_a.py`. `build(1..6)` creates a new scene; `export_model(root)` exports only that hierarchy, restoring temporary names and selection.
- Output: existing `Assets/Models/Bosses/B1_Ironback.fbx` through `B6_Leviathan.fbx`. Existing .meta identities and BossModels.asset references retained.
- Runtime: BossRig, BossModelFix, BossLook and BossActor partials. Brood geometry/animation: BossGuardLook and BossGuardParts.
- Review helper: `Tools/BossModelChecks.cs`, outside Assets. Captures and walking GIFs: `Temp/BossModelReview` (scratch artifacts).

## Art direction and decisions

| Decision | Implementation |
|---|---|
| Grounded mutant insects | Continuous head/thorax/abdomen masses, restrained organs, small eyes/antennae and matte faceted chitin. Remove decorative spike and floating-eye clutter. |
| Six distinct silhouettes | Broad horned beetle; elevated acid nozzle and swollen abdomen; heavy segmented brood queen; eight-legged web spinner; upright mantis with folding forearms; heavy digging insect. |
| Connected rigid joints | Geometry overlaps each hip/knee pivot, with small dark joint surfaces. Plates overlap the supporting body. |
| Module compatibility | All module ids retained. Matron's secondary-head slot is a compact sensory growth; Burrower's hill slot is an integrated dorsal mass. No attack, damage, hit-volume, enum or progression changes in this pass. |
| Forearm hierarchy | Reaper's blades live under Arm_L/R_Low; BossRig does not pose those descendants independently a second time. Wings pivot at their attachment. |
| Brood cleanup | Extra leg/scythe segments share endpoints; egg clusters have embedded supporting tissue. Weaver brood keeps its host's eyes instead of unsupported extra beads. Existing head/gaster bone parenting and pool cleanup retained. |
| Shared unlock | All species and smaller variants become eligible at blue evolution; colonies/raids choose types. Implemented in the subsequent world gameplay pass. |

## Model and export contract

- Blender units are metres, front is -Y, Z up, feet at Z=0. Root is B<n>_<Name> at ground centre; Body is the animated torso pivot.
- Mesh data is relative to its joint origin. Every authored node has identity rotation, unit scale and identity parent inverse; child position is child pivot minus parent pivot.
- Head/Gaster follow their body/neck. Legs use Leg_L1..4 / Leg_R1..4, or the existing Mod_LegL2 form, with matching _Low children at the knee. Both segment meshes cover the knee pivot.
- Reaper: Body > Arm_L/R > Arm_L/R_Low > Mod_BladeL/R. Head can be an empty with a Mod_Head child. Neck_1/2, jaws and wings retain the rig's supported names.
- Required markers: Mark_Mouth, Mark_Core, Mark_Top, parented to the relevant moving part. Mouth marker is at the nozzle/jaws. Removed modules leave closed supporting geometry or an embedded attachment surface.
- Materials: Chitin_A, Chitin_B, Flesh, Bone, Dark, Glow_Eye, Glow_Core, Accent (Blender suffixes allowed). BossLook supplies the existing dark ant paint and evolution stripes in Unity; Blender colour is not final game paint.
- FBX: selected hierarchy only; axis_forward='-Z', axis_up='Y', **bake_space_transform=False**, apply_unit_scale=True, FBX_SCALE_ALL, meshes/empties, FACE smoothing, no animation/leaf bones. The v1 bake_space_transform=True instruction is obsolete.
- Retain BossModelFix.Normalize: imported FBX axes still need normalization before BossRig.Init.

| Asset | Triangles | Required detachable nodes |
|---|---:|---|
| B1_Ironback | 4,262 | Mod_PlateFront, Mod_Horn, Mod_PlateL, Mod_PlateR, Mod_Elytra |
| B2_Spitter | 3,912 | Mod_Head, Mod_SacL, Mod_SacR, Mod_SacBack |
| B3_Matron | 5,082 | Mod_Crown, Mod_Head2, Mod_SacL, Mod_SacR, Mod_Brood |
| B4_Weaver | 4,452 | Mod_FangL, Mod_FangR, Mod_LegL2, Mod_LegR3, Mod_SpinL, Mod_SpinR |
| B5_Reaper | 3,836 | Mod_BladeL, Mod_BladeR, Mod_Head, Mod_WingL, Mod_WingR |
| B6_Leviathan | 3,376 | Mod_LegL1, Mod_LegR1, Mod_LegL3, Mod_LegR3, Mod_Head, Mod_Hill |

## Verification and remaining limits

- Blender: all six exported with clean authored transforms. Ironback established the initial silhouette/joint standard; multi-angle inspections covered all six.
- Unity preview scenes: module/marker presence, unique names, normalized transforms, above-ground feet, walking/turning samples, configured attack poses, stable joint positions, module release and death. Captures use actual BossLook materials at blue evolution.
- Live test: all **10 distinct** brood definitions (escort arrays repeat some definitions) spawned in a fresh agent-owned save directory under project Temp. Animated head/gaster anchors, full-rig swaps and immediate detach/reattach passed. Saves removed after stopping Play Mode; sound, input and preferences restored.
- Checks cover assets and procedural poses, not full boss encounters, projectile trajectories, terrain locomotion on slopes, or revised world behaviour. World integration remains unimplemented and unbalanced.
- Captures are evidence for visual review, not user art approval. Further art changes can use the retained editable scenes.

## Process notes

Never reset a live Blender file. The builder creates separate scenes and preserves unrelated data. The .blend source is a library of only the six generated scenes; writing it does not change the open file's save path. Review captures stay under Temp.

## Implementation log

- 2026-11-15: Rebuilt six v3 FBX models and saved editable Blender sources. Corrected Reaper forearm double animation, shared brood limb endpoints, supported egg clusters and removed unsupported extra eyes. Compiled; Blender, Unity preview and isolated brood checks performed. Ironback shield-break check confirms its horn becomes broken and shares the shield gib's rigidbody. Shared blue-evolution world integration remains separate.
