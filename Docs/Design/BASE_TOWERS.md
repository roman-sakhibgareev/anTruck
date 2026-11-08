# Base towers

**Status:** Fixes written, not play-tested (the project had an unrelated compile error from another session at the time: `CameraFollow` → `MinimapUI.BigMapOpen`). No Blender change needed.

See also [BASE_WALLS.md](BASE_WALLS.md) (walls: ant standoff, hangar blocking, weapon line of sight).

## Where the code is
- `Game/Base/BaseTowers.cs` — towers, target priorities, level stats (`TowerStats`).
- `Game/Weapons/WeaponController.cs` — aim, `CanEngage` (elevation limits), `Fire`.
- `Prototype/Weapons/tower_hmg127.asset` — tower weapon (clone of `hmg127`).
- `Prototype/BaseDefenseSettings.asset` — `towerLevels` (stat modifiers per level).
- `Editor/PrototypeSceneBuilder.cs` `SetupTowers` — creates/migrates the above.

## Decisions and deviations
| Item | Finding / decision |
|---|---|
| Damage 2 vs 4 | Not a projectile-path difference: the tower weapon has the same base damage as `hmg127` (3.6, shown as 4 on the truck). Tower level 1 had a **Damage ×0.5** modifier (`towerLevels[0]`), giving 1.8 ≈ 2. Fix: damage multipliers are now 1 / 1.1 / 1.25 / 1.5 / 2 (levels 1..5), so level 1 equals the truck weapon. Fire rate still starts at ×0.5, so level 1 towers are weaker by rate only. |
| Targets under the tower | `CanEngage` rejects targets below `minElevation - 1`; the limit was −75°. Ants at the foot of the 7 m column (≥2 m from the axis) need about −74° or more, so the nearest ones failed. Fix: `tower_hmg127.minElevation = -90` (straight down); the builder now sets this unconditionally. |
| Shots hit the tower's own column | `BaseDefense.Raycast` took no owner, so a steep shot could hit the shooter's own column collider (and cost it health with FriendlyFire). It now takes `ignoreId`, and `ProjectileSystem` passes the projectile's `ownerId` (the tower's structure id). Other structures still stop the shot. |
| Range / model | Unchanged (30 m + level bonus); no model change, so nothing added to `REQUESTS.md`. |

## Known gaps
- Not run in Play Mode: check that a tower at level 1 shoots an ant standing against its column and that no shot is blocked by the column.
- If the barrel model clips the column at −90°, the Blender `Tower_Mount` marker may need to sit further out; not checked.
- Level 1 now deals the truck's damage, which makes the early base stronger; balance untested.

## Process notes
- `tower_hmg127.asset` and `BaseDefenseSettings.asset` were edited directly; no scene rebuild needed. Old saves keep their tower level.
- The builder, `tower_hmg127.asset` (with another session's `fixedRange` line) and the `ProjectileSystem` change were swept into another session's commit (7d85dcf) before mine; this commit holds the rest.

## Implementation log
- 2026-10-17: damage parity, −90° minimum elevation, own-structure skip in projectile raycast.

## Update 2026-10-17: new base layout
The base is now a 64 x 128 m rectangle with two gates, the HQ building is gone and the hangar (28 x 38 m, drive-through) is the ants' objective. Towers: 6 now (4 corners + the middle of the east and west walls); "four towers" in the text above is now six. The HQ target is the garage. See [BASE_LAYOUT.md](BASE_LAYOUT.md). Older text above that says "HQ", "square" or "24x30 hangar" is superseded.
- 2026-11-04: tower shots fly over base walls and the gate (`BaseDefense.Raycast`: a shot owned by a tower skips Wall/Gate structures). With 2-3 extra wall rings the outer rings swallowed every shot at ants chewing the outermost ring. Other structures (towers, garage) still block. Alternative (not done): raise the tower mount.
- 2026-11-04: inner garage guard towers removed (10 wall towers left); tower range floor BaseTowers.MinCoverRange = 110 m so wall towers cover the garage. Older saves with 14 tower entries ignore the extras. Compiled offline, not play-tested.
- 2026-11-07: tower guns no longer target ants whose line crosses the hangar (`WeaponController.BlockedByHangar`, non-truck weapons); not play-tested.
- 2026-11-08: base tower gun tab: price now FullPrice (twin/quad were sold at the upgrade delta), list sorted by FullPrice, cards show real per-shot damage (all barrels), range and rate with the crew bonus, locked cache guns blocked in UI and `TrySetTowerGun`; `Tower.Dps` counts barrels.
