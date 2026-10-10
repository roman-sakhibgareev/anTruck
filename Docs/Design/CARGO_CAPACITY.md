# Cargo (biomass) capacity

**Status:** Built, not play-tested. Base 80; cargo parts reach 120 / 180 / 260.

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
