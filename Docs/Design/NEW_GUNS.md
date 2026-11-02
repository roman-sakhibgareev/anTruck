# New guns: minigun, 50 mm, naval canister, 80 mm, 122 mm and 152 mm howitzers

**Status:** built, compiles (0 errors). Assets generated and checked in the editor (all 19 weapon definitions load their model, projectile and swept profile; every model has Yaw, Pitch and Muzzle nodes). A 152 mm howitzer was fired in Play Mode on a KrAZ-255 (shots at 0.5/s, shell bursts, ants killed, stat panel correct). Balance is a first pass and not play-tested beyond that. The big guns were not looked at on the truck in the garage (see gaps).

## Model list found
Unity had W01-W04 (SPAS-12, 12.7 mm, twins) and W07-W10 (20/30 mm, twins). `blenderAgentDirectory/Weapons` also held models that were never imported:

| Model | Imported now | Gun | Twin model | Projectile |
|---|---|---|---|---|
| W05 / W06 | yes | Миниган | yes | P03_Bullet_Minigun |
| W11 / W12 | yes | Пушка 50 мм | yes | P06_Shell_50mm |
| W13 | yes | Морская картечница | none | P07_Canister |
| W14 / W15 | yes | Орудие 80 мм | yes | P08_Shell_80mm |
| W16 / W17 | yes | Гаубица 122 мм | yes | P09_Shell_122mm |
| W18 / W19 | yes | Гаубица 152 мм | yes | P10_Shell_152mm |

Also imported: spacers `SP_L_025/050/100` and `SP_XL_025/050/100` (the catalog only knew S and M). The projectile models P01-P10 were already in Unity and identical to the agent's.
The agent folder's W01-W04 and W07-W10 differ from the Unity copies (re-exported 2026-10-16 with new upgrade nodes). They were NOT copied: it would change the look and sockets of guns already in the game; do that together with the Upgrade-kit integration.

## Where the code is
- `Assets/Scripts/Editor/PrototypeSceneBuilder.cs`: `WeaponSpec` list (`twinModel`, `minMass`, `blockAmmo` fields), the price ladder in `BuildPartCatalog`, L/XL spacer classes in `BuildSpacerCatalog`.
- `Assets/Prototype/Weapons/*.asset` (new: minigun, gun50, canister, gun80, howitzer122, howitzer152, and `_twin`), `Assets/Prototype/Parts/weapon_*.asset`, `PartCatalog.asset`, `SpacerCatalog.asset`.
- `WeaponDefinition`: new `minChassisMassKg`, `ammoBlockMask`, `Accepts(AmmoType)`, `FitsChassis(TruckSpec)`.
- `TruckAmmo.Resolve(mount, weapon)`; `ProjectileSystem.Explode` (ammo status on shell bursts); `WorldActions` (purchase gate, chassis change); `GarageView` (disabled deal, scrolling list); `MenuUI.HelpInterface` (one Help line); `DebugOverlay`/`DebugOptions` (weapon stepper).

## Stat table (range is the common 40 m for all, `WeaponDefinition.CommonRange`)
DPS = damage x pellets x shots/s, one target, point blank. Twin = two barrels, rate x2, spread x1.15, turn x0.9, recoil x1.2 (existing pattern). Price: single / twin upgrade / twin bought straight (single + upgrade).

