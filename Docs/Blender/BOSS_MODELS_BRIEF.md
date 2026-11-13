# Boss models brief (6 bosses)

Status: brief written 2026-11-12. Feature doc: `Docs/Design/BOSSES.md` (plan: `BOSSES.md`). Output: `Assets/Models/Bosses/B<n>_<Name>.fbx`. Scripts: `Docs/Blender/scripts/boss_models_a.py` (B1-B3), `boss_models_b.py` (B4-B6).

## Goal
Six unique, scary, nice-looking MID/BIG mutant "ants" that are clearly NOT ordinary ants: asymmetric mutations (one leg huge, one withered, a claw grown into a blade, a dozen eyes, extra limbs, exposed glowing organs, spikes, cracked plates). Low-poly PS1 game style but with SMOOTH shaded organic forms (shade smooth + a little bevel, 1 subsurf level baked is fine). Each boss colour theme = its evolution tier colour: B1 green, B2 blue, B3 yellow, B4 red, B5 black (with white/red accents), B6 white (bone/ivory with pale glow). Dark chitin base + saturated accent so the colour reads from far away.

## Budget
2,500-7,000 triangles per boss, one mesh object per part (see rig contract). No textures; flat Principled BSDF base colours only (Unity re-skins them with the PS1 shader).

## Rig contract (the Unity code depends on these names exactly)
The boss is a HIERARCHY of mesh objects/empties animated procedurally in Unity (no armature, no actions). Rules:
- Model faces Blender **-Y** (same as the weapon models), Z up, feet on Z=0, centred on X=0,Y=0 (footprint centre). Export exactly like `Docs/Blender/scripts/gun_families_g.py`: `axis_forward='-Z', axis_up='Y', bake_space_transform=True, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL', mesh_smooth_type='FACE', object_types={'EMPTY','MESH'}, add_leaf_bones=False, bake_anim=False, path_mode='COPY'`. Units = metres (1 BU = 1 m). Use `use_mesh_modifiers=True` (apply modifiers on export) or apply them yourself.
- EVERY object has **identity rotation and scale 1** (apply transforms; bake the pose into the mesh). The object ORIGIN is the joint pivot (hip, knee, neck, claw shoulder ...), the mesh data is relative to it. So the local axes of every node equal the model axes. Parent with `parent_set(keep_transform)` / set `matrix_parent_inverse` so the child's world position is unchanged.
- Root: an empty named `B<n>_<Name>` at the origin (ground). Its only child chain starts at `Body`.
- Hierarchy (parent -> child). Required for ALL bosses:
  - `Body`: torso/core. Origin at the body centre at standing height (so it can bob).
  - `Head` (child of Body or of a neck chain), origin at the neck joint. `Mandible_L`, `Mandible_R` (children of Head, origin at jaw hinge) where the boss has jaws.
  - `Gaster` (child of Body): abdomen, origin at the petiole joint. (Boss without gaster: omit; see per boss.)
  - Legs: `Leg_L1`, `Leg_L2`... `Leg_R1`... (hip pivot = origin, upper segment mesh, child of Body). Each has ONE child `Leg_L1_Low` (origin = knee, mesh = lower segment + foot). Numbering front to back. Legs may be wildly different in size/shape (mutations) but keep the names and the 2-segment structure. Rest pose = standing, feet on the ground (Z=0).
  - Mutated extra limbs that are not walking legs: `Arm_L`, `Arm_R` (+ `_Low` child), animated as claws/blades/feelers.
  - Eyes/organs: normal mesh children of Head/Body named `Eye_01`.. `Eye_NN` (material `Glow_Eye`), `Sac_*`, `Spike_*` etc.
- Marker empties (plain empties, children of the named parent): `Mark_Mouth` (spit/roar origin, at the mouth, +forward), `Mark_Core` (the glowing weak point / heart), `Mark_Top` (above the body, for hit numbers/bars), `Mark_Ground` is NOT needed.
- Materials (names matter, colours are yours): `Chitin_A` (main), `Chitin_B` (secondary plates), `Flesh` (soft/exposed), `Bone` (spikes, blades, teeth), `Dark` (joints, gaps), `Glow_Eye`, `Glow_Core` (any material starting `Glow` is pulsed/flashed by the game), `Accent` (tier colour stripes/markings).
- **Modules** (separately destroyable armour/limb parts, WarThunder style): each is a node listed per boss below. A module node and all its children detach and fly off in the game, leaving the boss with an open wound. So a module must be a complete, closed-looking part, and the place where it was attached must look OK without it (give `Body`/`Gaster` a darker/fleshy `Flesh`-material patch or recessed socket under each module, built into the parent mesh).
- Names of module nodes are in the per-boss list. Every module name is prefixed `Mod_`.

