# Base services vs. enemies in the base

**Status:** 2026-10-17: ants inside the walls (`BaseDefense.Invaded`) now block ONLY healing the truck. Compiled via Unity CLI; not play-tested.

## Rules
| Service | With ants inside | Where |
|---|---|---|
| Truck repair (HP restore) | **Blocked** | `BaseController.Update` (`inside && !invaded` -> `WorldActions.Repair`) |
| Unload biomass | Works (was blocked). **Instant, every frame while inside** (not only on entry) | `arrived = inside`, `BaseController.UnloadTruck` |
| Ammo pack refill | Works (was blocked, rode on `arrived`) | `BaseController.Update` |
| Refuel | Works (never blocked) | `FuelStation` |
| Garage / hangar (open, buy, install) | Works (never blocked) | `Truck.InGarage` |
| Ammo packs / weapon purchases | Works | `WorldActions.TryBuy*` |
| Slot machine | Works (never blocked) | `SlotMachine` |
| Hidden-truck delivery | Works (was blocked) | `HiddenTruckSystem` |
| Base structure repair/rebuild (garage "База" tab) | Works (was blocked) | `WorldActions.TryRepairBase`, `GarageUI.RefreshBase` |
| Saving | Not tied to the base state | - |
| Gate | **Unchanged**: locked from inside while ants are inside or within 45 m; trucks outside still open it | `BaseController.RefreshEnemiesNearGate` |

HUD: with ants inside and a damaged truck in the base, the hint reads "Враги на базе — ремонт недоступен" (red); at full HP nothing special is shown.

## Decisions and deviations
| Decision | Why |
|---|---|
| Base-structure repair (walls/gate/towers, costs biomass) stays allowed | It is a purchase from storage, not healing; the request was "only healing". Ambiguous: could be read as healing of the base. Revert by restoring `defense.Invaded` in `TryRepairBase` and `GarageUI`. |
| Gate lock left as is | It is gate logic, not a service; no conflict found. Side effect: a truck inside with ants inside cannot open the gate with E (pre-existing design). |
| `AtBase` is true whenever inside the walls | Unload/ammo now ride on it; only the repair line checks `Invaded`. |

## Instant unload (2026-10-17)
The only player-carried loot is the bed cargo (`TruckCargo`, biomass from orbs). Entering the base already emptied it; now `UnloadTruck` runs every frame while the truck is inside, so orbs picked up in the base go straight to `Storage` (bed never fills there). Feedback: existing toast "+N биомассы на склад" + unload sound. XP orbs are untouched. `GameManager.OnUnloaded` saves at most once a second, since orbs arrive one by one.
Not applicable (no player loot): village loot is ants' supply (`AnthillSystem.Villages.cs`); thief-stolen goods are taken out of the bed and carried by ants, they are not returned.

## Known gaps
- Instant unload tested in Play Mode with `Cargo.Add(7)` inside the base (cargo 0, storage +7 next frame); real orb pickup in the base and the toast spam during a dense orb stream not watched.
- Not play-tested; the "Враги на базе" hint only shows in the HUD hint line, which a higher-priority hint (gate, slot machine, garage) can cover.
- Allowing unload/ammo under attack makes the base safer to retreat to; balance untested.

## Implementation log
- 2026-10-17: instant unload while inside the base (`UnloadTruck` per frame, save throttled to 1/s).
- 2026-10-17: audit and change described above.
