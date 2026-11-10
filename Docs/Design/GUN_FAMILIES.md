# Gun families G01-G10 (non-rocket weapon rework)

**Status:** built 2026-11-06; models from Blender, specs/prices first-pass, not play-tested (see Known gaps).

## Where the code is
- Models: `Docs/Blender/scripts/gun_families_g.py` -> `Assets/Models/Weapons/G<NN>_<Name>_x<1|2|4>.fbx` (29 files; Maxim has x2/x4 only). Nodes `_Yaw` stub, `_Pitch`, `_Muzzle_N`, `_Coax_N` (ZU-23 PKT). Wired by `RocketWeaponModels.GunSpecs()` (the common cradle replaces the FBX pedestal; a launcher placeholder is built if an FBX is missing).
- Stats: `PrototypeSceneBuilder.GunFamilies()` (`Fam` table, one row per gun; tiers derived), price ladder in `BuildPartCatalog`, towers in `SetupTowers` (tower_dshk / tower_dshk_twin).
- Chain: x1 -> `_twin` (x2) -> `_quad` (x4) via `TruckPart.upgradeOf`; `TruckPart.Root` / `FullPrice` used by ammo keys, town unlocks, `WorldActions.WeaponCost`; garage list shows twin and quad indented. Maxim: the base part `maxim` is already the x2 model (default, free), `maxim_quad` is its upgrade.
- ZU-23 coax: `WeaponDefinition.coax*`, `WeaponController.FireCoax` (PKTs fire in step with the main gun, own 250-round belt per gun, reload 6 s).
- Old saves: `PartCatalog.LegacyWeapon` maps hmg127 -> maxim, hmg127_twin -> maxim_quad, gun50 -> gun61k, canister -> gun72k.

## Look (x2 / x4)
Modelled on the M45 quad mount photo: all barrels on ONE shared cradle. x2 = two barrels side by side, an ammo box outside each; x4 = 2x2 block (two columns, two barrels each), shared cradle block between the columns, rear yoke, one ammo box per column. All barrels fire together each shot (salvo): same rate as the single, n projectiles per shot.

## Decisions and deviations
| Choice | Why |
|---|---|
| Removed: hmg127, gun50 (+ twins, old towers); the naval canister was removed by mistake and is back as the ship cannon (SHIP_CANNON.md). Kept: spas12, minigun, cannon20, cannon30, gun80, howitzers, rockets, Burya | User answer: keep SPAS, minigun and the cannons; towers get the new family |
| "N shots/min" is the rate of the whole gun; x2 / x4 fire all barrels together (`WeaponDefinition.salvo`), so rate is unchanged and a shot uses n rounds (magazine scales with n; corrected 2026-11-06, first version multiplied the rate) | Matches the existing twin rule; Maxim 250 / 500 as specified |
| Rotation (yaw / pitch deg/s) identical for every tier of a gun | Only "basic rotation" was given; set via `baseTurnSpeed` + `pitchSpeedFactor` |
| Damage by caliber (Maxim 2, DShK 4, KPVT 5.5, 23-25 mm 7-8, 30 mm 12 splash 2, 37 mm 20-22 splash 2.5, 57 mm 50 splash 3.5) | First pass between the old 12.7 / 20 / 30 / 50 / 80 mm guns |
| Reload by size: MG 4-5 s, small cannons 3-5 s, belts 6-8 s; x2 +15 %, x4 +30 % | User chose "by size" |
| Spacer class: x4 one class up; M45-style width | Clearance system uses class radius |
| Weights per family, x2 = 1.6x, x4 = 2.8x | `WeaponDefinition.WeightKg` |
| No innate blast or pierce on any non-rocket gun (splash 0, piercing 0); explosive / piercing packs are accepted everywhere except rockets | User, 2026-11-06: only rockets carry the explosive trait; kept guns (30 mm, 80 mm, howitzers) lose their splash too |

## Known gaps
- Balance not tuned against the Director ([[balance-vs-director]]): the start gun is now two Maxims (about 40 DPS vs 36 before).
- Models are low-poly PS1 geometry, no per-gun detail passes (no perforated DShK jacket, no real 2A11 feed).
- Coax PKTs share the main gun's projectile model (they do have their own ammo line, see the 2026-11-07 log entry).
- Not play-tested: garage listing of 3 tiers, coax fire, tower swap, old-save migration.

