# Towns: what POIs are for

**Status:** phases 0-7 BUILT and play-tested in the editor (2026-11-03), placeholder props, balance first pass. Gives the map POIs (towns, sanatoriums, factories, institutes; MAP_POI.md) gameplay: ants take them over, fuel stops, survivors, outposts, rocket caches, missions, street fighting, scorched earth.
User decisions so far: ideas 2-9 of the 2026-11-02 brainstorm accepted; **no loot in buildings** (idea 1 dropped); **outposts without fast travel**.

## What exists already (starting point)
- `PoiSystem.Sites` (10 sites in the current scene), `SiteAt(pos)`, buildings with roles (`PoiRole`: Garages, Lab, Bunker, Checkpoint, Admin, Warehouse...) and 5 damage stages, saved in `SaveData.poiBuildings`. `PoiSystem.Blast` already wrecks buildings (shots, rockets, nuke).
- POIs are also in `AnthillSettings.villages` (`VillageSite.kind`), so **ant towns already settle in POIs** and foragers already loot them (`AnthillSystem.Villages.cs`). There is no "this POI is held by ants" state yet.
- Ant Director (ANT_DIRECTOR.md) owns raid pacing; quests: `Quests/StartQuest.cs` (opening + 2 follow-ups, bespoke code, not a generic system).
- Hidden trucks already prefer POIs (HIDDEN_TRUCKS.md), interaction with E via `GameManager.ProcessActions`.

## Phase 0: POI state (foundation for everything below)
- New `Game/Map/Poi/PoiState.cs`: per site `owner` (Neutral / Infested / Cleared / Outpost / Razed), timers (cleared at, refuel ready at, event cooldown), flags (prototype taken, pump destroyed, survivors rescued).
- Save: `SaveData.poiStates` (append-only, null in old saves = all Neutral, infested ones derived from living colonies on load).
- Map/minimap icon per state (only when the POI is revealed by fog). F1 POI tab: show/set state.
- Hooks: colony settles in a POI -> Infested; colony dies -> Cleared.

## Phase 1: ants take POIs (idea 2) + scorched earth rules (idea 9)
- A colony whose centre is in a POI marks it **Infested**: dirt mounds/tunnel mouths against buildings, some buildings become spawn points (ants pour out of doors), darker ground decal. Placeholder: existing mounds/dirt walls (RUINED_TOWNS).
- Director: infested POIs count as ant territory (a small dominance/pressure input; front line prefers POIs as town sites - already partly true).
- **Clearing** = all hills of the colony dead -> Cleared + reward by kind (bio/XP, size of a queen kill x1.5..3). Ants do not resettle a cleared POI for N minutes (then they may retake it: the map keeps changing).
- **Scorched earth:** a POI whose buildings are mostly at stage 4-5 becomes **Razed**: infestation gone at once, but the reward is cut (x0.3) and everything below (pump, survivors, prototype, outpost) is lost for good. The nuke/rockets get a real cost. Rules only, no new art.
- Risk check first: how ants move between POI buildings (see phase 2 spike).

## Phase 2: street fighting (idea 8) - spike early, finish later
- Spike (1 session): watch ants path through a POI at the F1 test polygon or a real POI. Do they jam on walls/fences? Do they see the truck through buildings?
- Then: sight blocked by Scenery-layer buildings (raycast on target pick, cheap, cached), ambushes (infested POI ants wait inside/behind buildings and rush when the truck is in a street), streets as chokepoints (ants squeezed into columns -> splash/fire pays off).
- Biggest unknown of the plan: may need a coarse POI nav grid if ants jam.

## Phase 3: fuel stops (idea 3)
- Towns and factories get a fuel pump/tank prop (runtime, at a Garages/Checkpoint building or the main street). E near it: refuel up to X litres, then empty for a game day.
- Infested POI: the pump is unusable until cleared. The pump is destructible and explodes (a trap you can use on ants; losing it is permanent).
- Blender: fuel pump + small tank (placeholder: cube + cylinder).

## Phase 4: survivors (idea 4)
- Event, mostly at night: a flare/signal on a rooftop of a non-infested POI, shown on the map. Drive in, stop near the building, hold E / wait 20-30 s while ants converge (a Director-paid wave), survivors board the truck (no towing), drive them home.
- Truck death or the event timer running out = lost. Delivered survivors give a base perk, one per rescue, stacking slowly (decided 2026-11-03):
  - Tower crew: faster base tower reload.
  - Mechanic: passive truck repair, 1 HP per 10 s per stack, anywhere (up to 3 stacks).
  - Quartermaster: cheaper ammo for base towers.
  - Scout: bigger fog reveal.
