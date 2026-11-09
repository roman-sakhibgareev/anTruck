# Garage: equipment page, armor tiers 3-4, hangar refuelling, cargo off sale

**Status:** built 2026-10-22, compiles, tested in Play Mode (see log). Prices are a first guess, not played through.

## What it does
- **"Оснащение" garage page** (new `GarageView.Place.Equipment`, left-panel button + hotspot on the cab roof). Two new part slots, one tier installed per slot, full price per tier (like fuel tanks); buying a tier lower than the installed one is blocked ("Уже стоит уровень выше"):
  - `PartSlot.Magnet`, **orb pickup radius** (bio and XP orbs): `magnet_t1..t4` +15% / +35% / +70% / +140%, 80 / 200 / 450 / 900 bio.
  - `PartSlot.Revive`, **"Второе дыхание" (survive death)**: `revive_t1..t3` = 1 / 2 / 3 charges, 400 / 1400 / 3000 bio. A lethal hit leaves the truck at 100% max health (was 35% until 2026-11-05) with 3 s invulnerability (gold nova, LevelUp sound, toast with the charges left, pulsing gold bubble around the truck).
- (2026-11-01: armor no longer adds HP; tiers give damage reduction + plate durability that breaks off, see ARMOR_PLATES.md. The HP numbers below are history.)
- **Armor tiers 3-4** (armor stacks, `TruckPart.Stacks`): `armor_t3` "Усиленная броня" +150% HP, -5% speed, 400 bio; `armor_t4` "Бронекорпус" +200% HP, -5% speed, 900 bio. Totals: +50% / +150% / +300% / +500% HP, speed 0 / -10% / -15% / -20%. Both use the heavy armor visual.
- **Refuelling in the hangar**: a truck inside the hangar (`TruckEntity.InGarage`) fills up for free at the old station's rate (full tank in `BaseController.refuelSeconds` = 8 s, any tank size); the HUD's existing "Заправка…" hint shows it. The **fuel station is gone** (builder no longer creates it, `FuelStation.cs` deleted).
- **Cargo page greyed out**: no carry limit since commit 601230d. The "Кузов" left-panel button is disabled and muted ("Кузов (не нужен)"), the cargo hotspot is gone, `Capacity` left the garage stat comparison, and `WorldActions.TryPurchasePart` refuses non-default cargo parts. Parts, ids and the `Capacity` stat stay.

## Where the code is
- `Truck/TruckPart.cs`: `PartSlot.Magnet, Revive` (appended), fields `orbRadiusBonus`, `reviveCharges`, `SlotName`.
- `Truck/TruckLoadout.cs`: `Install` sets `TruckStats.OrbRadiusGarageMultiplier = 1 + orbRadiusBonus`; `CommittedReviveCharges` (never a previewed part).
- `TruckStats.cs`: `OrbPickupRadiusMultiplier = card multiplier x garage multiplier` (the card side belongs to the XP/cards rework), read by `Economy/BiomassSystem.cs`.
- `TruckHealth.cs`: `TrySurvive` (in `TakeDamage`, not during a garage preview), `ReviveShielded`, `RefillReviveCharges`, tuning `reviveHealthShare` const 1 / `reviveInvulnSeconds` 3. `Truck/ReviveFx.cs`: feedback.
- `Base/BaseController.cs`: `ServiceInHangar` (refuel + charges refill) every frame for a truck in the hangar.
- `Core/GameState.cs`: `TruckState.reviveCharges` (new save field, old saves 0).
- `UI/GarageView.cs`: `Place.Equipment`, `EquipmentDetails`, `IsEquipment/TierIndex`, cargo greyed out.
- `Editor/PrototypeSceneBuilder.cs`: `EquipmentPart(...)` (re-seeded every rebuild, like tires), `armor_t3/t4` (`Part()`: created once, inspector values kept), station removed.

## Decisions and deviations
| Decision | Why |
|---|---|
| Survive-death charges **refill on every hangar visit**, not once per life | Matches "garage service" (fuel, repair also happen at the base); a per-life charge would be burned once and forgotten. The truck must come home to recharge, so it is not unlimited. |
| Charges are lost with the truck: death resets the loadout to defaults (`revive_none`), and the next hangar refill sets 0 | Same as every other part (roguelite death). |
| Charges come from the **committed** part (`CommittedReviveCharges`) and a save is not spent during a preview | Previewing tier 3 in the hangar must not grant 3 free charges. |
| Equipment = new `PartSlot`s with own fields, not new `StatType`s | One installed tier per slot, preview/save/restore/death reset all come for free; no TruckDefinition base values needed. |
| One "Оснащение" page for both slots | The left panel is almost full (11 places + 6 mount sub-buttons). |
| Orb radius: garage x cards, multiplied | Requested; the cards session owns the card factor (`OrbRadiusCardMultiplier`). |
| Refuel is automatic inside the hangar (no button) | The truck drives through the hangar anyway; same pattern as auto-unload and auto-repair. |
| Revive applies only to damage through `TakeDamage`; `WorldActions.Kill` / debug kill still kills | A forced kill is a forced kill. |
| Fuel station materials (`Fuel*.mat`) and `Assets/Models/Base/FuelStation/` stay on disk | Harmless, unreferenced now; delete later if the model is not reused. |

