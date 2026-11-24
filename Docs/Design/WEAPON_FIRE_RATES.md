# Weapon fire rates

**Status:** full-roster dummy audit completed on 2026-11-16. All 85 shop weapons passed cadence and shop-formula checks; measured evidence corrected two price outliers. Normal moving-target/overkill balance remains distinct from these controlled tests.

## Current variant contract (2026-11-16)

`fireRate` is shots per second per firing unit. `WeaponDefinition.FiringUnitCount` counts barrels for salvo guns and pods/launchers for rockets; ordinary single guns count as one. All family tiers share the tuned base's damage per projectile, per-unit rate, range, pellet count, bullet falloff and reload duration. Total rate and magazine capacity scale with firing units. Maxim starts with two units (250 rounds total); its four-unit upgrade has 500 rounds and twice the output.

Units fire in a fixed sequence with no cadence jitter. The combined magazine triggers one shared reload, including manual reload; fractional capacity carry is retained. Coaxial PKTs retain their separate ammunition type and reload cycle, shared across the PKT units. Spread, turning and weight penalties remain unchanged. Rockets retain zero travel-distance damage loss and their existing explosion-distance falloff.

Base prices are recorded in `GunFamilyCatalog` and the builder weapon ladder, with matching live part assets. Other than the free Maxim / 500 upgrade, x2 total acquisition is 2.1 times base and x4 is 4.4 times base, rounded to the nearest 25 biomass with halves upward. Each part stores the difference from the preceding tier. Ammo and optics retain their existing formulas and follow the new root prices. Existing equipment and unlocks incur no retroactive charges.

The older entries below describe historical tuning; this contract supersedes their salvo, multiplied-rate and independent-reload descriptions. Theoretical output ratios are targets, not measured combat balance.

## Full-roster dummy audit and price corrections (2026-11-16)

Measured results: [WEAPON_DUMMY_RESULTS.csv](WEAPON_DUMMY_RESULTS.csv), 374 cases with before/after total acquisition prices. These measurements supersede the initial limited probes below for roster coverage.

- 269 cases: near single-target and five-target line tests for all 85 variants; far-range (85% of range), Armored and modified-stat tests for all 33 base mounts. Each used at least two main-magazine cycles and an eight-second projectile drain. All cadence checks passed within the recorded frame/initial-shot allowance. Fractional capacity can change individual reload sizes.
- 85 actual-card cases: real truck owner, damage/rate/capacity/reload cards, 100% critical chance and +40% critical damage, real `RollCrit`, and the actual private shop `FiringDps` calculation. All 85 shop calculations matched. All 50 nonrocket direct-hit damage totals matched expected emitted-shot damage (maximum relative error 0.000000053, well under 0.001%). All 35 rocket totals were positive and no greater than the full-hit bound; blast losses are not a direct-hit formula failure.
- 16 specialty cases: all 15 rocket base weapons against 25 dummies, plus the ship cannon against eight dummies in a line. The ship cannon measured about 381 HP/s in the line versus 65 HP/s on one target; Smerch measured about 5,444 HP/s against 25 versus S-8 at 1,107 HP/s. These are target-formation-dependent observations, not universal DPS multipliers.
- Four 55-second cases compared Burya and all three ZU-23 tiers and observed the PKT reloads. All cadence checks passed. Burya measured 393 HP/s versus quad ZU-23 at 349 HP/s in that finite window, despite costing 56% more before correction; steady-state estimates are 360 and 334 HP/s respectively.

The existing invulnerable ant dummies were used throughout. `AntManager.Ant.dummyDamageReceived`/`dummyHitsReceived` count damage after defenses at the existing dummy return and reset on pooled spawn; health is never subtracted. Tests used unobstructed temporary controllers on the polygon, real weapon assets/projectiles/spread/falloff/guidance and isolated fresh Temp saves. They verify firing and damage math rather than model sockets or truck clearance. Finite-window HP/s includes initial magazines, partial final cycles and actual hits, so it need not equal steady-state theoretical DPS. Armor uses the existing normal/explosive multipliers, not a caliber penetration bonus. Main fire-rate cards do not accelerate the separate coax timer; the shop agrees with that runtime rule.

