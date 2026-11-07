# Cargo (biomass) capacity

**Status:** Built, not play-tested. Capacity = bio carried free; only the overload above it weighs the truck (10 kg/unit, capped at 150 units). Base 80, stacked tiers 130 / 280 / 580.

## Where the code is
- `TruckDefinition.capacity` (code default + `Assets/Prototype/TruckDefinition.asset`) = 80.
- `PrototypeSceneBuilder` part catalog: `cargo_basic` (80), `cargo_large` (+40 = 120), `cargo_huge` (+100 = 180), `cargo_giant` (+180 = 260).

## Decisions and deviations
| Decision | Why |
|---|---|
| New third upgrade part `cargo_giant` (300, "Огромный кузов") | Request listed 80-120-180-260 = default + 3 upgrades; only 2 existed. Price 300 is a guess. |
| Flat modifiers retuned to deltas from 80 | Totals match the request before chassis `%` bonuses. |

## Known gaps
- Chassis `capacityBonus` (percent) multiplies these totals, so real capacity is higher on bigger trucks.
- Unbalanced; existing saves with `cargo_huge` equipped drop from 200 to 180.

## Process notes
- Rebuild the scene / part catalog (PrototypeSceneBuilder) for the new part to appear.

## Implementation log
- 2026-10-11: base 50 -> 80, tiers retuned, `cargo_giant` added.
- 2026-10-18: **tiers now stack** (cargo and armor, `TruckPart.Stacks`, `TruckLoadout.StackedModifiers`): a tier's modifiers are an increment added to all lower tiers of the slot. Inspector-tuned asset increments: +50 / +150 / +300 (`cargo_giant` 180 -> 300, the "level 3" the user named). Totals: 80 -> 130 -> 280 -> 580. Armor: light +50% HP, heavy +100% HP more and -10% speed: totals +50% / +150% HP (250 with the stock 100), speed -10% at heavy. Old saves store the installed part id, so an owned tier N loads with the cumulative value (cargo_giant owners: 260 -> 580, heavy armor: +100% -> +150% HP). Tested in Play Mode (buy each tier, `Restore`). Garage row summary shows "+increment (всего X); складывается с нижними". **Not changed:** fuel tanks (multipliers x1.4/1.9/2.5 are already absolute totals, one tier at a time) and tires (a ladder with `mastery`, different pattern). The `PrototypeSceneBuilder` seed numbers (40/100/180->300) differ from the assets and only apply to a fresh asset folder.
- 2026-10-22: garage cargo page greyed out (no carry limit since 601230d): button disabled, hotspot removed, `Capacity` left the stat comparison, purchase refused in `WorldActions`. Data and ids kept. See GARAGE_EQUIPMENT.md.
- 2026-10-22: cargo weight capped: only biomass up to the Capacity stat weighs the truck (`TruckCargo.WeighedAmount`, 10 kg/unit, so 800 kg at base 80); the rest is weightless. Fixes the unbounded slowdown after the carry limit was removed.
- 2026-10-31: **cargo back on sale, meaning inverted.** The 10-22 rule made a bigger bed heavier. Now bio up to Capacity rides free and only the overload weighs the truck: `WeighedAmount = clamp(Amount - Capacity, 0, maxOverloadUnits=150)` (max +1.5 t). Still no carry limit (`IsFull` stays false, orbs always picked up). Garage page/button/hotspot back, `Capacity` back in the stat comparison, place subtitle explains the overload; HUD shows "ПЕРЕГРУЗ" over capacity; `BioCapacity` card re-enabled. Tiers bought skipping lower ones pay for them too (`WorldActions.PartCost`, see GARAGE_EQUIPMENT.md). Untested.
- 2026-11-07: overload is now a fixed penalty, not mass (user: 446 carried over a 142 limit and the truck would not climb). Over capacity the engine torque is x0.85 (`TruckCargo.overloadTorque` -> `CarController.overloadTorque`, applied in the drivetrain step and the predictor); `TruckCargo.Mass` is 0, so `maxOverloadUnits` / `kgPerUnit` no longer matter. Compiles; not play-tested.
- 2026-11-07: base unload lag (user report): the unload ran a full `Save()` on the arrival frame. It is now deferred 6 s after the first unload of a burst (`GameManager.TickUnloadSave`). Cause not profiled; if the lag remains it is something else in `BaseController.UnloadTruck`/`OnUnloaded`. Not play-tested.
