# Exploding ants: friendly fire

**Status:** built, compile of my files clean; NOT play-tested (editor compile was blocked by other sessions' errors in `LegacyDataMigration.cs` / `TruckEngine.cs`).

## Where the code is
- `AntManager.cs`: `Detonate` queues a `Blast`; `ProcessBlasts()` (called after `ProcessSplits()` in `Update`) applies it; `friendlyBlast` flag; `Damage` marks kills `suicide` while the flag is on.
- `AnthillSettings.cs` (Exploder header): `exploderAntDamageShare` (default 1 = full damage, 0 = off), `maxBlastsPerFrame` (8).

## Decisions and deviations
| Choice | Why |
|---|---|
| Same radius (`exploderRadius`) and same falloff as on trucks (1.0 at centre to 0.4 at edge), times `exploderAntDamageShare`, tier damage mult included | consistent with the truck blast; one named knob |
| Blast is queued and applied after the per-ant update loop | `Damage` -> `Kill` swap-removes from `alive` while `Update` iterates backwards; doing it inside `EliteBehaviour` would skip/double-update ants |
| Uses `QueryRadius` (ant grid, capsule test) | no loop over all ants |
| Exploding ant is killed first, so it is not in the grid and cannot hit itself | no double damage |
| Ants killed by a blast do NOT detonate (only a lit fuse does) | that is existing behaviour; no chain reactions, no loops. Hurt exploders only die |
| Victims killed get `suicide = true` (reuses "nobody's kill") | `GameManager.OnAntKilled` returns early: no XP/bio orbs, stats, evolution count or streak. Group population still drops (`g.OnKilled`) |
| Damage source id = the exploding ant's id | not a truck, so no aggro on a truck, no very-easy damage bonus, random limb direction |
| `ExplosiveDamage` + `Kind.Explosion` context set during the blast | Armored takes explosive factor; damage numbers show as explosion; blast VFX/sound already come from `Detonate` |
| `maxBlastsPerFrame` = 8, excess waits a frame | caps spikes when a big group pops together |

## Known gaps
- Not run in play mode. To test: F1 polygon, spawn exploder + workers/soldiers within 7 m, trigger `Detonate`, check health/kills and that Stats/XP/bio are unchanged; clean up after.
- Status effects on victims are not applied; no per-victim hit spark.
- Balance: full damage may wipe dense groups around an exploder; lower `exploderAntDamageShare` if so.
- The edit sits in `AntManager.cs`/`AnthillSettings.cs` next to other sessions' uncommitted changes.

## Implementation log
- 2026-10-17: friendly fire added (queued blast, no-reward kills, settings).
