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

### Common range and shotgun spread (2026-10-17)
| Decision | Why |
|---|---|
| `WeaponDefinition.CommonRange = 40` m; `BaseStat(Range)` returns it unless `fixedRange` is on | The SPAS-12 had 15 m, so it only engaged ants at point blank. Weapon type no longer defines the targeting radius; 40 m = the old maximum (30 mm cannon). Range cards/upgrades still add on top. The per-weapon `range` field is ignored for truck weapons |
| `tower_hmg127` has `fixedRange: 1` (keeps 30 m + level bonuses) | Base towers have their own tuned radius; builder sets the flag too |
| SPAS-12 spread 12° -> 30° (twin 34.5°), falloff 6..15 m -> 6..35 m (min x0.3) | 12° pellets stacked into a tiny cluster. Each pellet already rolls its own random direction in the cone (`SpreadDirection`); the cone was just too narrow. Falloff stretched so the shotgun still does damage at the new range |
| Fire gate `FireTolerance` = max(aimTolerance, min(spread/2, 8°)) | With a 30° cone the old spread/2 gate (15°) would fire while far off target |
| Assets edited directly (spas12, spas12_twin, tower) and builder updated | No scene rebuild needed |

## Known gaps
- Common range 40 m and the 30° cone are not play-tested/balanced; shotgun DPS at long range is now diluted by spread (many pellets miss) — raise `pellets`/damage if too weak.
- Range display in garage/RangeIndicator now shows 40 m for every weapon.
- Not play-tested: projectile/ImpactFx load at 20 shots/s (twin HMG/20 mm) and 40 pellets/s (twin shotgun) is unmeasured.
- Recoil/muzzle flash may look near-continuous at these rates (`recoil` decays at dt*8).
- Ammo pack price/size not rebalanced beyond the 250 figure.
- `TruckDefinition.asset` `fireRate: 3` looks like a legacy base value; left alone.

## Process notes
No scene rebuild needed (assets edited directly). Existing saves keep their pack rounds (old counts, max now 250).

## Implementation log
- 2026-10-11: rates, damage, pack size changed as above.
- 2026-10-17: common 40 m range, shotgun spread 30°, fire-gate cap (see decisions).
- 2026-10-17: SPAS-12 spread halved on request: 30° -> 15° (twin 17.25°), in PrototypeSceneBuilder and the two weapon assets. Untested.

## Hangar wall gate (2026-10-17)
**Status:** built, compiles (0 errors); not play-tested.
**Code:** `WeaponController.BlockedByHangar` (called from `CanEngage`, so target acquisition and validation both use it). Only `truckWeapon` mounts; base towers are unaffected.
**Decision:** simple "inside hangar" gate instead of raycasts: a truck weapon whose pivot is inside `Hangar.IsInside` cannot target a point outside the hangar interior. No physics queries, so no per-retarget cost and no dependence on wall collider layers. Targets dropped by `ValidateTargets` the moment the truck drives in.
**Known gaps:** doors-open shooting out of the hangar is also blocked (intended: trucks only pass through). Base perimeter walls/gate are not covered (outdoor shooting over them stays as before). Targets inside the hangar are allowed.

## Spread x1.5 (2026-10-17)
**Status:** done, compiles; not play-tested.
- hmg127 3 -> 4.5 deg (twin 5.175), cannon20 2 -> 3 (twin 3.45), cannon30 1.5 -> 2.25 (twin 2.5875). Edited in `PrototypeSceneBuilder.BuildWeapons` (singles; twins stay single x1.15) and the six `Assets/Prototype/Weapons/*.asset` files. SPAS-12 (15 / 17.25) untouched.
- `tower_hmg127.asset` (base tower, spread 3) was NOT changed: the request listed the truck weapons only. Say so if towers should get x1.5 too.
- `FireTolerance` = max(aimTolerance 3, min(spread/2, 8)): the new spreads give spread/2 = 1.1-2.6 deg, still below the 3 deg floor, so the fire gate is unchanged and needs no adjustment. Practical effect: more shots miss at range, aim gate as before.
- The weapon .asset diff also contains `fixedRange: 0` lines, a Unity reserialisation unrelated to this change.

