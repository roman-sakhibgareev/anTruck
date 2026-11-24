# Foliage (grass, crops, bushes) and low-end performance

Status: IN PROGRESS (2026-11-01). Grass renders (scatter-mode fix), "Трава" option, 7 foliage kinds, foliage shader (distance fade + wind), crop lanes, straw ground under wheat: hedgerow shrubs and dry bushes: verified in Play Mode and benchmarked. Player builds up to 0.2.2 drew NO foliage (runtime mesh prototypes are Editor-only); fixed by baking prototype prefabs (FoliageBaker). Next: weather-driven wind.

## Where the code is
- `Game/Map/MapGrass.cs`: runtime terrain details (tufts, dry grass, pebbles), built from `Surfaces` at scene start; base-yard exclusion snapshots the actual `BaseDefense` transform and outer wall half-extents before worker generation.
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

## Content (MapGrass, 9 prototypes, one shared material)
| Prototype | Where |
|---|---|
| Green tuft | Ground layer, Perlin patches (thin scatter between) |
| Lush tuft (darker, taller) | Ground, big damp zones (Perlin 0.007 > 0.58) instead of green |
| Dry grass | Ground dry zones (green halved where very dry); 12% of dirt cells |
| Flowers (chamomile white, cornflower blue) | Ground, small Perlin patches, not in dry zones |
| Pebbles | Ground and dirt, rocky Perlin zones |
| Wheat clump (14 stalks + ears) | Wheat fields, 4-5 per cell, thinner spots |
| Sunflowers (3 per clump, heads face one way) | Sunflower fields, 3-4 per cell |
| Shrub (5 leaf puffs + yellow blossoms, 1.2-2 m) | Hedgerows on meadow cells next to fields (2-3 per cell, Perlin gaps), 12% of road-side cells, scrub Perlin patches |
| Dry bush (twig fan + brown core) | Same rules in dry zones and on dirt (3% of dirt cells) |
Colours are a 16x1 point-sampled palette (`MapGrass.Palette`); each mesh face has one palette colour via UVs, normals point up for blades (lit like the ground).

## Graphics option "Трава"
`GameSettings.GrassQuality` (pref `gfx.grass`, default 3), tiers in `GraphicsApplier.GrassDistances/GrassDensities`: Off 0 / Low 35 m x0.5 / Medium 55 m x0.75 / High 80 m x1 / Ultra 120 m x1. Applies even with the master switch off (it is a performance option). The default camera sees ~45 m to the top screen edge, so Medium already fills the view. PS1 pass no longer clamps details; the scenery benchmark sets its own values (`PerfTest.SceneryRunning`).

## Foliage shader (`Assets/Resources/Shaders/Foliage.shader`, "AnTruck/Foliage")
- Distance fade: plants shrink to nothing between 60% and 97% of `Terrain.detailObjectDistance` (globals `_FoliageFade`, pushed by `MapGrass.Update`), so the terrain's detail cut never pops, also when the orbit camera looks at the horizon.
- Wind: tops sway with height^1.5 plus slow gust waves (`_FoliageWind`, `MapGrass.Wind`).
- Lighting: URP main light (received shadows, 35% floor in shadow) + SH ambient; fog = the `_Ps1_Fog` override like Ps1/Lit, else scene fog.
- DepthOnly / DepthNormals passes apply the same vertex fade + wind (otherwise the deferred G-buffer gets holes where the prepass drew full-size plants). No ShadowCaster pass.
- Gotcha: do NOT multiply by `main.distanceAttenuation`: it comes from per-object `unity_LightData.z`, which the terrain's instanced detail draws leave at 0 (the sun vanished, wheat went brown).

## Crop lanes
`MapGrass.Update` every 0.15 s: when the local truck moved >= 3 m on the ground (within 3 m of the terrain), `Flatten` clears wheat/sunflowers/flowers and halves meadow grass in a 3.2 m lane along the segment. Pebbles stay. Not saved.

## Wheat field ground
PS1 pass maps the Wheat splat layer to `g_dry_hill` with a straw tint (`TerrainLayer.diffuseRemapMax` 1.35/1.18/0.6) so fields read golden from the top-down camera (the stalks alone looked thin over green). Sunflower fields keep `g_grass_dark` (leafy).

