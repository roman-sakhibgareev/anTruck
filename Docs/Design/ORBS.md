# Orbs: biomass and XP pickups

**Status:** Unity side built 2026-10-10 (compiles, not play-tested). Blender models requested (row 10), not delivered; procedural placeholder is in use.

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

## Known gaps
- Not play-tested: trail, burst, fallback look, and pool reuse were not seen running.
- No Blender models yet; emission boost for `Glow` materials is unverified until a real FBX is imported.
- Burst/trail colours are hardcoded (green/blue); the ant-side `xpColor` field only drives the fallback material.
- Perf with many simultaneous pickups (each now has several renderers + a trail) not measured.

## Process notes
- When the FBX arrive: copy `Props/Orbs/*.fbx` to `Assets/Resources/Orbs/`, re-import (postprocessor), check scale and glow, set REQUESTS rows to integrated.
- No scene rebuild needed.

## Implementation log
- 2026-10-10: `BiomassSystem` visuals reworked (models + fallback + trail + burst), postprocessor extended, briefs and request rows added.