| Corrected base mount | Previous price | New price | Evidence / retained tradeoff |
|---|---:|---:|---|
| 61-K | 850 | 550 | About 57 versus ZU-23's 91 observed near HP/s; theoretical sustained 54.4 versus 83.4. Its 44 m range and tighter spread retain a role versus ZU-23's 33 m, but do not justify the old higher price. |
| Burya-6 | 4,800 | 3,500 | Similar sustained output to quad ZU-23, shorter range, wider spread and greater weight; longer continuous burst and slightly faster turning retain a modest premium. |

61-K cumulative acquisition is now 550 / 1,150 / 2,425 (stored upgrade increments 600 / 1,275). Live parts and generation definitions match. Existing ownership/unlocks remain unchanged; ammo/optics retain their formulas and follow the lower root prices. Other prices were retained rather than inferred from raw DPS alone; very large blasts, piercing, range, handling, per-hit damage and burst windows have distinct uses.

Final compilation passed with no new console errors. All 85 cumulative price chains and family-shared ammo/optics quotes passed 935 assertions. The updated-price shop audit at 0.6/0.8/1.2 retained the same 157 existing findings as the initial shop audit, with no increase. Fresh test saves and transient probes were removed after stopping; audio, input, speed and captured preferences were restored. No player save was loaded.

## Initial focused verification (2026-11-16)

Compilation passed with no new console errors. Audited all 85 shop weapons (52 variants): normalized projectile stats, firing units, capacity, base/upgraded firing and full-cycle sustained ratios, cumulative acquisition prices and shared ammo/optics quotes; 9,475 assertions passed. All 33 base seeds and all 85 incremental generator/live prices matched. Fractional capacities passed 24 cases of 300 refills.

Controlled calls to the actual magazine/scheduling methods produced 52/104/208 shots for one/two/four units over 20 seconds at 5, 15, 30, 60, 144 and 240 FPS, including rate/capacity/reload upgrades. Each completed 13 shared reloads; completion times differed by less than one simulation frame. Empty/manual reload, fixed order and rocket-stub hide/refill checks passed. This controlled method check does not simulate aiming or projectile collisions.

Measured combat below used fresh isolated Temp saves, muted audio and disabled player input. Each approximately 10-second probe used stationary stunned workers, actual spread/projectiles, no cards or special ammo, and a temporary unobstructed controller. Endpoint damage excludes projectiles still in flight; arbitrary partial cycles and accuracy mean these are observations, not the theoretical complete-cycle ratios.

| Weapon | Targets | Observed main shots | Observed HP/s |
|---|---:|---:|---:|
| Pump shotgun | 1 | 10 | 11.1 |
| Pump shotgun x4 | 1 | 37 | 29.4 |
| ZU-23 + PKT | 5 | 54 | 84.9 |
| ZU-23 + PKT x4 | 5 | 214 | 339.2 |
| S-8 | 1 | 24 | 81.5 |
| S-8 x4 | 1 | 93 | 289.4 |
| S-8 | 5 | 24 | 351.2 |
| S-8 x4 | 5 | 93 | 1,346.6 |

Shop mount and ammo UI audits ran at 0.6/0.8/1.2 (2177×1225). They retained 157/141 existing typography/layout findings across the garage and HUD, including unchanged Maxim details; these are not clean UI-audit results. No new layout was introduced. Play Mode stopped, only agent-owned saves were removed, and input/audio/preferences restored. No player save was loaded; no further prices were changed from this limited combat evidence.

## Where the code is
- `Assets/Prototype/Weapons/*.asset` (`fireRate`, `damage`), seeded in `PrototypeSceneBuilder.BuildWeapons` (assets are only seeded on creation, so both were edited).
- Shot gap = 1 / (per-unit fireRate × FiringUnitCount), with shared magazine/reload scheduling in `WeaponController.Magazines.cs`. Ammo pack size: `AmmoInfo.PackRounds` (`AmmoType.cs`).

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