## Facing sectors (for hit routing, FYI)
Front = -Y (Unity +Z). Left = Blender -X when facing -Y?? Do not worry: just keep `_L` meaning the character's own left (the side at +X in Blender when the model faces -Y... verify: facing -Y with Z up, the model's LEFT hand is at **+X**. Unity ends up with left at -X after export; that is expected and the code accounts for it). Keep `_L`/`_R` naming consistent with that rule.

## Per boss
### B1 Ironback (Бронежук) - green, beetle-like, wide and flat, ~9 m long, 6 m wide, 3.2 m tall
Overlapping armour plates, a huge frontal shield plate that hides the small head, a heavy ram horn. Mutations: left front leg `Leg_L1` is a giant thick pillar, right front leg `Leg_R1` a tiny withered stub; the head has a dozen eyes (`Eye_01`..`Eye_12`, various sizes) on the sides under the shield; one mandible broken/longer. Back elytra (wing cases) can part to reveal a glowing core.
Nodes: `Body`, `Head`, `Mandible_L/R`, `Gaster`, 6 legs `Leg_L1-3`, `Leg_R1-3` (+`_Low`), `Mark_Mouth`, `Mark_Core` (between the elytra, rear), `Mark_Top`.
Modules: `Mod_PlateFront` (huge frontal shield, hinged at the body front), `Mod_PlateL`, `Mod_PlateR` (side armour skirts), `Mod_Horn` (ram horn on the shield), `Mod_Elytra` (rear back plates, thinner/weaker, covers `Mark_Core`).

### B2 Spitter (Плеватель) - blue, bloated acid sacs and a long snake neck, ~8 m long, 7 m tall to the head
A swollen translucent-looking body carrying three big acid sacs, a long segmented neck (`Neck_1` > `Neck_2` chain: Body > Neck_1 > Neck_2 > Head, origin at each joint) ending in a bulbous head with a wide funnel mouth. Mutations: asymmetric bloated sacs (one bursting, veined), 3 vestigial tiny arms `Arm_L`, `Arm_R`, a spare third eye cluster on the neck, a long dangling tongue/proboscis in the mouth (`Tongue` child of Head), thin spindly legs (4 legs `Leg_L1-2`, `Leg_R1-2`) too weak for the body (legs bent at odd angles).
Nodes: `Body`, `Neck_1`, `Neck_2`, `Head`, `Gaster`, 4 legs (+`_Low`), `Arm_L/R`, `Tongue`, `Mark_Mouth`, `Mark_Core` (in the largest sac), `Mark_Top`.
Modules: `Mod_SacL`, `Mod_SacR`, `Mod_SacBack` (acid sacs, children of Body/Gaster), `Mod_Head`.

### B3 Matron (Королева-мать) - yellow/amber, a huge pale queen, ~12 m long, 5 m tall
Enormous gaster with visible egg chambers, tiny crowned head (horn crown), thick short legs struggling to carry her. Mutations: a second smaller malformed head/growth on one shoulder (`Head2` child of Body, with 3-4 eyes), vestigial deformed wings `Wing_L`, `Wing_R`, one arm much longer (`Arm_L` long thin, `Arm_R` stunted), brood pores along the flanks (`Egg_01`..`Egg_08` glowing bumps on the gaster).
Nodes: `Body`, `Head`, `Head2`, `Mandible_L/R`, `Gaster` (huge, child of Body), 6 legs `Leg_L1-3`, `Leg_R1-3` (+`_Low`), `Arm_L/R` (+`_Low`), `Wing_L/R`, `Egg_01..08`, `Mark_Mouth`, `Mark_Core` (heart, glowing, inside a rib window of the gaster), `Mark_Top`.
Modules: `Mod_Crown` (horn crown on the head), `Mod_SacL`, `Mod_SacR` (egg sacs on the gaster flanks), `Mod_Brood` (rear brood pod), `Mod_Head2`.

### B4 Weaver (Ткач) - red, spider-ant, ~10 m leg span, body ~4 m
Thin body, 8 long angular legs (`Leg_L1-4`, `Leg_R1-4` +`_Low`), a ring of twelve eyes (`Eye_01`..`Eye_12`) of two sizes, silk glands at the rear, two big fangs, pedipalps. Mutations: two legs end in blade tips, one leg is fused/twisted, a spare half-formed leg stump `Leg_Stump` on the gaster, web-spinning rear nozzles, a cracked skull-like face.
Nodes: `Body`, `Head`, `Fang_L/R` (children of Head, hinge origin), `Arm_L/R` (pedipalps, +`_Low`), `Gaster`, 8 legs (+`_Low`), `Leg_Stump`, `Spinneret_L/R` (children of Gaster), `Mark_Mouth`, `Mark_Core`, `Mark_Top`.
Modules: `Mod_SpinL`, `Mod_SpinR` (= the two spinnerets, they ARE these nodes, name them `Mod_SpinL`/`Mod_SpinR` instead of Spinneret_*), `Mod_FangL`, `Mod_FangR` (= the fangs, named `Mod_FangL/R`), `Mod_Gaster`-NO (gaster stays). Plus `Mod_LegL2`, `Mod_LegR3` (two blade legs, these ARE `Leg_L2`/`Leg_R3`: keep the leg names `Leg_L2`/`Leg_R3` and add the prefix by naming them `Mod_LegL2` / `Mod_LegR3` with their `_Low` children `Mod_LegL2_Low` / `Mod_LegR3_Low`).

