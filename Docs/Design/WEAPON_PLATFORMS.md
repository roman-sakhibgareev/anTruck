Status: IMPLEMENTED 2026-10-31 (user approved every decision below). Compiled and checked on all 8 trucks in play (test polygon). Not yet played through a real run. Balance numbers are first guesses.

## Where the code is (after the rework)
- `Truck/TruckPlatforms.cs`: runtime mount layouts per truck from `TruckSpec` numbers (`PointsOf`), set prices `SetPrices`, mount kinds (`MountKind` Main / Ring / Tail / Trailer, `MountLimitKg`), extension pieces from the Blender kit `Resources/Platforms/PL_Kit.fbx` (placeholder boxes without it), frame obstacles for the clearance, outrigger jacks, `"weapons"` payload on the rigidbody. Hooked in `TruckChassis.Select` (play mode only; edit mode keeps the FBX racks).
- `TruckSpec.PayloadKg` / `MaxMounts`, `WeaponDefinition.WeightKg` (gun-family entries from GunFamilyCatalog, other ids from the existing fallback table, twin x1.6; `weightKg` field overrides), `LightMountKg` = 600.
- `TruckWeapons.FitProblem(mount, weapon, geometry)`: mount class -> payload -> cradle overlap. Russian reason, used by `WorldActions.TryPurchasePart` and the garage deal / row label. `StandFor` (cached pedestal height; tail = `ChooseTailStand`), `RefreshNeighbourClearance` (LateUpdate after any install), `KindOf`, `PreviousSet`.
- Truck-bound upgrades: `TruckLoadout.RefitMounts(from, to)` parks the old truck's wheels / armor / body / tank / platform sets / trailers / engine in `TruckState.parkedTrucks` (`ParkedTruck`, `GameState.cs`) and puts on the new truck's (defaults if never driven); the guns stay on their truck too (`ParkedTruck.weapons` / `trailerWeapons`); a never-driven truck gets the default gun. Parked guns stay owned (`EnsureStock` counts them, `WeaponSpare` excludes them); the garage offers one for free as "Снять с «...»" and asks Yes/No (`GarageView.AskConfirm`), `TakeWeaponFromParked` moves it. Equipment ("Оснащение"), skills and ammo stay with the player. `OwnsMountSet` = any bit at or above the set.
- Trailers: `TruckTrailers.PayloadKg` 1500, real gun weight in the trailer mass, prices 1500 / 4000. v2: the rotary gun fits the small trailer; heavy trailer (6000, 9 t) carries the MLRS; see TRAILERS.md.

# Weapon platforms, payload and gun-count balance

## Where the code is now
- Platforms = 4 mount sets baked into every truck FBX (`<id>_Platform_Single`, `_Rack_2/3/4`, `_Rack_N_Mount_M` empties; unused `_Sponson_L/R` on Ural/KamAZ/KrAZ). Names and prices hardcoded in `Editor/TruckChassisBuilder.BuildMountSets` (0 / 200 / 450 / 800, same on every truck).
- Ownership: `TruckState.mountSet` + `ownedMountSets` bit mask, shared by all chassis (`TruckLoadout.SetMountSet`, `WorldActions.TryBuyMountSet`). Lost on death.
- Weight gate: `WeaponDefinition.minChassisMassKg` vs `TruckSpec.massKg` (curb weight). Trailer mounts skip it.
- Pedestal height: `TruckWeapons.ChooseStandHeight` checks the gun against the truck body only.
- Trailers: `TruckTrailers.Prices` = 1200 / 3300, any gun, `GunMassKg` = 220 for every gun.

## Findings
### Geometry (measured from the FBX in Blender)
All rack mounts stand on the truck centreline at one height (2.2-3.1 m, a lattice tower over the bed, mount 1 of Rack_4 cantilevered over the cab).

