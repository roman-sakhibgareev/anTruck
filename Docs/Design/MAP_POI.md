# Map points of interest (POI)

**Status (2026-11-02):** code complete, scene rebuilt (10 sites, 150 buildings). Smoke-checked in Play mode (buildings stand at the institute); damage, ramming and saves not play-tested yet.

Ten villages become unique places:
- НИИ «Вектор», a research institute.
- Two sanatoriums.
- Two factories.
- Five small towns.

Each one is a planned set of buildings: roads, squares, fences with gates, trees and props. Every building has five damage stages. The ordinary villages got crossroads variants. Trunk roads and the roads into POIs are paved with asphalt.

## Where the code is
| Part | File |
|---|---|
| Types (site, plan, building spec, kinds/roles/styles: append-only enums) | `Game/Map/Poi/PoiTypes.cs` |
| Deterministic layout per kind (`Plan(site)`, `HalfExtents`) | `Game/Map/Poi/PoiPlanner.cs` |
| Building geometry: full detail mesh made of pieces, cheap shell, rubble | `Game/Map/Poi/PoiGeometry.cs`, `PoiMesh.cs` |
| Destructible building: HP, stages, colliders, falling pieces, LOD | `Game/Map/Poi/PoiBuilding.cs`; nuclear pressure-wave stage damage in `PoiBuilding.Shockwave.cs` |
| Runtime: builds every site from `AnthillSettings.pois`, blast, nearest, save | `Game/Map/Poi/PoiSystem.cs` |
| Bake: site choice, ground levelling, road skip mask, fences/gates/props, asphalt | `Editor/CountrysidePoi.cs` (+ hooks in `CountrysideBuilder.Generate/Build/Blocked`) |
| Terrain levelling | `PrototypeSceneBuilder.BuildTerrain` → `CountrysideBuilder.PoiLevel` |
| Damage hooks | `ProjectileSystem` (shots/blasts), `TruckDamage.RamPoi`, `CommandCenter` nuke → `PoiSystem.Blast` |
| Save | `SaveData.poiBuildings` (damaged buildings only) |
| Debug | F1 → "Объекты карты (POI)": choose a POI, teleport to it, deal -25% to the nearest building, repair all |

## Decisions
| Topic | Decision | Why |
|---|---|---|
| Buildings | Procedural at runtime from the same plan (seeded), not baked meshes or FBX | 5 damage stages × many unique buildings; no Blender kit exists yet; deterministic, so the save only stores HP per index |
| Stages | 100 / 75 / 45 / 15 / 0 % HP. Each piece of the detail mesh has a "drop" stage; when the building reaches that stage the piece falls off as a physics chunk. At 0 % the building turns to rubble | As the user asked |
| HP | `1500 × (volume/256)^0.55`, clamped to 800-40000. Armour is 20 mm: calibres below 5 mm do nothing, below 20 mm do less damage | Small arms barely scratch a factory; rockets and the nuke level it |
| Ram | Small buildings (under 40 m², fountain, watchtower) are smashed when the truck's momentum is over 60000. Big ones take `mass × speed / 400` | Buildings must not be a free speed bump |
| Site choice | НИИ at ≥2000 m from the base. Sanatoriums and factories at ≥900 m. Towns are made from the biggest villages. POIs keep 900 m apart (towns 700 m from each other) | Spread over the 6400 m map; the dangerous НИИ is far out |
| Villages near a POI | Removed (reach + 170 m) | The POI takes their place in the road network |
| Map size | Kept at 6400 m | Ten POIs fit with 900 m spacing |
| Ground | The whole site rectangle is fully flat (+6 m), easing back to the hills over 40 m | Runtime buildings stand on one floor level |
| Map roads through a POI | A building that a road or track crosses is left out (bit in `PoiSite.skip`); fence sections on the road are dropped (`Blocked`) | Generated MST roads can cross a site |
| Asphalt | A ribbon mesh along the road polyline (3 m steps) using the colours of the showcase road tiles (`Road_Asphalt_Straight/_Worn`). Main roads get a dashed centre line. Village streets stay dirt | The road tiles are straight pieces and cannot follow the curved `WavyPath` roads |
| Everything destructible | POI fences/props go through `Place` (destructible records). The procedural fallbacks are now destructible too: house, church, well, haystack, pole, windmill, tree, bush, fence | The user asked for everything on the map to be destructible |
| Villages | Big villages (≥14 houses) get a crossroads variant 50 % of the time, with a cross street holding a third of the houses and the well on the corner | Less cloning |

