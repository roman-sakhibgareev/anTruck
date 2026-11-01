# Ant gibs (severed limbs)

**Status:** Gibs no longer collide with trucks (2026-10-17). Compiles (checked 2026-11-01 release audit); not play-tested yet.

## Where the code is
- `Assets/Scripts/Game/Ants/AntLimbRig.cs` — `GibPool` (pooled rigidbody limbs, layer 29).

## Decisions and deviations
| Choice | Why |
|---|---|
| `GibPool.IgnoreTrucks` calls `Physics.IgnoreCollision` between each gib box and every collider under `TruckEntity.All` | Trucks and terrain are both on the default layer, so a layer matrix can't separate them. Gibs still hit ground/scenery. |
| Truck collider list refreshed at most once per second | Avoids per-spawn allocations; upgrade parts added within the last second may still bump a fresh gib. |

## Known gaps
- Not tested in play (compiles). Towed/other non-`TruckEntity` colliders still collide.

## Implementation log
- 2026-10-17: gibs ignore truck colliders.
- 2026-11-02: blast strength `AntManager.BlastPower` (0..1 = `BlastPowerFromRadius`: 1.5 m -> 0, 7 m -> 1), set next to `BlastOrigin` by shells (splash radius), exploder ants, mines, nuke (1). `AntLimbRig.Explode(away, max, power)`: weak blasts (explosive bullets, 2 m) pop limbs out in every direction at ~35-50 % impulse, strong ones throw them away from the centre as before. Blast-thrown limbs and giant chunks leave a blood trail (`GibPool` drops `Blood.Trail` every 0.045 s for 1.4 s while faster than 2.5 m/s; trail drops splat 30 %). Blown ants also leave a blood cloud (`Blood.Cloud`: 7-13 alpha-blended puffs that swell, drift up and fade in 4 steps, max 400 / 60 per frame, dimmed at night). Compiles, not tested in play.
- 2026-11-02: an ant loses its last leg (and so stops moving) only under 10% HP (`AntManager.LeglessHealth`; `AntLimbRig.SeverRandom(keepLastLeg)`); above that hits take every other limb but one leg stays. Killing blows and blasts still take anything. Director check: ants stay mobile a bit longer, a small difficulty bump the stress input already reads; no tuning. Compiles; not play-tested.
