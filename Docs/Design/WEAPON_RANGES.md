# Weapon ranges and Optics

Status: code written; compiles (checked 2026-11-01 release audit), NOT play-tested. `optics_none/t1/t2/t3` part assets exist and are in `PartCatalog`.

Code: `WeaponDefinition.BaseStat(Range)` (now reads each weapon's own `range`), `PartSlot.Optics` (`TruckPart.cs`), `OpticsPart` in `PrototypeSceneBuilder.cs`, garage "Оснащение" page (`GarageView.cs`), `Cards.Disabled` / `TruckStats.CardStat` (Range card removed).

## Decisions

| Topic | Decision |
|---|---|
| Base range | Per weapon, from `Assets/Prototype/Weapons/*.asset` `range`. The old shared `CommonRange = 40` / `fixedRange` is gone (`CommonRange` stays only as the tower fallback). |
| Range card | Disabled (never offered) and no longer feeds the Range stat, so old saved picks have no effect. |
| Upgrade | Garage Equipment slot `Optics`: tier I +5%, II +10%, III +15% total (tiers do not stack, one installed). Prices 600 / 2000 / 5000 bio. |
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
- No garage visual for the Optics parts.
- Ant sight/leash was not retuned for the shorter ranges.

## Implementation log

- Range card removed, per-weapon ranges (previous table x0.7), Optics slot with three tiers added.
- 2026-10-29: all rocket weapons x1.5 range (see HEAVY_ROCKET_WEAPONS.md).
- 2026-11-02: spas12 (+twin) range x2, 14 -> 28 m, capped at the 12.7 mm HMG's 28 m (user: never more than the 12.7). Falloff 6..35 m already covers it.
- 2026-11-07: range ladder by caliber/role (user: friend saw weapons with the same damage): maxim 28, kpvt 34, zu23 33, azp23 38, 72-K 36, ZK-453 38, 61-K 44, S-68 48, ship cannon 52, 80 mm gun 50 (twin/quad follow); twin rail missiles 60 -> 115.5 and twin RPG 60 -> 63 (match the single launchers). The base table above is stale for rockets (see HEAVY_ROCKET_WEAPONS.md) and for these guns; the asset values rule. Director does not read range. Not play-tested.
