# Garage weapons: inventory, direct twin purchase, quiet preview

**Status:** built, compiles. Death/ownership rules play-tested via eval (buy, kill, save round trip); garage list wording and death screen text not looked at on screen.

## Where the code is
- `TruckLoadout.cs` - weapon inventory (`WeaponOwned`, `WeaponSpare`, `AddWeaponStock`, `EnsureStock`), saved via `SyncState`/`Restore`.
- `GameState.cs` `TruckState.weaponStockIds / weaponStockCounts` (null in old saves).
- `Core/GaragePricing.cs`: weapon/part quotes, ancestor selection and repair/engine/trailer tier sums. Existing WorldActions quote methods forward to it; WorldActions.TryPurchasePart remains the purchase path.
- `GarageView.cs` - deal label, row price, "(есть: N)" suffix.
- `WeaponController.Update` - returns early (no target, no fire) while `TruckLoadout.Previewing`.

## Rules
- Owned count per weapon part (installed + in storage). Removing or replacing a weapon keeps it owned.
- Putting a weapon on a mount: free if a spare copy exists (owned > on mounts), otherwise buy a new copy at its price.
- Weapon tiers charge the sum of their incremental prices. An upgrade credits and consumes the highest ancestor available on that mount or in storage; skipped tiers are still paid. Buying x1 -> x2 -> x4 and buying x4 directly have the same total cost. Weapons installed on other mounts are not consumed.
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

## Pricing boundary

- **Entry points:** Core/GaragePricing.cs owns WeaponCost (both overloads), WeaponUpgradeBase (internal), PartCost, SkippedTiers, RepairLevelsPrice, EngineStagePrice/EngineStagesPrice and TrailerPrice/TrailersPrice. WorldActions retains its existing public method signatures as forwarding methods. TryPurchasePart uses the same ancestor selection through its retained private wrapper.
- **Owned state:** none directly. Callers supply a TruckLoadout/TruckPart/mount or owned/target indices. Pricing still reads SkillInfo repair prices, EngineConfig stage prices, TruckTrailers prices, and committed loadout/catalog/stock/parked-truck information through existing APIs. Those dependencies include component lookups/caches; this is not a fully pure pricing model.
- **Transaction boundary:** WorldActions still validates the player/truck, checks fit/unlocks, spends storage, consumes stock/ancestor or parked guns, installs/refills parts and saves. GaragePricing does not spend, install, transfer guns or save. Entity registration, damage and base purchases are unchanged.
- **Focused check:** exact source reconstruction verifies no change outside the replaced quote blocks, original quote bodies are preserved (only helper accessibility changes), public facade signatures and original meta remain identical, then compile and query new console errors. On 2026-11-16, 800 original-to-facade comparisons covered repair, engine and trailer quotes with negative/boundary/skipped/out-of-range indices. Loadout/weapon quote and purchase behavior was not live-tested; future changes to those rules need focused isolated cases under [current test rules](AGENT_WORKFLOW.md#workflow-rules), never player saves.

## Implementation log
- 2026-11-16: Separated quote rules into GaragePricing with the public WorldActions facade unchanged; transactions stayed in place. Exact source/API/meta checks, 800 tier-price comparisons, compilation and incremental console checks passed. No scene objects, purchases, Play Mode or save access.
- 2026-11-15: `WorldActions.WeaponCost` / `WeaponUpgradeBase` now credit any available ancestor, and `TryPurchasePart` consumes that same part (including x1 when skipping x2). Compiled; isolated Editor checks passed for sequential/direct totals, skipped tiers, storage, and guns on other mounts. No Play Mode purchase/save test.
- 2026-10-17: death keeps storage, loses installed weapons; counts in garage; RestoreTruck stock fix; death summary lines.
- 2026-10-17: items 1, 12, 16 of the garage list implemented.
- 2026-10-28: garage option list shows as many rows as fit the screen (up to 16, scrollbar follows), twin variants indented 34 px more, details text 22 pt.
