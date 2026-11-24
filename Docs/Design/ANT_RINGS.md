# Ant rings: concentric settlement bands, anger timeline

> **SUPERSEDED 2026-11-04 by "Edge first" (below) for placement.** Circular bands around the base, towns of 6 and "corners first" are gone. Anger, wake thresholds, raid ramp and the debug tools described further down still apply; band index 0 is now the map centre.

**Status:** BUILT, compiles (0 errors), sparse start verified at t=0 (map capture `ANT_RINGS_start_map.png`) and a simulated 3000 s fast-forward (see "Verified"). Balance untested by a human; old-save path only checked at game time 0.

Source: the user's sketch (red ring near the base, orange in the middle, blue near the map edge, stars on the rings, arrows = intent).

Game concept: the opening quest ([START_QUEST.md](START_QUEST.md)) keeps the player entertained while the real threat grows at the distance (this anger/rings timeline).

## The model
Bands are concentric around the base, one every `bandStep` (900 m) from `bandFirst` (900 m); the count is automatic up to the map edge (3 on the 6400 m map: 900 / 1800 / 2700), so a bigger map or smaller step just adds green, purple, ... bands. Role is derived from position in the list:

| Band | Role | What its ants do |
|---|---|---|
| innermost (red) | **Raid** | awake from t=0 (after the grace period): raids on the base; its queens found single hills near the player (between `ringMin` 450 m and the band's outer edge) |
| between (orange, green, ...) | **Expansion** | queens first found a hill in the same sector as an outer-band hill that has no hill of this band yet ("cover"), then (once the band is awake and `bandInwardCoverage` of its sectors are held) step one band inwards, else fill their own band. Towns also help the unfinished town in front |
| outermost (blue) | **Outer** | spread along the band, never step inwards; the abomination hive is only built here, and only when `hiveCoverHills` (3) hills of the next band inwards stand within `hiveCoverArc` (40°) of the town |

- **No hill on the circle:** every placement uses `band radius ± bandStep*bandJitter` (±360 m), cut short by the map edge. The band of an existing hill is the nearest centre line (`BandOf`), so there are no hard rings in the data, only distance.
- **Anger** (0..1) = play time / `angerTimeFull` (2400 s) + Evolution.Kills / `angerKillsFull` (700), clamped. A band *wakes* at `BandWake(b)`: red 0, second `bandWakeFirst` (0.30), then +`bandWakeStep` (0.25) each (0.55 for blue). Asleep bands: their hills **do not launch raids, and their queens do not step inwards / front-step**; they keep growing, fill their own band and cover the outer one. After waking raids ramp from 0 to full over `bandWakeRamp` (0.15 anger): each launch is rolled against the ramp.
- Starting settlements: the `nearColonies` towns stay as before (520-1100 m, i.e. the red band); far towns pick a band by `startBandWeights` (red 0, orange 1, blue 1.6, others 1) and a jittered distance. Scattered single hills are unchanged (uniform 700 m to the edge), but they are gated by the band they fall in.

## Sparse start and the timeline (correction 2026-10-17)
The first version still seeded the full old map (11 towns of 2-3 hills + 24 scattered hills = 80+ hills, 8 of them inside the red circle). The user wants a nearly empty map at the start, so with bands on `GenerateColonies` now only calls `GenerateBandStart`:
- **Red ring:** `startRedHills` (1..3, default 1) single hills, `startRedDistance` 600-1000 m from the base.
- **Other bands:** `startBandTowns` towns each (default orange 2, blue 3, further 3), each with `startTownHills` (1-2) hills at a jittered band distance.
- **Dropped at start in band mode:** the 24 scattered hills, the extra far towns, the village-founded starting towns (`villageStartTowns`). Human ruined towns / villages are untouched.
- **Timeline fills the map:** every `bandSpawnInterval` (40 s) each band whose hills are below `anger x bandHillsEnd[b]` ({8, 26, 40, 40, 40}) gets one new hill beside an existing hill of its own band (the next band out if it is empty): in the town if it has room, else a free sector spot. Never within `hunterMinPlayerDistance` of a truck. Queens still found hills on top of this.
- Debug readout shows hills/target per band.

## Corners first (2026-11-03)
Ants take the four map corners before anything else: they are the solid rear base for the attacks.
- Start: the outer band seeds its start hills at the corners (`GenerateCornerStart`).
- Spawn: `CornerSpawnTick` fills the neediest corner (round-robin) up to `cornerHills` (4) hills within `cornerRadius` (800 m) of a point `cornerInset` (450 m) in from both edges; the corner town takes them while it has room, else a new solo colony. While any corner is short, bands 1+ do not spawn (band 0, the raid band, still does).
- Expeditions: outer-band queens try a corner spot first (`PlanCornerSpot`, travel limit 2x `ringMaxTravel`).
- Settings `cornersFirst`, `cornerHills`, `cornerInset`, `cornerRadius`; F1 band report shows `corners a/b/c/d`.
- Director: corner hills are outer-band (no raids), so raid pacing is unchanged and the Director needs no tuning.
- Code: `Ants/AnthillSystem.Corners.cs`.

## Where the code is
- `Ants/AnthillSystem.Rings.cs` (new): bands, anger, `PlanBandExpedition` / `PlanBandSpot` / `FindBandSpot`, `HiveProtected`, `BandReport`, debug.
- `Ants/AnthillSystem.Colonies.cs`: `GenerateColonies` (start bands), `PlanExpedition` (hands over to bands), `CanBuildHive` (`HiveProtected`).
- `Ants/AnthillSystem.Encircle.cs`: the old single tightening ring stays as the legacy path; `UpdateRing`, `FindRingSpot` do nothing while bands are on, `MayRaid` delegates to the band gate.
- `Ants/AnthillSystem.cs`: `SimTick` (`UpdateBands`), `TryLaunchRaid` (ramp roll), `Clear` (reset), save/restore.
- `Ants/AnthillSettings.cs`, header "Ant rings": `bandsEnabled`, `bandFirst`, `bandStep`, `bandCount`, `bandEdgeMargin`, `bandJitter`, `startBandWeights`, `angerTimeFull`, `angerKillsFull`, `bandWakeFirst/Step/Ramp`, `bandInwardCoverage`, `hiveOuterOnly`, `hiveCoverHills`, `hiveCoverArc`.
- `Save/SaveData.cs`: `AntWorldSave.angerTime`, `bandsVersion`.
- Debug: F1 overlay line "Кольца: ярость ... | band radius: hills awake/asleep", buttons "Ярость муравьёв +10% / +50%" (fast-forward the timeline), `DebugOptions.BandReport()` (per-band hills, hives, queens on the way, sectors, wake, raid-blocked; for eval) and `AddAnger`.

## What changed in the older systems
| System | Change |
|---|---|
| Single tightening ring (ANT_ENCIRCLEMENT.md) | replaced by the bands while `bandsEnabled`; code kept, `bandsEnabled = false` restores it. Its solo hills / scattered hills / sectors are reused |
| Towns of 6, front step, TownInFront | unchanged for filling; stepping inwards and front steps now need the band awake and are not used by the outer band |
| Shields | still counted (`CountShields`, debug overlay); no longer decide the hive unless `hiveOuterOnly` is off |
| Abomination hive + giants | only in the outer band, needs cover from the next band in (default). Giants raid when their band is awake |
| Raid gate (`MayRaid`) | now the band's wake state, not the ring radius |
| Tactics (help calls, retreat, base judgment), night mods, elites/hunters | untouched; defence is not gated by anger |

## Decisions and deviations
| Decision | Why |
|---|---|
| Wake = anger threshold, anger = time + kills (player level not used) | user wanted time and/or progress/anger; kills are saved in `WorldStats`, time derives from `GameTime`, so only `angerTime` is stored |
| Red band is never gated | it is the entertainment ring, and the grace period still protects the first minutes |
| Outer band wakes last (0.55) | the horror hives' giants should not raid early either; user did not say |
| "Settlements" on the rings = single (solo) hills founded by queens | stars in the sketch read as settlements; the towns of 6 remain the starting ones |
| Expansion covers the outer band by *sector*, not by distance | simplest rule that gives the sketch's "orange next to each blue one" |
| Hive cover counts hills of the next band within 40° | "protected by the next ring"; 3 hills default, untuned |
| Roles derived from band index, not an editable list | the user asked for a configurable list "by radius step"; the step/first/count are configurable, a per-band role override is not built |
| Scattered hills not moved onto bands | superseded: in band mode they are no longer generated at start (see sparse start) |
| Sparse start, counts in settings, rest by timeline (user correction) | the first build still seeded ~80 hills; the user's minimap showed a fully developed map. Red ring = the "blue circle" of the user's minimap capture |
| Timeline spawns appear as finished hills (no queen walk) | simple, out of sight; the queen system alone is far too slow (supplies) |

## Ambiguities (readings picked)
1. "Anger meter": no such meter existed; built one (time + kills).
2. Whether blue hills may raid: yes, but last.
3. Whether orange steps inward on a timer: it steps when awake and half its sectors are held.
4. Per-ring list of colours beyond orange: only names (`BandName`), no behaviour difference.

## Verified
x20 run in the editor (slot 9, deleted afterwards, other sessions were also restarting games in the same editor so two series interleave): anger 0.00 -> 0.52 over ~1100 game s. Start: red 11-12 hills, orange 24-39, blue 32-47, bands 1-2 asleep with all their hills raid-blocked, raids 2-3. After anger 0.30 (t~700 s) orange woke: raids 3 -> 56 by t=1029, blue still asleep, 4 hives built in the blue band, queens heading to bands 1 and 2. Save round trip: `CaptureState`/`RestoreState` keeps anger; version-0 saves rebuild time anger from `GameTime` on the first tick (only checked at game time 0).

## Verified (sparse start)
t=0 on a fresh game: red 1 hill, orange 2-4, blue 3-6, 6 towns (was 80+ hills); the full-map capture shows 6 settlements, one near the base. Simulated fast-forward (private `SimTick` called 0.5 s steps, no ants materialised): anger 0 / 0.25 / 0.50 / 0.75 / 1.0 at t = 0 / 600 / 1200 / 1800 / 2400 s gave red 1 / 2 / 4 / 6 / 8, orange 4 / 6 / 13 / 19 / 22, blue 3 / 9 / 13 / 15 / 16, towns 6 / 13 / 21 / 30 / 37. Blue stops at 16 (one per sector); no hive appeared in that run (cover/min-hills not reached).

## Known gaps
- Balance untested by a human; wake thresholds, ramp, and 2400 s / 700 kills are guesses. In the run red hills did not grow (11 -> 11): its queens need supplies; "settlements near the player" is slow.
- No per-band role override or per-band colours in the world/minimap; no map overlay of the bands.
- The orange "step inwards" only started after waking in the run; not seen at length.
- `hiveOuterOnly` removes hives from non-outer towns that used to qualify: fewer hives than before.
- `startBandWeights` and `nearColonies`/`initialColonies` are unused in band mode. Old saves keep the dense map they had.
- The simulated fast-forward skips ants/raids/foragers, so supplies-driven queen growth is not in those numbers.

## Process notes
- No scene rebuild needed (new settings fields take their defaults on the existing asset). `AnthillSettings.asset` was not touched.
- I recompiled while the editor was already in Play Mode (another session's run) - that broke that run; restart Play Mode after compiles.
- Not committed: other sessions' hunks in `DebugOverlay.cs` / `DebugOptions.cs` (weapon stepper) were left out of the index; they stay in the working tree.

## Implementation log
- 2026-10-17: designed from the sketch, built `AnthillSystem.Rings.cs`, wired into spawn / expedition / raid / save / debug, x20 test.

- 2026-10-18: ant evolution (tiers green/blue/red, `Evolution.killsForTier`) made 3x slower: kills needed 120/450/1100 -> 360/1350/3300 via `Evolution.EvolutionSlowdown = 3`. Decision: "evolution" read as the kill-driven tier system; per-ant HP/damage multipliers untouched. `angerKillsFull` (ring anger from kills) and the time-based anger/ring timers were NOT changed; they are separate progression and can be slowed on request. Not play-tested; saved games keep their kill count so tiers may drop back on load.
- 2026-11-03: corners first (see section). Tested: new game seeded 1-2 hills per corner, spawn ticks filled all four corners to 4 round-robin, then the other bands resumed.

## Edge first (2026-11-04)
User test: ants built hills as close to the base as possible and formed towns. Wanted: one hill near the base at the start, everything else starts on the map edges, then the ants fill the edge frame (red), then the middle ring (blue), then the centre (black, around the base). No ant towns.
- Zones are **square rings by distance to the nearest map edge** (`zoneEdges` 1100 / 1900 m). Band 0 = centre (Raid role), last = edge (Outer). `BandOf` maps position to band; anger/wake/raid ramp unchanged.
- Start: `startRedHills` (1) hill 600-1000 m from the base + `startEdgeHills` (8) hills around the edge frame (corners and side middles, jittered).
- Timeline (`UpdateBandSpawns`, every `bandSpawnInterval` 40 s) and young queens (`PlanBandExpedition`) use `ZoneOrder`: the outermost zone below `zoneOpenShare` (70 %) of its target (`zoneHills` centre/middle/edge = 12/18/26) first, then the outermost zone below its full target. `FindZoneSpot` picks a free spot keeping `zoneSpacing` (650 m) that is nearest to an existing hill, so the front grows as a blob step by step. Queens are limited to `ringMaxTravel`.
- Every hill is a solo colony (`CreateSoloColony`); town code (`FindTownSpot`, `TownInFront`) stays only for the legacy non-band path. `AnthillSystem.Corners.cs` and the corner/town/band-start settings were deleted.
- Not play-tested; offline compile OK. Old saves keep their existing hills but new ones follow the edge-first order. Hive rules (`HiveProtected`) are untouched (legacy edge hives are off, mega evolution does not use bands).
- Director: raids are still gated by the band wake thresholds, but now the centre band holds the last hills, so early raid pressure comes only from the one near-base hill; the Director budget was not retuned.
- 2026-11-04 (2): hills layered/monstrous look: hills used to start at level 1 and grew only by foraging/kills, so the old edge showed small hills and big ones only near the centre. Now the start edge hills are L4-5 (`startEdgeLevels`) and timeline/expedition hills get a level by zone (`zoneLevels` centre 1-3, middle 2-4, edge 3-5) and are populated to 60-90% of that level's caps (`SeedMature`). POI priority: with `poiPriority` (80%) a new hill goes into a building of a not yet crowded POI (`FindPoiSpot`, `poiHillArea`, `poiHillSpacing`; villages skipped), the building is wrecked 60% on founding. Special hill-on-building models: Blender row 47 (placeholder = normal hill). Not play-tested.

- 2026-11-04 (3): strict outside-in fill + mega placement. `ZoneOrder` now offers only the outermost zone below its target; an inner zone opens only when every outer zone is full (`zoneHills` 12/24/44) or saturated (no free spot found, 90 s flag `zoneFullUntil`). `zoneOpenShare` is unused. `FindZoneSpot` picks the biggest gap (farthest from any hill, 140 samples) instead of the nearest-to-front spot, so edge holes close first; queens never step inwards past an unsaturated zone. Mega evolution (`MegaPlaceOk`): never in the centre zone; middle zone only after `megaEdgeFirst` (3) mega hives stand on the edge; needs `megaCoverHills` (3) ordinary hills of the next zone inwards within `megaCoverArc` (45 deg) of the bearing. Existing mega hives in the centre are left alone. Compiles offline, not play-tested.
- 2026-11-08: Anger no longer capped at 100%: raw time+kills maps through a curve (1:1 to 100%, 2x slower to 200%, 3x slower to 300% max). Bands/HUD read the curved value; past 100% there are no extra effects yet. Saved angerTime is now raw (can exceed 1).
- 2026-11-09: anger now goes up to 1000% (each further 100% step costs one more raw unit than the last, closed form); enemy draw distance slider goes up to x13.
- 2026-11-09: anger above 100% now matters: per extra 100% raid budget +40%, kills toward evolution +30%, hill queen laying +15% (AngerRaidBonus/AngerEvolveBonus/AngerLayBonus in AnthillSystem.Rings.cs). Untested in play.
- 2026-11-09: the timeline spawner (`UpdateBandSpawns`) no longer creates mature hills out of nothing: the nearest living hill with spare ants (`FindFoundingParent`, within ringMaxTravel) sends a normal expedition (why=timeline). No parent in reach = no new hill that tick. Outer zones therefore fill with L1 hills that grow on their own. Only world generation, loading and secret-site opening still create hills directly.
- 2026-11-10: start edge hills level 4-5 -> 2-3 (startEdgeLevels, code default + AnthillSettings.asset).

- 2026-11-15: Doubled QueenNeed supplies (AnthillSystem.cs); open-ground FindZoneSpot spacing now measures live hills and expedition targets, not potentially stale colony centres. Existing zone counts and POI density/infestation rules already count pending expeditions and remain intact; escorts and base-raid pacing unchanged. Implemented and compiled 2026-11-15; not play-tested.
