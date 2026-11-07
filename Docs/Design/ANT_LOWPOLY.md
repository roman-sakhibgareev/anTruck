# Ant low-poly rebuild

**Status:** 2026-11-07. All ant FBX files (A01-A10, larva, `*_Limbs`) rebuilt as real low-poly meshes; generated and previewed in Blender, NOT yet opened in Unity (animation clips and look unchecked). Anthill models (H01-H10) done the same day (see Hills below). Trucks, hangar, command center and other props not touched yet.

## Where the code is
- `Docs/Blender/scripts/ps1_lowpoly_ants.py` (headless: `blender.exe -b -P ... -- rig.fbx limbs.fbx|- out_rig.fbx out_limbs.fbx [preview.png]`). Input = the original FBX from git (`git show HEAD:<path> | git lfs smudge`; the FBX files are LFS).
- Outputs: `Assets/Models/Ants/A0x_*.fbx` (`A0x.fbx` and `A0x_Rig.fbx` are the same file), `A0x_Limbs.fbx`.

## Decisions and deviations
| Choice | Why |
|---|---|
| Rigid segments: every bone gets one low-poly part (UV-sphere ellipsoid for body bones, 3-5 sided tapered prism for legs/antennae/mandibles) fitted to the old LOD0 cluster of that bone, weight 1.0 | Same skeleton and animations; a blind decimate (2026-10-16, `f20a075`) destroyed legs |
| Extra features (eyes, armor plates, bone spikes, glow bumps) = small ellipsoids from connected face components of the old mesh; skipped when big (>20% of the body part volume) | Keeps the look without bulk |
| Main material per bone = largest face AREA (face count picked the tiny glow bumps) | Brute head came out green otherwise |
| Limb gib pieces rebuilt from the same parts in each piece's own space (alignment checked, <0.3 m centroid shift) | Gibs match the body |
| Shield discs: decimate to ~300 tris | Hand-modelled, kept their shape |
| Export uses the project settings (`ps1_lowpoly.py`: Y-up/-Z, FBX_SCALE_ALL, baked space transform; clips exported from NLA strips so take names stay plain `Idle`, `Walk`...). A first version used Blender defaults (100x scale, -90 deg on every node) and renamed takes in the `.meta` files: both fixed, metas are the originals | Header compared with the original FBX (`Lcl` rotation/scale, stack names) |
| Limbs FBX: root empty identity, pieces without rotation (vertex data carries the orientation), pivot = old piece origin | `AntLimbRig` reads each piece's local position/rotation |
| Shield: animated socket empties (Perch, Disc_Front, Disc_Rim_Top) attached to the bone they follow (Thorax / Disc_Bone, spread 0) and their own actions dropped | One take per clip (28), not 112; file back to 8 MB |

## Triangles (LOD0 / LOD1 / LOD2), old polygons in brackets
Worker 640 (2852), Soldier and Light soldier 1072 (3601), Queen 784 (4632), Hopper 1072 (3651), Shield 676 + discs 300 (3068), Brute 2440 (6677), Titan 1900 (5043), Horror 2276 (6227), Larva 328 (724). LOD2 is ~180 everywhere.

## Known gaps
- Not checked in Unity. Giants are still ~2k tris. Mandibles are plain slabs (the old teeth are gone). Other models (trucks, props, hills >1.5 MB) not audited for triangle count.

## Implementation log
- 2026-11-07: first pass for all ants.

## Hills (H01-H10, abominations)
- Script: `Docs/Blender/scripts/ps1_lowpoly_hills.py` (`-- in.fbx out.fbx`). Regular hills (L1-L9): each state (Intact / Damaged / Ruins) is REBUILT as a polar height-field dome fitted to the old soil surface (ray casts), ~300-1800 tris (was 3.6k-23k); entrance holes = H_Hole patches on faces near the `Hole_N` empties, some H_SoilFresh patches, half of the old stones kept, 2% of needles/twigs. A plain decimate tore holes in the dome (soil and thatch overlap), so it is not used there.
- Abominations (A/B/C): collapse decimation 15% (Intact 1.9-2.6k, LOD1 1.2-1.6k, LOD2 ~0.6k, Ruins 0.6-1k); looked solid in the render, not checked from every side.
- Colliders, empties (Hole, HoleIn, Spawn, Ground, QueenSeat) untouched; export header equals the original (identity root, Y-up locals).
- Known gaps: hole sockets can now float/sink a little against the smoother dome; the dome has no thatch bristles; not seen in Unity.

## Trucks (2026-11-07)
All 8 truck FBX rebuilt low-poly with `Docs/Blender/scripts/ps1_lowpoly_trucks.py` (25-49k -> 5-7k tris): bodies/racks/sponsons by planar dissolve + collapse, wheels regenerated as 14-sided tyre + rim + hub (same slots/materials). Markers/empties and identity-root FBX layout kept. Not yet verified in Unity (mount sockets, wheel alignment).

## Hangar, command center, vehicles, trailers, rocket pods (2026-11-07)
`Docs/Blender/scripts/ps1_lowpoly_static.py <in> <out> <ratio>` (planar dissolve + collapse per mesh, markers/colliders/lights keep their Lcl transforms; verified by diffing every object's Lcl values against the original). Hangar 16.4k->4.8k, CC_Complex 9.1k->2.6k, BMP2 2.7k->1.0k, Killdozer 4.0k->1.5k, trailers ~1k, pods 1.1-3.8k (many small tubes, floor 60 tris/object). Not yet seen in Unity.


## Scope decision (2026-11-07)
User: trucks and weapons may stay detailed. Truck, rocket pod, BMP-2, Killdozer and trailer low-poly passes were reverted to the originals. Low-poly stays for ants, hills, hangar and command center. `ps1_lowpoly_static.py` remains for future use.
- 2026-11-07: ant limb gibs got raw FBX materials (pooled renderers are tracked by the PS1 sweep once, while empty) -> glossy 'glow' on death/damage; AntLimbRig now converts via Ps1WorldApplier.ToPs1. Unverified in Unity.

## Correction (2026-11-07): rebuild approach dropped
The first ant/hill pass rebuilt bodies from primitives (ellipsoids per bone) and hills as height domes. In-game/Blender checks showed it was wrong: heads collapsed, eyes/mandibles/antennae lost, hills lost their dirt material and debris. Replaced by decimating the ORIGINAL meshes with skin weights kept:
- Ants: `Docs/Blender/scripts/ps1_lowpoly_ants.py` (LOD0 x0.30 min 700, LOD1 x0.5, LOD2 as is, limbs x0.4, shield discs x0.5). Worker 4.9k -> 1.5k tris. Shield limbs include the 4 `Disc_Shard_*` pieces (the first pass dropped them). Every limb/marker Lcl value diffed against the original FBX.
- Hills/abominations: `ps1_lowpoly_static.py <in> <out> 0.1` (67k -> 6k for L9). Originals come from git (`24e631b^`).
Note: the originals were only ~5-10k tris; the visible "high-poly look" came mostly from smooth shading + raw materials (see gib fix).
- 2026-11-07: ants "glowing from time to time": a freshly created model showed raw glossy FBX materials until the once-a-second PS1 sweep reached it; `AntManager.CreateModel` now converts renderer materials at creation (`Ps1WorldApplier.ToPs1`). Not play-tested.
