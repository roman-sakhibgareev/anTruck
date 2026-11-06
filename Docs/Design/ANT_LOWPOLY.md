# Ant low-poly rebuild

**Status:** 2026-11-07. All ant FBX files (A01-A10, larva, `*_Limbs`) rebuilt as real low-poly meshes; generated and previewed in Blender, NOT yet opened in Unity (animation clips and look unchecked). Hills (H01-H10) and non-ant models not touched.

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
| Blender prefixes takes with the armature name, so every `takeName` in the `.meta` files is now `<Armature>|<Clip>`; clip names and ids unchanged | Controllers reference clips by name/id |

## Triangles (LOD0 / LOD1 / LOD2), old polygons in brackets
Worker 640 (2852), Soldier and Light soldier 1072 (3601), Queen 784 (4632), Hopper 1072 (3651), Shield 676 + discs 300 (3068), Brute 2440 (6677), Titan 1900 (5043), Horror 2276 (6227), Larva 328 (724). LOD2 is ~180 everywhere.

## Known gaps
- Not checked in Unity. Giants are still ~2k tris. Mandibles are plain slabs (the old teeth are gone). Shield FBX is 19 MB (baked animation of the empties; was 8 MB). Other models (trucks, props, hills >1.5 MB) not audited for triangle count.

## Implementation log
- 2026-11-07: first pass for all ants.
