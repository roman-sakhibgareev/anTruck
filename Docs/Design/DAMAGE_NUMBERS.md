# Damage numbers

**Status:** built and compiles (no editor errors); not yet seen in play. Colours: normal cream, crit red and bigger (52 vs 30), poison green, fire orange, explosion yellow.

## Where the code is
- `Assets/Scripts/Game/UI/DamageNumbersFx.cs` - self-installing overlay (canvas order 40), pooled `Text` labels projected from a world point, static `Show(...)`, `Enabled`, and the `Context` / `CritContext` statics.
- `AntManager.Damage` - the hook: shows the amount after armor/shield/elite modifiers, before the shell absorbs. `UpdateStatus` sets `Context` to Fire/Poison for the tick.
- `ProjectileSystem` - `Projectile.crit` + `Fire(..., crit)`; sets `CritContext` around the direct ant hit; `Explode` sets `Context = Explosion`; direct hill hits call `Show` themselves.
- `WeaponController` (crit roll, now keeps the flag).
- Option: `GameSettings.DamageNumbers` (PlayerPrefs `ui.damageNumbers`, default on), toggle "Цифры урона" on the Graphics page (`MenuUI.BuildGraphics`, row pitch reduced 54 -> 49.5 to fit), and an F1 debug toggle.

## Decisions and deviations
| Decision | Why |
|---|---|
| Static `Context`/`CritContext` instead of new params on `WorldActions.ApplyDamage` | Same trick as `AntManager.ExplosiveDamage`; avoids changing the IDamageable interface. |
| Numbers merge per target+kind within 0.15 s | Shotgun pellets and splash would otherwise stack many labels. |
| Max 60 live labels, oldest dropped | Bounded UI cost. |
| Crit colour wins over damage kind | Only direct bullets can crit, so crit+fire does not occur in practice. |
| Option lives on the Graphics page | Settings page is full. |
| Not added to `DebugPresets` | File had unrelated uncommitted edits. |

## Known gaps
- Not play-tested: sizes, merge feel, and performance with many ants are unverified.
- Explosion splash on hills (`SplashHills`) and shield walls show no numbers; mounds, base structures and trucks are not covered.
- Abstract far groups (no ant object) show nothing.
- Graphics-page row spacing slightly overlaps buttons (4.5 px); look at it once.

## Process notes
- No scene rebuild needed. No Blender assets. No key bindings, so no Help-page change.

## Implementation log
- 2026-10-11: first version.
- 2026-10-17: enemy hit flash turned off. `AntManager.HitFlashEnabled` (static, default false) gates the 0.08 s tint/material swap on damage (`AntManager.cs` damage path, shell-absorbed hits, `AntManager.Shield.cs` `HitFlash` for shield discs). Exploder fuse blink (gameplay warning) and elite/tier/status tints are untouched. Anthills/mounds/structures have no hit flash (static tint only). Compile checked; not play-tested visually.
- 2026-11-09: poison numbers sit to the right, fire to the left, electric lower right; crits float 52 px higher (DamageNumbersFx.OffsetOf).
- 2026-11-10: numbers use a plain system sans (Segoe UI/Arial/Verdana) instead of the Soviet head font.
