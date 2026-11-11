# Breakable armor plates (truck and trailers)

**Status:** implemented 2026-11-01. Compiles; kit rendered on all 8 chassis in edit mode; buy / wear / drop-off / break / rebuy / refit / base repair / venom / trailer wear / save round trip checked in Play Mode via eval scripts on the test polygon. Not judged by a human: plate looks in motion, balance, garage rows.

User request: "improve the models of armor upgrades, think how it will look on each truck; armor drops off after some hits, must be bought again (reduces damage, but only for some hits, then breaks and falls off); base repair does not repair armor; trailer armor has no visuals, same breaking logic".

## Rules
- Garage "Броня" tiers still stack (`armor_light`, `armor_heavy`, `armor_t3`, `armor_t4`). They no longer add max health. Each tier adds **damage reduction** and **plate durability (hits)**:

  | Tier | Reduction (total) | Hits (total) | Speed (total) |
  |---|---|---|---|
  | 1 Лёгкая | 15% | 100 | 0 |
  | 2 Тяжёлая | 25% | 200 | -10% |
  | 3 Усиленная | 35% | 350 | -15% |
  | 4 Бронекорпус | 45% | 550 | -20% |
- Every hit with a source (ant bites, spit, blasts, crashes) is reduced while plates remain and wears `damage / 10` hits, min 1, max 8 (soldier bite = 1, giant = 4-8). Sourceless damage (venom ticks) passes the plates without wearing them.
- Plates fall off in proportion to the durability left, the one nearest the last hit first (`TruckDamage.Hit` point). At 0 the last plates fall, the slot goes back to "Без брони" (toast "Броня разбита!") and the armor must be bought again (`WorldActions.PartCost` rules: lower tiers are paid again).
- **Base repairs never mend plates** (they are separate from health). Garage: the installed armor row offers **"Заменить плиты — N био"**, N = missing share × sum of the tier prices up to the installed one. Buying any tier gives a full set of plates.
- Garage preview of a tier shows full plates; damage during a preview does not touch them.
- **Trailers:** same mechanics. Tiers 1-3, damage taken x0.8 / 0.65 / 0.5 (unchanged), durability small 30 / 60 / 100 hits, heavy 45 / 90 / 150; no more health bonus (small 120, heavy 260 flat). At 0 the trailer armor tier drops to 0 (toast "Броня прицепа N разбита!"). Row "Броня прицепа N": refit deal while worn, otherwise "Усилить" (a new tier comes with full plates).

## Visuals
- Plates are procedural (boxes on one lit material, colours via property block), built once per chassis and switched per tier. Tier 1 = rusty welded scrap with patches, tiers 2-4 = olive steel with bolt rows, ribs and slits.
- Truck kit (`TruckArmor.BuildTruckKit`), fitted to each chassis from its collider boxes (Cab, Hood, BedFloor, BedSideR, BedTail) and its body mesh (`BodyProfile`: percentile of the body vertices in a window, so mirrors and lamps do not push plates off):
  - T1: door plates L/R, louvred radiator plate (cab-over trucks: lower cab front).
  - T2: windshield shutters L/R (vision slit, hinge bar), hood plate (sized to the hood top), side window grilles L/R.
  - T3: high bed sides (2 panels per side), tail plate with firing slit, cab roof plate.
  - T4: one skirt per side over the rear (driven) wheels, hung from the bed floor with arms, braces and a top angle iron; steering wheels are left open; angled front glacis, slat cages along the bed.
  - 18-19 pieces.
- Trailer kits (`TruckTrailers.BuildArmorKit`): T1 wheel skirts (1 or 2 per side), T2 front glacis + rear plate, T3 bulwarks (2 or 3 per side), on the sprung body. The FBX `Armor_1..3` meshes are hidden (single meshes cannot break piece by piece).
- A plate that comes off is copied as a `FallingPlate` (no rigidbody: ballistic flight, ray against the ground ignoring trucks, lies 14 s, sinks); sparks + clank; max 40 alive.

