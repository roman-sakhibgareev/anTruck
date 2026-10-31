# Garage weapons: inventory, direct twin purchase, quiet preview

**Status:** built, compiles. Death/ownership rules play-tested via eval (buy, kill, save round trip); garage list wording and death screen text not looked at on screen.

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

## Truck death vs weapons
| Event | Weapons | Rest of truck |
|---|---|---|
| Truck dies | Installed weapons (all mounts) are lost. Storage (owned, not on a mount) stays, saved. | Cards, upgrades, level, chassis (back to GAZ_AA) reset as before |
| Respawn | A 12.7 mm goes on mount 0: the stored one if owned, else a free one (owned count becomes 1) | Fresh truck |
| Base lost (`OnBaseLost`) | Everything gone: `SaveSystem.Delete()` wipes the slot, storage included | Applies instead of the death rules, game over |
Example: 12.7 -> buy SPAS -> buy 20 mm. Die with the 20 mm on: 12.7 and SPAS stay in storage, 20 mm is gone, truck restarts with the 12.7.
Death screen lists "Оружие на машине" (lost) and "Оружие на складе" (kept). Garage rows show "(установлено: N, на складе: M)"; installed + stored = owned.

## Decisions and deviations
| Choice | Why |
|---|---|
| Stock stored as parallel arrays in `TruckState` | JsonUtility has no dictionaries; old saves just lack the fields |
| Old saves: stock = what is installed (`EnsureStock`) | Backward compatible; weapons already taken off before this change are lost |
| Twin consumes its single | A double is "single + upgrade"; otherwise buying doubles would also add a free single |
| Preview suppression via `GetComponentInParent<TruckLoadout>().Previewing` | Smallest change; also stops fire while any garage preview is active |

| Death: `TruckLoadout.LoseInstalledWeapons` before `ResetToDefaults` | Installed copies are subtracted from the owned count; the default 12.7 is re-owned by `EnsureStock` at the end of `ResetToDefaults` |
| `EnsureStock` public, called in `TryPurchasePart` | A fresh truck's starting 12.7 was not in the stock until a save/load, so replacing it would have lost it |
| Fix in `GameManager.RestoreTruck`: stock arrays read before `Chassis.Select` | Select refits mounts and rewrote the state's stock, so storage vanished on every load (bug from the first garage-weapons change) |

## Known gaps
- No selling/refund; the garage list does not show a separate "storage" section, only the count suffix.
- Replacing a double does not break it back into a single.
- Rules above verified in Play Mode with a debug kill; not tried with twins, several mounts or a chassis change.
- A twin lost at death loses only the twin (its single was used up when it was bought).

## Process notes
- No scene rebuild needed.

## Implementation log
- 2026-10-17: death keeps storage, loses installed weapons; counts in garage; RestoreTruck stock fix; death summary lines.
- 2026-10-17: items 1, 12, 16 of the garage list implemented.
- 2026-10-28: garage option list shows as many rows as fit the screen (up to 16, scrollbar follows), twin variants indented 34 px more, details text 22 pt.