- Blender: survivor figure (placeholder capsule), flare FX (particles).

## Phase 5: outposts (idea 6), no fast travel
- A Cleared POI can be fortified for bio (at the Checkpoint/Admin building): 1-2 towers (reuse `BaseTowers` guns/tiers), lamps.
- Services (decided 2026-11-03): weak repair zone (heals the truck only up to 70% HP), ammo for sale, refuel (needs the POI pump alive).
- Ants raid outposts: the Director chooses base or outpost as raid target (outposts are softer, so they draw raids away from home). A lost outpost turns Infested again; once cleared again it can be **rebuilt** (cheaper than the first build).
- No save point, no teleport. Outposts make long trips possible, not short.

## Phase 6: rocket weapon caches (idea 5, reworked)
- User: no new items; hide the existing rocket weaponry (HEAVY_ROCKET_WEAPONS.md) in POIs instead.
- Decided: the 5 advanced rocket weapons (Шершень, Гарпия, Ястреб, РК-24, Смерч) are locked in the garage until their cache is found; finding it unlocks buying (like a hidden truck unlocks its chassis). Simple pods / RPG / Буря-6 stay in the shop.
- One cache per institute / factory, inside a Lab/Bunker/Warehouse building that must be broken open (stage >= 2), then E. Heavier weapon = farther POI.
- Razed POI: the cache is not lost for good; it drops in the rubble (otherwise a nuke could softlock a weapon).
- Shown as "?" on the map once the POI is revealed.

## PoI contracts and unlocks

Permanent ruins retain weapon blueprints and can host roadside rescue signals, surveys, and recorder recovery. Rooftop signals retain their original shelter and end if it collapses. A delivered group gives one result from a saved rotating pool of twelve specialist and supply rewards. Legacy bonuses keep their original strength.

HQ defense contracts launch an actual raid when the truck approaches. Salvage and survey objectives advance from perimeter stops to HQ and pay once per site. A burnt vehicle marks the recorder pickup. Perimeter stops favor gate approaches and require flat, clear stopping space. Advanced weapon purchases share blueprint IDs across the shops that sell them. Mk2 HQ research requires a far-site blueprint. The campaign seed shuffles hiding spots beside named buildings and landmark props. Every unclaimed crate at a site is present simultaneously. Recovery contracts and revealed-site purchase hints name the relevant landmark.

## Phase 7: missions board (idea 7)
- At HQ (Штаб, `CommandCenter`): 3 contracts at a time, built from live POI states: clear an infested POI, rescue survivors, recover a prototype, and hold an outpost. HQ withdraws demolition contracts on load. Clearance requires the settlement to remain below the ruin threshold.
- Generic `Quests/Mission*.cs` (type, target site, goal, reward, expiry) reusing the StartQuest HUD style; StartQuest stays as is.
- Last, because it needs phases 1-6 to have things to ask for.

## Order and size
| # | Phase | Size | Depends on |
|---|---|---|---|
| 0 | POI state + save + icons | S | - |
| 1 | Ant takeover + scorched earth | M | 0 |
| 2 | Street fighting spike / finish | S spike, M-L finish | 1 |
| 3 | Fuel stops | S | 0 |
| 4 | Survivors | M | 0, Director |
| 5 | Outposts | L | 1, 3 |
| 6 | Rocket weapon caches | M | 0 |
| 7 | Missions board | M | 1-6 |

## Decisions (user, 2026-11-03)
- No loot in buildings; outposts without fast travel.
- No new prototype items: existing rocket weapons are hidden in POIs (phase 6).
- Survivor perks: tower reload, passive mechanic repair 1%/10 s, tower ammo discount, scout.
- Outposts: weak repair to 70%, ammo sales, refuel; can be lost and rebuilt.
- Ants may retake cleared POIs.
- Hardcore: not designed for now; same rules as the other difficulties.

- Rocket caches: finding one unlocks the weapon for buying (no free copy). Locked set = the 5 advanced ones proposed in phase 6.

## Open questions
None right now.