| Gun (id) | Dmg x pellets | Shots/s | DPS | Burst | Spread deg | Turn x (deg/s) | Price single / twin upg / twin direct | Min chassis | Spacer | Packs refused |
|---|---|---|---|---|---|---|---|---|---|---|
| Пулемёт 12,7 (hmg127) | 3.6 | 10 | 36 | - | 4.5 | 1.2 (144) | 0 / 150 / 150 | any | S | - |
| SPAS-12 (spas12) | 2.4 x 8 | 2.5 | 48 | - | 15 (falloff to 30% at 35 m) | 1.5 (180) | 60 / 130 / 190 | any | S | - |
| Пушка 20 мм (cannon20) | 6.25 | 10 | 62 (+45% free pierce) | - | 3 | 1.0 (120) | 120 / 260 / 380 | any | M | - |
| **Миниган** (minigun) | 2.4 | 30 | 72 | - | 6 | 0.9 (108) | 200 / 380 / 580 | any | S | - |
| Пушка 30 мм (cannon30) | 12 | 5 | 60 | 2.5 m | 2.25 | 0.7 (84) | 500 / 960 / 1460 | any | M | - |
| **Пушка 50 мм** (gun50) | 36 | 3 | 108 | 3 m | 1.8 | 0.55 (66) | 800 / 1500 / 2300 | 4.0 t (ZIL-130+) | L | explosive, piercing |
| **Морская картечница** (canister) | 6 x 20 | 1.2 | 144 (point blank; 20% at 30 m) | - | 21 (falloff 6..30 m, min 20%) | 0.6 (72) | 1100 / - / - | 6.0 t (ZIL-131+) | L | explosive |
| **Орудие 80 мм** (gun80) | 90 | 1.6 | 144 | 4 m | 1.5 | 0.4 (48) | 1600 / 3000 / 4600 | 6.0 t (ZIL-131+) | L | explosive, piercing |
| **Гаубица 122 мм** (howitzer122) | 220 | 0.8 | 176 | 5 m | 1.2 | 0.28 (34) | 2600 / 4900 / 7500 | 7.0 t (KamAZ, Ural, KrAZ) | XL | explosive, piercing |
| **Гаубица 152 мм** (howitzer152) | 480 | 0.5 | 240 | 7 m | 1.2 | 0.2 (24) | 4000 / 7600 / 11600 | 10.0 t (KrAZ-255 only) | XL | explosive, piercing |

Burst damage is full to every ant in the radius (existing `Explode` rule), so the shells' real value is area damage; single-target DPS only climbs from 36 to 240. Chassis masses: GAZ-AA 1.8 t, GAZ-53 3.3, GAZ-66 3.4, ZIL-130 4.3, ZIL-131 6.1, KamAZ 7.1, Ural 8.4, KrAZ 11.0.

## Rules
- **Ladder** (garage list order): 12.7, SPAS, 20 mm, minigun, 30 mm, 50 mm, canister, 80 mm, 122, 152, each twin is listed under its single (existing garage pattern). Price rule for new twins: upgrade price ~1.9x the single, rounded; the canister has no twin model, so none.
- **Ammo packs.** Heavy shells (50, 80, 122, 152) always burst, so explosive and piercing packs are refused (`ammoBlockMask`); the round goes out as standard and no pack round is used (the selector still shows the picked kind). The canister refuses explosive (20 pellets x a burst each would be 20 explosions per shot). Poison, fire, electric and frozen work on everything. Before this change a splash weapon (30 mm) ignored those four kinds entirely; now `ProjectileSystem.Explode` applies the status/shock to every ant in the burst, so the 30 mm gets it too.
- **Chassis fit.** Guns need `minChassisMassKg` (table). The garage shows a disabled deal "Нужна машина от N т", `WorldActions.TryPurchasePart` refuses it, and switching to a lighter chassis moves guns that no longer fit to storage (`TrySelectChassis`). The existing clearance rule (spacer choice) is unchanged: checked on GAZ-AA, ZIL-131 and KrAZ-255 with all 19 guns, every gun passes the README rule/level clearance on every chassis with L/XL spacer stacks (no warnings). The mass rule is therefore a balance gate, not a geometric one. The debug overlay ignores it.
- **Weapon storage on death** (GARAGE_WEAPONS.md): unchanged and generic by part id. Installed guns are lost on death, so losing a 4000-biomass howitzer hurts: it is the intended risk, no special case. A gun in storage on a chassis that cannot carry it simply cannot be mounted until a heavy chassis is back.
- **Damage kinds / kill feed.** There is no per-weapon kill feed. Shell bursts already show the Explosion damage-number kind and blood from splash; nothing new needed.
- **Stat panel.** The existing lines cover the new guns: damage (x pellets), rate, spread, turn speed, burst radius (`Разрыв: N м`), falloff line for the canister. The list row shows damage/rate/range.

## Decisions and deviations
| Choice | Why |
|---|---|
| Guns >=50 mm are splash shells with radius 3/4/5/7 m | Task asked for splash/explosive on the heavy end; 30 mm already had 2.5 m |
| Weight gate by chassis mass, not a new "slot class" | Smallest rule that uses data we have (`TruckSpec.massKg`); readable in tonnes |
| Spread: hand-set base x1.5 (listed values are final) | The x1.5 rule for non-SPAS; canister as a shotgun at 14 x 1.5 = 21 deg (SPAS is 15) |
| Minigun 30 shots/s (twin 60) | Real miniguns fire 50-100/s; capped for projectile load, never measured |
| Explosive/piercing packs refused on shells | They would be wasted: shells already burst, a burst ignores piercing |
| `Resolve` returns standard without consuming when the pack kind is refused | Does not eat the pack; HUD still shows the selected kind (gap) |
| Garage list scrolls (wheel over the list) | 19 weapon rows did not fit the 9 fixed rows, the heavy guns were unreachable. Title shows `a-b/n`; Help page got one line |
| New fields always follow the builder spec (like `piercingChance`) | Existing assets get `minChassisMassKg = 0` / mask 0, nothing changes for old guns |
| Old W01-W10 FBX left as they are | See model list |
| Part assets for new guns created with the prices above; old prices untouched | `Part()` only seeds on creation |

