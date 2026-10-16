# Orbs: biomass and XP pickups

**Status:** Unity side and all 8 Blender models in (2026-10-10). Compiles; models load with correct sizes and emission. Orb merging added 2026-10-17 (compiles, numbers verified in Play Mode via eval, looks not viewed).

## Where the code is
- `Assets/Scripts/Game/Economy/BiomassSystem.cs`: one `Pickup` class for both kinds (`xp` flag). Models load from `Resources/Orbs/ORB_{Bio|Xp}_{A|B|C|Big}`; missing ones fall back to `BuildFallback`.
- `Assets/Scripts/Editor/PropModelPostprocessor.cs`: `Assets/Resources/Orbs/` import settings; materials with `Glow` in the name get emission = base colour x2.
- Blender: `Docs/Blender/ORBS_BRIEF.md`, row 10 in `Docs/Blender/REQUESTS.md`, agent mirror `blenderAgentDirectory/REQUESTS_FROM_UNITY.md` + `Props/BRIEF_FROM_UNITY_ORBS.md`.

## Orb merging (2026-10-17)
Resting orbs of the same kind fuse into one orb carrying the summed amount, so a big fight leaves tens of orbs instead of hundreds.
- Code: `BiomassSystem.MergePass`/`Retier`/`ApplyScale` + constants `MergeInterval` 0.5 s, `MergeRadius` 3 m, `MergeCap` 50; static `MergeEnabled`, `MergedCount`, `DebugStress`. F1 overlay: toggle "Слияние сфер" and a button showing live/merged counts, +300 test orbs (`DebugOverlay.cs`).
- Mechanics: every 0.5 s orbs are bucketed into a grid (cell = radius), each unmerged orb absorbs same-kind neighbours in the 3x3 cells until the cap. O(n) per pass, no per-frame cost. Anchor moves to the amount-weighted centroid, age = amount-weighted average, Big model swaps in at amount >= 4, scale grows with log2 past 5 units (cap ~1.6 m).
- Skipped for merging: orbs that are flying to a truck, blinking (last 6 s) or already at the cap. Pickup/magnet code is untouched; a merged orb is just a Pickup with a larger `amount`, so totals, bed-full leftovers and the x4 bio / x2 XP multipliers (applied before `Drop`) are unchanged.
- Measured (Play Mode, eval): 300 single orbs spread 15-45 m around the truck -> 199 (sparse, converges); 30 drops of 40 (600 bio + 600 XP) in a 10x10 m patch: 300 orbs -> 35, sums 600/600 identical, max orb 48.

## Colour punch (2026-10-17)
- Orb hues are now saturated constants `BioHue (1,0,0)` / `XpHue (0,0.04,1)` in `BiomassSystem` (the serialized scene `bioColor/xpColor` are ignored: `MakeTinted` picks by red-vs-blue). Reason: any non-zero off-channel plus emission 3x lifted through the shader's linear->sRGB step and washed the orbs to salmon (206,102,86) / pale blue (67,145,206). Measured now at day: red (220,0,0), blue (1,37,220); night similar.
- Emission 3x base (was 1.5x; FBX import still x2 but the runtime copy overrides it), slow shared pulse (+-18% at ~0.6 Hz) on the two cached materials, no per-orb cost. Trail/burst colours made purer too.
- Tinted materials are converted to `Ps1/Lit` at creation and get new shader property `_FogResist` (0.6): fog factor is lerped towards "no fog", so orbs far away still show hue. `_FogResist` default 0 = no change for everything else (`Ps1Lit.shader`).
- Merged/Big orbs use the same tinted materials, so hue is identical; only scale changes.
- No light/sprite glow added (cost). Captures: `Docs/Design/img/orbs_day.png`, `orbs_night.png` (test polygon slab, 3 sizes per kind; checker ground, not real grass/yellow field, which were not checked).
- No prefab/material rebuild needed: everything is runtime; the FBX are untouched.

## Decisions and deviations
| Choice | Why |
|---|---|
| Models loaded at runtime from `Resources/Orbs`, not wired by the scene builder | Same pattern as `Debris`; no scene rebuild when the FBX arrives. |
| 3 variants per kind, chosen from the seeded `rng` | Breaks up the look of big drops. Adds one `rng` call per spawn, so the drop scatter sequence differs from before. |
| `Big` model when amount >= 4 (only if the file exists) | Large drops read as richer; size slot ~0.7 m. |
| Pools keyed per kind+variant (`pools` dictionary) | Different models can't share a pooled object. |
| Scale = old size formula / model base size (0.5 m, Big 0.7 m) | Keeps the old on-screen sizes (0.53-0.85 m) regardless of model. |
| Rotation changed from 45/45 diamond tilt to spin around Y only | Models are upright; the tilt only suited a cube. |
| Merge radius 3 m, cap 50 per orb, 0.5 s pass | A drop scatters over 4 m, so most of one kill-group fuses. Cap keeps one pickup from being a jackpot a bed-full truck cannot take in one go. Untuned. |
| Merged orb takes the weighted-average age | Neither extends nor cuts the 180 s lifetime much; only unblinking orbs merge. |
| One orb per drop (2026-10-17): `Drop` no longer splits into up to `maxPickupsPerDrop` pieces; each ant kill gives exactly 1 bio orb (kill reward + carried `stolen` loot summed in `GameManager.OnAntKilled`) and 1 XP orb | Optimisation: fewer objects/pickups; totals identical (multipliers and elite bonus applied before `Drop`). Visual tier by value via `ApplyScale`/Big model (cap ~1.6 m). `EconomySettings.maxPickupsPerDrop` is now unused. Orbs of 50+ are never merged (cap), which is fine. |
| Fallback: blob cluster (biomass), crossed cubes + flat ring (XP) | Distinguishable shapes before art arrives. |
| Collect effect = particle burst (8 particles) instead of the planned scale-pop | Pickup is released the same frame, so a scale-pop would not be seen. |
| Flight trail via `TrailRenderer` on each pickup (URP Unlit, fades) | Cheap and readable; only emitting while flying. |

| Biomass orbs are red, XP orbs blue (Blender *Glow materials recoloured at runtime via cached copies; fallback, trail and burst too) | Green vs blue were not distinguishable in play. Blender models are unchanged (still green/blue in the FBX). |
| `pickupLifetime` 60 -> 180 s; biomass dropped per kill x `EconomySettings.biomassDropMultiplier` (2) | Orbs vanished too fast; biomass felt rare (also because a full bed ignores biomass orbs). Untuned. |

## Known gaps
- Colour punch: blue is dark in luminance, so at night on bluish ground it is weaker than red (pure hue, clearly blue, but not glowing). Not checked on real green/yellow grass or with fog/storm; checker slab only. `_FogResist` 0.6 untuned.
- Merging: visuals (size jump, Big swap, orbs sliding to the centroid instantly) not viewed; a merged orb can be up to ~3 m from where one of its parts lay. Perf gain is by orb count only, no frame-time measurement. Sparse orbs (>3 m apart) never merge.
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

- 2026-10-17: orb merging (grid pass every 0.5 s, cap 50), F1 toggle + stress button; verified counts/sums in Play Mode.

- 2026-10-17: single orb per kill per kind (see Decisions). Compiled; Play Mode check: Drop(240 bio)+DropXp(80) produced 2 orbs total. A real ant kill and the look of big single orbs not viewed; the spread of drops (old 4 m scatter) is gone, so the merge pass has less to do.

- 2026-10-17: colour punch (saturated hues, emission 3x, pulse, `_FogResist` shader prop); day/night captures in `Docs/Design/img/`.