## Where the code is
- `Game/Towns/TownTypes.cs`: `TownOwner`, `TownPerk`, `TownMissionKind` (append-only), save classes `TownSave` / `TownSiteSave` / `TownMissionSave` (`SaveData.towns`, null in old saves = fresh state).
- `Game/Towns/TownSystem.cs` (core: sites, ownership poll, clear reward, map marks, E dispatch, debug) + partials `.Streets` (sight block, ambush), `.Pumps`, `.Caches`, `.Survivors` (signal, rescue, perks), `.Outposts` (+ `OutpostTower`), `.Missions`. `TownProps.cs` = placeholder primitives.
- `Ants/AnthillSystem.Towns.cs`: `SpawnAmbush`, `RouseNear`, `LaunchRaidAt` (raid at a point, Director budget when Directed).
- Hooks: `GameManager` (Create/Begin/Capture, E after garage close), `AntManager.GroupIntent` (`TownSystem.Sees`), `AnthillSystem.Colonies.IsFreeSite` (`BlocksSettle`), `Director.Pressure` (+`DirPoiWeight` 0.35 x infested share), `GameUI.HintText`, `MinimapUI` (`GetMarks`), `ProjectileSystem` (pump hits), `PoiSystem.Blast` (pump), `GarageView`/`WorldActions` (cache lock, ammo-only shop), `BaseTowers` / `AmmoInfo.TowerPrice` / `FogOfWar.RevealRadius` (perks), `BaseWindow` tabs «Заставы» / «Задания», F1 POI group in `DebugOverlay`.

## Decisions and deviations from the plan
| Topic | Built | Why |
|---|---|---|
| Ownership | Polled: living hills within radius+40 m = Infested; Cleared when they are gone; Razed at 60%+ ruined buildings | Ant towns already settle in POIs; no new ant state needed |
| Clear reward | Paid directly: bio (150+4/level) x kind, XP 12/level x kind; x0.3 when razed | No hill-kill reward existed |
| Resettling | Cleared/razed POIs block ant settling for 1200 s (one day), outposts always | Retake allowed (user), but not instantly |
| Ambush | Arms on entry, springs 6 s later; 3 doors 25-90 m away, 2 + kind/2 soldiers each, + nearby groups roused; 300 s cooldown | Play test: instant spawn at 10 m killed a fresh truck in 2 s |
| Sight | Buildings block ant sight in POIs past 18 m (raycast on Scenery, cached 0.4 s) | |
| Pumps | Town/factory, in front of a garage block; 200 L/day; shootable, explodes (14 m, 260 dmg) | |
| Caches | Weapon, truck-part and research blueprints share village slots as evenly as valid landmarks allow. Common blueprints are placed nearer the base and rarer ones farther out. Other sites take overflow only when village anchors run out. Break the wooden crate and collect the blueprint to unlock purchases. Outer crates cycle through six seeded designs shared by both loot categories. The revealed toolbox or military case uses card rarity colors based on the blueprint’s base price within its category. Mk2 research uses gold. | The first paid truck-part tier and already installed parts remain available. |
| Lost outpost | Becomes Cleared (not Infested), rebuild 400 vs 800 bio | Ants on the spot then settle normally |
| Outposts | Also on Neutral sites; tier 2 (second tower, +600 HP) bought in the base window | |
| Outpost siege | Raids from hills within 2200 m every 360-600 s; drain 1.5 HP/s per ant within 22 m; off-screen tower kills 1 ant / 6 s / tower within 40 m; real tower 12 dmg / 0.4 s | Play test: with 70 m off-screen kills nothing reached it; with drain 3, 14 ants took it in 30 s |
| Ammo at outposts | Garage in ammo-only mode (no hangar, no other pages, no part markers) | Reuses the belt shop |
| Missions | Accept buttons in base/Journal (max 2 accepted HQ contracts, 3 offers); survivor signals are automatic tasks outside that quota | Reward paid wherever the truck is |
| Survivors | Signal every 1500-2400 s (first at 900 s), waits up to 300 s for night; stand 25 s within 22 m below 3 m/s; rescue rouses ants + a raid; lost on truck death | Automatic accepted rescue; expiry/death ends the task |

## Rescue navigation
- Survivor signals are accepted automatically and appear once in the Journal without consuming either HQ contract slot; restored legacy offers migrate to accepted. Orphaned saved rescue tasks are removed before the active signal task is restored. The pickup task timer matches the 10-minute signal; boarding starts a separate 15-minute delivery window.
- Journal/map targets use the exact pickup point at the building, then the base after boarding. Within 250 m, the contextual hint shows distance and compass direction.
- The selected roof stays lit red for the whole event, and its sky flare repeats every 45 s. Stop within 22 m of the pickup point below 3 m/s for 25 s.