| Truck | Rack_2 gap | Rack_3 gaps | Rack_4 gaps (cab mount first) |
|---|---|---|---|
| GAZ-AA | 1.30 | 0.58 / 0.59 | 1.29 / 0.58 / 0.59 |
| GAZ-53 | 1.30 | 1.23 / 1.23 | 1.38 / 1.23 / 1.23 |
| GAZ-66 | 1.30 | 1.10 / 1.10 | 1.68 / 1.10 / 1.10 |
| ZIL-130 | 1.30 | 1.30 / 1.30 | 1.42 / 1.30 / 1.30 |
| ZIL-131 | 1.30 | 1.14 / 1.14 | 1.86 / 1.14 / 1.14 |
| Ural | 1.29 | 1.39 / 1.38 | 1.73 / 1.39 / 1.38 |
| KamAZ | 1.30 | 1.45 / 1.45 | 2.66 / 1.45 / 1.45 |
| KrAZ | 1.30 | 1.45 / 1.45 | 2.17 / 1.45 / 1.45 |

Room a gun needs from a neighbour at the same height = its barrel reach + the neighbour's cradle radius: minigun 1.0, SPAS 1.4, 12.7 mm 1.6, 20 mm 2.2, 30 mm 2.6, 50 mm 3.4, 80 mm 3.9, 122 mm 5.0, 152 mm 6.1, MLRS 3.3-4.5 m.
**Every gun except the minigun hits its neighbour on every rack of every truck.** Nothing in code prevents it (no gun-vs-gun check, no fire sectors).

### Balance
1. **Mounts are the cheapest upgrade in the game and the strongest.** Rack_4 = 800 bio = x4 firepower. One heavy gun costs 5,000-46,000. Same price on a GAZ-AA and a KrAZ.
2. **Gun count does not grow with the truck.** GAZ-AA carries 4 guns + 2 trailers like a KrAZ. Finding a bigger truck only unlocks heavier guns.
3. **Trailers bypass the weight gate.** A GAZ-AA can tow a 152 mm howitzer, TOS-1A or Smerch on a 450 kg one-axle trailer. Every gun weighs 220 kg on a trailer; on the truck guns weigh nothing at all.
4. **Weight gate holes.** `rocket_block_12` needs 12 t, heaviest truck is 11 t: unmountable on any truck (15,600 bio, trailer only). Uragan (11 t) = KrAZ only. Ural (8.4 t, found 6th) can carry what KamAZ (7.1 t, found 7th) cannot (S-24 at 8 t).
5. **Weapon price outliers** (sustained DPS incl. reload, splash weighted roughly):
   - Too cheap: TOS-1A 7,500 and Uragan 8,200 are by far the best area damage per bio in the game; 50 mm single 1,600 beats everything near it.
   - Too expensive: Burya-6 36,000 (point DPS 360, no splash), S-24 pod 14,400 (73 sDPS), rail missiles 13,600 single, block-16 8,400, S-13 pod 6,600.
   - Twin upgrade ratio is random: rail missiles twin = 0.24x single, RPG 0.47x, Fagot 0.95x, 50 mm 2.8x, 80 mm 2.5x, 122 mm 2.5x. A twin saves a mount, so it should cost a bit less than a second single.

## Plan
### 1. Payload instead of the curb-weight gate (real physics, one rule for everything)
Each truck has a payload (t); each gun has a weight (t, twin x1.6); a platform frame has a weight. Sum must fit. Gun weight is added to the truck's rigidbody (slower, longer braking), like trailers already do.
Payload (real figures nudged to rise with the find order): GAZ-AA 1.5, GAZ-53 2.5, GAZ-66 3.0, ZIL-130 4.0, ZIL-131 5.0, Ural 6.0, KamAZ 7.5, KrAZ 9.0.
Gun weight (mount + ready ammo): SPAS 0.1, RPG / Fagot / 12.7 mm 0.2, minigun / S-5 / UB-32 0.3, S-8 0.5, 20 mm 0.6, 30 mm 1.0, S-13 / block-16 / rail ATGM 0.8-1.2, canister 1.5, 50 mm 1.8, BM-13 2.0, 80 mm 2.2, Burya / BM-21 / S-24 / Kornet top-attack 2.5-3.0, 122 mm 3.0, 152 mm 4.5, TOS-1A 6.0, Uragan 7.0, Smerch block-12 8.5.
Result: a GAZ-AA holds 2-3 light guns; a KrAZ holds one 152 mm + a light gun, or two 122 mm. Big guns compete with gun count, which is the trade-off the game is missing. `minChassisMassKg` goes away (or stays as a derived display "from N t").
Trailer: payload 1.5 t (light/medium guns only), real gun weight counts toward the trailer mass.

