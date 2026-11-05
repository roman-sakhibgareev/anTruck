# Secret vehicles (Killdozer, BMP-2)

**Status:** written 2026-11-05; compiles (offline Roslyn check), NOT play-tested.

The two finds at the secret sites (`SECRET_SITES.md`) are drivable. Walk/drive up (11 m), press **E**: the chassis is unlocked for good (`BaseState.unlockedTrucks`), the truck switches to it on the spot with a full tank, the parked model goes away. From then on it is in the garage chassis list (hidden from the list until found).

## Where the code is
- `Truck/TruckSpecs.cs`: `TruckSpecs.Secret[]` (own array, so hidden-truck sites/placer/builders that loop `All` are untouched), `Get()` searches both, `Listed(baseController)` = All + unlocked secrets (garage). New `TruckSpec` fields `secret`, `tracked`, `trackWidth`.
- `Map/Secret/SecretVehicles.cs`: `SecretVehicles.AppendVariants` (called from `TruckChassis.Awake`) builds the chassis variants at runtime from the SecretKit models (body boxes, 4 wheel colliders under the belts, hull) - no scene rebuild. `SecretVehicle` = the parked, boardable prop (E, HUD hint, hides itself when the id is unlocked, so new game/load just work).
- `SecretSites.Boardable` wraps the two hero props; `GameManager.ProcessActions` tries `SecretVehicle.TryBoard` first; `GameUI.HintText` shows the hint.
- Tracks: `TruckSpec.tracked` -> `TruckStats.SetChassisTire(TireProfile.Crawler)` (physics) + `TireVisuals.ForceTier(6, trackWidth)` (procedural animated belts); the model's flat `*_Track_*` meshes are hidden. Same system as the tier 6 part, see `TRACKED_WHEELS.md`.
- Weapons: `TruckPlatforms.Bed/PointsOf` special roof decks, 2 mounts each (main + ring). Killdozer: main on the low central cab roof, ring on the tall rear tower. BMP-2: main behind the turret, ring over it.

## Decisions
| Decision | Value |
|---|---|
| Unlock | boarding at the site (no towing); death resets to GAZ-AA like any chassis, the vehicle stays unlocked |
| Fuel | `Fuel.Fill()` on boarding (Killdozer 600 L, BMP-2 460 L) |
| Boarding outside the base/garage | allowed on purpose (garage swap rule is base-only) |
| Stats | Killdozer: 24 t, 320 hp, +400% health; BMP-2: 14.3 t, 300 hp, +250% health; both +30% grip; crawler top speed = spec x 0.9 |

## Known gaps
- Not play-tested: check model orientation/pivot, track belt size vs the model, collider fit, weapon mount heights, camera height on the 7 m Killdozer, armor plate scaling (scaled from the GAZ-AA box).
- Blade/ripper/turret/gun of the models are static (no dozer ram bonus, BMP turret does not turn).
- Not in hidden-truck towing (they are not towable sites); wreck/lights markers absent (code is null-safe? unverified).

## Models
- 2026-11-05 detail pass in Blender (same part names, markers, materials; the original FBX files are in git history). The pass added geometry only, so pivots and orientation are unchanged. Bounds grew: Killdozer 5.7 x 7 x 9.2 m (blade lip and wings), BMP-2 3.6 wide (side skirts). Colliders and specs were widened to match.
- The generator script (`blenderStuff/Vehicles/scripts/special_vehicles.py`) is not in this repo, so the detail was added on top of the imported FBX; regenerating from that script would lose it.

## Implementation log
- 2026-11-05: first version (specs, runtime variants, boarding, crawler tracks, garage listing).
