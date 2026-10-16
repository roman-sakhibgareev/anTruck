# Garage weapons: inventory, direct twin purchase, quiet preview

**Status:** built, compiles (`recompile_status` up_to_date). Not play-tested in the garage.

## Where the code is
- `TruckLoadout.cs` - weapon inventory (`WeaponOwned`, `WeaponSpare`, `AddWeaponStock`, `EnsureStock`), saved via `SyncState`/`Restore`.
- `GameState.cs` `TruckState.weaponStockIds / weaponStockCounts` (null in old saves).
- `WorldActions.WeaponCost` + `TryPurchasePart` - the single purchase path.
- `GarageView.cs` - deal label, row price, "(есть: N)" suffix.
- `WeaponController.Update` - returns early (no target, no fire) while `TruckLoadout.Previewing`.

## Rules
- Owned count per weapon part (installed + in storage). Removing or replacing a weapon keeps it owned.
- Putting a weapon on a mount: free if a spare copy exists (owned > on mounts), otherwise buy a new copy at its price.
- Twin (double): price shown = twin price + single price, unless a single is at hand (on that mount or spare), which is then used up. So a double can be bought straight away.
- More mounts + want 2x SPAS: second one is bought at the SPAS price, then both stay owned.

## Decisions and deviations
| Choice | Why |
|---|---|
| Stock stored as parallel arrays in `TruckState` | JsonUtility has no dictionaries; old saves just lack the fields |
| Old saves: stock = what is installed (`EnsureStock`) | Backward compatible; weapons already taken off before this change are lost |
| Twin consumes its single | A double is "single + upgrade"; otherwise buying doubles would also add a free single |
| Preview suppression via `GetComponentInParent<TruckLoadout>().Previewing` | Smallest change; also stops fire while any garage preview is active |

## Known gaps
- No selling/refund; the garage list does not show a separate "storage" section, only the count suffix.
- Replacing a double does not break it back into a single.
- Not play-tested; no check of save/load round trip beyond compile.

## Process notes
- No scene rebuild needed.

## Implementation log
- 2026-10-17: items 1, 12, 16 of the garage list implemented.
