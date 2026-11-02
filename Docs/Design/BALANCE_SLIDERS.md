# Balance sliders (F1 debug, "Баланс" tab)

Status: built 2026-11-02, compiles, not play-tested.

User request: a debug submenu "balance" with sliders that raise/lower the ants' overall anger and all prices, except the starting 50/60 bio prices.

## Where
- `Assets/Scripts/Game/Core/Balance.cs`: `Balance.Anger`, `Balance.Prices` (0.25..3, default 1, slider snaps to 0.05), `Balance.Price(base)`, `PriceList` (indexer over base prices).
- UI: `DebugOverlay.AddSlider` (uGUI Slider built in code; the label cell resets to x1), tab "Баланс" in `BuildButtons`. Values are in `DebugPresets` (reset + 3 slots).
- Anger: `AnthillSystem.Director.Pressure` (x `Balance.Anger` next to `DirAnger`) and `Difficulty.AngerMul` (ring wake-up / map fill growth, also Hardcore).
- Prices: each source returns the scaled price, so labels, affordability and the actual charge agree:
  `TruckPart.price`, `BaseDefenseSettings` tower/wall tier `price`, `TruckWeapons.MountSet.price` (now properties over a serialized `basePrice`, `[FormerlySerializedAs("price")]`), `BaseUpgrades` (layers, thorns, paints, lamps, minefield, mine rearm, command center, warhead), `EngineConfig` swap/stage prices, `SkillInfo.Price` / `RepairPrice`, `TruckTrailers.Prices` / `HeavyPrice` / `ArmorPrice`, base repair/rebuild (`BaseDefense` x `Balance.Prices`).

## Decisions
| Topic | Decision |
|---|---|
| Kept fixed | base price 0 or 50-60 (slot machine, engine stage 1, armor_light, fuel_t1, magnet_t1, spas12, cargo_large, wheels_reinforced) and ammo (`AmmoInfo.Price`), same rule as PRICE_CUT.md |
| Rounding | nearest 5, under 40 nearest 1, at least 1 (as the price cut) |
| Anger | one multiplier on Director pressure (clamped 0..1, so above ~x2 it saturates) and on anger growth |
| Persistence | not in the save; debug presets only. Release builds: F1 is DevMode-only, so always x1 |

## Known gaps
- Anger above the point where pressure hits 1 does nothing more for the Director (raid timers on Hardcore still follow `AngerMul`).
- Not play-tested.

## Implementation log
- 2026-11-02: built.
