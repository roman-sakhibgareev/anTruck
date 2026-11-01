# Ammo VFX (electric chain lightning, fire flames)

**Status:** built and seen in Play Mode 2026-10-17 (fire flames and blue chain bolts on ants staged with direct `ApplyStatus`/`Shock` calls); not yet seen from real shots.

## What it does
- **Electric:** when an electric round shocks an ant, jagged blue-white bolts (~0.25 s, re-jittered every 0.05 s, shrinking) are drawn from it to each of the up to 3 arc targets; sparks on the shocked ant, on each arc victim, and a small spark at the muzzle.
- **Fire:** a flame burst on every ignition (fire ammo, shell blasts, and the fire-nova card's burn) and orange/yellow flames that follow each burning ant for as long as its `fireStacks`/`fireUntil` burn lasts. Rate grows with stacks, size with the ant's height. A small flame puff at the muzzle.

## Where the code is
- `Assets/Scripts/Game/Weapons/AmmoVfx.cs`: self-installing `AmmoVfx` (like `ImpactFx`). Statics: `Arc(from,to)`, `Spark(at,count)`, `Burn(ant)`, `Muzzle(at,dir,type)`, `Enabled`.
- Hooks (one line each): `AntManager.ApplyStatus` (fire branch), `AntManager.ApplyBurn`, `AntManager.Shock` (spark + one `Arc` per chained ant), `ProjectileSystem.Fire` (muzzle for electric/fire).

## Decisions and deviations
| Decision | Why |
|---|---|
| Hooks sit in the status-effect functions, not at projectile impact | Covers direct hits, shell blasts and shotgun pellets with no extra code in the weapon path (the ammo-belt session is reworking it) |
| Flames = one shared world-space particle system fed from a 40-entry tracking array, not a system per ant | No per-ant objects, nothing to pool or destroy; cap 40 burning ants (extra ones still get the ignition burst) |
| 20 bolts in a ring buffer, each two LineRenderers (wide blue glow + thin white core) | Cap 20; the oldest bolt is reused when full; no allocation after startup |
| Bolt ends are fixed at spawn (not following the ants) | Bolts live 0.25 s; the ants are stunned for 0.4 s anyway |
| Sprites/Default material, alpha blend, point-filtered 16 px soft dot | Always in builds, matches the PS1 look; no additive shader dependency |
| Sizes scale with camera distance (`Far`, same idea as `ImpactFx`) | Far effects stay readable |
| No ember trail on the projectile | Not done: the tracer/model code is shared with the belt rework; add later if wanted |
| Frozen/poison got nothing | Out of scope for this task |

## Known gaps
- Checked only with staged calls (eval) from the high base camera; real bullets/shotgun/blast paths and the muzzle puffs were not watched. Bolts are thin from that camera height (widened 0.05 -> 0.09 after the first look; the last re-capture missed the 0.25 s window).
- Performance not profiled with hundreds of burning ants. Particle `Emit` calls are per particle (struct EmitParams, no heap allocs), `Shock` itself still allocates a List per call (existing code, not touched).
- `AmmoVfx.Enabled` has no Graphics-options toggle yet.
- Muzzle position is the projectile origin passed to `Fire`.

## Process notes
- No scene rebuild needed. `AntManager.cs` contained another session's uncommitted edits (fire nova) when the hooks were added; only the hook hunks were committed.

## Implementation log
- 2026-10-17: AmmoVfx.cs + hooks written; Play Mode check (5 soldiers, 2 shocked, 3 burning): flames and bolts render. Flames enlarged x1.6 and bolts widened after the first capture.
- Committed: `AntManager.cs`/`ProjectileSystem.cs` staged with only the hook lines (the working copy had other sessions' uncommitted edits).
- 2026-11-01: fire look reworked (`FireFx.cs`, shared with truck/wreck fire): procedural 4x2 flame-tongue flipbook (alpha) + additive glow core (URP Particles/Unlit, Sprites/Default fallback), noise turbulence, stretched embers, black soot puffs; tongues stay upright (+-14 deg). Truck/wreck fire adds a flickering point light via `FireRig` (`TruckDamageFx.SetRate` drives all layers). Seen only at gameplay zoom (flames + soot render); close-up check cut short by another session's recompile.
- 2026-11-01: black squares in builds: runtime URP particle materials lost the transparent variant (shader_feature stripped). `FireFx.MakeMat` now clones `Resources/Fx/ParticleAlpha.mat` / `ParticleAdditive.mat` (old path as fallback). Soot lighter/greyer, fainter, grows more, turbulence. Electric ammo no longer stuns (`AntManager.Shock`), chain lightning only; `ElectricStun` removed, description updated. Not checked in a player build yet.
