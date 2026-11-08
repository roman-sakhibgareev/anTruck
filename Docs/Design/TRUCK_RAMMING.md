# Truck ramming: ant stun and truck collision damage

**Status:** built, compiles, partly play-tested (stun and ant damage seen; truck damage not isolated, see Known gaps). Balance is a first guess.

## Behaviour
When the truck touches an ant (hull overlap) at >= `roadkillSpeed` (10 m/s) and the ant's per-ant `rammedTimer` (0.5 s) is clear:
1. The ant takes ram damage (already existed: `roadkillDamage * speed / roadkillSpeed * RamMultiplier`). Giants now take it too, at `ramGiantDamageFactor` (0.25). Queens are still never rammed.
2. The ant is stunned (`Ant.stunUntil`, same mechanic as electric ammo): stand still, no bites. Time = lerp(`ramStunMin` 0.5 s, `ramStunMax` 1.5 s) by speed from 10 to `ramFullSpeed` (25 m/s); giants get half. A bite in progress is cancelled.
3. The truck takes `ramTruckDamage` (3) x speed/10 x weight, through plating cards, with a yellow floating number over the truck.
Below 10 m/s nothing happens (the soft push-out stays).

## Where the code is
- `Assets/Scripts/Game/AntManager.cs`: header "Ramming" (fields), `RamImpact`, `RamWeight`, call in `HandleTruckContact`, stun check before the bite. Existing stun: `Steer` zeroes speed.
- `Assets/Scripts/Game/Ants/AntRole.cs`: `TurnRateMultiplier` (see ANT_MOVEMENT.md).

## Tuning
| Value | Default | Note |
|---|---|---|
| `roadkillSpeed` | 10 m/s | threshold (existing) |
| `roadkillCooldown` | 0.5 s | per-ant, so one pass hits once (existing) |
| `ramStunMin/Max`, `ramFullSpeed` | 0.5 / 1.5 s, 25 m/s | stun by impact speed |
| `ramTruckDamage` | 3 | at 10 m/s, weight 1; 20 m/s soldier = 6 |
| weight | worker 0.5, shield 0.5, default 1, giant 5, titan 8, horror 10 | truck HP is 100 at start |
| `ramGiantDamageFactor` | 0.25 | ant damage taken by giants |

## Decisions and deviations
| Choice | Why |
|---|---|
| Reuse `stunUntil`, and make a stunned ant not bite | The electric stun only froze movement, so an ant standing at the truck still bit; "cannot instantly hit the truck" needs the bite gate. This also makes electric stun stop bites (side effect, intended). |
| Shield ants: no stun, 0.5 weight, ant damage unchanged (the 5% `shieldDamageTaken` applies) | They are wall pieces; the wall's own stun (`ShieldBreak`) is their mechanic. |
| Giants now rammed, hurt the truck 5-10x, take 25% damage, half stun | Rock-hard monsters should punish ramming but still flinch. |
| Truck damage skipped when `IgnoredByAnts` (dead truck / debug "ants ignore player") | Debug state must stay consistent. |
| No new number kind; uses `Kind.Explosion` colour on the truck | Reads as impact, avoids touching DamageNumbersFx. |

## Known gaps
- Only partly tested: in a live play session an ant stunned and lost HP on contact; the truck's HP loss could not be separated from the swarm biting it. Exact numbers per hit were not recorded.
- Exploders, spitters and hoppers can still explode/spit/jump while stunned (only walking and biting are blocked).
- Giant spawn via `DebugSpawn(Giant)` did not show up in `Alive` during the test, giant behaviour is unverified.
- Truck-side effects (knockback, slowdown, camera shake) not added.

## Process notes
- No scene rebuild: new fields are on `AntManager` (scene-serialized components pick up defaults).
- The editor was shared with another session's play run; test flags (`invulnerable`, `antsIgnorePlayer`) were turned off for the test and restored.

## Implementation log
- 2026-10-17: stun on ram, truck ram damage, giants rammable, stunned ants do not bite.
- 2026-11-01: garage dozer (DOZER.md) boosts front rams; the "Таран" card is no longer offered. `RamImpact` takes stun / self-damage multipliers.
- 2026-11-01: fix: hull roadkill used scalar truck speed, so ants biting the rear of a fleeing truck got rammed. Now impact speed = truck velocity along the contact normal (into the ant); rear/side brushes no longer ram, reversing into ants still does. Stun, ant damage and truck self-damage scale with that impact speed.
- 2026-11-08: ant-ram damage to the truck capped at `ramCapShare` (0.2) of max HP per second (leaky bucket in `AntManager.RamImpact`) after a 40 min run died in <1 s ramming ~70 soldiers (session_20261107_222743). Untested in play.
