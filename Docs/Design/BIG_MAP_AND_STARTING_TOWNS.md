# Big map (6400 m), road network and starting ant towns

**Status:** built (2026-10-17: in band mode the start is sparse (1 red hill + a few towns per band), see ANT_RINGS.md); and scene rebuilt; start-town placement tested over 6 seeds in Play Mode, layout checked on a top-down render. Not driven or looked at in the game view yet (see Known gaps).

## What changed (2026-10-09)
1. **Map 3200 m → 6400 m** (±3200 m, "x2" read as doubled side length, like the 1600 → 3200 step before it; area x4).
2. **Starting ant towns are random again**, stratified around the base, and some start close to the centre.
3. **Village roads form a tree with dead ends**, a few loops, and **off-road dirt tracks** that go nowhere in particular.

## Where the code is
- `Assets/Scripts/Editor/PrototypeSceneBuilder.cs`: `MapSize = 6400`; `mapV3Migrated` block that sets the new `AnthillSettings` values on the existing asset.
- `Assets/Scripts/Editor/CountrysideBuilder.cs`: `Generate` (villages, road tree), `AddTracks`, `StampTrack`, `WavyPath`; `Layout.trail` / `trackEnds`; `Road.track`; `N()` / `mapScale` for scatter counts.
- `Assets/Scripts/Editor/CountrysideVariety.cs`: `PropTracks` (puddles/weeds along tracks, a small site at each trail end); counts go through `N()`.
- `Assets/Scripts/Editor/HiddenTruckBuilder.cs`: far distance 1330 → 2700, map limit 3080, spacing 320.
- `Assets/Scripts/Game/Ants/AnthillSystem.Colonies.cs`: `GenerateColonies` (rewritten), `DistanceToMapEdge`.
- `AnthillSettings` header "Colonies": `initialColonies` 11, `nearColonies` 2, `colonyNearDistance` 520-1100 m, `nearColonyHills` 1-2, `colonyStartDistance` 1700 (far towns), `maxAnthills` 90.

## How it works
**Starting towns.** The old code scored candidates by `room + 0.25 * distance` with a minimum of 1250 m, so towns always ended up in the corners and the same few places (random seed or not). Now: the compass is cut into one sector per town (random turn per game, sectors shuffled); `nearColonies` towns get a distance in `colonyNearDistance`, the rest anywhere from `colonyStartDistance` to the map edge along that bearing (biased a little towards the near end). A sector with no room retries at other bearings. Seed is random per game unless `useFixedSeed` (currently off). Test of 6 seeds: all 11 towns placed each time, 3 at 550-1030 m, the rest between 1100 and 4300 m, bearings all around.

**Roads.** Villages are a jittered 10x10 grid thinned by a noise field (whole regions stay empty) -> 74 villages (was ~32). Prim tree from the base gate. Trunk = 5+ villages behind the edge (wide, poles, alleys, billboards, km posts); other edges are narrower roads; 40% of far single leaves (>480 m) get only a dirt track. Loops: 1 in 5 villages links to its nearest unlinked neighbour within 640 m. Result: most villages hang on spurs, i.e. dead ends.

**Off-road tracks** (`Road.track`, 2.4 m half width, own `Layout.trail` coverage painted as bare dirt layer, only 50% ground smoothing, no poles/alleys): a field track from 55% of villages, cut-throughs between near villages that have no road (22%), and ~32 wild trails (random walk 180-700 m from a road or street end that stops at open ground; each end gets a camp / logging site / haystacks / abandoned vehicle / roadside cross).

