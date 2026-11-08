# Ship cannon (cannonball gun)

**Status:** built 2026-11-06; not play-tested.

## Where the code is
- Weapon spec `shipcannon` in `PrototypeSceneBuilder.BuildWeapons`, price ladder entry (2475), model `W13_Naval_Canister` (the old naval gun cradle, reused), projectile `P11_Cannonball` (`Docs/Blender/scripts/cannonball_p11.py`).
- `WeaponDefinition.pierceTargets`: ants the ball plows through at full damage (`ProjectileSystem.Fire` sets `pierceLeft`). Its `knockback` (14) is not capped at the usual shot shove (`AntManager.Knock(maxSpeed)`).
- Old saves: `weapon_canister` maps to `weapon_shipcannon` (`PartCatalog.LegacyWeapon`).

## Numbers
Damage 140 (x2 on 2026-11-08), 0.7 shots/s, 4-ball magazine, 4 s reload, ball speed 55 m/s, range 40 m, plows through 8 ants and throws each back at 14 m/s (giants x0.15, shield ants x0.5). Caliber 100 mm (big group, main mount only, min chassis 6 t). No splash, no twin.

## Decisions and deviations
| Choice | Why |
|---|---|
| Replaces the shotgun-style naval canister | User: cannonballs, big, ramming the enemies; the canister was deleted by mistake in the gun-family rework (misread "keep the cannons") and comes back as this |
| Reuses the canister gun model | Model is the old naval carriage; only the projectile changed |
| New id `shipcannon`, old `canister` saves migrate to it | The weapon no longer fires pellets |

## Known gaps
- Not play-tested; damage and ram numbers are a first pass, not checked against the Director.
- Ball does not bounce or roll after the last ant; it stops on the first non-ant hit.

## Implementation log
- 2026-11-06: first version.
- 2026-11-08: damage 70 -> 140. Drag added: ants the ball hits are carried at 0.8x ball speed until it ends (`Projectile.dragged`, `ProjectileSystem.UpdateProjectiles`); on release they keep only the 14 m/s throw-back and slide to a stop. Before, a hit ant got one 14 m/s shove that decayed in under a second, so the ball just flew past. Queen not dragged; giants/shields lag via `AntManager.Knock` scale. Not play-tested; Director DPS scale raised (ANT_DIRECTOR.md).
