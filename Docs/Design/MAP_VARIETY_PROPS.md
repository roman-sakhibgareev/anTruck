# Map variety props (66 Blender props, 2026-10-08)

**Status:** imported and placed by the map builder; scene rebuilt, no missing-prop warnings. Not looked at in Play Mode yet (see Known gaps).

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
| Stream/path/bridge orientation computed from the baked bounds (`LongAxisYaw`) | the FBX axis convention was not checked in Unity, so alignment is derived from the longer horizontal extent |
| Ponds need flat ground (`FlatEnough`, 1.2 m) and a clear radius | otherwise the water plane floats/clips on slopes; this is why only 2 large ponds were placed |
| Counts are fixed caps (22 ponds, 14 military, 16 dumps, 20 landmarks) | a first pass; cost was +0.4M triangles (4.5M -> 4.92M total) |
| Not themed to ant infestation | no infested variants exist for the new props |

## Known gaps
- Not viewed in Play Mode: orientation of streams/paths/bridges/docks and the pond edge fit are unverified. Hedgehog and tank wreck were flagged by the Blender author as likely to need tweaks.
- Ants and trucks ignore ponds/streams (driving through water is allowed).
- Tri budget +9%; not profiled on a build.
- Animals do not move; crows do not fly.

## Process notes
- Rebuild with Tools > Truck Prototype > Build Scene after changing the placement.
- Committed with the rebuilt `Assets/Prototype/Scenery/Chunk_*` outputs. Left out on purpose: pre-existing local changes to `AntAnimator.controller`, `MapTerrain.asset`, `AnthillSettings.asset`, `.mcp.json`, `fromBlender/`.
- The Blender author left `.git/stale-HEAD-lock-0` and temp files in `F:\projects\blenderStuff\.git/objects` (harmless).

## Implementation log
- 2026-10-08: copied the 66 FBX, added `CountrysideVariety.cs`, hooked into `PropScatter`/`PropVillage`, rebuilt the scene (all 66 placed at least twice, no warnings).
