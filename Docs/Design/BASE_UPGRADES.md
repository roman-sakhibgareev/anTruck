# Base upgrades (wall tier, tower gun tier)

**Status:** Built, compiles, purchase logic and the garage "База" screen checked in Play Mode via debug calls. Wall tier 2 uses a tint placeholder (no Blender model yet). Balance untested.

## Tiers
| Upgrade | Tier 1 (free) | Tier 2 | Price | Requires |
|---|---|---|---|---|
| Walls (all perimeter segments + gate) | segment 3000 HP, gate leaf 4000 HP | ×2: 6000 / 8000 HP, darker blue-grey tint | 700 bio | nothing |
| Tower guns (all four towers) | single 12.7 mm, fire rate 5/s (×0.5 tower handicap), dmg 3.6, 30 m | twin 12.7 mm (`hmg127_twin`: rate ×2 = 10/s with the handicap, spread ×1.15, turn ×0.9), dmg 3.6, 30 m | 900 bio | all four towers standing |

Damage per bullet stays equal to the truck gun (parity from [BASE_TOWERS.md](BASE_TOWERS.md)); the twin rule is the truck's (rate ×2, spread ×1.15, turn ×0.9, twin model `W04_HMG_12_7_Twin`).

## Where the code is
- `Game/Base/BaseDefenseSettings.cs` — `TowerTier` (price, weapon, modifiers), `WallTier` (price, healthMultiplier, tint); arrays `towerTiers`, `wallTiers`.
- `Game/Base/BaseTowers.cs` — `Tier`, `SetTier` (rebuilds the gun on every tower: `BuildGun`), `StatAt`, `AllStanding`.
- `Game/Base/BaseDefense.cs` — `WallTier`, `SetWallTier` (max HP × multiplier, damage share kept, tint), save/restore, old-save migration.
- `Game/Core/WorldActions.cs` — `TryUpgradeWalls`, `TryUpgradeTowers`.
- `Game/UI/GarageUI.cs` — base window: two SovietUI upgrade blocks (now → next stats, price, prerequisite warning).
- `Game/Core/GameState.cs` (`BaseState`) — `baseUpgradesVersion`, `towerTier`, `wallTier`.
- Assets: `Prototype/Weapons/tower_hmg127_twin.asset` (new), `BaseDefenseSettings.asset` (tiers filled by `PrototypeSceneBuilder.SetupTowers`, which was also run directly via eval; no scene rebuild needed).
- Debug (F1): "Башни: ур." and "Стены: ур." buttons cycle the tiers.

## Decisions and deviations
| Item | Decision / why |
|---|---|
| Old 5 tower stat levels | **Removed.** They were generic bonuses (damage ×1…2, range +20, turn, spread) that overlapped the new explicit tier. Tier 1 = old level 1 stats. |
| Old saves | Tiers start at 1. Bio paid for old tower levels 2–5 is **refunded** (cumulative 150/450/950/1750) once on load (`baseUpgradesVersion` 0 → 1). |
| Rate handicap | Both tiers keep the old ×0.5 tower fire-rate handicap, so tier 2 is exactly 2× tier 1. |
| Wall upgrade with damage | Health share is kept (a half-broken segment stays half broken at the new max); destroyed segments stay destroyed and rebuild to the new max. Repair/rebuild prices use the new max automatically (they read `maxHealth`). |
| Colliders | Untouched: same footprint, so ant blocking / LOS from [BASE_WALLS.md](BASE_WALLS.md) is unchanged. |
| Tower prerequisite | Upgrading needs all four towers standing (a destroyed tower has no gun to swap). Walls need nothing. |
| Wall look | Placeholder: per-material `_BaseColor` MaterialPropertyBlock × tint on the intact and damaged models. Blender request row 20 in `Docs/Blender/REQUESTS.md` (mirrored). Blender MCP is up but no model was made in this piece of work. |

## Known gaps
- Not seen in flight: the twin tower gun's firing, muzzle positions and the −90° depression with the twin model were not watched; the tint's visibility at day was not compared (only a night screenshot).
- Wall tier 2 price/HP and tower tier 2 price are first guesses.
- Tint relies on the `Ps1/Lit` shader reading `_BaseColor`; if it does not, walls look unchanged.
- The Play Mode check ran through `WorldActions` calls and one screenshot of the screen; buttons were not physically clicked.

## Implementation log
- 2026-10-17: tiers replace the 5-level tower ladder; wall tier 2 + twin tower gun; UI blocks; save migration; doc.

## Update 2026-10-17: new base layout
The base is now a 64 x 128 m rectangle with two gates, the HQ building is gone and the hangar (28 x 38 m, drive-through) is the ants' objective. Tower gun tier applies to all **six** towers and needs all six standing (GarageUI text updated). See [BASE_LAYOUT.md](BASE_LAYOUT.md). Older text above that says "HQ", "square" or "24x30 hangar" is superseded.

- 2026-11-01: 3D base view labels no longer overlap (`BaseView.Sync` lifts a label above any already placed one, e.g. tower 5 vs WALLS).
- 2026-11-09: walls Mk1..Mk4 (4 tiers: x1/x2/x4/x8 health, prices 0/1050/3200/8500; UI says "Стены Mk n"), garage Mk2 (`BaseState.garageTier`, x2 health, 4500 bio, `Hangar.SetTier` puts a world-mapped grey panel texture on the `Hangar_Wall*` renderers via property block, preview `BasePreview.Kind.Garage`). All structure max HP = raw (kind, tiers) x `LevelHpScale` = 1 + levels x (0.7 % truck level bonus + `levelHpPerLevel` 2 %); `BaseDefense.RefreshMaxHealth` re-runs on a level-up (polled every 30 frames) keeping the damage share. Tower guns multiply damage by the local truck `AmmoDamageFactor` (damage cards + level bonus). Untested in play: texture on the Ps1 shader, tier-3/4 tints.
