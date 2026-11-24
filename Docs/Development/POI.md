# New point of interest (POI) / POI building

Code paths are relative to `Assets/Scripts/Game/` unless stated otherwise. Search the relevant symbol before editing.

- Layout: `Game/Map/Poi/PoiPlanner.cs` (one static method per `PoiKind`: buildings, roads, plazas, fences, props; `HalfExtents` per kind). Kinds/roles/styles are append-only enums in `PoiTypes.cs`. Buildings are built at runtime by `PoiSystem` from `AnthillSettings.pois` (5 damage stages in `PoiBuilding`/`PoiGeometry`); fences, props and asphalt are baked by `Editor/CountrysidePoi.cs`. Site choice: `CountrysidePoi.PickPois`. Rebuild the scene after any planner change. Long buildings split into sections, street furniture in `PoiGroundDetail.cs`: [MAP_POI_DETAILS](../Design/MAP_POI_DETAILS.md). See [MAP_POI](../Design/MAP_POI.md).