## Known gaps
- No real low-end hardware tested; tiers are set from budgets (Low should stay under ~100k extra tris). Graphics menu row not seen on screen yet.
- Detail meshes get a random yaw from the terrain, so sunflower heads do not all face the sun.
- Wind is constant (not tied to WeatherSystem).
- Only the local truck flattens crops (not trailers, ants, other trucks).
- Shrubs/dry bushes are decor details (no collider, crushed by the truck lane, bullets pass); the baked destructible chunk bushes are unchanged.

## Implementation log
- 2026-11-01: found the grass never rendered (Coverage mode + stale prototypes); fixed in MapGrass, shadows off; scenery benchmark added; measured as above. Verified in Play Mode with screenshots. The blank areas seen next to grass were wheat/sunflower fields (PS1 repaints them with grass tiles because the tile kit has no crop tiles), not a render bug.
- 2026-11-01: "Трава" graphics option (MenuUI graphics panel row, pitch 46 -> 43, plate 860 -> 900); Ps1WorldApplier detail clamp removed; MapGrass rewritten: shared palette material, lush/dry/flower zones, wheat and sunflower crops, sparse dry grass on dirt. Compiles; not yet run.
- 2026-11-01: seen in Play Mode (meadow with lush/dry/flowers/pebbles, wheat field, sunflower field). Benchmark across the sunflower field (start 560,-1474, +X): grass off 2.73 ms CPU / 1.19 GPU / 432k tris; High 80 m +0.26 ms CPU, +0.16 ms GPU, +240k tris, only +2 setpass (shared material); Ultra +368k tris. Tuned: wheat 14 -> 11 stalks per clump, Low density 0.5 -> 0.35, sunflower leaves bigger (3, lush colour) because from the high camera the heads looked like they floated.
- 2026-11-01: foliage shader (distance fade, wind, lighting fix for instanced detail draws), crop lanes, straw ground under wheat. Verified in Play Mode: low horizon view fades smoothly, lane visible through wheat after an autopilot drive, field reads golden top-down. Bench (field route, other camera angle so other baseline): High +0.32 ms CPU, +0.07 ms GPU, +246k tris; shader cost within noise. Final tint bump (1.2/1.05/0.55 -> 1.35/1.18/0.6) compiled, not re-shot.
- 2026-11-01 process: a Play test overwrote the user's slot 1: a game was already running in slot 1 when the test script ran (a new game started at Play with gameTime 0; `NewGame()` deletes the current slot first), so the script skipped its NewGame(3) and the stop-save wrote the test game. Trigger NOT confirmed (QuickStart pref read 0 afterwards and the other session never set it). Restored from the pre-test backup (verified byte-identical by both sessions). Test scripts now abort unless CurrentSlot is the scratch slot.
- 2026-11-01: shrubs and dry bushes as detail prototypes 7/8 (hedgerows along field borders, road sides, scrub patches; ~56k shrubs + ~38k dry bushes map-wide before the hedge density bump). Scaled up after the first look (low mounds -> 1.2-2 m hedges). Bench over a meadow/field-border route: +2 setpass, +100-150k tris at High/Ultra, CPU/GPU deltas within run noise (~0.3 ms).
- 2026-11-01: main menu uses the new foliage (`UI/MenuBackdrop.Foliage.cs`): `MapGrass.BuildMeshes/BuildMaterial/SizeRange` drawn with `Graphics.RenderMeshInstanced` for the menu camera (~19k plants, own fade 120-175 m pushed in LateUpdate), meadow/dry/flowers, two wheat fields + a sunflower field on the in-game tiles, hedges on field borders; old capsule tufts removed. The menu ground looked flat because the PS1 pass capped its 1024 px tile bake to 64 px: `Ps1WorldApplier.KeepFullSize` opts it out, near ground now point-sampled. Note: `capture_game_view` does not show RenderMeshInstanced draws; use `ScreenCapture.CaptureScreenshot` via eval_file to check the menu.
- 2026-11-01: startup stutter (user: first 1-3 s at ~5 fps). Measured with a temporary frame probe in the editor: MapGrass fill ~93 ms per frame for 16 frames (1.5 s of Perlin noise on the main thread), Surfaces.Build 6-16 ms per frame, menu build 0.2 s once inside the load frame. Fix: the detail layers are computed on a worker thread (Task.Run, one 128-row slice ahead; Mathf.PerlinNoise works off the main thread), the main thread applies one SetDetailLayer per frame (~1 ms); Surfaces slice 128 -> 32 rows. After: average frame 4.6 ms during loading, worst ~31 ms (vs ~100+ ms for 1.6 s). Grass counts unchanged.
- 2026-11-01: **exe had no grass at all** (user report on 0.2.2; every earlier build too). Cause: mesh detail prototypes made from runtime GameObjects only draw in the Editor; the player logs "only implemented in editor" once per prototype (3 lines in 0.2.1 = 3 protos, 9 in 0.2.2) and the scenery bench in the exe showed the same tris with grass off and Ultra. Fix: `Editor/FoliageBaker.cs` saves the plant meshes, palette, material and 9 prefabs under `Assets/Prototype/Terrain/Foliage/` and sets them as the terrain's detail prototypes (end of Build Scene, again in `PlayerBuild.Run`, and menu Tools > Truck Prototype > Bake Foliage Prototypes). MapGrass uses baked prototypes when present and only fills the density layers; on exit it wipes the layers in the Editor but keeps the prototypes. Lesson: check new rendering paths in a player build, not only in Play Mode.
- 2026-11-01: verified in a 0.2.3 player: grass draws, no "only implemented in editor" lines. Roads also checked (user said they were missing in the exe): layer names/tiles are right in the player and a road spot (1117.7, 373.6; splat 56% road) shows the gravel tile, so no road bug found there. Player check tool: `anTruck.exe -quickstart -dev -tp <x> <z>` teleports, then saves `persistentDataPath/tp_shot.png` and logs the splat under the truck.

