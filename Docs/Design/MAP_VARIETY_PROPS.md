# Map variety props (66 Blender props, 2026-10-08)

**Status:** imported and placed by the map builder. 2026-10-17: tight per-prop colliders + Walnut tree fix (second pass, see log); static animals switched off, fences verified upright, colliders added to most solid scenery; drive-tested in Play Mode (see below).

## Where the code is
- FBX: `Assets/Models/Props/{Animals,Water,Wild,Village,Memorial,Industrial,Military,Camp,Junk,Wreck}` plus `Rocks/Rock_Mossy_Large`, `Trees/Tree_Maple_Autumn`, `Vehicles/Combine_Harvester_Rusty`. Source copy in `fromBlender/Props` (untracked), Blender source `F:\projects\blenderStuff\Props` (commit `88d5859`, README `PROPS_README.md`).
- `Assets/Scripts/Editor/CountrysideVariety.cs`: `PropVarietyScatter(lay)` (called at the end of the map-wide scatter in `PropScatter`) and `PropVarietyVillage(...)` (called from `PropVillage`). Placement counts are logged after each Build Scene ("Variety props placed: ...").
- Import: existing `PropModelPostprocessor` (path-based, so the new folders are covered).

## What goes where
| Where | Props |
|---|---|
| Wild (map-wide) | ponds (+reeds, rowboat/dock, willow), streams (3-6 tiles, footbridge or stepping stones, ferns), undergrowth (ferns, flowers, mushrooms, leaf litter, puddles, mossy boulders, maples), grazing animals, crows over fields, combines at field edges |
| Wild sites | 14 military sites (sandbag nest/walls, hedgehogs, wire, barriers, tent+campfire+ammo+jerrycans, tank wreck 30%), 16 junk dumps, 20 landmarks (mast, towers, silo, substation, tank, obelisk, graveyard), billboards along the main roads |
| Villages | square (pump or monument), 3 street spots (kiosk, phone booth, stall, swings...), 4 back-yard items (laundry, greenhouse, banya...), animals around, dirt path out of every second village, graveyard / junk pile / billboard on some, farm industry at every third village |

## Decisions and deviations
| Decision | Why |
|---|---|
| No colliders for ponds, streams, puddles, litter, ferns, flowers, path, stepping stones, wire-less decoration; solid boxes (shrunk 0.6-0.9) for buildings, vehicles, monuments, junk, military | follows the blender README; the builder only bakes solid boxes, so ponds/streams are visual only instead of the suggested triggers |
| Animals are static, one prop = a small group | as delivered (no rig) |
| **2026-10-17: static animals removed** (`SpawnAnimals = false` in `CountrysideVariety.cs`: grazing herds, yard animals, crows) | they only stood around. Flag kept (const, rebuild needed). The animal FBX stay in the project. Side effect: the random sequence shifts, so all later props (trees, rocks...) land in different places than before the rebuild |
| **Fences checked, no fix needed** | baked bounds: length along X, base at y=0, upright (e.g. Fence_Picket_Section 2.56 x 1.20 x 0.13, root rotation 0); placement yaw `atan2(-dir.y, dir.x)` maps X onto the fence line; sections sit on `Ground()` per section. Play Mode capture of a village showed upright fences following the terrain |
| **Colliders on fences, posts, guardrails, culverts, hay bales, small rocks, log piles, cans/tyres/crates stacks, graveyard crosses, rowboats** (boxes via `Place(solid)`) and **post prisms** (`SolidPost`) for streetlamps, signs, km posts, bus-sign poles, scarecrows, stumps, dead trees, pond trees | houses, barns, cars, towers, trees, rocks, wells, haystacks, poles, monuments etc. already had colliders; fences and the small things listed here did not |
| Every solid box is at least 0.3 m thick in x/z (`Place`) | fence boards are 0.1-0.2 m; thinner than the truck's step per physics tick would let it tunnel |
| Gates (`Gate_*`) stay without colliders | they act as the gap in a fence line |
| Same mechanism as before: one baked `Solid` MeshCollider per chunk on layer 30 (Scenery); no per-object colliders | cheap on a 6400 m map. Fence sections add 12 triangles each |
| **Collider pass 2 (2026-10-17):** `AddSolid` in `CountrysideProps.cs`. Props under 0.75 m high get no collider (low rocks, rock clusters, small rocks, sandbag nest, campfire ring, jerrycans, ammo/crates stacks, stumps, rowboat): the truck rolls over them. Rocks, boulders, scrap heaps, infest mounds = 8-sided frustum (base 0.85 x half the smaller footprint side, top 0.45 of the base, 0.85 of the height): sloped so the truck can climb a little | user screenshots: a low rock pile acted as a wall |
| Tent = low gable collider from the canvas only (half width 2.0, half length 1.5, height 1.55, ridge along local z); log pile = gable along its long side | the tent bounds (5.2 x 6.0) include poles and guy lines, so the box was far bigger than the canvas |
| Tree_Walnut: trunk extended in `PropTree` (`WalnutTrunk`: tapering 6-sided prism, bark colour, from 2.6 m up to 5.4 m x scale) | FBX bug: bark ends at 2.8 m, crown starts at 3.1 m, so ~45% of all generic trees were a thick stub with a floating crown. Checked all 15 tree FBX (bark top vs crown bottom): only Walnut has a gap. Procedural fallback trees (`Tree()` when no props) have a similar 0.8 m gap but are never used while the props exist |
| Bushes, grass, flowers, ferns, weeds, crops, puddles, ponds, streams, litter stay non-colliding | as requested |
| Stream/path/bridge orientation computed from the baked bounds (`LongAxisYaw`) | the FBX axis convention was not checked in Unity, so alignment is derived from the longer horizontal extent |
| Ponds need flat ground (`FlatEnough`, 1.2 m) and a clear radius | otherwise the water plane floats/clips on slopes; this is why only 2 large ponds were placed |
| Counts are fixed caps (22 ponds, 14 military, 16 dumps, 20 landmarks) | a first pass; cost was +0.4M triangles (4.5M -> 4.92M total) |
| Not themed to ant infestation | no infested variants exist for the new props |

