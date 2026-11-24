# SPECIAL CARDS (ammo upgrade cards)

**Status:** The ammo cards listed below are design only, NOT implemented. Level-25 super cards are implemented; the new level-55 set is described in [SUPA_CARDS_55.md](SUPA_CARDS_55.md). These future ammo cards should only be offered when the truck owns that ammo (same rule as BlastRadius in `UpgradeSystem`).

## Cards

| Ammo | Card | Effect | Hook in code |
|---|---|---|---|
| Piercing | +1 pierce target | `AmmoInfo.PierceTargets` (1) becomes a per-truck value, +1 per card | `ProjectileSystem` sets `p.pierceLeft`; read the truck's bonus where the projectile is created |
| Poison | +1 stack | max poison stacks 3 -> 4 (per card) | `AmmoInfo.MaxStacks` used in `AntManager.ApplyStatus`; make it `truck.Ammo`-side per shooter |
| Fire | +1 stack | max fire stacks 3 -> 4 (per card) | same; hills use `AnthillSystem.Burn.cs` (keep 3 or follow the card) |
| Electric | +1 jump | `AmmoInfo.ElectricArcTargets` (3) per truck +1 | `AntManager.Shock` loop count |
| Electric | -5% jump loss | jump factor 0.5 -> 0.55 (each jump keeps 55% of the previous) | `AmmoInfo.ElectricArcFactor` in `AntManager.Shock` |

Open ideas (not agreed): explosive radius is already the `BlastRadius` card; frozen could get "+slow" / "+duration"; a "+DoT duration" hook already exists (`TruckAmmo.DotDurationMultiplier`).

## Implementation notes for later
- Per-shooter values belong next to `TruckAmmo.DotDurationMultiplier` (same lookup `ShooterDotDuration` in `AntManager`), not in the `AmmoInfo` constants.
- Add the card to the pool in `UpgradeSystem` and `CardDefs`, update `Docs/PROJECT_MAP.md` (cards section) and the Director's ammo rating (`AnthillSystem.Director.cs AmmoFactor`).

## Implementation log
- 2026-11-15: Level 55 offers Last Convoy / Scrap Armour / False Convoy instead of repeating level 25; owning More Choice adds a fourth option for 25% cheaper slot-machine spins. Already-earned legacy rewards remain. See SUPA_CARDS_55.md for implementation and verification limits.
- 2026-11-08: doc created (cards requested by the player, nothing built yet).
- 2026-11-08: Level-25 super card (ROADMAP_2026_11 item 30) is implemented: UpgradeSystem.SuperOffer; superCard 1 = extra breath (TruckState.superBreath, spent after bought charges), 2 = one more pick per level-up, 3 = bullets pierce +1 (ProjectileSystem.Fire; explosive bursts on the last target).
- 2026-11-09: dummy test of the +1 pierce super card: every ammo hits one more target (hit counts +1). Poison/fire stack up to 3 per ant and the DoT ticks (real 100k-HP soldier: 3 poison stacks ~20 HP/s, 3 fire stacks ~60 HP/s, expire ~5 s after the last hit); no application bug found, poison is just weak.

- 2026-11-12: Level 55 repeats the level-25 special choice (TruckState.super2Offered); with the +1 card taken a 4th option gives -25% slot machine price (slotDiscount).