## Where the code is
| What | File |
|---|---|
| Plate builder, sync of attached plates, debris | `Truck/ArmorKit.cs` (`ArmorKit.Builder`, `ArmorKit.Sync`, `FallingPlate`) |
| Truck tiers, durability, absorb, break, refit price, truck kit, body profile | `Truck/TruckArmor.cs` (added in `TruckEntity.Awake`, `entity.Armor`) |
| Damage hook | `TruckHealth.TakeDamage` -> `TruckArmor.Absorb` (before the plating cards) |
| Trailer durability / kit / wear | `Truck/TruckTrailers.cs` (`MaxArmorHits`, `ArmorHitsOf`, `ArmorRefitPrice`, `RefillArmor`, `BuildArmorKit`, `Damage`) |
| Purchase refill, refits | `WorldActions.TryPurchasePart` (Armor slot -> `Refill`), `TryRefitArmor`, `TryRefitTrailerArmor` |
| Garage rows | `GarageView.DealFor` / `Summary` |
| Save | `TruckState.armorHits`, `trailerArmorHits` (also `ParkedTruck`, preview snapshot); negative / null = full (old saves) |
| Old scene plate sets | `TruckVisuals` keeps `ArmorLight/ArmorHeavy` hidden |
| Part assets | `armor_*.asset`: MaxHealth modifiers removed (builder seeds too) |

## Decisions and deviations
| Decision | Why |
|---|---|
| Durability counted in hits scaled by damage (1..8) | User asked for "some amount of hits"; scaling stops a giant bite from costing the same as a worker's. |
| Full reduction until the last plate, plates fall proportionally | Simple to read: the look shows how much is left, the effect does not fade unnoticed. |
| Armor no longer adds max health | The new effect replaces it; keeping both would make armor much stronger than before. Players lose the old +50..+500% HP (old saves with armor installed start with full plates). |
| Procedural plates fitted from the body mesh instead of per-truck models | Works on all 8 chassis now; a Blender kit (row 34) can replace the boxes later. |
| Trailer FBX armor hidden, rebuilt in pieces | The FBX sets are one mesh per tier; breaking needs separate plates. |
| Debris without rigidbodies | Cheap and never shoves the truck; it only has to fall and lie. |

## Known gaps
- No HUD readout of plate durability (garage shows "плиты N/M ударов"); the plates themselves are the indicator.
- Not tested: chassis park/unpark keeping `armorHits`, the garage rows by a human, multiplayer.
- The hood plate may touch card upgrade pieces (hood blower, roof spotlight) or the hood ornament on some trucks.
- Trailer plates wear without a hit point (`Damage` has no position), so the outermost / highest-tier plates go first.
- Ps1Style paints the plates with the camo tile like the body (matches the truck, but the scrap colour of tier 1 is subtle).

## Process notes
- Edit-mode check: build `TruckArmor.BuildTruckKit` into a temporary object under the scene truck, toggle each variant model, render with a temporary camera, destroy (scripts in the session scratchpad; not committed).
- Play test: `NewGame(7)` on the test polygon, `TryPurchasePart(pid, "armor_t4")`, `RegisterHit` + `ApplyDamage(id, 10, 999)` in a loop with `Heal`, trailer `Damage(0, 10, 999)` with `RepairFull` (without it the trailer is destroyed). Test slot 7 deleted afterwards.

## Implementation log
- 2026-11-01: tiers -> reduction + hits, procedural truck kit for all chassis, trailer kits, falling plates, break -> slot reset, refit deals, save fields. Also fixed the small trailer model: a fender plate box inside the tyre poked out of its face ("little thing at the top of the wheel"); removed in `build_trailers.py`, both trailer FBX re-exported through the Blender MCP.
- 2026-11-01: user: front wheel skirts floated beside the wheels ("why cover the front wheels?") -> removed; rear skirts are one bed-hung piece per side with arms. Trailer skirts got hanger arms to the deck, trailer glacis struts to the deck.
- 2026-11-06: truck plate durability x2.5: totals 40/80/140/220 -> 100/200/350/550 hits (`TruckArmor.HitsInc`). Reduction, wear per hit and trailer armor unchanged. Saves keep the absolute hits left, so a worn old set shows as a smaller share of the bigger total.
- 2026-11-07: HUD bar "БРОНЯ hits/max" under the fuel gauge (`DriveGauges.UpdateArmor`, from `TruckArmor.Hits/MaxHits`; hidden with no plates, red under 25%). Not compiled or seen in play; UiAudit not run.

- 2026-11-12: PlateDurability card multiplies plate hit durability (TruckStats.PlateDurabilityFactor).
