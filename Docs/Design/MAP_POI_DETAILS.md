# MAP_POI_DETAILS: building sections and POI ground detail

Status: compiles offline (Roslyn), NOT play-tested.

## Code
- `Assets/Scripts/Game/Map/Poi/PoiBuilding.cs` (section HP/stage/colliders/rubble), `PoiGeometry.cs` (`SectionCount`, `RubbleSection`, piece->section assignment), `PoiMesh.cs` (`Piece.sec`, `SetStages`), `PoiSystem.cs` (save, detail streaming), `Save/SaveData.cs` (`PoiBuildingSave.sec`).
- `Assets/Scripts/Game/Map/Poi/PoiGroundDetail.cs`: per-site merged ground/furniture mesh.

## Decisions
| Topic | Decision |
|---|---|
| Which buildings | Every storey/hall/garage building with width >= 26 m (not towers, fountain, dome, bunker): `round(width/15)` sections, 2..6, split along local X. |
| Pieces | Procedural mesh pieces are assigned to a section by centre X. Plinth belongs to no section and stays. |
| HP | Building MaxHp is split evenly; `Hp` = sum of sections. A hit damages the section under the point (100%) and neighbours within 5 m (up to 50%); works for shots, rams and blasts through the existing `Hurt`. |
| Stages | Each section has the old 4 stages + collapse. Stage 4 of a section: its pieces vanish, collider removed, section rubble heap (`RubbleSection`), debris burst + dust via `DebrisSystem`/`ImpactFx`. Last section down switches to the old whole-building rubble (`Ruined`). |
| Cut edge | Pieces of a standing section next to a collapsed one, high up within a random 0.6-3.8 m strip, are hidden (jagged edge). |
| Far shell | Partly collapsed sectioned buildings keep the detail mesh at any range (`NeedsDetail`), the far shell would show lost sections. |
| Save | `PoiBuildingSave.sec` (per-section HP) appended. Old saves: `hp` is spread evenly over sections. Count mismatch falls back to `hp`. |
| Ground detail | One mesh per site, submesh per material (max 10), no colliders, no shadows. Flat parts sampled on terrain per vertex (3 m segments). Lifts above terrain: paint 0.10, pavement 0.14, kerb 0.19 (above the baked asphalt ribbon). |
| Contents | kerbs+pavements on streets (road half width >= 3), centre dashes / edge lines on wide roads, crosswalks + stop lines, manholes, parking bays on plazas, yard paths from entrances to nearest road, lamp posts, benches, bus stops, dumpsters, rubbish, sandbox+swing, burnt car wrecks. |
| Budget | Counts scale with site size (`min(half)/140`): village ~10 lamps; city ~120 lamps, 34 benches, 14 wrecks. Built once at load. |

Factory receiving and fabrication yards and institute instrument and bunker service areas reuse existing plazas and props.

## Known gaps
- Wrecks, lamps, benches have no colliders (trucks and ants drive through). Wrecks are plain boxes.
- Villages have no planned roads, so they only get yard paths/benches/bins.
- Pavement is not cut by map roads that enter a POI (only the planned internal roads).
- Section rubble does not exactly match the final whole-building rubble (small visual pop on the last section).
- Ants (`PushOut`, `TopAt`) use per-section colliders now; collapsed sections are walkable ground.

## Implementation log
- 2026-11-12: sections (HP/stage/collapse/save) and `PoiGroundDetail` added; compile-checked only.
