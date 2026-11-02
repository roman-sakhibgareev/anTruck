# Towns: what POIs are for

**Status:** PLAN only (2026-11-03), nothing built. Gives the map POIs (towns, sanatoriums, factories, institutes; MAP_POI.md) gameplay: ants take them over, fuel stops, survivors, outposts, prototype upgrades, missions, street fighting, scorched earth.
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
- Truck death or the event timer running out = lost. Delivered survivors give a base perk (ideas: tower crew = faster tower reload, mechanic = repair discount, quartermaster = ammo discount, scout = bigger fog reveal). One perk per rescue, stacking slowly.
- Blender: survivor figure (placeholder capsule), flare FX (particles).

## Phase 5: outposts (idea 6), no fast travel
- A Cleared POI can be fortified for bio (at the Checkpoint/Admin building): 1-2 towers (reuse `BaseTowers` guns/tiers), lamps, a slow repair zone, ammo/fuel top-up if the pump survived.
- Ants raid outposts: the Director chooses base or outpost as raid target (outposts are softer, so they draw raids away from home). A lost outpost turns Infested again.
- No save point, no teleport. Outposts make long trips possible, not short.

## Phase 6: prototype upgrades (idea 5)
- Each institute (and maybe one factory) holds one unique item inside a Lab/Bunker building. The building must be broken open (stage >= 2) to reach it, then E like a hidden truck.
- Items: one-off things not in the garage shop (a prototype gun, an experimental part, a skill). **Needs the user's list.**
- Shown as "?" on the map once the POI is revealed.

## Phase 7: missions board (idea 7)
- At HQ (Штаб, `CommandCenter`): 3 contracts at a time, built from live POI states: clear an infested POI, rescue survivors, recover a prototype, hold an outpost against a raid, raze a POI (rewarded scorched earth).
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
| 6 | Prototype upgrades | M | 0 + item list |
| 7 | Missions board | M | 1-6 |

## Open questions for the user
1. Prototype items (phase 6): which ones? Weapons, parts, skills, or a mix?
2. Survivor perks (phase 4): are the 4 ideas above ok, or something else (e.g. survivors as tower crew you can see)?
3. Outposts (phase 5): which services - repair, ammo, fuel? Can the player lose one for good?
4. Retaking: may ants retake a cleared POI later (map keeps changing), or is a clear permanent?
5. Hardcore: same rules, or harsher (shorter resettle timer, pumps refill slower)?

## Blender needs (rows go to Docs/Blender/REQUESTS.md when each phase starts)
Infested building dressing (mounds, tunnel mouths, resin), fuel pump + tank, survivor figure, flare, prototype crate/case, outpost barricades. All start with placeholders.

## Implementation log
- 2026-11-03: plan written.
