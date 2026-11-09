# Hidden trucks: where they stand

**Status:** built; compiles; checked in Play Mode over ~12 new games (placement, save/load round trip, two screenshots). Balance and long drives to the far spots not tested.

## Answer to "random or fixed?"
Before this change: **fixed**. `HiddenTruckBuilder` placed them once at scene-build time with a hard-coded seed (51423), so every new game and every save had the same seven spots. Now: **rolled per new game**, saved per slot.

## Where the code is
- `Assets/Scripts/Game/Base/HiddenTruckPlacer.cs`: search, validation, `HiddenTruckSave`.
- `HiddenTruckSystem.Arrange(saved)` / `CaptureSpots()`; `HiddenTruckSite.Yaw` / `PlacementNote`.
- `GameManager.StartGame` calls `Arrange` (new game: re-saves right after, because the first save runs before spots exist); `CreateSaveData` writes `SaveData.hiddenTrucks` (no save-version bump: JsonUtility ignores/defaults the field).
- Debug (F1, Truck group): stepper "Скрытый i: id (x,z) distance, phase", button "→ к скрытому грузовику", button "Скрытые грузовики → лог" (position, yaw, cover, and why the spot was accepted). `DebugOptions.HiddenTruckLabel` / `LogHiddenTrucks`.

## Rules
Seed = `GameManager.Seed ^ 0x517A3D`; the result is stored as (id, x, z, yaw) and restored on load (old saves without it roll once from their seed). Truck count and chassis list unchanged. Distance bands kept from the old layout (index 1 ≈ 450 m ... biggest ≈ 2700 m, ±120..., widening with attempts) so the biggest still hides farthest.

A spot is found by: random point in the band → cheap rejects → nearest wall/trunk via 16 horizontal rays (layer `MapLayers.Scenery`) → truck parked **parallel to that surface**, `WallGap` 1.6 m from it, nose direction random of the two, other as fallback → validation.

Rejection criteria (all must hold):
| Check | Rule |
|---|---|
| Map / base | inside map minus 140 m; ≥ 300 m from base |
| Ant land | ≥ 70 m from any living hill; ≥ townRadius + 40 m from any living colony centre |
| Spacing | ≥ 300 m between hidden trucks |
| Slope | terrain steepness ≤ 6° on a 3x3 grid under the footprint; corner height spread ≤ 0.45 m; site is tilted to the ground normal (so ≤ ~6° tilt, measured 0–1.5°) |
| Ground | no road or crop field (wheat/sunflower alphamap) > 0.12 anywhere on the grid |
| Clipping | `CheckBox` of truck + 0.9 m margin on layer Scenery must be empty (room for the tarp) |
| Cover | strict: ≥ 2 rays hit scenery within 8 m and ≥ 4 within 18 m; "wild" hunt (half the trucks that don't need a village): ≥ 1 / ≥ 2; relaxed pass (after 2500 attempts): ≥ 1 near |
| Reachable | `BoxCast` 14 m ahead of the nose is clear and the point 17 m ahead has no scenery within 3 m |
Junk/Shed covers prefer village spots (strict pass requires a village within radius + 60 m). If nothing is found the site keeps its scene position and logs a warning (never seen).

## Decisions and deviations
| Decision | Why |
|---|---|
| Placement at runtime, not in the scene builder | scene builder is once per build; per-game randomness needs runtime. Scene sites now only provide the models and a fallback position. |
| Cover = any solid on layer 30 (trees, houses, fences, haystacks, rocks) | scenery is baked into combined chunk meshes, so tree/house identity is lost at runtime; rays + normals are what is available. |
| Covers (Hay/Junk/Shed/Brush/CamoNet/Tent) stay as baked | prefabs are in the scene, not loadable at runtime. Mismatch possible (e.g. Hay cover in a forest). |
| Persist (x, z, yaw), recompute y/tilt from terrain | ant state differs between a new game and a load, so re-rolling on load would move the trucks. |
| Distances kept per truck rank | progression: small trucks easier. Angle fully random. |
| Fields rejected | first test put a truck on a wheat field "covered" by haystacks. |

## Known gaps
- Reachability is a local check (free corridor ahead of the nose), not a path search from the base; a spot enclosed by distant walls/water is conceivable. No water exists on the map as far as the code shows.
- Almost all strict spots end up in villages (houses are the main solid scenery); wild spots (tree groups) are 1–3 of 7 per game, and loose (a lone tree can pass the wild thresholds).
- Hidden (tarped) trucks only seen in screenshots after reveal; the old Hay/Tent cover vs surroundings mismatch is unaddressed.
- Candidate search is up to 5000 attempts per truck; a whole `NewGame` takes ~1.3 s in the editor (placement is a part of it).

## Process notes
No scene rebuild needed. Files left out of the commit: the many unrelated modified assets from parallel sessions.

## Implementation log
- 2026-10-17: runtime placer, save field, F1 debug entries, this doc.
- 2026-10-28: towed truck wheels roll by distance travelled (HiddenTruckSystem.SpinWheels). Uncompiled.
- 2026-11-02: about half the trucks (PoiChance 0.5) hide in a POI (town/sanatorium/factory/institute, not villages): one truck per POI, the POI whose base distance is closest to the truck's wanted distance (within 900 m); 1500 tries inside the POI radius against buildings/fences, then the ordinary search. New games only (saves keep their spots). F1 placement note shows the POI. Compiles; not play-tested.
- 2026-11-04: towed truck now lays tyre tracks (SpinWheels stamps a segment under each rolling wheel). Compiled offline, not play-tested.
- 2026-11-07: wild trucks can be driven: with a revealed truck within 11 m (`HiddenTruckSystem.boardRange`) **Q** (`TruckActions.Board`) climbs in, same rules as the secret vehicles (chassis unlocked for good, full tank, the old truck stays parked there and E climbs back in via `SecretVehicle.LeaveBehind`, the wild model goes away). Towing with E is unchanged and still delivers/unlocks; the hint shows both. Help page updated. Not compiled or play-tested; the left-behind truck is not saved (as for the secret vehicles).
- 2026-11-08: x3 spots: every truck type has 2 extra copies (`HiddenTruckSystem.ExtraCopies`, clones of the scene site, `HiddenTruckSite.copy`), always inside a POI (nearest POIs first, may share a POI at 70 m spacing, never the open map; no spot = `Unplaced`, stays off). Saved with `HiddenTruckSave.copy` (old saves: copies re-rolled from the seed). Copies are back under cover on every load; the scene site (copy 0) stays gone once owned. Towing or boarding an already-owned type pays 400 bio (`SpareBio`). Play-tested placement only (21 sites, all 14 extras in POIs; towing/bio payout not tried).
- 2026-11-08: extra POI copies switched off (`HiddenTruckSystem.ExtraCopies = 0`): the player wants every truck unique, one per map; the copy code stays dormant. Old saves with copy spots just ignore them. Compiled offline, not play-tested.
- 2026-11-10: POI truck spots must be hidden from outside the POI: 16 viewpoints on a ring 35 m outside the radius, a Scenery linecast to the truck centre; at most 7% visible in the first two thirds of the search, 25% after (HiddenTruckPlacer.ExposedFromOutside). Compiles; not play-tested.