## Implementation log
- 2026-11-06: first version (29 models, 10 families x 3 tiers, towers, coax, migration).
- 2026-11-06: fix: x2/x4 fire a salvo at the single's rate instead of multiplying the rate.
- 2026-11-06: salvo guns play one report per barrel (deeper, thicker); each barrel fires from its own muzzle.
- 2026-11-06: fix: `MB.box` faces were wound inward (boxes vanished from some angles under back-face culling); winding reversed, all 29 FBX re-exported.
- 2026-11-06: fix: removed canister is back as the ship cannon (SHIP_CANNON.md); non-rocket guns have no innate splash/pierce; garage order by caliber, Burya before rockets, RPG-7 medium.

- 2026-11-06: removed cannon20 and cannon30 (+twins): builder specs/ladder, assets, prefabs, debug buttons. Old saves map to weapon_zu23 / weapon_gun2a11 (+_twin) via PartCatalog.LegacyWeapon; BMP-2 cannon now clones gun2a11. Not compiled in editor; rebuild the scene to refresh PartCatalog.asset.
- 2026-11-07: x2/x4 variants (ids ending _twin/_quad, plus the Maxim base) turn 1.5x faster, yaw and pitch (`WeaponDefinition.TurnSpeed`); every weapon except spas12 has its spread cone cut 25% (`WeaponDefinition.EffectiveSpread`, also the ZU-23 coax PKT). Runtime only, no asset rebuild needed. Not compiled or play-tested; the dispersion cut may need a Director balance check ([[balance-vs-director]]).
- 2026-11-07: balance pass (user: buff the weak, turn-rate floor by size class). Sustained DPS (magazine + reload) of the x1 guns was far off their price: 72-K 9.7 -> 40 (dmg 8 -> 18, mag 7 -> 15, reload 4 -> 3), 61-K 22.6 -> 54 (dmg 22 -> 34, mag 5 -> 10, reload 3 -> 2.5), S-68 28.6 -> 96 (dmg 50 -> 80, mag 4 -> 12, reload 5 -> 4), DShK 22 -> 33 (dmg 4 -> 6). Fire rates untouched (near-real rates rule). x2 / x4 tiers follow (same damage, magazine x n, reload x 1.15 / x 1.3). Rockets: S-24 reload 9 -> 5 (73 -> 112 DPS), Smerch reload 20 -> 14 (180 -> 229), Uragan 14 -> 10 (190 -> 240), Kornet reload 2.4 -> 1.5 (93 -> 124). Turn floor (yaw / pitch deg/s, pitch = 75%): S 60/45, M 45/34, L 35/26, XL 25/19; only values below the floor were raised (Maxim and DShK 42,24.5 -> 60; 72-K, KPVT, ZU-23, ZK453 -> 45; 61-K, S-68 -> 35; Smerch and 152 mm howitzer 24 -> 25.2). The x1.5 multi-barrel bonus applies on top. Untouched on purpose: minigun, SPAS, ship cannon (pierces 8), 2A11, AZP-23, 80/122 mm, tower guns (base defence balance). Builder `Fam` rows and rocket specs updated; the live assets were written through the editor (damage is only seeded at creation). Director not re-tuned: only the bottom of the ladder got stronger, but check kill speed on the test polygon ([[balance-vs-director]]). Not play-tested.
- 2026-11-07: weapon price rebalance (user: prices were forgotten in the damage/turn pass). Price was far off sustained DPS (61-K 3.1x, S-68 3.6x, 152 mm 7x, Burya 3.8x too dear; DShK, minigun, SPAS, Fagot, quads too cheap; twins of RPG-7/Fagot/Kornet cheaper than their single). Model: effective DPS (magazine + reload, splash x(1 + 0.2 per m up to 8), guidance x1.2/1.3, pierce) -> total price 6.6 x eff^1.1 x hit factor ((dmg/20)^0.25, 0.75..2.2); a tier's price is the cumulative total minus the previous tier. Applied as the geometric mean of old and model price (no economy shock), rounded (5/25/50/100), upgrade capped at 0.9 x everything below it. Examples: DShK 150 -> 190, 61-K 1700 -> 1000, S-68 3600 -> 2250, 152 mm 12000 -> 6650, Burya 16500 -> 7600, TOS-1A 12000 -> 15200, Fagot 1500 -> 2000, 2A11 x4 upgrade 3400 -> 3300. Maxim stays free. Sources: `Assets/Prototype/Parts/weapon_*.asset` basePrice + builder ladder. Director: rating is DPS-based, unaffected. Not play-tested; the model script is `pfit.py` logic (see this line).
- 2026-11-07: ZU-23 coax PKTs are independent: own timer (`WeaponController.TickCoax`), shoot whenever the barrel is on a target or the trigger is held (also while the main gun reloads), own 250-round belt and 6 s reload, and a "ПКТ" ammo line with bar under the main gun in the HUD (`GameUI.UpdateAmmo`). Checked in play: main gun reloading while the PKT kept firing, both lines visible.
- 2026-11-07: x2 / x4 guns (non-rocket salvo) fire barrel by barrel instead of all at once: the gap between shots is 1/rate/barrels with +-30% jitter and a 30% chance to pick a random muzzle (`WeaponController.Sequential`, up to 3 catch-up shots per frame for very high rates). HUD shows one ammo bar per barrel (and one PKT bar per coax gun). Garage lists weapons by sustained DPS (weakest first, `GarageView.SustainedDps`) and shows "≈N ур/с" in the info line. Compiles clean; not play-tested.

