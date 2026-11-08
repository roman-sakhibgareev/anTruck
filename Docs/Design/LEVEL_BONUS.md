# Level bonus and caltrops buff

**Status:** written 2026-11-08. Level bonus compiled offline; the caltrops change is two constants. Not play-tested, not committed.

**Why:** session_20261107_222743 (43 min, level 41): the bought caltrops hit for 1 damage per tick, because `CaltropsDps` (2) only scaled with the Damage cards, not with anything that grows over time. A share-of-max-HP hit was rejected (too strong against big-HP enemies), so the base numbers go up instead, and the truck gets a small bonus per level.

## Where
- `Assets/Scripts/Game/TruckStats.cs`: `LevelBonusPerLevel` (0.007), `LevelBonus`; added in `Evaluate` for `StatType.Damage` and `StatType.MaxHealth`, and in `SkillDamageFactor`. Stats are recalculated on `Experience.LeveledUp`.
- `Assets/Scripts/Game/Experience.cs`: `LevelSafe` (1 until the truck state exists).
- `Assets/Scripts/Game/Skills/SkillInfo.cs`: `CaltropsDps`, `BleedDps`.

## Decisions
| Choice | Value |
|---|---|
| Level bonus | +0.7% weapon damage, +0.7% skill damage, +0.7% max HP per level above 1 (level 41 = +28%, level 100 = +69%) |
| How it adds | into the same additive percent as the cards (weapon damage, max HP); added to `SkillDamageFactor` for skills |
| Caltrops | `CaltropsDps` 2 -> 8 (4 per 0.5 s tick on a patch), `BleedDps` 2 -> 5 for 5 s; the garage text reads the constants |
| Rejected | caltrops as a share of ant max HP (too strong against giants / big-HP enemies) |

## Known gaps
- Thunder (flat 100) and Fire Nova (`AmmoInfo.FireDps` 6) are unchanged; thunder will fall behind big-HP ants.
- The HP bonus applies to the truck's max HP only, not to trailers.
- Stats are recalculated on level-up (and on card / loadout changes), so a loaded save may show the bonus only after the first of these. Check this in play.
- Prices, `ramCapShare` and field raids were not changed here.

## Implementation log
- 2026-11-08: written. Level bonus first set to 0.5%, raised to 0.7% on request.
- 2026-11-08: Level-up panel shows this level bonus and the running total; card stamps show exact before/after numbers (items 27, 29).