## Known gaps
- Balance: nothing beyond one 152 mm firing test. Damage-per-biomass, burst radius at full damage (7 m on a crowd), turn speeds (152 mm = 24 deg/s) and the price ladder are guesses. 11,600 for a direct 152 mm twin may be out of reach or trivial depending on income.
- Not viewed: the heavy guns on the truck in the garage (labels and darkness hid them in captures), projectile look in flight, the minigun's barrels (no spin animation), muzzle flash sizes. Dead zone next to the truck is large with the 152 mm (front 3.9 m, KrAZ).
- Minigun twin = 60 projectiles/s, canister = 24 pellets/s with falloff: load not profiled.
- HUD ammo strip shows the selected kind even when the gun refuses it.
- Chassis switch removal of too-heavy guns and the purchase gate were not exercised in Play (compiles; fit rule evaluated in editor on all chassis).
- Heavy guns need a heavy truck: the player finds KrAZ-255 last, so the 152 mm is a late-game goal by design.
- The garage in the capture ran with `GameManager.NewGame()` on a clean profile; existing saves keep their loadouts.

## Process notes
- Scene was NOT rebuilt (other sessions have uncommitted scene edits). Assets were generated by calling `PrototypeSceneBuilder.BuildSpacerCatalog / BuildWeapons / BuildPartCatalog` by reflection from an `eval_file` (same asset paths, so the scene's references stay valid). A normal `Build Scene` gives the same assets.
- Unity creates `.meta` files for the 17 new FBX; they are committed with the models.
- `Assets/Prototype/PartCatalog.asset` also contains another session's earlier uncommitted line (`cargo_giant`); it is part of the file as it is now.
- The shared editor was stopped and restarted by other sessions several times during testing; play tests were repeated.

## Implementation log
- 2026-10-17: found 17 un-imported weapon FBX + 6 spacers, added 6 guns (+5 twins), ladder, fit rule, ammo refusal, shell statuses, scrolling garage list, debug weapon stepper. Compile verified; firing test with the 152 mm.

## Fix: guns floated behind the truck (2026-10-17)
**Cause:** the FBX of W05, W06, W11-W19 (and the L/XL spacers) were exported with their showroom-row position on the root node (e.g. W11 at x -19.9, z -16; W18 at -43, -16). `TruckWeapons.Build` instantiates the model with its local position, so the whole gun sat that far from the mount, off behind the truck. The older W01-W10 have root at 0, so they were fine. Yaw/Pitch/Muzzle nodes, scale and rotation were correct (checked: pitch at y 1.65, muzzle reach as in the spec).
**Fix:** `BlenderModelPostprocessor` zeroes the root position for `Assets/Models/Weapons/` and `Assets/Models/Spacers/` on import; folders reimported. No change to `TruckWeapons`.
**Verified:** in Play Mode, for all 8 chassis (GAZ-AA, GAZ-53, GAZ-66, ZIL-130, ZIL-131, Ural, KamAZ, KrAZ) with 12.7 mm, minigun, 50 mm twin, 152 mm and 152 mm twin: the pitch pivot sits exactly at x=0, z=0 over the mount, y = spacer stack + 1.65. A garage capture of the 152 mm on KrAZ shows it centred over the truck. Not captured per chassis (garage is dark, labels cover the truck); the numeric check covers it.
**Gap:** if the Blender agent re-exports these files with a different root offset the postprocessor still zeroes it; if their origin is wrong inside the mesh, it would not be caught.
- 2026-11-02: SPAS-12 spread 15 -> 10 deg (twin 17.25 -> 11.5). New `WeaponDefinition.knockback` (m/s shove per pellet hit, via `AntManager.Knock` on the dozer's decaying `shove`, capped 5 m/s; giants x0.15, shields x0.5, queen immune): SPAS 0.7. Not play-tested.
