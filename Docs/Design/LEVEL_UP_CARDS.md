# Level-up cards

**Status:** Common tier only. Each card adds 2–5% per level (was a flat +50% test value). No other tiers yet.

## Where the code is
- `Assets/Scripts/Game/TruckStats.cs` — `CardPercents` table / `CardPercent(type)`; used by `RebuildCards` and `PickupRadiusMultiplier`.
- `Assets/Scripts/Game/UpgradeSystem.cs` — card catalog and text; the "+N%" line is generated from the same table.
- `TruckDefinition.cardBonus` / `accuracyCardFactor` removed (old values stay as orphan data in `TruckDefinition.asset`, harmless).

## Decisions and deviations
| Choice | Why |
|---|---|
| Fixed value per stat, not a random 1–5% roll | Card levels are saved as ints per type; a roll would need new save data. Fixed values keep saves compatible and the numbers readable. A roll is the natural way to add tiers later. |
| Range/Damage/FireRate 3%, Health/Turn/Bio/Xp 5%, Speed 2%, Accuracy −4% spread (multiplicative) | Speed also scales motor torque, so it gets the lowest value; damage-type stats sit in the middle; utility stats (turn, pickup radius) can be higher. Untuned. |
| Table lives in code, not on `TruckDefinition` | One value per card type is needed, the single field could not express it. Per-truck overrides can come back if trucks should differ. |

## Known gaps
- Not play-tested; values are a first guess. Existing saves keep their card levels, so a loaded truck with many cards becomes weaker than before.
- Mass added by card visuals (`+N кг`) is unchanged.

## Process notes
- No scene rebuild needed.

## Implementation log
- 2026-10-09: replaced flat +50% test bonuses with the common-tier table above.