## Known gaps
- Not play-tested. Watch for:
  - Building/terrain floor mismatch.
  - The asphalt ribbon z-fighting or floating at a distance (terrain LOD).
  - Fences cut by map roads.
  - Performance of the detail meshes (detail is built only near the truck).
- Asphalt has no collider of its own (the terrain carries the truck) and cannot be destroyed.
- Hidden trucks now prefer POIs (HIDDEN_TRUCKS.md). Hooks for ants conquering POIs, hidden upgrades and missions are not built yet. `PoiSystem.SiteAt` and `Sites` are ready for them.
- `poiBuildings` indices only hold for the same scene build (same seed and planner). Rebuilding the scene after a planner change mismatches old saves: buildings would get the wrong damage, but nothing breaks.
- Blender: no POI building kit yet. Everything is procedural, with props from `Assets/Models/Props`.

## Process notes
- Any change to `PoiPlanner` needs a scene rebuild, because the bake places fences and props from the same plan.
- Offline compile: Unity's bundled Roslyn (see `offline-compile-check` memory).

## Implementation log
- 2026-11-02:
  - First version: PoiTypes/Planner/Geometry/Mesh/Building/System.
  - Bake in `CountrysidePoi.cs`.
  - Crossroads villages.
  - Destructible fallbacks.
  - Asphalt ribbons.
  - F1 POI tab.
  - Not play-tested (editor unavailable).
- 2026-11-02: scene rebuilt with POIs (10 sites, 150 buildings at runtime); in-game smoke check at НИИ «Вектор» OK. Buildings also shown in the model showcase (MODEL_SHOWCASE.md).
- 2026-11-02: asphalt ribbons lowered from 9-12 cm to 2-3.2 cm, POI squares 7 -> 1.5 cm (wheels ride the terrain collider and sank into the ribbon); Ps1 depth offset (-1,-2) on Asphalt/LineWhite/BasePad materials hides terrain LOD instead. Needs a Build Scene re-bake; not play-tested.
- 2026-11-02: where the paving stops (village edges, base, map edge) the asphalt crumbles into the dirt road over 20 m (`CrumbleSegment`: ~1 m patches, strip narrows, holes grow; centre line stops at the fade). Scene rebuilt; checked in the scene view.
- 2026-11-02: hidden trucks placed in POIs on purpose (`HiddenTruckPlacer`, see HIDDEN_TRUCKS.md).
- 2026-11-03: damaged buildings (stage > 0) keep their detail mesh out to 1600 m (`PoiSystem.DamagedRange`, freed beyond 1740 m) and a building hit while only its shell exists builds its detail first, so shelling/nuking a town from range shows the damage stages instead of an intact far shell. Tested: water tower hit with the camera 1425 m away -> stage 1, detail built.
- 2026-11-07: ants are blocked by POI buildings (they have no physics): `PoiBuilding.PushOut` pushes them out of the tall boxes of standing buildings (rubble is passable), called at the end of the ant move in `AntManager`. Checked that a point inside a building is pushed to its wall; not watched in a real raid, no path-around steering (they slide along walls).
- 2026-11-09: fixed layout (user-approved from the interactive plan). `PickPois` no longer picks villages at random (the extra tier `rng.Next` in the city loop had shifted every old pick, which is why POIs "vanished"); `PoiLayout` is a table of 12 sites with exact coordinates: towns Светлогорск/Первомайск/Октябрьск/Красноднепровск/Зареченск, sanatoriums Сосновый бор/Берёзка, factories Серп и Молот/Красный Октябрь, НИИ Вектор, cities Новогорск (250,2650) and Красногорск (-850,-1550). All towns back to tier 0. Needs Build Scene; not rebuilt/play-tested yet.
- 2026-11-09: maze cities redone as a garrison town (`PoiPlanner.City`): 5x5 blocks of two parallel slabs facing across a 24 m courtyard, chessboard-rotated, streets >= 24 m and straight; the "maze" now comes from 8 shops/garages plugging staggered street segments plus the civic buildings closing the two avenues at the square. Courtyard garages removed, yard props skip the avenue blocks, 5 m roads on every street line. Layout was reasoned on paper, not seen: needs Build Scene + a drive across both cities (check no plug traps a pocket, props/cars not on plugs).
- 2026-11-09 (redo): the block-grid city had shops/garages plugging streets and standing on roads, which looked wrong. `PoiPlanner.City` is now three square ring roads (62/132/202 m) with continuous rows of long slabs between them and 10 m radial connectors, one per side per band, rotated and offset differently in each band, so reaching the square means zigzagging round the rings. Nothing stands on a road, all streets are real 10 m roads, gates feed the outer ring, four short axis streets lead from the inner ring to the square, civic buildings sit in its corners. ~45 buildings. Not seen in game yet: check connector openings line up with the slab ends and the rows do not clip the ring roads.
- 2026-11-09: POI road ends extended by half-width (corners/T-junctions fill), dashed centre lines for hw>=5, lift 0.06, asphalt forced darker (0.12); checked in game in Новогорск.

