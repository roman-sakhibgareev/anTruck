# Price cut 25% (2026-11-02)

Status: done, compiles, not play-tested.

User request: everything 25% cheaper, except items priced 50-60 bio and ammo.

## Where
- Truck parts: `Assets/Prototype/Parts/*.asset` `price` (weapons, tires, armor, fuel, cargo, magnet, revive, NVG, optics, dozer). `PrototypeSceneBuilder.cs` literals updated too (tires/equipment are re-seeded on rebuild; the weapon ladder is kept equal to the assets).
- Base: `BaseDefenseSettings.asset` tower/wall tier prices, `repairCostPerHp` 0.02 -> 0.015 (repair and rebuild); `BaseUpgrades.cs` layers, thorns, paints, lamps, minefield, mine rearm, command center, warhead.
- Truck: `SkillInfo` skill + repair-level prices (Fire Nova follows Frost Nova), `TruckEngine` Mamont swap + stages 2/3, `TruckPlatforms.SetPrices`, `TruckTrailers` trailer and trailer-armor prices (armor refit sums these).

## Decisions
| Topic | Decision |
|---|---|
| Rounding | x0.75 rounded to the nearest 5 (prices < 40: nearest 1, mine rearm 8 -> 6) |
| Kept | 0, anything 50-60 (slot machine 50, engine stage 1 50, armor_light 50, fuel_t1 50, spas12 60, cargo_large 60, wheels_reinforced 60), ammo belt slots (`AmmoInfo.Price`) |
| Included | Warheads, mine rearm and base repair/rebuild (treated as purchases, not ammo) |

## Implementation log
- 2026-11-02: cut applied (script, one pass).
