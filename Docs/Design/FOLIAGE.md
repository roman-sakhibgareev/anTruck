# Foliage (grass, crops, bushes) and low-end performance

Status: IN PROGRESS (2026-11-01). Grass renders (scatter-mode fix), "Трава" option, 7 foliage kinds (crops, flowers, zones) verified in Play Mode and benchmarked. Next: distance blend tint, crop flattening, more bushes.

## Where the code is
- `Game/Map/MapGrass.cs`: runtime terrain details (tufts, dry grass, pebbles), built from `Surfaces` at scene start.
- `Game/PerfTest.cs` `RunScenery()`: scenery benchmark (`-sceneryperf` in a player build, F1 button "Замер пейзажа (трава)"). Carries the truck kinematically along a fixed route at 40 m/s, no ants, grass off/30/50/80/120 m, moving and parked. Writes `perf_scenery.txt`.
- `Game/Ps1WorldApplier.cs`: PS1 mode clamps detail distance to 65 m, density x0.85, and repaints wheat/sunflower fields with grass textures.

## Decisions
| Decision | Why |
|---|---|
| `SetDetailScatterMode(InstanceCountMode)` before writing layers | Unity 6 defaults to Coverage mode (0..255), so the 1..5 counts gave ~1% of the grass: the map was bare since 2026-10-28 |
| Rebuild prototypes whose mesh/texture is missing | an earlier Play session saved runtime prototypes (with dead GameObjects) into `MapTerrain.asset`; MapGrass then skipped setup and drew nothing |
| Grass casts no shadows (prototype MeshRenderer) | thousands of tufts in the shadow pass for little visual gain |
| Keep opaque blade meshes, no alpha cards | alpha-test overdraw is the main grass cost on weak GPUs |
| Variety via colour/scale, few prototypes (<=5) | each prototype adds draw calls per patch |

## Measurements (editor, RTX 4080S / i7-13700, 2177x1225, PS1 on, 40 m/s)
Grass off: CPU main 2.56 ms, GPU 1.10 ms, 407k tris, 42 setpass.
High (80 m): +0.16 ms CPU, +0.11 ms GPU, +60k tris, +8 setpass. Ultra (120 m): +0.19 ms CPU, +0.10 ms GPU, +107k tris.
3x density: High +0.12-0.15 ms CPU, +0.12 ms GPU, +150k tris; Ultra +280k tris.
Driving vs parked makes no real difference: patch streaming is cheap. Conclusion: terrain details are cheap enough; no custom GPU grass needed. Budget for a low-end PC (CPU ~3x slower, GPU ~10x slower): keep Low under ~100k grass tris.
Detail instances per cell are capped (`maxDetailScatterPerRes` = 16).

## Content (MapGrass, 7 prototypes, one shared material)
| Prototype | Where |
|---|---|
| Green tuft | Ground layer, Perlin patches (thin scatter between) |
| Lush tuft (darker, taller) | Ground, big damp zones (Perlin 0.007 > 0.58) instead of green |
| Dry grass | Ground dry zones (green halved where very dry); 12% of dirt cells |
| Flowers (chamomile white, cornflower blue) | Ground, small Perlin patches, not in dry zones |
| Pebbles | Ground and dirt, rocky Perlin zones |
| Wheat clump (14 stalks + ears) | Wheat fields, 4-5 per cell, thinner spots |
| Sunflowers (3 per clump, heads face one way) | Sunflower fields, 3-4 per cell |
Colours are a 16x1 point-sampled palette (`MapGrass.Palette`); each mesh face has one palette colour via UVs, normals point up for blades (lit like the ground).

## Graphics option "Трава"
`GameSettings.GrassQuality` (pref `gfx.grass`, default 3), tiers in `GraphicsApplier.GrassDistances/GrassDensities`: Off 0 / Low 35 m x0.5 / Medium 55 m x0.75 / High 80 m x1 / Ultra 120 m x1. Applies even with the master switch off (it is a performance option). The default camera sees ~45 m to the top screen edge, so Medium already fills the view. PS1 pass no longer clamps details; the scenery benchmark sets its own values (`PerfTest.SceneryRunning`).

## Known gaps
- No real low-end hardware tested; tiers are set from budgets (Low should stay under ~100k extra tris). Graphics menu row not seen on screen yet.
- Detail meshes get a random yaw from the terrain, so sunflower heads do not all face the sun.
- No distance blend: the grass edge can pop; a ground tint under thick grass is the planned fix.
- Trucks drive through crops without flattening them (idea: Clear a strip behind the wheels at a low rate).
- Bushes are only the baked destructible chunk bushes (more need a CountrysideBuilder change + scene rebuild).

## Implementation log
- 2026-11-01: found the grass never rendered (Coverage mode + stale prototypes); fixed in MapGrass, shadows off; scenery benchmark added; measured as above. Verified in Play Mode with screenshots. The blank areas seen next to grass were wheat/sunflower fields (PS1 repaints them with grass tiles because the tile kit has no crop tiles), not a render bug.
- 2026-11-01: "Трава" graphics option (MenuUI graphics panel row, pitch 46 -> 43, plate 860 -> 900); Ps1WorldApplier detail clamp removed; MapGrass rewritten: shared palette material, lush/dry/flower zones, wheat and sunflower crops, sparse dry grass on dirt. Compiles; not yet run.
- 2026-11-01: seen in Play Mode (meadow with lush/dry/flowers/pebbles, wheat field, sunflower field). Benchmark across the sunflower field (start 560,-1474, +X): grass off 2.73 ms CPU / 1.19 GPU / 432k tris; High 80 m +0.26 ms CPU, +0.16 ms GPU, +240k tris, only +2 setpass (shared material); Ultra +368k tris. Tuned: wheat 14 -> 11 stalks per clump, Low density 0.5 -> 0.35, sunflower leaves bigger (3, lush colour) because from the high camera the heads looked like they floated.
