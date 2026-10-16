# Orbs: biomass and XP pickups

**Status:** Unity side and all 8 Blender models in (2026-10-10). Compiles; models load with correct sizes and emission; not seen in Play Mode.

## Where the code is
- `Assets/Scripts/Game/Economy/BiomassSystem.cs`: one `Pickup` class for both kinds (`xp` flag). Models load from `Resources/Orbs/ORB_{Bio|Xp}_{A|B|C|Big}`; missing ones fall back to `BuildFallback`.
- `Assets/Scripts/Editor/PropModelPostprocessor.cs`: `Assets/Resources/Orbs/` import settings; materials with `Glow` in the name get emission = base colour x2.
- Blender: `Docs/Blender/ORBS_BRIEF.md`, row 10 in `Docs/Blender/REQUESTS.md`, agent mirror `blenderAgentDirectory/REQUESTS_FROM_UNITY.md` + `Props/BRIEF_FROM_UNITY_ORBS.md`.

## Decisions and deviations
| Choice | Why |
|---|---|
| Models loaded at runtime from `Resources/Orbs`, not wired by the scene builder | Same pattern as `Debris`; no scene rebuild when the FBX arrives. |
| 3 variants per kind, chosen from the seeded `rng` | Breaks up the look of big drops. Adds one `rng` call per spawn, so the drop scatter sequence differs from before. |
| `Big` model when amount >= 4 (only if the file exists) | Large drops read as richer; size slot ~0.7 m. |
| Pools keyed per kind+variant (`pools` dictionary) | Different models can't share a pooled object. |
| Scale = old size formula / model base size (0.5 m, Big 0.7 m) | Keeps the old on-screen sizes (0.53-0.85 m) regardless of model. |
| Rotation changed from 45/45 diamond tilt to spin around Y only | Models are upright; the tilt only suited a cube. |
| Fallback: blob cluster (biomass), crossed cubes + flat ring (XP) | Distinguishable shapes before art arrives. |
| Collect effect = particle burst (8 particles) instead of the planned scale-pop | Pickup is released the same frame, so a scale-pop would not be seen. |
| Flight trail via `TrailRenderer` on each pickup (URP Unlit, fades) | Cheap and readable; only emitting while flying. |

| Biomass orbs are red, XP orbs blue (Blender *Glow materials recoloured at runtime via cached copies; fallback, trail and burst too) | Green vs blue were not distinguishable in play. Blender models are unchanged (still green/blue in the FBX). |
| `pickupLifetime` 60 -> 180 s; biomass dropped per kill x `EconomySettings.biomassDropMultiplier` (2) | Orbs vanished too fast; biomass felt rare (also because a full bed ignores biomass orbs). Untuned. |

## Known gaps
- Not play-tested: trail, burst, fallback look, and pool reuse were not seen running.
- Emission is enabled on all `*Glow` materials (checked by script), but how it looks is unseen. Bio models have non-uniform heights (0.33-0.59 m); they sit centred 0.6 m above ground, so the flat ones float a little higher visually.
- `P_BioGlow` green (0.35,1,0.45) differs from the upgrade jar's `P_BioGlow` (0.25,1,0.12): separate materials, harmless but not unified.
- Trail/burst colours still hardcoded.
- Burst/trail colours are hardcoded (green/blue); the ant-side `xpColor` field only drives the fallback material.
- Perf with many simultaneous pickups (each now has several renderers + a trail) not measured.

## Process notes
- Scene values (`Experience`, `BiomassSystem.xpColor`) edited in SampleScene.unity and live in the editor; if the editor keeps old values, re-set them.
- FBX copied from `blenderAgentDirectory/Props/Orbs/` to `Assets/Resources/Orbs/` (done). Agent left its finished brief + FBX copies in `blenderAgentDirectory/Props/_to_delete/`; safe to delete, left in place.
- No scene rebuild needed.

## Implementation log
- 2026-10-10: red/blue recolour, 180 s lifetime, biomass x2 (not seen in Play Mode).
- 2026-10-10: `BiomassSystem` visuals reworked (models + fallback + trail + burst), postprocessor extended, briefs and request rows added.
- 2026-10-10: Blender delivered 8 orbs (64-224 tris); imported, verified load/size/emission, rows set to integrated.

- 2026-10-16: drops doubled on request: biomassDropMultiplier 2->4, new xpDropMultiplier 2 (EconomySettings, applied in GameManager.OnAntKilled). Defaults in code; EconomySettings.asset has no override. Balance untested.