### 2. Realistic mount layouts per truck (replaces the lattice racks)
Real gun trucks (technicals, ZU-23-2 on Ural/KamAZ, BM-21 on Ural, 2B9 on GAZ-66) put the heavy weapon low on the bed over the rear axle on a steel subframe, small guns on pintles at the bed corners or a ring over the cab. Mount positions per truck, generated from `TruckSpec` numbers:
- **M (main)**: turntable on a bed subframe over the rear axle / bogie centre. Any size the payload allows. Heavy (>= 2.5 t) guns show folding outrigger jacks at the tail.
- **C (cab ring)**: ring mount on a pedestal standing on the cab roof (over the middle of the roof, pivot ~0.7 m above it; was a roll bar behind the cab until 2026-11-08; secret crawlers keep the roll bar). Small weapons up to 0.6 t; chassis with at least 6 t payload also take medium weapons up to 1.2 t. Covers the front arc.
- **T-L / T-R (tail pintles)**: posts at the rear bed corners, x = +-(halfWidth - 0.45). Light only, low; the main gun fires over them.
- Max mounts by truck: GAZ-AA 2 (M + C, the bed is 2.6 m), GAZ-53 / GAZ-66 3 (M + C + one tail), ZIL-130 and up 4.
Garage options stay "1/2/3/4 mounts" (save fields unchanged); a truck that cannot take N shows "нет места". The Sponson nodes get deleted.

### 3. No gun-vs-gun collisions (code)
- Mount size class on each socket (`Light` / `Any`): the garage refuses a gun over the class.
- Superfiring: pedestal height also clears the guns on lower neighbouring mounts (cradle + barrel swept volume), main gun above tail pintles; cab ring is the top.
- Fire interlock sectors: where a barrel would still meet a neighbour (barrel of a tail gun turned toward the main pedestal), the gun keeps tracking but holds fire and lifts over (like real cut-out cams). Computed per installed set, shown as a grey arc on the range ring.
- Garage install check: cradles may never overlap (gap >= rA + rB + 0.15 m); a gun that cannot fit next to its neighbour gets a disabled deal naming the mount.

### 4. Prices
- **Mounts** (own a count, works on every truck that has room): 2 mounts 400, 3 mounts 1,500, 4 mounts 4,000. Still cheap early (two light guns), real cost late.
- **Trailers**: 1,500 / 4,000 (a mount + a frame; light/medium guns only now, so they are no longer a heavy-gun bypass).
- **Weapons**, rule: price ~ effective damage per second, twin upgrade = 0.8x the single. Proposed changes: TOS-1A 7,500 -> 16,000, Uragan 8,200 -> 18,000, 50 mm 1,600 -> 2,200, Burya-6 36,000 -> 22,000, S-24 14,400 -> 8,000, rail missiles single 13,600 -> 7,000 (twin upgrade 3,300 -> 5,600), block-16 8,400 -> 5,000, S-13 6,600 -> 4,000, twins: RPG 850 -> 1,400, Fagot 1,900 -> 1,600, 50 mm 4,500 -> 1,800, 80 mm 12,000 -> 3,800, 122 mm 19,600 -> 6,200, 152 mm 30,400 -> 12,800. Smerch block-12 becomes mountable (8.5 t on KrAZ 9.0) at 15,600.
- Check after: no weapon outside +-30% of the bio-per-DPS line of its tier; play one run per truck class.

