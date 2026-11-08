# Rocket blast radius and falloff

**Status:** built 2026-11-08; not compiled in the editor, not play-tested.

## Where the code is
- `ProjectileSystem.Explode` / `BlastFactor`: every blast (rockets, splash guns, explosive ammo) scales damage by distance: 100% at the centre, 75% half-way, 50% at the radius (linear, `BlastEdgeFactor`). Ant distance is measured to its body edge.
- `AnthillSystem.SplashHills`: same falloff, distance to the hill's surface; now shows a damage number (before, splash hits on a hill dealt damage silently, which looked like "RPG-7 does nothing to anthills").
- Rocket radius = 0.032 m per mm of caliber (rounded to 0.1): `PrototypeSceneBuilder` and the rocket `.asset` files (assets edited directly, a rebuild gives the same).
- Director/Garage DPS: splash bonus weighted by 0.75 for the falloff.

## Decisions
| Choice | Why |
|---|---|
| One linear falloff for all blasts, not only rockets | `Explode` is shared; separate curves would be confusing |
| Radius linear in caliber | 57 mm keeps its 1.8 m; RPG-7 85 mm 3.2 -> 2.7, Smerch 300 mm 12 -> 9.6, S-24 7 -> 7.7 |

## Known gaps
- Non-rocket guns have no innate blast (builder zeroes it); only explosive ammo and rockets explode.
- Mounds (`SplashMounds`) and map destructibles still take the flat blast.

## Implementation log
- 2026-11-08: first version.