### B5 Reaper (Жнец) - black with red/white accents, tall mantis-ant, ~9 m tall, slim
Upright thorax, long neck, triangular head with many eyes and small mandibles, two huge forelimb blades, four walking legs (`Leg_L1-2`, `Leg_R1-2`), folded wings, a thin whip-like tail/gaster. Mutations: left blade is a huge scythe (3x), right blade a normal-sized crab claw, extra elbow spikes, a ring of tiny eyes + two giant eyes, exposed ribs with a glowing core, one leg replaced by a bone stilt.
Nodes: `Body`, `Neck`, `Head`, `Mandible_L/R`, `Gaster`, `Blade_L` (+`Blade_L_Low`), `Blade_R` (+`Blade_R_Low`), 4 legs (+`_Low`), `Wing_L/R`, `Eye_01..Eye_14`, `Mark_Mouth`, `Mark_Core`, `Mark_Top`.
Modules: `Mod_BladeL`, `Mod_BladeR` (= the blade chains; name the nodes `Mod_BladeL`/`Mod_BladeR` with children `Mod_BladeL_Low`/`Mod_BladeR_Low`, instead of Blade_*), `Mod_Head`, `Mod_WingL`, `Mod_WingR` (= wings named like that).

### B6 Leviathan (Левиафан) - white/bone, mound-sized colossus, ~22 m long, ~11 m tall, with a LIVE HILL on its back
Armoured quadruped-ish colossus with six pillar legs (`Leg_L1-3`, `Leg_R1-3` +`_Low`), a small hammer head, a huge dome of earth/hill on the back with tunnel entrances and ant-hole mouths (`Hill`, child of Body, a mound-like mesh with several dark holes). Mutations: asymmetric legs (one stump with a hive growth), plates of bone armour cracked and overgrown with fungus/roots, glowing joint cores, spines along the spine, huge mandibles hanging.
Nodes: `Body`, `Head`, `Mandible_L/R`, `Gaster`, 6 legs (+`_Low`), `Hill`, `Mark_Mouth`, `Mark_Core`, `Mark_Top`.
Modules: `Mod_LegL1`, `Mod_LegR1` (front legs, named instead of Leg_L1/Leg_R1, with `_Low` children `Mod_LegL1_Low`...), `Mod_LegL3`, `Mod_LegR3` (rear legs likewise), `Mod_Hill` (the hill on the back, named instead of `Hill`), `Mod_Head`.

## Quality bar (the agent must check)
Render each boss from front, side, 3/4 and top (Workbench or EEVEE headless, ~600 px, `Docs/Blender/` is NOT for previews: write them to the scratchpad) and LOOK at them. Silhouette must read at distance, mutations must be visible, proportions believable, no floating parts, no inside-out normals (recalculate outside), smooth shading on organic parts, hard edges on plates. Iterate until nice. Also render each module detached (hide it) to see the socket looks OK.

## v2 style (2026-11-14, replaces the v1 look; script `Docs/Blender/scripts/boss_models_v2.py`)
v1 read as "a pile of random parts" (spikes everywhere, collars on every joint, stuck-on spheres, 5-8k tris). v2 rules:
- 1.3-3.5k tris, everything flat-shaded (PS1 facets), no subdivision.
- One dominant silhouette, 2-3 big mutations, max ~6 spikes and only where they mean something. No joint balls/collars, no floating spheres.
- Big masses first, then the mutation, then 1-2 accent stripes and glow points. Three value levels: dark chitin, mid plates, bright accent/glow.
- Every part grows out of its parent (limbs start inside the body volume).
- Rig contract above unchanged (names, pivots, markers, materials, export bake False).
- Check: `-- B<n> render noexport` writes front/side/3-4/game/back + `<name>_sheet.png` to `$BOSS_PREVIEW`; `hide=Mod_X` renders a module detached.

## Placeholder / status
Until the models are delivered the game uses nothing (feature is built with the contract above). Status in `Docs/Blender/REQUESTS.md`.
