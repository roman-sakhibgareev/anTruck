# 01. Coordinate systems, model import, every model family

Most of the "upside down", "floats", "doesn't steer" bugs of a port come from here. Read this before touching any model.

## 1. The three coordinate systems

| | Handedness | Up | Model front | Model right | 1 unit |
|---|---|---|---|---|---|
| Blender (source files) | right | +Z | **-Y** | +X | 1 m |
| Unity | **left** | +Y | **+Z** | +X | 1 m |
| Godot | right | +Y | +Z for these models (Godot's own "forward" convention is -Z) | **-X** | 1 m |

Conversion rules (measured, stated in `blenderAgentDirectory/Base/BASE_README.md`: "Unity: позиция = (-x, z, -y)"):
- Blender (x, y, z) → **Unity (-x, z, -y)**.
- Blender (x, y, z) → **Godot (x, z, -y)** (what Godot's FBX/glTF importer produces for a Y-up, -Z-forward export).
- So **Unity (x, y, z) → Godot (-x, y, z)**. Every truck-local or base-local position quoted from Unity code or Unity-space manifests must get its **X negated** in Godot. This includes wheel positions, weapon mount points, the hitch/tow eye (x = 0, harmless), upgrade sockets, door slide directions in the hangar (Unity Door_L slides +6.1 on X → Godot -6.1), fuel tank / ammo pack positions, body collider boxes with non-zero x.
- A model whose front is +Z in Godot is **not** what `Node3D.look_at()` expects (look_at points **-Z** at the target). Either build bases with `Basis.looking_at(dir, up, true)` (the `use_model_front = true` argument makes +Z face the target), or build the basis yourself: `z = dir.normalized(); x = up.cross(z).normalized(); y = z.cross(x)`. Do not use plain `look_at` on trucks, ants, turrets.
- Yaw angles: Unity `yaw = atan2(dir.x, dir.z)` in degrees, positive = clockwise seen from above (turn right). In Godot with +Z-front models, `rotation.y = atan2(dir.x, dir.z)` still points the model along `dir` (because both X sign and rotation sense flip), but **a positive change of rotation.y turns the model to its left**. Any Unity code using `Vector3.SignedAngle(a, b, Vector3.up)` or "positive steer = right" flips sign in Godot. Write one helper `signed_yaw(from, to)` and test it.
- Left/right labels: wheels and limbs named `_L` / `_R` in the files are the model's own left/right; they are still correct in Godot, but their **local x sign is opposite** (Godot left = +X).

### Mandatory probe (do it once, keep it as a test)
Load `01_GAZ_AA.fbx`, print in truck-root space: the four wheel centres, `GAZ_AA_WeaponMount`, and the AABB. Expected (Godot, after X negation of Unity values): front wheels at z ≈ +1.67, rear at z ≈ -1.67, wheel centre y ≈ 0.43, |x| ≈ 0.80, AABB z from about -2.96 to +2.25 (bed at -Z, bonnet at +Z), height 1.95, weapon mount at (0, 1.04, -1.32). If any of these is off by a swap of axes, the importer or the code reading node positions is wrong. Fix it **before** writing vehicle code.

## 2. FBX nested-node quirk (trucks, weapons, spacers)
Unity found (`Assets/Scripts/Editor/BlenderModelPostprocessor.cs`): in the truck / weapon / spacer FBX files the **top-level objects** arrive with the Blender→engine axis conversion applied, but **nested objects** (mount points `*_WeaponMount`, `*_Rack_N_Mount_M`, weapon `Wxx_Yaw`, `Wxx_Pitch`, `Wxx_Muzzle_N`, spacer `SP_*_Top`) keep it unapplied: the whole nested subtree is rotated +90° about X around the model origin. Unity rotates those subtrees back by -90° about X on import.

In Godot this shows up as a nested empty's local `position` being (x, y_blender, z_blender) instead of (x, up, forward). The current port compensates by hand in `truck.gd::_rel_pos` with `(x, z, -y)`. Better: write one import-time or load-time fix that mirrors Unity's postprocessor (for each child of a top-level child: `pose = Rx(-90°) * pose_relative_to_root`), then every consumer reads plain transforms. Verify with the probe above (mount at y = 1.04, z = -1.32).

**Always read node positions in the truck root's space** (`root.global_transform.affine_inverse() * node.global_transform`), never `node.position` of a nested node: FBX imports often add an intermediate `RootNode` / armature node with its own transform.

Ant models do **not** need this fix (their nested objects are bones, animated in their own space; anthill children are all top level).

## 3. Model families
All files: `F:\unity\My project\Assets\Models\<Family>\` (Unity copies) and `F:\unity\My project\blenderAgentDirectory\<Family>\` (originals + README + manifest). Origins are on the ground under the model centre unless noted. Scale 1 everywhere (1 unit = 1 m); do not rescale on import.

### 3.1 Trucks (`Models/Trucks/0N_<Name>.fbx`)
- 8 files: `01_GAZ_AA, 02_GAZ_53, 03_GAZ_66, 04_KrAZ_255, 05_Ural_4320, 06_ZIL_131, 07_ZIL_130, 08_KamAZ_5320`. Truck id = file name without the number (`GAZ_AA`...). Origin on the ground under the middle of the body box.
- Wheels are separate top-level mesh objects named `<Id>_Wheel_<n><L|R>`. Unity maps them by position: left = local x < 0 (Unity), sorted by z descending; the first of each side is the front wheel; the rest are rear. Wheel radius = the wheel mesh's bounds extents.y (`TruckChassisBuilder.MapWheels`). Godot: left = local x > 0.
- 6-wheel trucks (ZIL-131, Ural, KamAZ, KrAZ): Unity uses only **four** WheelColliders. The rear left/right collider sits at the **mean position of the two rear axles**, and both rear wheel meshes follow that collider's pose with a fixed offset (`ExtraWheel`). Do the same in Godot: 4 physics wheels, 6 visual wheels.
- Wheel collider position = wheel mesh centre **+ 0.15 m up** (`WheelColliderLift`); the suspension hangs from there (see `02_TRUCK_DRIVING.md`).
- Weapon platforms: `<Id>_Platform_Single` (mount `<Id>_WeaponMount`), `<Id>_Rack_2` (`<Id>_Rack_2_Mount_1..2`), `<Id>_Rack_3`, `<Id>_Rack_4`. Only the active set is visible. `*_Sponson*` objects stay hidden. Mount coordinates per truck: `blenderAgentDirectory/Weapons/weapons_mounts_spec.json`.
- Body facts per truck (half width, z front/rear, cab roof, cab rear wall, windshield, platform height, tow eye, pintle, rear axle z, mass, top speed, hp, gears, fuel): `Assets/Scripts/Game/Truck/TruckSpecs.cs` (copied in `truck.gd::TRUCKS`, check the copy). Wheel radius, track half width and axle positions per truck: `blenderAgentDirectory/Props/trucks_dims.json` (Blender space: `axles_y` are Blender Y, so Unity z = -y).
- Tow gear: `Models/Props/Tow/TowGear_<Id>.fbx`, parented to the model at identity.
- Body colliders: boxes, listed in `TruckChassisBuilder.StartingColliders` (GAZ-AA, hand fitted) and `GeneratedColliders` (others, derived from the spec). See `02` §8.

### 3.2 Weapons, spacers, projectiles
- `Models/Weapons/W01..W19_*.fbx`. Pivot = centre of the bottom flange. Hierarchy: `Wxx_Yaw` (turns horizontally) > `Wxx_Pitch` (elevates) > `Wxx_Muzzle_N` (one per barrel). Barrel axis 1.65 m above the base for all. Muzzle forward offset per weapon in `WEAPONS_MOUNTS_README.md`. Barrel points along model front (+Z Unity).
- `Models/Spacers/SP_<S|M|L|XL>_<025|050|100>.fbx`, stacked on `SP_*_Top` of the previous one.
- `Models/Projectiles/P01..P10`: nose along **+Y** of the model (rotate so +Y = flight direction). `PROJECTILES_README.md`.

### 3.3 Ants (`Models/Ants/A0N_*.fbx`), skinned
Facts from `blenderAgentDirectory/Ants/ANTS_README.md`:
- Skinned, **Generic rig, 30 fps, no root motion**. Front = model front (+Z in Unity/Godot), feet on the ground at y = 0 in the bind pose and in every clip (the Blender agent checked foot IK error 0). The root of the prefab is **not moved by clips**: all locomotion is code.
- Skeleton, 30 bones, same names on every adult: `Root > Thorax > Head (Carry_Socket, Mandible_L/R, Antenna_{L|R}_1 > _2), Petiole > Gaster, Leg_{L|R}{1-3}_Femur > Tibia > Tarsus`. Horror giant has 4 extra bones (`Extra_Claw_L/R`, `Extra_Leg_L/R`). Shield ant has `Disc_Bone` (child of Head) plus sockets `Perch`, `Disc_Front`, `Disc_Rim_Top`.
- Meshes `*_LOD0`, `*_LOD1`, `*_LOD2` in the same file (Unity builds a LODGroup from the suffix). **Draw only one LOD at a time.** Shield ant: body `A09_Shield_LOD0..2` + disc `Shield_Disc_LOD0..2` + `Shield_Disc_Cracked_LOD0..2`.
- Sizes at scale 1 (prefab scale 1, the queen role uses scale 0.7):

| File | Height | Length | Walk m/s | Run m/s | Sprint m/s | Turn °/s | Cripple m/s |
|---|---|---|---|---|---|---|---|
| A01_Worker | 1.31 | 3.34 | 1.6* | 3.5* | 9.45 | 61 | 0.90 |
| A02_Soldier | 2.07 | 5.25 | 1.6* | 4.0* | 10.95 | 49 | 0.91 |
| A03_Queen | 3.37 | 11.4 | 1.7* | 3.85* | 9.5 | 37 | 0.96 |
| A05_Hopper | 1.75 | 4.2 | 1.5* | 3.75* | 12.3 | 71 | 1.09 |
| A06_Giant_Brute | 12.95 | 35.24 | 3.58 | 7.81 | 12.0 | 20.6 | 2.14 |
| A07_Giant_Titan | 13.87 | 22.63 | 2.91 | 6.73 | 14.0 | 22.5 | 1.74 |
| A08_Giant_Horror | 10.56 | 33.18 | 3.78 | 8.28 | 11.0 | 25.7 | 2.27 |
| A09_Shield | 3.83 | 4.61 | 1.14 | 2.33 | 8.0 | 45 | 0.68 |
| A04_Larva | 0.63 | 1.4 | 5 bones, clips Idle and Death only | | | | |

   \* = the "native" clip speeds Unity actually uses (`AntAssetBuilder.BuildRoles`, measured by `AntModelCheck` on the imported clips); README numbers are slightly different (worker 1.5 / 3.06). Native speed = the ground speed at which the clip at speed 1.0 has no foot sliding.
- Clip names (the Animator state name = the clip name). Worker set: `Idle Walk Run Sprint Turn_L Turn_R Attack Death Alert Idle_Hurt Crawl_Hurt Attack_Hurt Idle_Dying Crawl_Dying Attack_Dying Carry_Idle Carry_Walk Carry_Run Carry_Sprint Grab Drop Crawl_NoLeg_L Crawl_NoLeg_R Crawl_NoFront Crawl_NoHind`. Hopper adds `Jump_Windup Jump_Air Jump_Land Leap_Attack`. Giants add `Stomp Spawn_Emerge`. Shield adds `Shield_Raise Shield_Hold_Low Shield_Hold_High Shield_Lower Shield_Hit Climb_Up Climb_Down Shield_Break Spawn_Emerge`.
- Looping clips (Unity `AntModelPostprocessor.LoopingClips`): `Idle Walk Run Turn_L Turn_R Idle_Hurt Crawl_Hurt Idle_Dying Crawl_Dying Carry_Idle Carry_Walk Carry_Run Jump_Air Sprint Carry_Sprint Crawl_NoLeg_L Crawl_NoLeg_R Crawl_NoFront Crawl_NoHind Shield_Hold_Low Shield_Hold_High`. Everything else plays once (`Attack Alert Death Grab Drop Jump_Windup Jump_Land Leap_Attack Shield_* Climb_*`). In Godot set `Animation.loop_mode` per clip after import (import script or at load), FBX does not carry it reliably.
- Clip lengths (frames at 30 fps), worker: Idle 60, Walk 24, Run 16, Turn 24, Attack 30, Death 45, Idle_Hurt 60, Crawl_Hurt 33, Attack_Hurt 50, Idle_Dying 60, Crawl_Dying 48, Attack_Dying 50, Sprint 13, Alert 30 (scream frame 15), Grab 36 (loot attaches at frame 18), Drop 30 (released at frame 8). Giants and shield: see README §7-§10.
- Death pose: the clip ends with the body lying on its back; giants' resting top point up to 18.6 m (README §8). Unity sinks corpses (`corpseLifetime` 5 s, `corpseSinkTime` 2 s).
- `A0N_*_Limbs.fbx`: one static mesh per limb (`Leg_L1..R3`, `Antenna_L/R`, `Mandible_L/R`, `Gaster`), wound material on the cut; used for flying gibs.
- `A0N_*_Rig.fbx`: identical copy of the model that Unity imports with the full bone hierarchy as transforms (the normal one is "optimized", bones not exposed). Unity swaps to it when a limb is cut (limb bone scaled to ~0 to hide it). In Godot one file is enough: `Skeleton3D.set_bone_pose_scale(bone, Vector3(0.001,...))` after the animation is applied (in `_process` after AnimationPlayer, or via a `SkeletonModifier3D`).

### 3.4 Anthills and hives (`Models/Ants/H0N_*.fbx`), static
- `H01_Anthill_L1..H04_Anthill_L4`: diameter 12 / 22 / 36 / 54 m, height 5 / 9 / 14 / 21 m, entrances 2 / 4 / 6 / 9. Unity uses collider dome sizes ×1.1: heights 5/9/14/21, diameters 13/24/40/59 (`AntAssetBuilder.SetupAnthillLevels`).
- Children: `Anthill_Lx_Intact`, `_Damaged`, `_Ruins` (switch by HP), `Anthill_Lx_Collider`, `_Collider_Ruins` (hidden, convex mesh collider), and per entrance i the empties `Anthill_Lx_Hole_i` (edge of the hole, its **-Y axis points outward** in Blender), `_HoleIn_i` (hidden point inside the tunnel: ants appear/disappear here), `_Spawn_i` (on the hill right outside), `_Ground_i` (at the foot). New ants walk HoleIn → Hole → Spawn → Ground (`AntManager` "Along the entrance markers"). Coordinates in `anthills_manifest.json`.
- `H05_Abomination_A/B/C`: diameters 190.4 / 164.9 / 204 m, heights 94.4 / 106.1 / 130 m, LOD1/LOD2 only on Intact, `_QueenSeat` empty, entrances like the hills. `abominations_manifest.json`.
- Place on slopes at the **lowest** ground point under the footprint and sink slightly (the current port does this, keep it).

### 3.5 Base (`Models/Base/`), flat FBX (every object is a direct child of the root)
Hangar, walls, gate, towers, HQ, fuel station. Full table: `blenderAgentDirectory/Base/BASE_README.md` and `base_manifest.json` (positions already in **Unity** coordinates: negate X for Godot). Key pieces in `05_BASE_GATE_WALLS.md`.

### 3.6 Props, loot, upgrades, orbs
- Props (`Models/Props/...`, ~400 files): houses, trees, cars, covers for hidden trucks, mounds, map variety. `PROPS_README.md`, `props_manifest.json`.
- Loot `L01..L18`, pivot at centre, sized for ant jaws, attached to `Carry_Socket`.
- Upgrade pieces `UP_*` (28): sockets in `Upgrades/truck_sockets.json` (Unity space).
- Orbs `Resources/Orbs/ORB_Bio_A..C`, `ORB_Xp_A..C`.

### 3.7 Where the models are in the Godot repo (`truck-ants/assets/`)
| Folder | Contents | Unity source |
|---|---|---|
| `trucks/` | 8 trucks `0N_<Name>.fbx` | `Models/Trucks` |
| `tanks/`, `ammo/` | fuel tank tiers per truck, ammo pack crates | `Models/Trucks/FuelTanks`, `AmmoPacks` |
| `tow/` | `TowBar_<Id>` (A-frame bar) and `TowGear_<Id>` (hitch hardware on the truck, parent at identity under the model) | `Models/Props/Tow` |
| `weapons/` | weapon FBX (W01–W10 range in use) | `Models/Weapons` |
| `spacers/` | `SP_S_*`, `SP_M_*` (only S and M exist in Unity) | `Models/Spacers` |
| `proj/`, `fx/` | projectiles P01–P05; orbs `ORB_Bio_A/B/C/Big`, `ORB_Xp_A/B/C/Big` | `Models/Projectiles`, `Resources/Orbs` |
| `ants/` | A01–A09 skinned ants, H01–H04 hills, H05 hives | `Models/Ants` |
| `limbs/` | `A0N_*_Limbs.fbx` gibs per limb (Leg_L1..R3, Antenna, Mandible, Gaster) | `Models/Ants` |
| `loot/` | `L01..L18` items carried in the jaws (`Carry_Socket`) | `Models/Loot` |
| `base/` | hangar, walls, gate, towers, HQ, fuel station | `Models/Base` |
| `cover/` | hidden-truck covers incl. `Cover_Infested_S/M/L` | `Models/Props/Covers` |
| `props/`, `up/` | map props; 28 upgrade pieces `UP_*` | `Models/Props`, `Models/Upgrades` |
Not copied on purpose: `A0N_*_Rig.fbx` (a Unity-only import trick, use the normal file and scale bones), `A04_Larva`, `P06–P10` (weapons not in the game), `Super Truck.fbx` (unused).

## 4. Materials
Models carry flat colours (vertex colour or material base colour), no textures for most. Unity tints ants by evolution tier and elites via a per-renderer colour multiply (`MaterialPropertyBlock`), and flashes white on hit. Light albedo is used on purpose so tinting works. The PS1 shader in the port may replace materials; keep the base colour of each imported surface.

## 5. Import checklist for Godot
1. Import FBX at scale 1, no "root scale" fudge. Check one truck, one ant, one anthill with the probes in this file before anything else.
2. Fix nested empties of trucks / weapons / spacers (section 2) in one place.
3. Set loop modes of ant clips (section 3.3).
4. Draw only LOD0 (or a real LOD switch); never all three LODs at once.
5. Keep a `--view=<model> --clip=<name> --frame=<n>` debug path that renders a model in a neutral pose with axes drawn (red +X, green +Y, blue +Z) so orientation can be checked numerically and visually.
