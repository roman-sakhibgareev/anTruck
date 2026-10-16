# Base services vs. enemies in the base

**Status:** 2026-10-17: ants inside the walls (`BaseDefense.Invaded`) now block ONLY healing the truck. Compiled via Unity CLI; not play-tested.

## Rules
| Service | With ants inside | Where |
|---|---|---|
| Truck repair (HP restore) | **Blocked** | `BaseController.Update` (`inside && !invaded` -> `WorldActions.Repair`) |
| Unload biomass | Works (was blocked) | `arrived = inside`, `OnTruckEntered` |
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

## Known gaps
- Not play-tested; the "Враги на базе" hint only shows in the HUD hint line, which a higher-priority hint (gate, slot machine, garage) can cover.
- Allowing unload/ammo under attack makes the base safer to retreat to; balance untested.

## Implementation log
- 2026-10-17: audit and change described above.