- 2026-11-13: INFESTED BUILDINGS. A hill founded on a POI building (any POI incl. villages, which were wrongly skipped in `FindPoiSpot`) no longer wrecks it: `PoiBuilding.Infest(center, radius)` marks every section the dome overlaps as infested (HP x1.6, damage taken x0.6, dirt/stick/stone overlay mesh per section, `BuildInfest`; small houses < 160 m2 get a heavy cover). Called from `AnthillSystem.InfestBuildingsUnder` at founding and on hill level-up, so a growing hill takes neighbours. Damaged infested sections throw fewer wall pieces, puff brown dust, the overlay sinks per stage and leaves a low dirt heap when the section collapses. Saved as `PoiBuildingSave.inf`. Known gaps: infestation stays after the hill dies; no village-specific look beyond the cover mode; play-tested 2026-11-13 near a town (infest, section damage -> low dirt heap, save round-trip; overlay made denser + end-face lumps); hill growth infesting neighbours not exercised.
- 2026-11-13: VILLAGES ARE POIs. Every ordinary village is now a `PoiKind.Village` site (appended after the special POIs in `AnthillSettings.pois`, so saved indices stay): `PoiPlanner.Village` lays PoiRole.House buildings (1 storey, gable, ridge along the street; crossroads variant = cross street; second row of farmsteads), `PoiPlanner.HalfExtents(PoiSite)` sizes the site from `PoiSite.length/variant`. FBX houses are gone; `CountrysideBuilder.BuildVillage` bakes only yards/fences/orchards/church/well/trees from the plan (`Layout.villagePlans`; `Blocked` and `MarkSkippedBuildings` consider them). Village sites skip `PoiGroundDetail` (no asphalt furniture); `MapIntel` lists them once (via `settings.villages`); `PoiCentreSpot` no longer skips villages. Scene rebuilt: 63 village sites, 1277 PoiBuildings in total. Play-tested in a 19-house village: houses built, hill founded infests 1, level-ups take 3 neighbours, dome swallows houses visually. Known gaps: church stays a baked destructible prop (not a PoiBuilding, ants can found over it); houses are all grey plaster; startup cost of ~1000 extra buildings not profiled; town/larvae systems still use `settings.villages` for villages.
- 2026-11-13: Village church is a real `PoiRole.Church` PoiBuilding (12x7 nave, 11 m bell tower at the +x end with onion dome and cross; two box colliders, infestable, collapses like any building). The baked `Church()`/`@church` token are gone. Also fixed: the planner never actually emitted the church (slot condition could not fire) - 17 of 21 flagged villages now have one. Village houses get a per-house `PoiBuildingSpec.tint` (palette in `PoiMaterials.Palette`: whitewash/ochre/blue/green/brick/wood walls, red/green/slate/brown/dark roofs). Plan indices shifted, scene + AnthillSettings rebuilt. Gaps closed: church baked prop, all-grey houses.
- 2026-11-15: Nuclear shockwaves now advance each standing building section exactly one destruction stage, once per blast when the front reaches its footprint (`PoiSystem.Shockwave`, `PoiBuilding.Shockwave.cs`). Uses existing stage effects and HP/section saves, including infested buildings. Section transition effects are shared with normal hits through `ApplySectionStages`. Compiled; not play-tested.
