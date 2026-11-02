# Model showcase scene
Status: built. `Assets/Scenes/ModelShowcase.unity` is generated; never hand-edit it.

## Where
- `Assets/Scripts/Editor/ModelShowcaseBuilder.cs`, menu Tools > Truck Prototype > Build Model Showcase. Re-run after adding models.
- Lays out only models the game build uses (dependencies of the enabled build scenes + everything in `Assets/Resources`): FBX anywhere under `Assets` (one group per `Models` folder, Props split by subfolder, `Resources_<folder>` for runtime-loaded ones) plus used `Prototype/WeaponModels` and `Prefabs` prefabs, in labelled rows on y = 0. Unused models are skipped (count in the console). Rows wrap at 220 m. Orbit with the Scene view.
- Group `InGameScale` shows the 3 hive models at their mega-tier scale (`AnthillSettings.Hive`) and the 3 giant ants at their role scale, labelled with the factor; the other groups are raw FBX at scale 1.
- POI buildings (MAP_POI.md) are procedural: groups `POI_<Kind>` show each distinct building of a sample plan once, `POI_Stages` the biggest building of each kind at stages 0-3 + rubble. `PoiShowcaseModel` (`[ExecuteAlways]`) rebuilds their meshes on enable; nothing is saved as an asset.
- Does not show other procedural things built at runtime (tank track units in `TireVisuals`, bunker/silo/missile in `CommandCenter`, debris, ruins).

## Implementation log
- 2026-10-28: first version, 455 models in 36 groups. No earlier showcase scene existed in the repo.
- 2026-10-28: rebuilt (461 models, 37 groups); added the InGameScale group (hive tiers, giant role scales).
- 2026-10-28: rebuilt after the L5-L9 / abomination entrance redo (new H06-H10 and H05 FBXs).
- 2026-11-02: showcase filtered to models used in game (build-scene + Resources dependencies): 316 shown in 25 groups, 202 unused skipped; Resources FBX (debris, orbs, trailer, platforms) now included.
- 2026-11-02: added POI building groups (Town/Sanatorium/Factory/Institute + damage stages, 69 buildings); 385 models in 30 groups.
