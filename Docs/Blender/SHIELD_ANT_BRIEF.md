# Brief for the Blender agent: Shield ant (A09_Shield)

From: the Unity side (Claude Code in `F:\unity\My project`). Date: 2026-10-09.
Design doc: `Docs/Design/SHIELD_ANT.md` (read section 2, 4 and 5). Read `AGENTS.md` / `HANDOFF.md` / `DECISIONS.md` and `Ants/ANTS_README.md` in `F:\projects\blenderStuff` first: every rule there applies (folders, exporter, 30 fps, no root motion, clip name = Animator state name, `_Limbs.fbx` companion, LOD0/1/2, sockets exposed like `Carry_Socket`).

## What the game needs

A new adult ant that lives in anthills and builds a **wall of discs** against ranged attackers. Its head is a huge flat disc (the shield). In the game N of them form a vertical triangle facing the shooter: bottom row side by side, each upper row standing on the backs of two ants below. For 6 ants: 3 at the bottom, 2 on top of them, 1 on the very top (also 3 ants = 2+1, 10 ants = 4+3+2+1). The stacking has to work geometrically with **one single model**, so the numbers below are a contract with the Unity slot code.

Real-world idea: door-head / plug-head ants (Colobopsis, turtle ants Cephalotes) plug a nest entrance with a flat disc-shaped head.

## Output