### 5. Models (Blender, MCP available: Blender 5.2.3, addon OK)
Per truck, new nodes in the truck FBX (same naming so `TruckChassisBuilder` keeps working): `<id>_Platform_Single` = subframe + turntable plinth over the rear axle; `<id>_Rack_2..4` = that subframe plus the cab roll bar with ring, tail posts, ammo boxes, ladder; outrigger jacks as a separate node `<id>_Outriggers` (shown when a heavy gun is on M). Steel channel sections bolted to the frame rails through the bed, no lattice towers, low-poly to match the PS1 look, existing truck paint material. Mount empties at the top of each plinth (the pedestal grows from there).
Blender request row + brief to add when building.

## Order of work
1. Payload + gun weights + mass on the rigidbody (code, data). 2. Layout sockets + size classes + install check. 3. Superfiring heights + interlock sectors. 4. Models in Blender, one truck first (ZIL-131) for the look, then the other 7. 5. Prices. 6. Play test per truck class; doc log.

## Decisions (user: "do all")
Payload system: yes. Mount caps 2 / 3 / 4: yes. Price table: applied.

## Deviations from the plan
| Plan | Done | Why |
|---|---|---|
| New nodes inside each truck FBX | Modular kit `PL_Kit.fbx` (10 unit pieces: rail, cross, turntable, post, ring plate, tail base, gusset, ammo box, jack, jack pad), assembled in code from the spec | One model serves 8 trucks; no FBX re-export or scene rebuild; sizes follow `TruckSpec` |
| Frame weight counts toward payload | Extensions (~300-500 kg) go on the rigidbody only | GAZ-AA would lose most of its 1.5 t |
| Grey interlock arc on the range ring | Dropped | Interlock removed 2026-11-01 (guns fire 360°) |
| Tail = light only | Tail takes up to 1.2 t on trucks with payload >= 6 t | Ural / KamAZ / KrAZ beds are wide |
| Owned sets reset per chassis | Per truck, like every other non-equipment upgrade (first build kept them across chassis; changed on user feedback) | User: a platform is bought for that truck |
| Set 3 = main + ring + one corner post | Set 3 = main + ring + a centre tail post; set 4 = two corner posts | User: a one-sided gun looks like it would tip the truck |
| Kit frame replaces the truck's bed | The truck's own FBX cargo bed (`<id>_Platform_Single`) stays; turntable, roll bar, tail posts, ammo boxes and jacks stand on its floor (`TruckPlatforms.Bed`: floor, front, rear, half width per truck, measured in Blender) | User: the first build floated, the second (own flatbed) clipped the wheels; the original beds clear them |

## Known gaps
- The main gun keeps the old pedestal rule (depress -10° over the cab), so heavy guns stand on tall columns (122 mm on ZIL-131: 1.59 m). A lower rule would bring back the front blind zone from the 2026-10-30 report.
- Neighbour obstacles are static cradle and column boxes. Barrel-vs-barrel clipping between two moving guns is not checked.
- The first install of a gun on a mount costs ~100-500 ms of clearance runs per truck (bisection; cached afterwards). Noticeable on a chassis switch with 4 guns.
- Death loses the parked trucks' upgrades too (as before, where everything went with the truck). Their guns are kept (they become storage spares), like the storage guns.
- Old saves: guns over the payload stay mounted until the next chassis change (only purchases are gated). Sets above `MaxMounts` fall back to the largest set the truck has.
- `minChassisMassKg` is still filled by the builder but only used as a fallback weight guess.