## Known gaps
- No HUD indicator of the charges left (only the toast when one is used and the garage details). `GameUI` was being edited by another session.
- Prices/values untuned. Magnet IV + cards can make the pickup radius huge.
- Toast/bubble only; ants are not knocked back on a save.
- `Assets/Scenes/SampleScene.unity` must be rebuilt (`Tools/Truck Prototype/Build Scene`) after checkout for the new parts in `PartCatalog.asset` and for the station to disappear; an old scene keeps a GameObject with a missing `FuelStation` script.

## Process notes
- Built in parallel with the XP/cards session, which added `OrbRadiusGarageMultiplier` in `TruckStats.cs`; this work only sets it.
- Tested on a throwaway save slot 2 (deleted afterwards; `save.lastSlot` pref restored to 3). Another session edited a .cs file during the first Play Mode run, so the editor reloaded mid-test and the run was repeated.
- Depends on `TruckStats.OrbRadiusGarageMultiplier` from the XP/cards work (same working tree, committed separately).

## Implementation log
- 2026-10-22: equipment page (magnet 4 tiers, survive death 3 tiers), armor tiers 3-4, hangar refuelling, fuel station removed, cargo page greyed out. Play Mode: scene rebuilt, no `FuelStation` object; hangar refuel 4 -> 26 L in ~3 s (full 40 L in about 8 s); `cargo_large` purchase refused; armor HP 100 -> 150 -> 250 -> 400 -> 600, speed -15% / -20%; magnet IV orb multiplier 1 -> 2.4; revive II: 2 charges after a frame in the hangar, on the test polygon a lethal hit leaves 210/600 HP and charges 1, a hit during the shield does nothing, the next lethal hit uses the last charge, the third one kills; death resets the slots to `revive_none` / magnet x1. Toast and gold bubble seen in a capture; garage "Оснащение" page and greyed "Кузов (не нужен)" button fit the left panel.
- 2026-10-22: lower equipment tiers show "ниже" and cargo tiers "не нужен" instead of a price.
- 2026-10-31: skip-tier buying for every ladder, like engine stages: buying tier N above the installed one pays all skipped tiers too (`WorldActions.PartCost` / `SkippedTiers`: wheels, armor, cargo, fuel, magnet, revive, NVG, optics; catalog order = tier order). Lower non-equipment tiers still cost their own price. Trailer 2 without trailer 1 buys both (`TrailersPrice`, `TryBuyTrailer(pid, target)`); `TryUpgradeRepair(pid, target)` sums levels (UI still offers only the next level). Buy button shows "(с N пред. ур.)". Cargo page back (CARGO_CAPACITY.md). Base ladders (walls, thorns, lamps, layers) untouched: the UI only offers the next step there. Untested.

- 2026-10-28: late-game price pass after a player with 17k kills / 80 min bought everything. Part, tire, tower/wall tier, skill, engine-stage/swap and trailer prices scaled by tier: <100 x1, 100-399 x1.5, 400-999 x2, 1000-2999 x3, >=3000 x4 (rounded to 50). Ammo slots, paints, mount sets (baked in chassis prefabs) and Command Center prices unchanged. Not yet playtested.
- 2026-10-28: second wind is consumable: `TryPurchasePart` grants the tier charges once (upgrade grants the difference, `TruckHealth.GrantReviveCharges`); the hangar no longer refills (`RefillReviveCharges` removed). Garage text shows charges left. Not play-tested.
- 2026-11-10: new equipment slot "Усилитель умений" (PartSlot.SkillAmp, appended; skillamp_t1..t3 = +15/30/50% radius of frost, thunder and fire nova, one tier installed, prices 400/1200/3000). TruckStats.SkillRadiusGarageMultiplier feeds TruckSkills.AreaFactor; stacks with the per-skill radius cards. Parts exist only after Tools > Truck Prototype > Build Scene. Untested.