## 20 mm free piercing shot (2026-10-17)
**Status:** built, compiles (0 errors), asset value checked via eval (0.2 on `cannon20_twin`); never fired in play, tracer look unseen.
- `WeaponDefinition.piercingChance` (0-1, per projectile). Set to 0.45 (was 0.2) for `cannon20` and `cannon20_twin` (`WeaponSpec.piercing` in `PrototypeSceneBuilder`; twins copy the single). Unlike other balance values it is written on every scene build (not only on asset creation) so older assets get it; the two `.asset` files were also edited directly.
- Rolled per projectile in `WeaponController.Fire` (own RNG), then `ProjectileSystem.Fire(..., freePierce)`. Details of stacking and the cue: see AMMO_PACKS.md "Free piercing shot".
- Garage: highlighted amber bold line "45% — пробивающий выстрел" (read from the field) in the weapon list row summary and in the stat panel (current and preview comparison), `GarageView.PierceTip`.
- Gap: cannon30 and other weapons have 0; towers untouched.

## Tuning 2026-10-17: 20 mm pierce 45%, 30 mm price x2
| Change | Why / note |
|---|---|
| `piercingChance` 0.2 -> 0.45 on `cannon20` / `cannon20_twin` (builder spec `piercing`, assets edited directly) | Requested. Garage tip is `GarageView.PierceTip` and reads the field, so it shows 45% with no code change. |
| `weapon_cannon30` price 250 -> 500 | Requested (2x). Single source: `TruckPart.price` (builder `WeaponPart(...)`), shown by `GarageView` from `part.price`; nothing hard-coded. |
| `weapon_cannon30_twin` upgrade price 480 -> 960 | Twin price is an independent upgrade price; `WorldActions.WeaponCost` adds the single's price when no single is at hand. Doubled too so the ratio (~1.9x) holds; full price from scratch is now 1460 (was 730). If only the single was meant, set the twin back to 480. |
Known gaps: not balanced or play-tested; 20 mm at 45% free pierce is a big DPS jump vs crowds.

## New guns (2026-10-17)
Six more guns (minigun, 50 mm, naval canister, 80 mm, 122 and 152 mm howitzers) follow the same rules: common 40 m range, spread x1.5 for non-SPAS, twins = rate x2. Full table with DPS, prices, chassis weight gates and ammo rules: `NEW_GUNS.md`. Notable: minigun 30 shots/s (twin 60), howitzers 0.8 / 0.5 shots/s with 5 / 7 m full-damage bursts.

- 2026-10-28: every non-tower gun now has a magazine and reload (1.5-5.5 s, ~70% uptime; twins double the magazine, same reload): hmg 100/3 s, spas 12/2.5, 20 mm 80/3, 30 mm 40/3, minigun 300/4, 50 mm 18/3, canister 8/3.5, 80 mm 12/3.5, 122 mm 8/4.5, 152 mm 5/5.5, Burya 600/5. HUD ammo strip shows a 10-cell magazine bar per weapon (amber while reloading). Garage summary lists magazine and reload.
- 2026-11-07: minigun real rate 3000 rpm: 50 shots/s (twin 100), damage 2.4 -> 2 (same as the Maxim, the other 7.62), magazine 500/1000; DPS 72 -> 100, so price 225/415 -> 315/580 (x1.4). Assets and builder spec edited together.
- 2026-11-07: gun twins (SPAS, minigun, 80 mm, 122, 152) are no longer a faster gun: same shots/s as the single, both barrels fire together (WeaponDefinition.salvo, rounds used = 2), magazine x2. Total output unchanged. Rocket twins (RPG-7, Fagot, Kornet) follow the same rule since the next entry. Builder (twin copy) and the five *_twin.asset files edited. Relies on the twin FBX having Muzzle_0/1; untested in play.
- 2026-11-07: rocket twins (RPG-7 10->5, Fagot 2->1, Kornet 2->0.8 shots/s) also fire both launchers together at the single's rate; every twin now uses salvo. Assets + builder edited; untested in play.
- 2026-11-09: bullets (not rockets) lose damage with distance by caliber: full up to 30% of range, then linear to 50% (7.62 mm) .. 95% (57 mm) at full range; explicit falloff (shotgun) wins. WeaponDefinition.FalloffMin/HasFalloff; garage and Director DPS use it. Bullet speed already 95-125 m/s per gun (builder).