## Implementation log
- 2026-11-16: Family fallback weights now share GunFamilyCatalog registrations with generation stats and shop prices. Explicit weightKg overrides, suffix rules, non-family fallback and Maxim special weights are unchanged; 1,584 weight comparisons passed as part of the focused catalog verification. No asset rebuild or Play Mode.
- 2026-10-31: analysis (FBX mount positions measured in Blender, weapon assets, part prices) and this plan.
- 2026-10-31: implemented. Checked in play on all 8 trucks with 122 mm + 12.7 + minigun + SPAS: the 122 mm is refused on GAZ-AA/53/66 (payload); tail guns stand 0.30-0.55 m and get a ~100-140° forward interlock; the ring gun gets a rear interlock behind a tall main gun. Look checked on ZIL-131 (renders in the scratchpad, not kept).
- 2026-10-31: user feedback. (1) Upgrades are per truck: `parkedTrucks` save field, park/unpark in `RefitMounts`; tested KrAZ (armor t4, wheels, set 4, engine 1, trailer) -> ZIL -> KrAZ restores all, magnet stays. (2) Platforms floated (no bed under them): flatbed rebuilt on the chassis rails measured by raycasts on the Body meshes. (3) 3-mount set uses a centre tail post. Main pedestals got ~0.1-0.2 m taller with the lower deck (1.46-1.84 m for a 20 mm).
- 2026-10-31: user feedback 2. Garage freeze: every list row ran the full gun-fit check (pedestal + clearance sweep per weapon); rows now use the weight-only check (`DealFor(o, geometry: false)`), pages refresh in <10 ms. The own flatbed clipped the wheels: back to the original FBX beds (floors 0.92-1.52 m, all above the wheel tops) with the extensions on top; set 1 renamed "Турель в кузове". The flatbed note in the previous line is obsolete.
- 2026-11-01: user feedback: fire interlock removed. With 2+ guns (e.g. 30 mm + 20 mm) the neighbour cradles blocked 100-140° sectors and `CanEngage` refused ants there, so guns looked dead. Truck guns now have no geometric aim limit (`MinElevationAt = null`, only the weapon's own min/max elevation); projectiles never hit the own truck, so barrels may visually pass over the cab/neighbours. Clearance still picks pedestal heights and feeds the F1 report. The interlock lines above are obsolete.
- 2026-11-02: user request: guns stay on the bought truck. Park stores mount + trailer guns, Unpark puts the truck's own back (default gun on a new truck); garage row shows "на др. грузовике", the owned note counts them, buying from a parked truck is free after a Yes/No dialog. Unpark now drops the truck's own parked entry (stale entries counted its guns twice) and the save load selects the chassis without parking (`SelectChassisForRestore`: before, loading a save on a non-start truck parked the scene's start truck over the saved one and unparked a stale engine). Director check: rating reads the driven truck only, so a bare swapped truck lowers pressure honestly; `dirPeakRating` still keeps evolution from dropping; no tuning. Compiles; not play-tested.

- 2026-11-05: GAZ-AA payload 1500 -> 2000 kg so the starting truck takes a 30 mm (1000 kg) or 50 mm (1800 kg) gun (not both at once).
- 2026-11-08: ring mount moved onto the cab roof (TruckPlatforms.PointsOf/Build); compiles, not play-tested on all trucks.
- 2026-11-09: removed the unused bed turntable rings and the basic-ammo boxes on tail posts; the cab-roof mount is now a different stand per truck (`TruckPlatforms.CabMount`: tripod, column, rail frame, arch, Y-fork, tower, drum, A-frames); mudflaps are placed from the real rear wheel colliders (behind the rearmost tyre, hung from the fender line). Compiles offline; not seen in Play Mode.
- 2026-11-09: main gun mount lowered from deck + 0.30 to deck + 0.02 (it floated once the turntable rings were removed) and the turntable baked into every bed FBX was deleted. Untested.
- 2026-11-09: cab-roof stands lowered: `ringTop` cabRoof + 0.55 -> + 0.22 (plate a hand above the roof); ZIL-131 post and KrAZ A-frame cross bars shortened to fit. The gun's own pedestal (WeaponStand, bisected for cab clearance) is unchanged. Not seen in Play Mode.
- 2026-11-09: cab-roof stands redone after "ugly, gaps, transparent": they no longer use the Blender kit pieces (open tubes: see-through from inside, stretched) but closed Unity primitives (`Builder.Solid`); legs/uprights/cross beams now end inside the ring plate (they stopped 10 cm below it before) and feet sink 15 cm into the roof. Cause of "transparent" is a hypothesis, not seen in Play Mode.
