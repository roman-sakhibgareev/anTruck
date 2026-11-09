# Dozer ram upgrade ("Отвал")

**Status:** implemented 2026-11-01. Compiles; models rendered on all 8 chassis in edit mode; tier 3 rammed a line of 8 soldiers on the test polygon in Play Mode (eval scripts). Not judged by a human: feel, balance, garage rows.

User request: "buldoze upgrade for ramming the enemies most efficiently (and remove lvlup card); 3 lvls - simple steel bars first, next buldozer bucket, simple, next lvl3 is tank buildozer bucket, reinforced one".

## Rules
- Garage page "Броня", rows after the armor tiers: new part slot `PartSlot.Dozer` (truck-bound like armor: parked with the chassis, lost with the truck). One tier installed; buying higher pays the skipped tiers (`WorldActions.PartCost`).

  | Tier | Part | Price | Ram dmg | From | Truck takes | Stun | Giants take | Shove | Speed |
  |---|---|---|---|---|---|---|---|---|---|
  | 1 | `dozer_t1` Таранные брусья | 350 | ×1.6 | 8 m/s | 50% | ×1.2 | 35% | — | 0 |
  | 2 | `dozer_t2` Бульдозерный отвал | 1100 | ×2.5 | 6 m/s | 25% | ×1.4 | 50% | 0.6 × speed | −3% |
  | 3 | `dozer_t3` Танковый отвал | 2800 | ×4 | 4 m/s | 10% | ×1.7 | 70% | 0.9 × speed | −6% |
  (no dozer: hull ram from 10 m/s, giants 25%.)
- Only the **front** counts: the blade has its own contact box in front of the hull (`TruckDozer.ClosestPoint`). An ant touching it while the truck drives forward at the tier's minimum speed is rammed (damage, stun, truck damage scaled down); slower, the blade only plows ants aside. Side and rear contacts use the old hull ram.
- From tier 2 Spiked elites no longer hurt the truck on a blade ram. Shove: ants are thrown sideways-forward (giants 15%, shield ants 50%), max 14 m/s, decaying (`Ant.shove`).
- The "Таран" level-up card is no longer offered (`Cards.Disabled`); cards already picked still count (`TruckStats.RamMultiplier` multiplies the blade ram too).

## Visuals
Procedural boxes (`ArmorKit.Builder`, not breakable), fitted per chassis from the front tyres (ground height, track) and the body mesh (bumper face, `BodyProfile`); 0.3 m in front of the bumper so the armor glacis (tier 4) fits behind it. T1 bull bars with ram prongs and struts into the frame; T2 concave blade (4 strips) with cutting edge, back ribs, push arms and lift rams; T3 wider, taller blade with bolted armour facing, ripper teeth, top spikes, angled side wings, double arms. The level-up card bumper pieces (`UP_Armor_BumperRam`, `UP_Armor_Spikes`) are hidden while a dozer is fitted. Blender kit requested (REQUESTS row 35).

## Where the code is
| What | File |
|---|---|
| Tier tables, models, contact box, card piece hiding | `Truck/TruckDozer.cs` (added in `TruckEntity.Awake`, `entity.Dozer`) |
| Blade ram / plow / shove | `AntManager.DozerContact` (called from `HandleTruckContact`), `RamImpact(stunMul, selfMul)`, `Ant.shove` applied in the steering step |
| Parts | `PrototypeSceneBuilder.DozerPart`; assets `Assets/Prototype/Parts/dozer_*.asset` |
| Garage | `GarageView` `Place.Armor` options + `Summary` line |
| Save | `TruckState.parts[(int)PartSlot.Dozer]`, `ParkedTruck.parts` (`TruckLoadout.TruckBoundSlots`); old saves: no dozer |

## Decisions and deviations
| Decision | Why |
|---|---|
| Garage part, not a card | User asked to replace the card with a 3-level upgrade. |
| Front-only bonus via a separate contact box | "Ramming most efficiently" = drive into them; extending the hull would move dents, fire, skill FX and target points that use the hull box. |
| Shown on the "Броня" page | It is bolted-on front protection; no new page / hotspot needed. |
| Old Ram card picks still count | Disabled cards keep their effect (same rule as Range); taking it away silently would weaken saves. |
| No collider on the blade | Props / walls / gate keep using the truck colliders; no physics changes. |

## Known gaps
- Props and buildings are not smashed better by the blade (only ants).
- The blade sticks out ~1 m: in the garage, gate and hangar it passes through things (no collider).
- Balance untested beyond one run (tier 3 at ~10 m/s: 160 damage per soldier, 2 of 8 killed outright, the rest left at 18-31 hp or shoved aside; truck HP unchanged).
- Tier 1/2 not play-tested, only rendered.

## Process notes
- Part assets created by invoking `PrototypeSceneBuilder.DozerPart` via reflection in an eval (no scene rebuild); a full Build Scene seeds the same.
- Play test on slot 2 (deleted afterwards): `TryPurchasePart(pid, "dozer_t3")`, 8 soldiers spawned 40 m ahead, `DebugOptions.manualThrottle = 1`.

## Implementation log
- 2026-11-01: slot, 3 tiers, blade contact / ram / shove, procedural models, Ram card disabled.
- 2026-11-01: truck share of ram damage 50/25/10% (user: 10% at the tank blade); now also on hull rams (side/corner) and on props smashed with the front (`TruckDamage.RamScenery`). Compiles offline, not play-tested.
- 2026-11-10: props break easier with the blade (user request). Front hits count truck momentum x1.5/2.2/3 (`MapDestructibles.DozerMomentumMul`) and smash small props from 6/4/2 m/s instead of 30 km/h (`DozerSmashSpeed`); tier 3 breaks trees at about 4 m/s for a 3 t truck. A blade probe (`TruckDozer.Blade`, `MapDestructibles.DozerSweep`, 0.15 s tick in `TruckDamage.FixedUpdate`) smashes props in front of the blade before the hull touches them. Compiles offline, not play-tested.