## Known gaps
- Collision: ants do not use physics against scenery (custom movement), so they walk through fences/houses as before; only the truck and bullets feel the colliders. Bullets (`ProjectileSystem` linecast on layer 30) now also stop on fences (1.2-2.5 m high), including the see-through wire mesh and picket types; houses/barns use their bounding boxes (96% / 90%), so shots stop on the empty corners of the box too.
- Drive test (Play Mode, scripted throttle straight at the target, 22 m run-up): truck stopped at 2.2-2.8 m from the face for houses/tall walls (4 of 4), fences (3 of 3) and tree trunks/boulders; one low (~1.1 m) face was driven over once (not identified; may be a rock box the truck climbed). A trunk-only test was by position, not by prop name. Not tested: base walls/gates (code untouched, new colliders are only in the scenery chunks) and driving through a gate gap.
- Low props with no collider on purpose: Rock_Flat_Slab, benches/bins are solid but tiny things (bicycle, rain barrel under 0.8-1.2 m) still are not.
- The Play Mode test used `NewGame()` which wipes the current save slot: slot 2 was overwritten (slots 1 and 3 untouched).
- Not viewed in Play Mode: orientation of streams/paths/bridges/docks and the pond edge fit are unverified. Hedgehog and tank wreck were flagged by the Blender author as likely to need tweaks.
- Ants and trucks ignore ponds/streams (driving through water is allowed).
- Tri budget +9%; not profiled on a build.
- Animals do not move; crows do not fly.

## Process notes
- Blender request (not logged in `Docs/Blender/REQUESTS.md` / its mirror because both files hold other sessions' uncommitted edits): `Tree_Walnut.fbx` should get a real trunk up into the crown (bark to ~5 m, a few branches). When delivered, remove `WalnutTrunk` from `PropTree`.
- Debug view used for the collider audit (not committed): in Play Mode add a MeshRenderer with a red `Sprites/Default` material to every `Solid` object (layer 30) and capture.
- Rebuild with Tools > Truck Prototype > Build Scene after changing the placement.
- Committed with the rebuilt `Assets/Prototype/Scenery/Chunk_*` outputs. Left out on purpose: pre-existing local changes to `AntAnimator.controller`, `MapTerrain.asset`, `AnthillSettings.asset`, `.mcp.json`, `fromBlender/`.
- The Blender author left `.git/stale-HEAD-lock-0` and temp files in `F:\projects\blenderStuff\.git/objects` (harmless).

## Implementation log
- 2026-10-28: Tree_Walnut.fbx fixed at the source in Blender (bark top ring moved from 2.8 m to 5.4 m, tapered x0.6, so the trunk reaches into the crown); `WalnutTrunk` workaround removed from `PropTree`. Needs a scene rebuild + Unity reimport to show; not yet checked in Play Mode. Original FBX is not kept in the repo (git history has it).
- 2026-10-17 (pass 2): colliders fitted per prop (see Decisions), min height rule, tent/log gables, rock frustums; Walnut trunk fix. Audited in Play Mode with a red collider overlay: tent gable sits on the canvas, sandbag walls/barriers/fences/houses are tight boxes (houses include the porch), trees show a trunk up to the crown. Not re-driven after pass 2 (frustum climbability untested).
- 2026-10-17: removed static animals (flag), verified fence orientation, added colliders to fences and other solids (`SolidPost`, `Place` min thickness), rebuilt the scene (animal counts 0), drive-tested house/fence/tree/rock walls. Committed code and doc only; `SampleScene.unity` and chunks left out (others' changes / gitignored).
- 2026-10-08: copied the 66 FBX, added `CountrysideVariety.cs`, hooked into `PropScatter`/`PropVillage`, rebuilt the scene (all 66 placed at least twice, no warnings).

- 2026-10-28: sparse grass tufts over the whole map (`Game/Map/MapGrass.cs`): runtime terrain details on the Ground splat layer only (Perlin patches, none on roads/dirt/fields/base), built from `Surfaces` at scene start, no rebuild. Not destructible; `MapGrass.Clear` removes tufts in explosions (shell bursts in `ProjectileSystem`, `BlastFx.Spawn`); no regrow, not saved. Terrain asset prototypes are emptied again on destroy. `CountrysideBuilder.PaintGrass` was never called and is left unused. Not yet checked in Play Mode.
- 2026-11-01: village dirt paths (`Path_Dirt_Straight` strips) removed: flat tiles did not follow slopes and looked like stray planks/slabs (user report at -175, -215). The rng draw is kept so the layout stays the same. Scene rebuilt (0 gravel tris in 400 chunks); scene/Destr assets not committed.