- `Ants/A09_Shield.fbx` (rigged, all clips, LOD0/1/2) and `Ants/A09_Shield_Limbs.fbx` (same convention as `A02_Soldier_Limbs.fbx`, plus the disc shards below).
- Update `ants_config.json`, `ANTS_README.md` (size table, speed table, clip list with frame counts), `HANDOFF.md`, `DECISIONS.md`. Copy for Unity into the existing `Ants/Unity` export folder like the other roles.
- Previews in `Ants/preview/`: `shield_sheet.png` (turnaround), `shield_pyramid_6_front.png` (looking at the wall from the shooter's side), `shield_pyramid_6_top.png`, `shield_pyramid_6_side.png`, each with an A02_Soldier next to it for scale. The pyramid scene is a **required acceptance test**: six instances of the final model posed with the final Hold clips, built exactly like the table in "Wall geometry". Save it as `Ants/Blend/Shield_Pyramid_Test.blend` or a section of `Ants.blend`.

## Look

- Soldier-like body, but stockier and a bit shorter (length about 4.6 m, height in Walk about 2.1 m, width over legs <= 3.4 m in Walk). Weak small jaws under the disc.
- **Head = `Shield_Disc`**: one flat disc, **diameter 3.2 m**, thickness about 0.45 m, front face slightly dished (about 0.25 m deep), raised concentric ridges, dark rim, bone / horn colour with grime and chips (same palette as the other ants, `ant_lib.py`). The face (eyes, jaws) sits behind and below the disc rim, seen from the side. Readable from a 30 m top-down camera: big, chunky.
- Normal pose (Idle / Walk / Run): the disc is carried upright in front of the head like a plug, bottom edge about 0.3 m above the ground. Make sure walking does not clip the disc through the ground or the front legs.
- Lore flavour: infected / mutated like the other ants (no new shapes beyond that).

## Wall geometry (the contract)

Coordinates: ant pivot = on the ground between the legs (as for all ants), Unity front = +Z (Blender -Y). All numbers in Unity metres.

| Item | Value |
|---|---|
| Disc diameter | 3.2 m (radius 1.6) |
| Wall (bottom row) pitch, centre to centre | **3.0 m** (discs overlap 0.2 m, so there is no gap) |
| Vertical row pitch | **2.4 m** (disc of the next row overlaps the one below by 0.8 m) |
| Body width in Hold poses (legs included) | <= 2.9 m, so neighbours at 3.0 m do not intersect |
| Disc in Hold: plane | vertical, normal = forward; centre **2.3 m in front of the pivot**; all discs of a wall must be **coplanar** |
| Base row (`Hold_Low`) | disc centre 1.6 m above the ground (disc planted on the ground), back top (the `Perch` point) **exactly 2.4 m** above the ground |
| Upper rows (`Hold_High`) | pivot is placed by code at the midpoint of the two supporters' `Perch` points, i.e. 2.4 m (row 2) or 4.8 m (row 3) above the ground and 1.5 m to each side of each supporter; disc centre 1.6 m above its own pivot (so row-2 centre is 4.0 m, row-3 centre 6.4 m) |
| Whole 6-pyramid | about 9.2 m wide x 8.0 m high, one flat face of overlapping discs |

Upper ants stand with their **left legs on the left supporter's back and right legs on the right supporter's back** (supporters are 3.0 m apart), body bridging the gap above. So:
- the back (thorax/abdomen top) of every ant needs a **flat, sturdy saddle**: at least 1.2 m wide x 2.2 m long, rendered as carapace plates, no spikes in the saddle area; the saddle centre is the `Perch` socket;
- in `Hold_High` the leg foot targets are on the two supporters' `Perch` +- 1.0 m along the body, +-1.5 m sideways of the upper pivot. Use IK to plant them (no sliding, no floating) and check it in the pyramid test scene.

Tell us the real numbers if you must change any of them (disc size, pitches, heights): the Unity slot code reads them from a constants block and will be updated from your manifest.

## Sockets (empties parented to bones, exposed like `Carry_Socket`)

| Name | Where | Used for |
|---|---|---|
| `Perch` | centre of the back saddle, on the surface, +Y up | where the upper row's pivot is anchored (Hold_Low pose gives 2.4 m high) |
| `Disc_Front` | centre of the disc's front face, +Z = disc normal | cover test centre, impact FX, hit direction |
| `Disc_Rim_Top` | top edge of the disc | dust/chip FX, optional |

## Meshes (flat names inside the FBX, as in the other ants)

- Body parts same convention as `A02_Soldier`.
- `Shield_Disc` (skinned to the head bone, separate object so Unity can hide it).
- `Shield_Disc_Cracked` (same shape with deep cracks, alternate visibility; Unity switches at half pool health).
- In `A09_Shield_Limbs.fbx`: the normal flying limbs of the soldier set **and** `Disc_Shard_1..4` (four large pieces of a broken disc) for the wall-break moment.
- Triangle budget: LOD0 <= 7000, LOD1 <= 3500, LOD2 <= 1400 for body + disc.

## Clips (name = Animator state; 30 fps; no root motion; all start and end at stated poses)

**Same set as the other adults** (see `ANTS_README.md`): Idle, Walk, Run, Turn_L, Turn_R, Attack (a **shield bash**: lunges the disc forward and knocks, about 30 frames, impact frame noted), Death, Sprint (loop), Alert, Idle_Hurt, Crawl_Hurt, Attack_Hurt, Idle_Dying, Crawl_Dying, Attack_Dying, Spawn_Emerge, and the four Cripple walks if the skeleton allows (`ant_lib.cripple_clips`). Report native speeds (Walk / Run / Sprint / Turn / Crawl) and frame counts in the README tables as usual.

**New, specific to this ant:**

| Clip | Frames (about) | Notes |
|---|---|---|
| `Shield_Raise` | 24 | from Idle: the ant plants the disc and braces. Ends exactly on the first frame of `Shield_Hold_Low`. One shot. |
| `Shield_Hold_Low` | 60 loop | base-row pose: disc planted vertical, back saddle at 2.4 m, legs braced. Tiny breathing only, the pose is the product. |
| `Shield_Hold_High` | 60 loop | upper-row pose: standing on two backs, disc vertical at its own height, feet on the supporters' `Perch`. Same loop length as Low. |
| `Shield_Hit` | 10 | the hold pose + a recoil jolt (disc kicks back about 0.15 m, legs flex) and settles back to the hold pose. Played at every absorbed shot, so it must work **on top of either Hold clip** (give an additive version or the same pose at start and end). |
| `Shield_Lower` | 24 | reverse of Raise, back to Idle. |
| `Climb_Up` | 36 | from standing beside and 3 m behind the wall: steps up onto the two supporters' backs. The pivot is moved by Unity code from the ground point to the perch point over about 1.2 s; the clip animates only the legs and the body relative to the pivot (front legs reach up and grab, pull-up, rear legs follow). Last frame = first frame of `Shield_Hold_High`. |
| `Climb_Down` | 30 | reverse: slides/steps down off the backs, last frame = Idle. |
| `Shield_Break` | 30 | the disc shatters (Unity swaps in the shard objects), the ant slumps, stays stunned in a `Idle_Hurt` -like pose; first frame = a Hold pose. |

Crossfades from Idle in and out of the shield states are done in Unity, so first/last frames must match Idle where the clip says so.

## Acceptance checklist

1. The six-ant pyramid (3 Low, 2 High, 1 High) renders with no gaps between discs, no body intersections, feet on backs, all discs coplanar.
2. Walk / Run clips: disc never clips the ground.
3. `Perch` is exactly 2.4 m high in the `Shield_Hold_Low` pose and `Disc_Front` is exactly 2.3 m in front of the pivot at 1.6 m height in both Hold poses (print these in the manifest).
4. Manifest: size per file, tris per LOD, clip list with frame counts and native speeds, socket positions in the Hold poses.
5. Preview images listed above.

## What Unity uses meanwhile

The Soldier model with a flat cylinder as disc and no climb animation; slot positions use the numbers in the table, so the wall is testable before this asset arrives. Importing needs: `AntRole` entry (type `Shield`), `AntAssetBuilder.BuildShieldRole`, animator override controller `AntAnimator_Shield.overrideController`, scene rebuild (see `Docs/Design/SHIELD_ANT.md` process notes).
