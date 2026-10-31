# Base walls, hangar blocking and weapon line of sight

**Status:** Built and checked in Play Mode with debug spawns (see Known gaps). No Blender change needed.

## Where the code is
- `Game/Base/BaseDefense.cs` — `Block` (ant body vs walls/gate/towers/HQ/hangar), `Standoff`, `LineBlocked`, `PushOut`.
- `Game/AntManager.cs` — `BlockAgainstBase` (sub-stepped), `SiegeIntent` / `BiteStructure` reach via `Standoff`, block on jump landing.
- `Game/Weapons/WeaponController.cs` — `BlockedByBaseWall`, called from `CanEngage` next to `BlockedByHangar`.
- Part of [BASE_TOWERS.md](BASE_TOWERS.md) (towers, HQ, base defence).

## Causes found
| Report | Cause |
|---|---|
| (a) Ants half inside the wall | `Block` pushed the ant out as a **circle** of radius `HitRadius + 0.5` (worker 0.88 m). The body is a capsule: worker half-length 1.05 m, soldier 1.65 m, giant 10.5 m. An ant facing the wall had its head 0.2–1 m (giants ~6 m) inside it. Bite reach used the same circle radius. |
| (b) Weapons shoot through walls | Only the hangar had a targeting block (`BlockedByHangar`). Nothing looked at the base ring, so a truck inside the base targeted ants at the foot of the wall on the outside and the bullets hit the wall. |
| (c) Ants through the hangar | **Ants were not blocked by the hangar at all.** Ant movement is not physics: the only things that stop them are `BaseDefense.Block` (wall/gate/tower/HQ footprints) and `Raid`/hill circles. The hangar's colliders are for the truck only. So ants walked through any wall, not only the corners. |

## Fix
- **Heading-aware body.** `Block(ref pos, radius, heading, halfLength)`: the push-out distance is `radius + halfLength * |dot(heading, direction to wall)|`. Facing the wall, the ant stops with its nose at the surface plus the margin; walking along the wall it stays close. Bite reach (`Standoff + attackReach`) is measured from that same stop distance, i.e. from the wall surface and not its centre.
- **Hangar is solid for ants.** Its whole footprint (24x30 plus 0.3 m) is an obstacle, door included. Cheap, and leak-proof: no corner joins or gaps to get wrong, and an ant that ends up inside (jump landing, spawn) is pushed out through the nearest face.
- **No tunnelling.** If an ant moves more than ~0.8 body radii in a frame (lag spike, push), the step is checked in up to 16 sub-steps. Hopper jump landings are also pushed out.
- **Weapon LOS.** `LineBlocked(from, to)` is analytic: the segment against each standing wall / closed-gate footprint (slab test in the segment's frame), blocked if the line is below the wall top (`center.y + height`) where it crosses. No physics query, so it can run for every candidate target. Truck weapons only; destroyed segments and an open gate do not block (same `Blocks()` as the ants). It runs in `CanEngage`, so acquiring, keeping and firing all go through it.

## Decisions and deviations
| Item | Decision |
|---|---|
| Hangar door | Ants cannot enter even when the door is open: a truck in the hangar is safe from ants, and the garage never fills with ants. Trade-off: ants chasing a truck in the hangar pile up at its walls. |
| Towers | Not checked: they shoot over the wall from 7 m up by design. A truck weapon shoots over the wall only if its line clears the wall top, which in practice means the ant is inside or at the gate. |
| Burrowing ants | Their underground path is **not** blocked (they tunnel under walls and surface at the truck by design); they are pushed out of the hangar/walls when they surface. A first version blocked the path too and left two burrowers stuck underground at the wall; removed. |
| Wall cache | No per-interval cache: the check is a 2D slab test against ~70 boxes after a cheap reject on the base's outer square, only for truck weapons. Add a cache if profiling says so. |
| Other ants pushing | Each ant resolves its own overlap after separation, so neighbours cannot shove it through (Block runs last). The truck-contact push runs before Block as well. |

## Known gaps
- Checked with 45 debug feral ants around the hangar (corners, sides, inside, one giant): none inside the footprint, none with nose in it. And with a debug siege: no ant of a raid had its nose in a wall; sampled while they bit it. Not watched visually (no screenshots).
- LOS checked with a truck inside the base and ants outside/inside the east wall and the closed gate; the **open gate** case was not played (the gate would not open from a teleported truck), it relies on the shared `Blocks()`.
- Giants now stop ~10 m from walls (their `hitHalfLength`); `attackReach` 4 m is added on top. Not checked that they still reach the wall visually.
- A ground-level bullet can still be stopped by the wall when the truck is at the foot of the wall: the weapon simply refuses those targets.
- ~~Hoppers are only pushed out when they land, not during the flight (they still visually cross a wall in the air).~~ Fixed 2026-11-01: leaps and hops are clipped before the first wall (see log).

## Process notes
- No scene rebuild needed.
- `BaseDefense.cs` had another session's uncommitted `BaseInvincible` line in `Damage`; it is deliberately not part of this commit.

## Implementation log
- 2026-10-17: capsule-aware ant standoff, hangar footprint blocking, sub-stepped blocking, analytic weapon LOS against base walls; doc.
- 2026-11-01: fix hoppers/spitters through walls. New `BaseDefense.CrossesWall(from, to, out t)` (flat footprint test, height ignored). Hopper attack leap refused if the path to the hull crosses a wall (old test compared only the inner rectangle, missed outer rings, and was skipped for storming raids); every leap/hop is cut short before the first wall at launch (cancelled if < 1 m). Spitters: AI, launch (to truck and to the landing spot), in-flight glob, burst damage and acid-puddle damage all use `CrossesWall`, so globs no longer arc over walls and puddles against a wall do not hurt across it. Compiled, not play-tested.

## Update 2026-10-17: new base layout
The base is now a 64 x 128 m rectangle with two gates, the HQ building is gone and the hangar (28 x 38 m, drive-through) is the ants' objective. Wall runs: north / south (gates in the middle) 66.4 m, east / west 128 m; `Block` / `LineBlocked` use the rectangle; the hangar footprint (28 x 38 + 0.3 m) and the garage structure both block ants. See [BASE_LAYOUT.md](BASE_LAYOUT.md). Older text above that says "HQ", "square" or "24x30 hangar" is superseded.
