# 10 - Ant spawn rates, timings and numbers (Unity reference)

**Status:** written 2026-10-23 from the code at HEAD `ed3ec3a` plus the *uncommitted* `Assets/Prototype/AnthillSettings.asset` (the real values; it already carries the food, band and light-soldier fields). Read-only research; nothing was run in Play Mode, so every number is from code/asset, not measured. Where the asset and the C# default differ, the **asset value is quoted** and the default is noted.

Conventions
- **gs** = game seconds (`Time.deltaTime` of the sim: stops on pause, 0.2x in the garage). **gt** = `GameManager.GameTime` (gs since the game started). Nothing here uses real/unscaled time.
- All sim timers run in `AnthillSystem.SimTick`, called every `simTickInterval` = 0.5 gs (`AnthillSystem.cs:120-127`, `169-203`). Moving groups and tactics run every frame.
- Files are under `Assets/Scripts/Game/Ants/` unless stated. `ASSET` = `Assets/Prototype/AnthillSettings.asset`, `CS` = field default in `AnthillSettings.cs`. **[slider]** = tunable in F1/F3 debug or an inspector field.
- Soldier numbers in the asset are *pre-multiplied*: `AnthillSettings.GetLevel` (`AnthillSettings.cs:665`) multiplies `soldierCap`, `guardLimit`, `raidSoldiers` by `lightSoldierCountMult` = 2. The tables below list the **effective** (x2) value. Workers are not scaled. Hive levels (`Hive()`) are NOT scaled.

---

## 1. Food economy (every laid ant is paid)

