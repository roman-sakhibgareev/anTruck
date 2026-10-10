# Weapon fire rates

**Status:** built, not play-tested. Rates raised to near-real values; per-hit damage lowered so DPS is unchanged.

## Where the code is
- `Assets/Prototype/Weapons/*.asset` (`fireRate`, `damage`), seeded in `PrototypeSceneBuilder.BuildWeapons` (assets are only seeded on creation, so both were edited).
- Cooldown = 1/fireRate in `WeaponController.cs`. Ammo pack size: `AmmoInfo.PackRounds` (`AmmoType.cs`).

## Decisions and deviations
| Choice | Why |
|---|---|
| hmg 6→10, spas 1.2→2.5, cannon20 2.5→10, cannon30 1→5 shots/s; twins = x2 | Close to DShK/M2 (~600 rpm), semi-auto shotgun, Hispano-class 20 mm, 2A42 slow mode 30 mm |
| damage = old damage x old rate / new rate (3.6, 2.4/pellet, 6.25, 12) | Keeps DPS as tuned before; raise damage later if a stronger truck is wanted |
| tower_hmg127 asset changed the same way | It is a copy of hmg127; tower level multipliers unchanged |
| `PackRounds` 100→250; garage hint text updated | Special-ammo packs would otherwise empty 2.5x faster. Pack price is per pack, so rounds per biomass improved ~2.5x |

## Known gaps
- Not play-tested: projectile/ImpactFx load at 20 shots/s (twin HMG/20 mm) and 40 pellets/s (twin shotgun) is unmeasured.
- Recoil/muzzle flash may look near-continuous at these rates (`recoil` decays at dt*8).
- Ammo pack price/size not rebalanced beyond the 250 figure.
- `TruckDefinition.asset` `fireRate: 3` looks like a legacy base value; left alone.

## Process notes
No scene rebuild needed (assets edited directly). Existing saves keep their pack rounds (old counts, max now 250).

## Implementation log
- 2026-10-11: rates, damage, pack size changed as above.