- 2026-11-07: brass casings are now one stream per barrel (x2 / x4 guns eject from each barrel, outer barrels to their own side) and mesh particles by caliber class (rifle / heavy / cannon / shotgun hull, procedural lathe meshes in ImpactFx; Blender FBX at Resources/Casings/Casing_<Rifle|Heavy|Cannon|Shell> overrides). Compiles offline; not play-tested.
- 2026-11-08: KPVT damage 5.5 -> 9 (x1/x2/x4): the 11-07 balance pass raised DShK 4 -> 6 but left KPVT at 5.5, so the bigger gun hit weaker per shot. Not play-tested.
- 2026-11-08: per-shot damage now rises with caliber: KPVT 9, ZU-23/AZP-23 7 -> 12, ZK453 12 -> 22, 2A11 20 -> 28 (x1/x2/x4). DPS of those guns rises accordingly; not play-tested, Director not retuned.
- 2026-11-09: GunBelt now covers every gun under 57 mm (added 72-K, 61-K, ZK453, AZP-23, 2A11; S-68 stays beltless) and belts hang 16 rounds instead of 7. Compiles offline; not play-tested.
- 2026-11-09: hanging gun belts take the colour of the mount's ammo belt: round i shows belt slot i % 4 (`TruckAmmo.Effective`, `GunBeltRounds`, recoloured on `TruckAmmo.Changed`); Standard stays brass, specials use `AmmoInfo.Tint`. Compiles, not play-tested.
- 2026-11-09: belt redesign: dark link per round, brass case, and the gun's own projectile model (`WeaponDefinition.projectileModel`, scaled to the round size) laid sideways as the bullet; falls back to a brass cylinder without a model. Checked visually on the Maxim with poison/fire/electric slots; other families not checked.
- 2026-11-09: belts redesigned again: rounds now point along the barrel (+z) and the bullet sits half inside the brass case. Minigun (W05) and twin (W06) Pitch meshes rebuilt in Blender (6 barrels, clamp rings, rear drum, grips, side ammo box; Yaw pedestal unchanged; exported with bake_space_transform=False to keep the nested-node axis quirk the postprocessor expects) and given belts (GunBelt.TryFamily W05/W06 entries). Checked in play on W05; the twin and low-poly pass not checked.
- Minigun Yaw (pedestal/yoke) rebuilt in Blender, old leftover legs and bar removed. The game uses the baked prefab and YawBase: export FBX with bake_space_transform=False, then run GunBaseBuilder.BuildAll().
- 2026-11-10: x4 (`_quad`) guns W20 80 mm, W21 SPAS-12, W22 122 mm, W23 152 mm and ship cannon x2/x4 (W24/W25), built in Blender from the twin/single meshes (2x2 barrels, olive cheek plates + spine; exported bake_space_transform=False), registered in `GunBaseBuilder.Bases.more` and `WeaponSpec.quadModel`. Quad = salvo, mag x4, price list in PrototypeSceneBuilder. Prefab bounds/muzzles checked; not play-tested.
