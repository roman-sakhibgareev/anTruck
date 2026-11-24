# Weapon ranges and Optics

Status: per-weapon Optics Mk1-3 written 2026-11-10; compiles offline, NOT play-tested. The old global Optics garage slot is gone (the `optics_*` part assets are orphaned in `PartCatalog` until the next builder run; harmless).

Code: `WeaponDefinition.BaseStat(Range)` (now reads each weapon's own `range`), `Truck/WeaponOptics.cs` (levels, bonus, price, refund), `SlotStats.Range` in `TruckWeapons.cs`, `WorldActions.TryBuyOptics`, garage Ammo page (`GarageView.cs`, `Option.isOptics`), `Cards.Disabled` / `TruckStats.CardStat` (Range card removed).

Bullet damage loss over distance is halved relative to the original curve, including explicit shotgun falloff and beyond-range shots: caliber-based end-of-range retention is 75–97.5%, then 55% at 3× range and 50% at 5× range. Falloff distances and rocket curves are unchanged.

## Decisions

| Topic | Decision |
|---|---|
| Base range | Per weapon, from `Assets/Prototype/Weapons/*.asset` `range`. The old shared `CommonRange = 40` / `fixedRange` is gone (`CommonRange` stays only as the tower fallback). |
| Range card | Disabled (never offered) and no longer feeds the Range stat, so old saved picks have no effect. |
| Upgrade | Per-weapon optics Mk1/Mk2/Mk3, bought on the garage Оптика tab (next to Патроны) for the weapon type on the selected mount (twin/quad share the single's level, lost with the weapon type like ammo slots). Tiers replace each other, bought in order. Bonus by base range (`WeaponOptics.AutoBonus`, override `WeaponDefinition.opticsBonus`): <=40 m +15/25/35%, 40-60 m +10/18/25%, rockets or >60 m +5/10/15%. Price per tier = 100 + 20/40/60% of the x1 weapon price (free Maxim counts as 100). Saved in `TruckState.opticsKeys/opticsLevels`. |
| Old optics | Global slot removed; on load a saved `optics_t1/2/3` is refunded in bio (450 / 1950 / 5700, cumulative old prices) and cleared. `PartSlot.Optics` stays as an enum value. |
| Towers | Unchanged, 30 m. |
| Manual aim | Unchanged, `ManualReach` 700 m. |

## Base ranges (metres)

| Weapon | Range |
|---|---|
| canister | 20 |
| minigun (+twin) | 25 |
| spas12 (+twin), hmg127 (+twin) | 28 |
| rotary_burya, cannon20 (+twin) | 32 |
| cannon30 (+twin) | 35 |
| gun50 (+twin) | 38 |
| gun80 (+twin), rocket_pod_5, rocket_pod_8 | 45 |
| rpg_single | 42 |
| rocket_pod_13 / 24, rocket_block_12 / 16 | 52 |
| howitzer122 (+twin) | 56 |
| howitzer152 (+twin) | 63 |
| atgm_topattack | 70 |
| rail_missiles | 77 |

## Known gaps

- `RangeIndicator` still draws one ring (first weapon's range).
- `UP_Gun_Scope`, `UP_Util_Spotlight`, `UP_Util_Mast` visuals were keyed to the Range card and no longer appear.
- No garage visual for optics. Weapon rows in the garage show the base range (no optics bonus).
- Ant sight/leash was not retuned for the shorter ranges.

## Implementation log

- Range card removed, per-weapon ranges (previous table x0.7), Optics slot with three tiers added.
- 2026-10-29: all rocket weapons x1.5 range (see HEAVY_ROCKET_WEAPONS.md).
- 2026-11-02: spas12 (+twin) range x2, 14 -> 28 m, capped at the 12.7 mm HMG's 28 m (user: never more than the 12.7). Falloff 6..35 m already covers it.
- 2026-11-07: range ladder by caliber/role (user: friend saw weapons with the same damage): maxim 28, kpvt 34, zu23 33, azp23 38, 72-K 36, ZK-453 38, 61-K 44, S-68 48, ship cannon 52, 80 mm gun 50 (twin/quad follow); twin rail missiles 60 -> 115.5 and twin RPG 60 -> 63 (match the single launchers). The base table above is stale for rockets (see HEAVY_ROCKET_WEAPONS.md) and for these guns; the asset values rule. Director does not read range. Not play-tested.
- 2026-11-10: Optics reworked from one global slot (+5/10/15% on all guns) to per-weapon Mk1-3 with range-class bonuses and weapon-price-based costs; old tiers refunded on load.
- 2026-11-10: optics moved from the Ammo page to its own Оптика tab (weapon group, same mount row; it hid explosive ammo on the Ammo page). Compiles; not play-tested.
