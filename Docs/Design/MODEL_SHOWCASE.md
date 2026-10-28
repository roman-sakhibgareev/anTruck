# Model showcase scene
Status: built. `Assets/Scenes/ModelShowcase.unity` is generated; never hand-edit it.

## Where
- `Assets/Scripts/Editor/ModelShowcaseBuilder.cs`, menu Tools > Truck Prototype > Build Model Showcase. Re-run after adding models.
- Lays out every FBX under `Assets/Models` (one group per folder, Props split by subfolder) plus `Prototype/WeaponModels` and `Prefabs` prefabs, in labelled rows on y = 0. Rows wrap at 220 m. Orbit with the Scene view.
- Group `InGameScale` shows the 3 hive models at their mega-tier scale (`AnthillSettings.Hive`) and the 3 giant ants at their role scale, labelled with the factor; the other groups are raw FBX at scale 1.
- Does not show procedural things built at runtime (tank track units in `TireVisuals`, bunker/silo/missile in `CommandCenter`, debris, ruins).

## Implementation log
- 2026-10-28: first version, 455 models in 36 groups. No earlier showcase scene existed in the repo.
- 2026-10-28: rebuilt (461 models, 37 groups); added the InGameScale group (hive tiers, giant role scales).
- 2026-10-28: rebuilt after the L5-L9 / abomination entrance redo (new H06-H10 and H05 FBXs).