Doc: `Docs/Design/ANT_FOOD_ECONOMY.md`. Its note "asset has no food fields yet" is stale: the working-tree asset has them (values equal the C# defaults).

| parameter | value | unit | where | note |
|---|---|---|---|---|
| `foodEconomy` | on (1) | bool | ASSET; used `AnthillSystem.cs:981` | off = free laying |
| `antFoodCost` | 2 | food / worker | ASSET; `AnthillSystem.cs:979` | |
| soldier cost | `antFoodCost x SoldierStrength` = 2 x (1/2) = **1** | food / light-soldier unit | `AnthillSystem.cs:979`, `AnthillSettings.cs:262` | giants (hive) also cost 1 |
| `queenSpawnFoodMult` | 1 | x cost | ASSET; `AnthillSystem.cs:1184` | emergency laying costs cost x this |
| `startFood` | 30 | food | ASSET; `AnthillSystem.cs:1056` (new hill), `:1362` (old save without the field) | every start hill, every new expedition hill |
| `foodStorePerLevel` | 40 | food / level | ASSET; cap = 40 x max(1, level) (`:976`) -> L1 40, L2 80, L3 120, L4 160 | |
| food income | each forager delivery adds `supplies` to `food` (capped) in addition to the level bar and young-queen bar | | `AnthillSystem.cs:600-607` | bars are not reduced |
| laying interval | `productionInterval` L1 **12**, L2 **9**, L3 **6**, L4 **4**; hive **50** | gs / ant | ASSET `levels[]`, `abomination`; `AnthillSystem.cs:992-1034` | one ant per interval per hill |
| food empty | `TryPayFood` false -> nothing is laid, `productionTimer` is pinned at one interval (no banked time) -> lays the instant food arrives | | `:981-987`, `:1017-1021` | cleared hills run dry and regrow only from what surviving workers bring |
| queen emergency laying | queen comes out when hill HP < `queenEmergeThreshold` **0.25** and the hill is `aggro` | share of HP | ASSET; `:1152-1190` | |
| emergency interval | `queenSpawnInterval` **1** gs per ant (hive: x8 = 8 gs) | gs | ASSET; `:1178` | |
| emergency cap | `queenSpawnCapMultiplier` 1.5 x (workerCap + soldierCap) | ants | ASSET; `:1176` | L1: 1.5 x (35+64) = 148 |
| emergency mix | every 3rd ant is a worker (`queenSpawned % 3 == 2`), other two soldiers | | `:1181` | cost per ant as above x `queenSpawnFoodMult` |
| queen returns | hill not `aggro` for `queenReturnDelay` **8** gs | gs | ASSET; `:1166-1170` | |

Caps and mix of the normal producer (`Produce`, `AnthillSystem.cs:992`), effective values:

| level | HP | workerCap | soldierCap (x2) | guardLimit (x2) | workerShare | raidSoldiers (x2) | levelUpSupplies | queenSupplies |
|---|---|---|---|---|---|---|---|---|
| L1 | 1500 | 35 | **64** | 12 | 0.58 | 36 | 250 | 500 |
| L2 | 3000 | 55 | **100** | 18 | 0.58 | 50 | 700 | 600 |
| L3 | 5200 | 80 | **150** | 24 | 0.58 | 70 | 1400 | 700 |
| L4 | 8500 | 110 | **210** | 32 | 0.55 | 100 | 0 (max) | 800 |
| hive (abomination) | 40000 | 14 | **7** (unscaled) | 2 | 0.6 | 3 | 0 | 0 |

(ASSET `levels[]`: soldierCap 32/50/75/105, guardLimit 6/9/12/16, raidSoldiers 18/25/35/50 before the x2. CS defaults differ: soldierCap 25/40/60/85, raidSoldiers 14/20/28/40, queenHealth - the **asset wins**.) Caps count ants at home + out foraging + (hive only) giants out raiding (`UpdateTotals`, `AnthillSystem.cs:407-425`).

---

## 2. Hills, colonies, bands

Band model is ON (`bandsEnabled` 1, ASSET), so `GenerateColonies` returns early into `GenerateBandStart` (`AnthillSystem.Colonies.cs:71-75`). The old keys `initialColonies` 18, `nearColonies` 3, `initialHillsPerColony` 3-4, `scatteredHills` 24, `villageStartTowns` 5, `ringEnabled` etc. are **unused while bands are on** (they only run with `bandsEnabled` = 0).

| parameter | value | unit | where | note |
|---|---|---|---|---|
| map | playable square +-3170 m (terrain 6400 m minus 30 m margin each side) | m | `AnthillSystem.cs:106-107` | terrain size taken from the doc, not re-measured |
| `bandFirst` | 900 | m | ASSET; `Rings.cs:38` | radius of the red (raid) band centre line |
| `bandStep` | 900 | m | ASSET | red 900, orange 1800, green/"blue" 2700 |
| `bandCount` | 0 = auto -> `floor((3170 - 250 - 900) / 900) + 1` = **3** | | `Rings.cs:26-34`; `bandEdgeMargin` 250 | roles: band 0 Raid, 1 Expansion, last Outer (named "синяя") |
| `bandJitter` | 0.4 | share of bandStep | ASSET | hills sit within +-360 m of a centre line |
| `startRedHills` | 1 (clamp 1..3) | hills | ASSET; `Rings.cs:280-285` | one solo hill, 600-1000 m from base (`startRedDistance`) |
| `startBandTowns` | [0, 2, 3, 3, 3] -> band1 **2 towns**, band2 **3 towns** | towns | ASSET `startBandTowns` (hex `00,02,03,03,03`); `Rings.cs:287-294` | |
| `startTownHills` | 1-2 | hills / town | ASSET | |
| so at game start | 1 + (2 + 3 towns x 1-2 hills) = **7-12 hills** total | | | all L1 |
| start population per hill | workers `startWorkers` 20-30; soldiers `startSoldiers` 16-26 x2 = **32-52**; guard = min(soldiers, 12) | ants | ASSET; `Colonies.cs:171-180` | uniform integer; plus `levelProgress` 0-40% of 250, `queenProgress` 0-40% of 500, `forageTimer` 0..24 gs random |
| start food | 30 | food | `CreateAnthill` `AnthillSystem.cs:1056` | |
| `townMaxHills` | 6 | hills | ASSET | a town stops growing at 6 hills (+1 hive) |
| `townRadius` / `townGap` | 140 / 12 | m | ASSET | |
| `colonySpacing` | 330 | m | ASSET | min distance between town centres (start: x1.0; later spots x0.6) |
| `maxAnthills` | **220** (CS default 60) | hills + expeditions | ASSET; `AnthillSystem.cs:215`, `Rings.cs:333` | |
| `ringSectors` | 16 | sectors | ASSET | a hill covers its compass sector of its band |
| `ruinsLifetime` | 90 | gs | ASSET; `AnthillSystem.cs:181-189` | destroyed hill stays as enraged ruins, then survivors go feral |

### 2.1 Anger and the timeline (what raises spawn pressure)

| parameter | value | unit | where |
|---|---|---|---|
| `angerTimeFull` | 2400 | gs of play for time-anger to reach 1 (= +1/2400 per gs, +0.000208/gs) | ASSET; `Rings.cs:97` (in `UpdateBands`, per tick) |
| `angerKillsFull` | 700 | `Evolution.Kills` for kill-anger 1 | ASSET; `Rings.cs:45` |
| Anger | `clamp01(angerTime + Kills/700)`; a queen kill counts 10 kills, other ants 1 | | `Rings.cs:46`, `Evolution.cs:RegisterKill` |
| `bandHillsEnd` | [8, 26, 40, 40, 40] | hills the band is grown to at Anger = 1 | ASSET; `Rings.cs:318` |
| band target | `round(bandHillsEnd[b] x Anger)` | hills | `Rings.cs:318` |
| `bandSpawnInterval` | **40** | gs between timeline placements; each timer fire places at most one new hill **per band below target** | ASSET; `Rings.cs:328-358` |
| placement rule | parent = random live non-hive hill in band b (or band b+1 if b empty); joins parent's town if non-solo and `hills+sites < 6` else a new solo town in an empty sector; skipped if spot is within `hunterMinPlayerDistance` **450** m of a truck; skipped if `hills+expeditions >= 220` | | `Rings.cs:337-357` |
| new hill | instant L1 with `SeedStartingHill` population (same 20-30 W / 32-52 S etc.) and 30 food | | `Rings.cs:354` |
| `bandWakeFirst` / `bandWakeStep` | 0.3 / 0.25 | Anger | ASSET; `BandWake(b)` = min(0.95, 0.3 + (b-1) x 0.25): band1 wakes at Anger > **0.30**, band2 at > **0.55** | `Rings.cs:49` |
| `bandWakeRamp` | 0.15 | Anger | ASSET; `BandRamp = clamp01((Anger - wake)/0.15)`: band1 full at 0.45, band2 full at 0.70 | `Rings.cs:50-51` |
| red band | always awake, ramp 1 | | `BandAwake`: `b <= 0` | |
| young queens (the other growth path) | see 2.2 | | | |

Combined with the Anger time: with zero kills, band1 raids start at gt = 0.30 x 2400 = **720 gs**, full at 1080 gs; band2 at 1320 gs, full at 1680 gs; anger saturates at 2400 gs. Each kill pulls this forward by 1/700 Anger (= 3.4 gs of time).

### 2.2 Young queens (expeditions)

| parameter | value | unit | where | note |
|---|---|---|---|---|
| young queen ready | `queenProgress >= QueenNeed` | | `AnthillSystem.cs:593-597` | `QueenNeed = queenSupplies x (1 + 2 x crowd)`, `crowd = clamp01((hills + expeditions)/220)`; L1 500 -> up to 1500 |
| supplies fed to the bar | the same forager supplies that fill food | | `AddSupplies` | a delivered 9-supply trip fills 9 of 500 |
| `expeditionMinLevel` | 1 | | ASSET | all non-hive hills raise queens |
| escort | `escortSoldiers` 5 x2 = **10** soldiers + `escortWorkers` **10** workers (beyond guard/shield) | ants | ASSET; `AnthillSystem.cs:222-225` | must be spare (soldiers - guard - shield quota) |
| retry when no site | `expeditionRetry` 15 | gs | ASSET; `:226-230` | |
| build | progress += workers x `buildRatePerWorker` (1/600) x t (hive x `abominationBuildFactor` 0.3) -> 10 workers = **60 gs**, hive **200 gs** | gs | ASSET; `:291` | |
| stall | no workers left: ask parent for 10 workers once, give up after `stallTimeout` 150 | gs | ASSET; `:296-305` | |
| young queen walk speed | `Role(Queen).WalkSpeed` (nativeWalkSpeed x scale; fallback 1.5 m/s) | m/s | `AntGroups.cs:322` | exact Queen role scale not read |
| hive | allowed when town is in the outer band **and** `>= hiveCoverHills` 3 hills of the next band inwards lie within `hiveCoverArc` 40 deg of the town's bearing, town has `>= abominationMinHills` 3 hills, no hive yet, `HiveCount < maxAbominations` 4 | | ASSET; `Rings.cs:125-128`, `Colonies.cs:273-275` | hive hill: 40000 HP, `productionInterval` 50, caps 14 workers / 7 giants |
| `abominationShields` 2 | only used when `hiveOuterOnly` is off | | ASSET | |

---

## 3. Per-type shares and weights

Which variant a **soldier** gets is rolled at *materialization* (when the ant model appears near the truck), not when it is laid: `RollVariant`, `AnthillSystem.cs:1707-1731`. Counts in `AntGroup.counts[]` are only Worker/Soldier numbers. `g.tier` = evolution tier (below).

Roll order for one materializing soldier (one uniform `r` against cumulative shares):
1. giants (hive) / non-soldier: no variant.
2. **Shield ant** if the hill's `ShieldQuota` > currently materialized shields (hills only, never hive/raids/columns/hunters), or a raid with `raid.shields` left.
3. `r < hopper` -> Hopper; hunters stop here (never exploder etc.).
4. then cumulative: Exploder, Leafcutter, Burrower, Spitter.
5. otherwise a plain soldier is **Light with p = `lightSoldierShare` 0.8** (ASSET), else the heavy standard soldier.

| tier (kills) | hopper | exploder | leafcutter | burrower | spitter | plain left | light (80% of plain) | heavy soldier |
|---|---|---|---|---|---|---|---|---|
| 0 (0) | 0.12 | 0 | 0 | 0 | 0 | 0.88 | 0.704 | 0.176 |
| 1 (360) | 0.20 | 0.06 | 0.04 | 0.03 | 0.03 | 0.64 | 0.512 | 0.128 |
| 2 (1350) | 0.30 | 0.10 | 0.06 | 0.05 | 0.05 | 0.44 | 0.352 | 0.088 |
| 3 (3300) | 0.40 | 0.15 | 0.08 | 0.08 | 0.07 | 0.22 | 0.176 | 0.044 |

Sources: ASSET `hopperShare`, `exploderShare`, `leafcutterShare`, `burrowerShare`, `spitterShare`, `lightSoldierShare`. (Shares are of what's left after shield ants.) "Light soldier is 80% of soldiers" is only true of *plain* soldiers after mutants; at tier 0 light = 70.4% of all non-shield soldiers.

| item | value | where / note |
|---|---|---|
| tier thresholds | kills 0 / **360 / 1350 / 3300** (`120/450/1100 x EvolutionSlowdown 3`) | `Evolution.cs:15-16`; kills = player ant kills, queen = 10 |
| HP / damage mult by tier | 1 / 1.6 / 2.5 / 4 ; 1 / 1.4 / 2 / 3 | `Evolution.cs` |
| a hill's tier | moves up to the global tier when it lays its next ant | `Produce` `:1005`; new hills / raids / foragers copy the home tier |
| shield ants per hill | `shieldQuota` [0, 6, 15, 28] by level, rounded **down to a triangular number** (1,3,6,10,15,21,28,36); town shielded by others x `shieldFrontMult` 1.5; capped at soldiers/2 -> L1 0, L2 6, L3 15, L4 28 (front: 6, 21, 36) | ASSET; `AnthillSettings.cs:626`, `Shield.cs:49-60` |
| shield replacement | a killed shield ant is replaced after `shieldReplaceSeconds` 75 gs | ASSET; `Shield.cs:74-` |
| raid takes shields | chance `raidShieldChance` 0.3; then 1..`raidShieldMax` 2 of its soldiers | ASSET; `AnthillSystem.cs:644-646` (only if the source hill has a shield quota) |
| workers | no variants | |
| foragers | not a type: workers (+ escort soldiers) of a hill, see section 4 | |
| giants (hive) | hive `giantKind` = `HiveVariantAt(pos)` = hash of position % 3 (Brute/Titan/Horror); the hive lays soldiers = giants; cost 1 food each | `AnthillSettings.cs:HiveVariantAt` |
| ants per hive | 14 workers cap, 7 giants cap, one ant per 50 gs, raid of 3 giants | ASSET `abomination` |

### 3.1 Elites

`ApplyElite`, `AntManager.cs:1626-1646`. Only soldiers that are not exploder/leafcutter/shield. Rolled when the ant materializes (a stored result in the group is reused: `TakeStored`).

| parameter | value | note |
|---|---|---|
| `eliteChance` by tier | [0.015, 0.04, 0.08, 0.12] | ASSET |
| raids | chance x `raidEliteFactor` **2.5** (CS default 2) | ASSET |
| night | chance x lerp(1, `nightEliteChanceMul` 1.3, Night) | `NightMods.cs:37` |
| cap | no new random elite while `EliteCount >= maxElites` **20** (CS 14); hunters/giants ignore it | ASSET |
| affixes count | uniform integer in [`eliteMinAffixes`, `eliteMaxAffixes`] by tier: min [1,1,1,2], max [1,2,3,4]; hunters at least 2 | ASSET (hex arrays); `AntManager.cs:1639-1641` |
| which affixes | `Elites.Roll`: distinct, **uniform** over 12 (Armored, Regenerating, Berserker, Splitter, AcidBlood, Spiked, Commander, Exploder, Shielded, Venom, Thief, Burrower) with conflict rules (Exploder excludes Splitter/Commander/Thief; Commander excludes Exploder/Thief/Burrower) | `Elites.cs:37-43,119-143` |
| stats | HP x 1.5 (`eliteHealthMult`), size x 1.2, reward x (1 + 0.75 per affix) | ASSET |

### 3.2 Lone hunters

`UpdateHunters`, `AnthillSystem.Elites.cs:22-40`. A hunter is a raid of 1 soldier, `hunter=true`, always elite with >= 2 affixes, roams freely, never retreats, never merges.

| parameter | value | unit | note |
|---|---|---|---|
| not before | grace period over (`gracePeriod` 600 gt) | gs | `GraceActive` |
| max alive | `hunterMax` by tier [3, 4, 6, 8]; at night x lerp(1, 1.5, Night), rounded | count | ASSET (hex `03,04,06,08`) (CS default 2,3,4,6) |
| respawn delay | uniform `hunterRespawn` 90-180 gs; at night x lerp(1, 0.6, Night) | gs | ASSET; `:36` |
| first timer after (re)start | `uniform(90,180) x 0.3` = 27-54 gs, but nothing spawns until grace is over | gs | `AnthillSystem.cs:149` |
| at cap / no spot | retry in 10 gs | gs | `:30-35` |
| spot | 40 tries: uniform random point in map, >= `hunterBaseKeepOut` **500** from base, >= `hunterMinPlayerDistance` **450** from every truck, free ground | m | `:44-55` |
| speed | raid speed `raidSpeed` 4.2 m/s x night speed mul | | ASSET |

---

## 4. Foragers (food income) - the economy side

`TryDispatchForager` `AnthillSystem.cs:434-455`, `PickForageSpot` `:468-491`, `DeliverForager` `:576-585`. Runs in the SimTick loop for every non-hive hill that has a queen.

| parameter | value | unit | note |
|---|---|---|---|
| `ForageSplit` | **3** (static, F1 stepper "Колонн x", saved in debug presets) | divisor **[slider]** | `AnthillSystem.cs:431`; makes columns 3x smaller and 3x more frequent |
| column workers | `min(homeWorkers, max(2, round(squadWorkers 8 / 3)))` = **3** | ants | ASSET `squadWorkers` 8 |
| min to leave | workers >= `max(2, round(squadMinWorkers 4 / 3))` = **2** and spare soldiers >= 1 | | |
| escort | `min(spare, max(1, ceil(workers / workersPerEscort 2)))` = **2** soldiers | | ASSET (CS default 4) |
| hill cooldown | `forageRest` 6 / 3 = **2** gs per hill | gs | ASSET |
| blocked while | `queenReady` (young queen waiting for escort) or `Night >= nightForageStop` 0.6 (columns already out finish) | | `:439,441` |
| spot | 24 tries: angle uniform, radius = 40 + 760 x u^1.6 (`forageMinRadius` 40, `forageMaxRadius` 800, `forageDistanceBias` 1.6; mean ~333 m), on map, >= `forageBaseKeepOut` 130 from base, and this hill must be the nearest live hill to the spot | m | ASSET |
| villages | with `villageForageChance` 0.4 (if any village within `villageForageRadius` 1100 and not looted in `villageLootCooldown` 240 gs) the column goes to a village instead; loot x `villageLootMult` 2 | | ASSET; `Villages.cs` (78 villages in the asset) |
| walk speed | `forageSpeed` **3.36** m/s | m/s | ASSET (CS 2.4) |
| gather | `forageGatherTime` **4** gs at the spot | gs | ASSET (CS 8) |
| carry | `carryPerWorker` 3 -> 9 supplies per 3-worker trip (18 from a village) | supplies | ASSET |
| trip time (mean) | 2 x 333 / 3.36 + 4 = ~**202 gs** | gs | derived |
| income per worker | ~9 / 3 / 202 = **~0.015 food/gs** per out-working worker; e.g. 35 workers ~0.5 food/gs ~ 0.25 ants/gs of worker cost | | derived: laying L1 needs only 1/12 ants/gs, so food limits only cleared/starved hills |
| home destroyed | column becomes an enraged raid | | `UpdateForagers` |

---

## 5. Raids, waves and tactics

### 5.1 Raid launch (the "wave" generator)

`TryLaunchRaid`, `AnthillSystem.cs:635-653`, checked each SimTick for each non-ruins hill that did not just launch an expedition.

| parameter | value | note |
|---|---|---|
| gate 1 `MayRaid` | bands on: `BandAwake(band of hill)` (red always, others per 2.1) | `Encircle.cs:89-92`, `Rings.cs:271` |
| gate 2 ramp roll | `Random < BandRamp(band)`; **evaluated every 0.5 gs tick**, so a ramp of even 0.2 only delays launch by ~2.5 gs; it only matters in the first ~0.01-0.05 Anger after waking | `Rings.cs:273` |
| launch condition | spare soldiers (`soldiers - guard - shieldQuota`) >= raid size and workers >= `raidWorkers` (0) | `:638-639` |
| raid size | `NightMods.RaidSoldiers` = `max(1, round(raidSoldiers_eff x lerp(1, 0.7, Night)))`: L1 36 (25 at full night), L2 50 (35), L3 70 (49), L4 100 (70), hive 3 | `NightMods.cs:29` |
| so the cadence | a hill sends a raid whenever it has `guard + raid` soldiers at home: L1 needs 48 of 64; refill rate 1 ant/12 gs minus workers/guard picks and food | derived |
| raid speed | `raidSpeed` **4.2** m/s roam (x lerp(1,1.15,Night)); chase anchor `raidChaseSpeed` 12.6 m/s; retreat `retreatSpeed` 7 | ASSET; `AntGroups.cs:296` |
| route | roaming legs `raidStep` 40-90 m, direction = random blended with the base direction by `raidBaseBias` 0.45 | ASSET; `NextWaypoint` `:676-697` |
| grace period | `gracePeriod` 600 gt (debug can skip): raids stay >= `graceKeepOut` 320 m from base, no storming, no hunters | ASSET; `GraceLeft` `:81` |
| storm the base | raid with >= `siegeMinSize` **10** ants (or giants) within `siegeRadius` **250** m of base, grace over, becomes Siege | ASSET; `UpdateRaids` `:906-909` |
| merge | roaming raids within `raidMergeRadius` 35 m merge into the bigger (same state, same giants flag, not hunters) | ASSET; `:911-926` |
| `raidReach` | 0 (legacy ring gate; unused with bands) | |

### 5.2 Help, reinforcement, retreat (`AnthillSystem.Tactics.cs`)

| parameter | value | unit | where |
|---|---|---|---|
| tactics plan | every `PlanInterval` 0.5 | gs | `:26` |
| help call | a group in a fight calls groups within `helpRadius` **160** m (hills whose territory contains the truck send soldiers; roaming raids come; columns' soldiers help only if truck in their leash) | m | ASSET; `CallForHelp` `:174-200` |
| alarm cooldown | 15 | gs | `AlertCooldown` `:30` |
| sight / leash | `aggroRadius` 70 x `combatSightMul` **3** (CS 2) = 210 m; leash hill 130 x3 = 390, escort 60 x3, raid 120 x3; x lerp(1, 1.25, Night) for both; shot recently (`HurtMemory` 4 gs) leash x `hurtLeashFactor` 1.4 | m | ASSET; `InLeash` `:150-170` |
| hunt a shooter | hill hit within `huntMemory` 20 gs hunts up to `huntLeash` 300 m | | ASSET |
| dome-hit memory | `HillHitMemory` 6 gs -> all hands | gs | `:28` |
| retreat trigger | own strength + 0.5 x allies < `retreatStrength` **5**, or morale broken (population < engageStrength x (1 - `moraleBreak` 0.55)) with weaker allies; strength = soldiers x 0.5 (light) + workers x `workerStrength` 0.6 (giant 10, hunter 6 per soldier); giants/hunters/enraged never retreat | | ASSET; `:238,287-296` |
| retreat | to nearest hill within `refugeRadius` 450 m at 7 m/s; no refuge: run for `LoneRetreatTime` 15 gs | | `:374-400` |
| surround | raid with >= `SurroundSoldiers` = 8 x2 = **16** soldiers surrounds, else charges | ants | `:299` |
| base judgment | in tower range, raid storms only if strength + 0.5 allies >= live towers x `baseJudgeStrengthPerTower` **4** (or giants/hunters, or 0 towers) and has not lost >= `baseJudgeLossFrac` **0.3** of its ants since entering range; else breaks off and retreats | | ASSET; `BaseVerdict` `:325-345` |
| base lure ban | fighting groups neither start nor keep a chase of a truck within tower range + `baseLureMargin` **40** m of the base (storming raids, enraged, giants, hunters exempt) | m | ASSET; `InBaseDanger` `:315-322` |
| last stand | hill HP <= `lastStandFrac` 0.3 nobody heals, all fight; ends > 0.4 | | ASSET; `UpdateLastStand` `:36` |
| healing | below `healBelow` 0.6 go home within `healSeekRadius` 150, heal 0.08 of max HP/gs, back out at 0.95 | | ASSET |
| abstract siege (not materialized) | storming raid with no ants near the player is simulated: towers' DPS kills workers first then soldiers (`AbstractTowerFire`), bites `AbstractBites` | | `:795-860` |
| enraged ruins / leftovers | attack trucks within `enragedRadius` 150 m | | ASSET |

---

## 6. Caps, budgets, distances (materialization)

Hills and groups are numbers (`AntGroup.counts`) across the whole map; real ant models only exist near trucks (`Materialize`, `AnthillSystem.cs:1568-1665`, every frame).

| parameter | value | unit | where | note |
|---|---|---|---|---|
| `materializeRadius` | **280** | m from nearest truck | ASSET | a group (hill, raid, column) within this shows its ants |
| `dematerializeHysteresis` | 25 -> exit at 305 m | m | ASSET | groups with an ant still chasing within 305 m keep exactly those ants (`holdAnts`) |
| `maxMaterializedAnts` | **800** (alive models incl. feral) | ants | ASSET (CS 800) | budget = 800 - feral; closest groups served first, queen before her ants |
| desired per group | whole population (`Population`) up to budget; split soldiers/workers by the group's composition | | `DesiredOf` `:1679` | |
| `maxSpawnsPerFrame` | 20 | ants / frame | ASSET; `:1642` | time slicing of model creation |
| `maxDespawnsPerFrame` | 40 | ants / frame | ASSET; `:1625` | |
| `entranceSpawnInterval` | 0.35 | gs per entrance | ASSET; `AntGroups.cs:249` | hill ants emerge one per entrance at a time (queen: instant) |
| `maxBlastsPerFrame` | 8 | exploder blasts / frame | ASSET | |
| `maxAnthills` | 220 | | ASSET | |
| `simTickInterval` | 0.5 | gs | ASSET | |
| spawn-free zones | start hills: >= `baseExclusionRadius` 330 from base (legacy; band start puts the first hill 600-1000 m away); expeditions: >= `expeditionMinBaseDistance` 220; timeline hills: >= 450 m from every truck; hunters: >= 500 m from base and >= 450 m from trucks; foraging spots: >= 130 m from base; raids: >= 320 m from base during grace | m | ASSET | |
| `maxHives` | `maxAbominations` 4 | | ASSET | |
| `maxAnthillSlope` | 20 deg | | ASSET | hill sites |

---

## 7. Time of day and weather

| item | value | where |
|---|---|---|
| day length | `dayLengthMinutes` **20** min of `GameTime` per 24 h (= 1200 gs, 1 clock hour = 50 gs; equals real minutes at normal speed); start hour 9 | `Environment/DayNightCycle.cs:13,15,102` (uses `GameTime`, so the garage's 0.2x time slows it too) |
| sunrise / sunset | 05:15 / 18:45 clock hours (sun up 13.5 h) | `DayNightCycle.cs:17-18` |
| `Night` | `1 - smoothstep(inverseLerp(-0.60, -0.05, sunDir.y))` : 0 day .. 1 full night, smooth at dusk/dawn; `Night > 0.5` ~ 8 h of 24 (~6.7 min of the 20 min cycle) | `DayNightCycle.cs:133` |
| everything night-related | blend `lerp(day, day x mul, Night)` ("Scale") | `NightMods.cs:20` |
| sight & leash | x `nightAggroMul` 1.25 | ASSET |
| raid/hunter speed | x `nightSpeedMul` 1.15 (raids and hunters only) | ASSET |
| foraging | no new columns while `Night >= nightForageStop` 0.6 | ASSET; `NightMods.ForagingAllowed` |
| raid size | x `nightRaidSizeMul` 0.7 (smaller, launches sooner) | ASSET |
| hunters | max x `nightHunterMaxMul` 1.5; respawn x `nightHunterRespawnMul` 0.6; elite chance x `nightEliteChanceMul` 1.3 | ASSET |
| food at night | foraging stops, so hills live on the stored `food`; production continues | derived |
| weather | **no ant code reads `WeatherSystem`** (grep of `Ants/` and `AntManager*.cs` for "Weather" = 0 hits). Rain/cloud/lightning do not change spawn or behaviour | grep |
| difficulty | `Difficulty` (Standard / "Очень легко") only multiplies the **player's damage** by 1.2 in `AntManager.Damage` / `DamageAnthill`; it changes no spawn count, timing or stat | `Docs/Design/DIFFICULTY.md` |

---

## 8. Formulas (plain steps)

**A. Game loop**
1. Each frame with `dt = Time.deltaTime` (>0): update tactics, wall logic, move all groups (raids, foragers, expeditions); `simTimer += dt`; while `simTimer >= 0.5`: `simTimer -= 0.5; SimTick(0.5)`; then `Materialize()`.
2. `SimTick(t=0.5)`: update colonies -> (ring skipped with bands) -> `UpdateBands` (anger, timeline) -> hunters -> totals -> raids -> sieges -> expeditions -> foragers -> per-hill loop (ruins timer, last stand, `UpdateQueen`, `Produce`, mounds, shield replace, then `TryExpedition` else `TryLaunchRaid` + `TryDispatchForager`).

**B. Laying (`Produce`)**
1. `timer += t`. If `timer >= interval[level]` and the hill's tier < global tier: tier = global.
2. While `timer >= interval`: `needW = totalWorkers < workerCap`, `needS = totalSoldiers < soldierCap` (both include ants out foraging). If neither: `timer = 0; stop`.
3. Choose: if `needS` and `guardSoldiers < guardLimit` -> soldier (guard first); else if not `needS` -> worker; else if not `needW` -> soldier; else worker iff `totalW / (totalW + totalS + 1) < workerShare` (0.58, L4 0.55).
4. `cost = antFoodCost (2)` for a worker, `2 x 0.5 = 1` for a soldier. If `food < cost`: `timer = interval; stop` (waits, no banking). Else `food -= cost`, `count++` (guard++ if guard soldier), `timer -= interval`.
5. Net: at most 1 ant per `interval` (12/9/6/4 gs); steady-state worker ratio 0.58 once the guard is full.

**C. Food income**
- On delivery: `supplies = workersInColumn x 3 x villageMult(2 if village else 1)`; `food = min(food + supplies, 40 x level)`; also `levelProgress += s` (level up at 250/700/1400, extra carries over) and `queenProgress += s` (young queen at `queenSupplies x (1 + 2 x crowd)`).

**D. Emergency queen** (`UpdateQueen`)
- If HP fraction < 0.25 and hill under attack, queen is out: `spawnTimer += t`; each 1 gs (8 for hive): if `workers + soldiers >= 1.5 x (workerCap + soldierCap)` skip; else the n-th laid ant is a worker if `n % 3 == 2` else soldier; pay cost x 1 or `spawnTimer = 0; stop`; count++. Queen goes back in after 8 gs without `aggro`.

**E. Band timeline**
- `angerTime = min(1, angerTime + t/2400)`; `Anger = clamp01(angerTime + kills/700)`.
- Every 40 gs, for each band b in 0..2 with `liveHills + queensOnTheWay < round(bandHillsEnd[b] x Anger)`: pick a random live non-hive parent (in band b, or b+1 if b empty); place a new L1 hill (in the parent's town if there is room, else a solo town in a free sector of band b), unless that spot is < 450 m from any truck or the global cap 220 is hit.

**F. Raid**
- Each tick per hill: if band awake and `random < ramp` and `spareSoldiers >= raidSize(night)`: remove `raidSize` soldiers (the rest of the hill unchanged), create raid at a point near the hill (`radius+10`), 30% (if the hill has a shield quota) takes 1-2 shield ants; the raid roams legs of 40-90 m biased 45% towards the base at 4.2 m/s; becomes a Siege when >= 10 ants within 250 m of the base after grace.

**G. Materialize**
- Candidates = groups within 280 m (305 m if already shown) of a truck, sorted by distance. `budget = 800 - feralCount`. Each group gets `min(population, budget)`; despawn excess (<= 40/frame, farthest first), spawn missing (<= 20/frame, hill ants from entrances every 0.35 gs) with `RollVariant` (section 3) and `ApplyElite`.

---

## 9. Known gaps / not sure

- **Nothing was measured in Play Mode.** All values are read from code + serialized asset; derived rows (trip time, income, "7-12 start hills") are arithmetic, not observed. The food doc's own test (nearest L1 hill held W35/S64 over 10 sim minutes) agrees with the soldier cap 64.
- **The asset is uncommitted** (`git status` shows `AnthillSettings.asset` modified). The values quoted here include those working-tree edits (`combatSightMul` 3, `baseLureMargin` 40, food, bands, light soldier). If the user reverts the asset the C# defaults apply instead (several differ: `maxAnthills` 60, `soldierCap` 25/40/60/85, `forageSpeed` 2.4, `forageGatherTime` 8, `workersPerEscort` 4, `raidEliteFactor` 2, `maxElites` 14, `hunterMax` 2/3/4/6).
- Map half-size 3170 m and thus **3 bands** are derived from "terrain 6400 m"; the terrain asset was not opened. `BandCount` is computed at runtime.
- Hive `level` (for `FoodCap`, `foodStorePerLevel x level`) not traced: a hive probably has level 1 -> cap 40. Unverified.
- `Queen` role scale / `WalkSpeed` (young-queen speed) not read; fallback 1.5 m/s.
- Per-type base stats (HP, speed, damage of workers/soldiers/giants) are not in this doc (see `04` and `Roles`/AntRole); only spawn counts and shares.
- `Villages.cs` (village loot position pick) and `FindTownSpot`/`FindHiveSpot`/`IsFreeSite` spatial rules were not read in detail; only their numeric parameters are listed.
- Legacy non-band settings (`ring*`, `initialColonies`, `scatteredHills`, `frontStep`...) are listed in the asset but inactive while `bandsEnabled` = 1; village start towns (`villageStartTowns` 5) are also only in that legacy path, so in band mode ruined villages only matter as forage targets and as fallback settle spots for awake non-outer towns (`villageSettleChance` 0.6).
- `AnthillSystem.cs:1722` still draws the daytime aggro gizmo (editor only, irrelevant for the port).

## Implementation log
- 2026-10-23: written (spawn-rate research for the Godot port).