## Soviet flora pass (2026-11-04)
User: are trees, bushes and flowers Soviet-like? Make it so; everything stays destroyable.
- Audit: the model set is mostly right (birch, pine, spruce, poplar rows, willow, apple/cherry in yards, lilac, currant, hollyhock, sunflowers, burdock, corn, pumpkins). Not Soviet: **walnut** (was the "oak" and "autumn" kinds) and an oak-heavy forest.
- Changed (`CountrysideBuilder.RandomForestKind`, `CountrysideProps.PropTree`, `CountrysideVariety` wild trees): walnut removed (autumn kind = Norway maple, oak kind = oak / big birch / willow), forests are birch first then pine/spruce with a little oak and maple, wild undergrowth trees are birch/spruce instead of maple.
- Needs a scene rebuild (Countryside builders) to show up; not rebuilt in this session.
- Missing species are in `Docs/Blender/REQUESTS.md` row 45 (rowan, aspen, linden, elder, rosehip, fireweed, cornflower, lupin, nettle, hogweed). New props must be added to the `DestructKind` mapping in `CountrysideProps` (prefix rules `Tree_`, `Bush_`, `Flowers_`, `Weeds_`).
- 2026-11-09: Soviet colour grade for props and villages (`CountrysideProps.SovietGrade`/`SovietOverride`, muted `CountrysideBuilder.Palette`): red/orange maples, purple lilac, pink cherry, bright blue walls were candy colours. Scenery materials also double sided (single-sided FBX houses read as holes). Rebuilt and checked in Play Mode.

- 2026-11-09: roads were in the terrain data and connected (audit: 61 of 63 villages reach the gate road network, Васильевка included) but the PS1 gravel tile read as grass/dirt at play time; Ps1WorldApplier.CloneLayers now brightens the Road layer (diffuseRemapMax 1.7/1.6/1.25) so roads show. Audit of Выселки and Белый Колодезь (roads nearby, not joined to the gate network) is open.
- 2026-11-15: Removed the hardcoded +/-100 m foliage keep-out square that left a bald strip outside the 128x128 m base. Runtime generation now snapshots the real base transform and OuterHalfX/Z on the main thread and excludes only that footprint; road layers still remain bare. No scene rebuild required. Compiled; isolated muted Play Mode sampled 4330 grass tufts (4624 total details) in the formerly empty strip, zero details inside the yard and zero on roads. Terrain appearance was not visually inspected.