## Decisions and deviations
| Decision | Why |
|---|---|
| "x2 bigger" = doubled side (6400 m, x4 area) | previous doubling was linear too; one constant (`MapSize`) if you meant x2 area (~4500 m) |
| Scatter counts (trees, bushes, rocks, ponds, camps, ...) scale x2, **not** x4 | chunk meshes were already 596 MB on disk and all stay resident; x4 would be ~2.4 GB. Wild areas are half as dense as before. Result is 1.4 GB / 400 chunks |
| Villages x2.3, not x4 | travel distance between villages was already long; empty land is wanted for the dead ends |
| Alphamap `Grid` stays 2048 (3.1 m/cell now, was 1.56 m) | 4096 would add ~130 MB to the terrain asset and ~500 MB editor memory. Road falloff is cell-aware and tracks are 2.4 m half width so they still show; roads are softer than before |
| Heightmap stays 2049 (3.1 m/cell) | terrain noise wavelengths are >= 14 m, fine at 3.1 m |
| Detail (grass) resolution 1024 → 2048 | keeps grass density per area |
| Starting towns: 11 (3 near, 8 far), near ones start with 1-2 hills | more towns for 4x area; the near ones are the first thing the player meets |
| `frontStep`, `colonySpacing`, `townRadius` unchanged | the front line still needs ~10 steps from the far edge to the base; not tuned for the bigger map |
| Hidden trucks keep the nearest at 450 m, farthest 2700 m | same relative spread |
| Generated outputs not committed (see Process notes) | 1.4 GB of YAML meshes |

## Known gaps
- Not driven in the game view: track look, terrain smoothing under tracks, props at trail ends, and whether the bigger map is fun to cross have not been checked visually.
- Balance not retuned: front-line advance speed, hunter count (`hunterMax`), `maxAnthills` 90, fuel/travel times on a 4x area. The expansion pace across 6400 m is untested over a long session.
- Perf not measured: more chunks resident (400 vs 100 chunks, ~1.4 GB meshes on disk), the minimap fits the whole map so it is coarser.
- The layout seed is fixed (`ScenerySeed`): the map is the same every build, only the ant start varies per game.
- The menu backdrop has its own scenery and was not touched.
- Roads over 700 m between trunk villages can look long and empty.

## Process notes
- **Rebuild required after checkout**: Tools > Truck Prototype > Build Scene (about 1.5 min). The committed `SampleScene.unity`, `MapTerrain.asset` and `Scenery/Chunk_*`/`Solid_*` are still the 3200 m versions; the new 6400 m outputs (1.4 GB) are deliberately left out of the commit. Decide whether generated chunks should be tracked at all (they are 600 MB of YAML per full build already; `.git` is 556 MB). Option: gitignore them, or serialise them binary.
- Left out as before: `AntAnimator.controller`, `.mcp.json`, `fromBlender/`.
- New serialized fields only reach the existing `AnthillSettings.asset` through the `mapV3Migrated` block (rebuild runs it once).

## Generated files policy (decided 2026-10-09)
`Assets/Prototype/Scenery/Chunk_*` / `Solid_*` (1.4 GB) and `Terrain/MapTerrain.asset` (52 MB) are in `.gitignore` and were removed from the index (files stay on disk). `SampleScene.unity` (3.4 MB) is tracked and now holds the 6400 m map. **After checkout run Tools > Truck Prototype > Build Scene** (about 1.5 min) to regenerate the ignored files. Old commits still contain the 3200 m chunks (`.git` stays ~556 MB; shrinking it needs a history rewrite, not done).

## Implementation log
- 2026-10-09: map 6400 m; village grid + road tree with trunk/branch/track kinds; `AddTracks`; `PropTracks`; `GenerateColonies` rewritten (sectors, near/far); settings migration; hidden truck distances; docs. Verified: compile clean, scene build 1m27 without errors, 74 villages / 219 roads / 229 fields / 70 tracks / 27 trail ends, 7 hidden trucks placed (470-2695 m), start towns over 6 seeds.
- 2026-11-06: villages: roads now join a village at the end of its street (nearest of the 2 or 4 street ends) instead of its centre, so the street is the through road with houses along it (was: wavy road + separate straight street stub, houses beside nothing, houses dropped where the road crossed). Lone far villages no longer get only a dirt track (5 did); all 64 non-POI villages have a real road. Field tracks and wild trails unchanged. Checked by dumping `Generate` + top-down renders. Not yet done: house spacing/orientation is still random (+-6 deg, 2nd-row farmsteads 38-50 m out), cross-street houses are few.
