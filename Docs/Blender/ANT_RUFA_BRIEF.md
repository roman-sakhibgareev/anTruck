# Ant restyle: Formica rufa look (brief)

**Status (2026-11-03):** brief written; worker v1 being blocked out by Claude via background Blender (`F:\projects\blenderStuff\Ants\rufa_lib.py`, job `rufa_worker`). Nothing exported to Unity yet; the current A01-A10 stay in the game.

## Goal
Replace the all-brown, glossy, detail-heavy ants with a **simplified, clean, readable** style based on the red wood ant *Formica rufa*: few big shapes, strong two-tone colour, matte chitin. Must read from the ~30 m top-down game camera at PS1-style resolution.

## Hard constraints (keep everything that code/clips depend on)
- Same skeleton per model: 30 bones, names `Root > Thorax > Head (Carry_Socket, Mandible_L/R, Antenna_{L|R}_1 > _2), Petiole > Gaster, Leg_{L|R}{1-3}_Femur > Tibia > Tarsus`; **same bone positions** (clips and foot planting depend on them). The rufa builder takes the bones from `ant_lib.build_ant(kind)` and only replaces the mesh.
- All clips unchanged (base, hurt/dying, carry, sprint/alert, cripple set). LOD0/1/2, `_Limbs.fbx` (`A_Wound` caps), export via the shared `export_fbx` (Forward -Z, Up Y, FBX_SCALE_ALL, face smoothing, no leaf bones).
- Rigid skinning (each part weighted 100% to one bone): no rubbery joints, clean limb cuts.
- File names unchanged when it replaces a model (`A01_Worker.fbx` ...), old file backed up in `_backup_pre_rufa/` first.
- Size unchanged (worker 1.31 m high, 3.34 m long at `ant_scale` 0.5).
- Material names: keep the existing ones where they exist (`A_ChitinDark`, `A_ChitinRed`, `A_ChitinLeg`, `A_Eye`) so the Unity tint/elite/evolution pipeline keeps working; colour values change.

## Real reference (photos)
- Bioimages UK, all castes incl. male dorsal/lateral: https://bioimages.org.uk/html/Formica_rufa.htm ; worker head lateral: https://bioimages.org.uk/image.php?id=135703
- Greek Ants media (queen/male/worker, head shots): https://greekants.myspecies.info/taxonomy/term/462/media , species page https://greekants.myspecies.info/taxonomy/term/92
- AntWiki head of specimen casent0173863 (AntWeb lab shots: head/profile/dorsal): https://antwiki.org/wiki/File:Formica_rufa_casent0173863_head_1.jpg
- Formicamarket, 100+ photos tagged by caste: https://formicamarket.com/da/species/formica-rufa
- EOL media: https://eol.org/pages/463657/media ; BioLib: https://www.biolib.cz/en/image/id234106

**Biology note:** *F. rufa* has **no soldier caste**: workers are continuously sized (4.5-9 mm). Our soldiers = stylised majors (bigger head and jaws), same colour scheme. Queen 9-11 mm, bulky flight-muscle thorax, dealate (wing scars). Males slim, nearly black, small head, big eyes.

## Rufa style rules
| Part | Real rufa | Our simplified version |
|---|---|---|
| Head | Reddish-orange cheeks/underside, dark brown top (vertex/frons), heart-shaped from above | Smooth rounded head, top half dark cap, lower half orange-red; no ridges/carinae |
| Eyes | Small oval, dark, on the sides | Small black glossy ovals, slightly sunk |
| Mandibles | Short triangular, toothed, dark tips | Simple wedge, 2-3 low teeth, dark |
| Antennae | Elbowed, long scape + 11-seg funiculus | Two smooth tapering tubes, slightly clubbed tip, no bead rings; dark brown |
| Mesosoma | Orange-red, dark blotch on top of the pronotum | Three clear smooth humps (pronotum, mesonotum, propodeum); orange-red with a dark patch on the pronotum |
| Petiole | Upright scale (flat plate) | Thin upright scale, orange-red |
| Gaster | Matte black-brown, faint hairs, segment lines | Big smooth egg, 3 subtle step lines (no flared plates), dark |
| Legs | Long, dark reddish brown, slim | Clean tapered tubes, slight joint knobs, femur reddish, tibia/tarsus darker; tarsus one piece + 2 tiny claws |

**Palette (linear RGB for Blender; sRGB hex):**
| Material | Use | sRGB | Roughness |
|---|---|---|---|
| `A_ChitinRed` | head underside, mesosoma, petiole, femur base | #A0461F | 0.6 |
| `A_ChitinDark` | gaster, head cap, pronotum patch | #2B1F1A | 0.5 |
| `A_ChitinLeg` | legs, antennae, mandibles | #5A2E1C | 0.6 |
| `A_Eye` | eyes | #0B0B0E | 0.15 |

Matte (roughness 0.5-0.6), no specular shine like the current models; Unity tints multiply these, so they are mid-bright, not dark.

## Mapping of our ants to rufa
| Our model | Rufa base | Notes |
|---|---|---|
| A01 Worker | medium worker | First, establishes the style |
| A10 Light soldier | small-headed major | Thin worker proportions, slightly paler orange |
| A02 Soldier | large major | Head x1.45, broad heart-shaped head, heavy jaws, darker head cap |
| A09 Shield | major + disc | Rufa body, disc stays |
| A03 Queen | dealate queen | Big thorax with wing scars, huge gaster, larger dark area on the thorax |
| A04 Larva | larva | White C-shaped grub, segment lines; optional cocoon (pale tan) as a prop |
| A05 Hopper, giants A06-A08 | mutated rufa | Keep the mutant features, base colours from this palette |
| Exploder/Leafcutter/Burrower/Spitter | (use soldier/worker models + tints) | Unchanged |
| Male (new, optional) | winged male | Only if a flying/swarm feature wants it |

## Budget
LOD0 at or below the current model (worker 4900 tris); target ~2500 for the worker (simplified look, also a perf win). LOD1/2 via the existing `make_lods` ratios.

## Order of work
1. Worker v1: previews (side, top, 3/4, walk frame) next to the current worker; user approves the look.
2. Export worker (backup first), Unity reimport, check in Play Mode (tint, elites, limbs, carry).
3. Soldier, light soldier, queen, larva; then the mutants' colours.

## Where things are
- Builder: `F:\projectslenderStuff\Ants
ufa_lib.py` (`build_worker`, `rufa_mats`); job `Ants/rufa_job.py` (run `blender -b --factory-startup --python Ants/rufa_job.py`); it does not export.
- Previews: `Ants/preview/rufa_{compare,34,side,top,head,walk,game}.png`; source `Ants/Blend/A01_Worker_Rufa.blend`.

## Known gaps
- Not checked yet: whether Unity uses the FBX material colours or its own materials for ants (AntAssetBuilder / tint pipeline); if its own, the palette has to go there.
- Limbs (`make_gibs`) and FBX export not run for the rufa worker yet.
- The pronotum patch is a hard-edged rectangle (face-based colouring), by design for the clean look.

## Implementation log
- 2026-11-03: brief; worker v1 (too-saturated orange, head cap too big from above, petiole scale hidden) -> v2: rust-red #A0461F, smaller head/pronotum patches, taller scale, rounder eyes.
- 2026-11-03: dropped by the user (current ants are fine); nothing exported, nothing in Unity changed.
