# Ant gibs (severed limbs)

**Status:** Gibs no longer collide with trucks (2026-10-17). Not compiled/play-tested yet.

## Where the code is
- `Assets/Scripts/Game/Ants/AntLimbRig.cs` — `GibPool` (pooled rigidbody limbs, layer 29).

## Decisions and deviations
| Choice | Why |
|---|---|
| `GibPool.IgnoreTrucks` calls `Physics.IgnoreCollision` between each gib box and every collider under `TruckEntity.All` | Trucks and terrain are both on the default layer, so a layer matrix can't separate them. Gibs still hit ground/scenery. |
| Truck collider list refreshed at most once per second | Avoids per-spawn allocations; upgrade parts added within the last second may still bump a fresh gib. |

## Known gaps
- Not compiled or tested in play. Towed/other non-`TruckEntity` colliders still collide.

## Implementation log
- 2026-10-17: gibs ignore truck colliders.
