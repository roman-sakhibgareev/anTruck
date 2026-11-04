# Tires (garage Wheels slot)

**Status:** built and compiled 2026-10-11; ladder, garage card, placeholder visuals and the physics hooks work in a Play Mode smoke test (tier 5 installs, fuel +12%, no errors). Balance and the look of the placeholders are untested by a human.

## Idea
The whole map is soft ground, so every tire is an off-road tire. Instead of flat "+X% speed" parts the Wheels slot is a ladder of five tiers. Each tier has `mastery` (0..1): how much of the soft-ground penalty it removes. Surface grip and rolling resistance are pulled toward the road's by that share, so a field at 0.52 grip becomes ~0.76 at mastery 0.5 and ~1.0 at 1.0. Each tier also adds a perk, and the top tier (chains) has real costs.

| Tier | id | Name | Price | mastery | Perk | Cost |
|---|---|---|---|---|---|---|
| 1 | wheels_basic | Базовые колёса | 0 | 0 | — | default |
| 2 | wheels_reinforced | Усиленные колёса | 60 | 0.25 | slow resist 25% | — |
| 3 | wheels_offroad | Внедорожные колёса | 140 | 0.5 | slides recover x1.5, slow resist 25% | fuel +4%, +10 kg/wheel |
| 4 | wheels_mud | Грязевые колёса | 260 | 0.75 | wet grip loss -70%, slow resist 50%, recovery x1.5 | fuel +8%, +25 kg |
| 5 | wheels_chains | Колёса в цепях | 480 | 1.0 | wet -90%, slow resist 80%, recovery x2 | road speed -10%, fuel +12%, +45 kg |

## Where the code is
- `Truck/TruckPart.cs`: `TireProfile` (tier, mastery, slowResist, wetKeep, easeMul, fuelMul, roadSpeedMul, massAdd) on `TruckPart.tire`; garage texts `Summary()` / `Details()`.
- `Truck/TruckLoadout.cs` `Install` -> `TruckStats.SetTire` -> `CarController.SetTire`. Works for garage preview too (same Install path).
- `TruckStats.FuelBurnMultiplier` includes `Tire.fuelMul`; `TruckEntity.ApplySlow` blends the slow toward 1 by `slowResist`.
- `DriveTuning.GripOf(surface, tire)` / `RollOf(surface, tire)`; `CarController.ApplyFriction`, `ApplyResistance`, road top speed in `FixedUpdate`.
- `UI/GarageView.cs`: Wheels summary line and a tire block under the stats.
- `Truck/TireVisuals.cs` (added by `TruckVisuals.Apply`): placeholder lugs from tier 3, chain links at tier 5.
- `Editor/PrototypeSceneBuilder.cs` `TirePart(...)`: seeds the five assets.
- Blender: row 11 in `Docs/Blender/REQUESTS.md`, brief `Docs/Blender/TIRES_BRIEF.md`.

## Decisions and deviations
| Decision | Why |
|---|---|
| Ladder of off-road tires, not road/mud specialisation (my first plan) | User: all terrain is almost the same offroad; wants better and better tires ending in chains. |
| Flat Speed/Grip modifiers removed from wheel parts | They were boring and hid the tradeoffs; the Speed/Grip stats no longer change with tires. |
| `TirePart` re-seeds name, price, profile on every scene rebuild (other parts keep inspector edits) | The ladder is design data. Old assets were patched in place by the rebuild; tune values in `PrototypeSceneBuilder` or the asset, but the rebuild overwrites the asset. |
| Old ids kept; prices of reinforced/offroad raised 40/120 -> 60/140 | Saves still load; 5 tiers need a spread. |
| `upgradeOf` not used for tires | It is weapon-only gating in the garage (`GarageView`, `WorldActions`); any tier can be bought directly. |
| Chain cost is road speed -10% (only while the rear wheels are on Road) | Matches "chains hammer asphalt" without needing a road-damage system. |

## Known gaps
- Numbers are first guesses, never balanced in play. Only the stock tire and chains were smoke-tested.
- Placeholder visuals never looked at in the garage or in motion; wheel sizes on the 6-wheel trucks use the rear collider radius.
- Chains do not leave a different track mark (`TyreTracks` unchanged).
- Mastery only matters off-road; the test polygon is all Road so the soft-ground effect itself (field/grass) was not driven.
- Old saves keep their part ids; a save that held reinforced/offroad now gets the new profile (no stat bonus).

## Process notes
- Run `Tools > Truck Prototype > Build Scene` once so the two new part assets and the catalog exist (done 2026-10-11 here).
- Blender tire kit open (row 11); replace `TireVisuals` placeholders when delivered.

## Implementation log
- 2026-10-11: ladder, profile hooks, garage card, placeholder visuals, Blender request. Stability fix in the same piece of work: see `DRIVING.md`.
- 2026-10-28: tier 6 (tank tracks) added on top of the ladder: see `TRACKED_WHEELS.md`.
- 2026-11-04: tracks came out pitch black: SetColor/SetColor-on-block converted the multiply factors to linear and the texture was read as sRGB. Now SetVector + linear texture. Compiled offline, not seen in the editor.
- 2026-11-05: friend build v0.2.8 showed BLACK tracks. Probable cause (not verified in a player): the runtime-only transparent+instanced Unlit material lost its shader variants in the build (same trap as blood, see BloodMaterials). Fix: `Resources/Fx/TyreTrack.mat` (made by `Editor/FxMaterials.cs`) is the template for the track and blood-cloud materials. Needs a rebuild to confirm.