## Known gaps
- All props are primitives (pump, crate, flare, sandbags, tower, mounds); Blender rows 38-42.
- Balance is a first pass; tune with the F1 POI buttons.
- Survivors have no figures; the flare is a light + sphere.

## Blender needs
Rows 38-42 in Docs/Blender/REQUESTS.md: infested dressing, fuel pump (+ wreck), weapon cache crate, survivor flare + figures, outpost kit (sandbags, watchtower with gun, flag, lamp). All placeholders now.

## Implementation log
- 2026-11-15: `TownSystem.Begin` resolves plain village names through `MapNames.Village` in baked village order, matching `MapIntel.EnsurePlaces`. Notifications, missions and outpost labels now use the existing map names; site indices and saves are unchanged. Compiled; read-only Editor check confirmed matching order for all 63 villages and the name formatter. No new console errors; no Play Mode or save access.
- 2026-11-15: `TownSystem.Missions.cs` excludes survivor offers from generic stale-offer refresh (their lifetime differs from normal contracts) and reconstructs a missing offer for a restored live signal. Compiled; isolated Editor checks passed for restore, refresh, acceptance, HUD task data, and tracking aboard. No Play Mode/UI test.
- 2026-11-03: plan written.
- 2026-11-03: user answers recorded (rocket caches instead of new items, perks, outpost services, retake yes, Hardcore parked).
- 2026-11-03: phases 0-7 built (Towns/*.cs, hooks listed above). Offline Roslyn compile, then play-tested in slot 3: 10 sites, pumps refuel, cache unlocks buying (ids fixed to `weapon_*`), outpost repair/refuel/ammo shop, a raid takes an outpost, survivors rescued + delivered (Mechanic heals 1%/10 s), Recover mission pays, clearing pays, base tabs render. Fixes from the test: ambush delay/distance, outpost drain/tower tuning, cache never shares the pump building, ammo-only garage hides other pages, debug clear overkills hills.
- 2026-11-03: Hold missions only for a standing outpost (offer and validity). Director POI input 0.1 -> 0.35 (`DirPoiWeight`): measured share 0 at start, 0.2 at ~20 min, plateau 0.3 for 5+ h, so 0.1 added under 0.05 pressure; now ~+0.16 at the plateau. Share shown in `DirectorReport`.
- 2026-11-04: outpost look reworked (placeholder primitives, `TownProps.Outpost`): 24x24 m sandbag-walled yard (3 courses, terrain-snapped), back gate with raised striped barrier, sign and guard booth, command tent, camo canopy over ammo crates and barrels, tank hedgehogs in the open front, tall flag with star, corner lamp posts. No colliders; footprint, tower slots (+-6, 5) and gameplay unchanged. Compiled offline, not seen in the editor yet. Blender kit row 42 still open.
- 2026-11-04: outpost gun tower look reworked (`TownProps.Tower`): leaning legs with X-braces, planked deck, rails with a sandbag front, flat roof, ladder, gun on a pedestal with shield, barrel, muzzle brake and ammo box. Turret still yaws as before, muzzle is its child; tower now ~7 m tall. Compiled offline, not seen in the editor.

- 2026-11-05: rescued survivors now sit on the cab roof as placeholder figures (`TownProps.Survivor`, `SyncRoofFigures`) until delivered.

- 2026-11-05: journal (L) also lists offered contracts with an "Принять" button (same AcceptMission as the base window tab); 5 rows.
- 2026-11-06: mission offers are picked weighted by distance from the base (1/(1+d/400)^3) instead of uniformly, so the opening offers are the nearest POIs, not the farthest.
- 2026-11-07: rescue task no longer vanishes when the survivors are picked up: the unaccepted Rescue offer failed `StillValid` once the signal ended (`survivorSite` cleared); it now stays while `survivorsAboard > 0`, so the tracker shows "довезите выживших на базу". Not play-tested.
- 2026-11-07: night fixes (user: far objects pitch black at night, survivor signal flare invisible). Night fog/horizon colour (0.02,0.03,0.05) -> (0.07,0.09,0.14) in `Ps1Atmosphere` so distant props fade into dim blue instead of black. Signal flare head now uses a flat fog-free `Sprites/Default` glow and scales with camera distance (0.012 x dist) so it reads from across the map. Compiles; not play-tested at night.
- 2026-11-08: caches now hide in a wooden crate (TownCrate, 4 demolition stages, 150 HP) at a free spot in the POI instead of behind a building; survivors flare only on standing flat-roof buildings; never-infested POIs get 1-4 wild larvae (TownSystem.Larvae, SecretEgg.wild: popped = 1-3 ordinary mixed ants, popped state saved as TownSiteSave.larvae). Compiles, not play-tested. Crate broken state is not saved (the crate is whole again after a load until the cache is taken).
- 2026-11-09: wild larvae per POI are now random from half to all of its building count (cap 62, popped mask is now long); a hatched brood follows the evolution stage (1-3 ants at stage 0, +1 per stage, more soldiers, shield ants from stage 2, a lone giant at stage 4). Compiles not checked, not play-tested.
- 2026-11-09: wooden cache crates are x4 bigger (TownCrate.Scale; collider, splinters and blast reach scale with it), E-pickup reach 7 -> 12 m. Not play-tested.
- 2026-11-09: wooden cache crates are x4 bigger (TownCrate.Scale; collider, splinters and blast reach scale with it), E-pickup reach 7 -> 12 m. Not play-tested.
- 2026-11-09: very light blue smoke rises from weapon caches (CacheSmoke: wooden crate until smashed, then the olive cache crate). Not play-tested; tune rate/alpha in CacheSmoke.cs.
- 2026-11-09: wild larvae drawn x2.5 (TownSystem.Larvae.WildScale) because they were too small to spot.
- 2026-11-09: ants now walk over fences, walls, houses, rocks, cars, POI buildings and their own hills (they climb to the top surface, AntManager.PushOutOfBuildings returns the height); only trees stop them, and a head-on ant slips round the trunk. Base walls/towers and the base circle are unchanged. Compiled? No; not play-tested. Risk: hills no longer repel ants, so crowds may pile up on a hill.
- 2026-11-09: ants pitch their body along the climb when walking over obstacles (Ant.lifted, PlaceVisual; up to 75 deg, smoothed). Not play-tested.
- 2026-11-09: wild larvae pop instantly on any damage (SecretEgg.Hurt) and on any truck contact at any speed (touch radius = larva radius x scale + 2.6 m). Not play-tested.
- 2026-11-10: pumps outside the base fill gradually (E starts, 6 L/s, E again or driving off stops; was instant). Survivor rescue rebuilt (SurvivorRescueFx in TownProps.cs, replaces SurvivorRopeDrop): during the wait they walk to the roof edge on the truck side, one rope drops outside the wall, they climb down one by one in step with progress, each landed one runs to the truck and boards. Survivor materials now Cull Off (open shells showed no edges). Compiles; not play-tested.
- 2026-11-10: cache smoke x5 smaller and emits only within 30 m of the camera (CacheSmokeRange). Not play-tested.
- 2026-11-10: larvae/eggs sit lower: larva sunk 0.4 x radius, pad sunk ~1 pad height (SecretEgg.Create). Not play-tested.
- 2026-11-10: the map's plain villages (AnthillSettings.villages, kind Village, 63 of them) hold 1-8 wild larvae each unless a hill sits in them (SeedVillageLarvae; popped masks in TownSave.villageLarvae). Larva size follows the brood it will hatch (AnthillSystem.WildBroodPlan, size = weight^0.45 clamped 0.9..3.2, was a flat 2.5); the plan re-rolls when the evolution stage changes. Play-tested in the editor: 63/63 villages seeded, 241 larvae, scale 1.0-1.84.
- 2026-11-10: POI larvae count x2..x4 of the old count (random per POI, cap 200); popped bits beyond 63 go to TownSiteSave.larvaeMore. Old saves: spots re-roll, popped bits may not match. Compiles; not play-tested.
- 2026-11-10: survivors-delivered bonus toast stays 9 s (was 3 s). Not play-tested.
- 2026-11-10: delivering a group of N survivors now gives N perks (the group's perk plus N-1 random) with N toasts in turn (`GameUI.ShowToastQueue`, 7 s each); was one perk per group. Not play-tested.

- 2026-11-13: wild larva brood (`Raid.stand`) never retreats and engages the nearest truck within the raid leash (was 120 m, no Engage), so hatched ants no longer idle/flee.

- Verification 2026-11-16: Editor compilation and focused edit-mode checks passed for wrong-site rescue restoration, pickup expiry, duplicate registration, delivery deadline, expired signals and orphan tasks. End-to-end rooftop pickup was not play-tested.
