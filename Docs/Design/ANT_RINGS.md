# Ant rings: concentric settlement bands, anger timeline

**Status:** BUILT, compiles (0 errors), one x20 Play Mode run (see "Verified"). Balance untested by a human; old-save path only checked at game time 0.

Source: the user's sketch (red ring near the base, orange in the middle, blue near the map edge, stars on the rings, arrows = intent).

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
| Scattered hills not moved onto bands | user did not ask; they are the "random hills near the middle" of the earlier design |

## Ambiguities (readings picked)
1. "Anger meter": no such meter existed; built one (time + kills).
2. Whether blue hills may raid: yes, but last.
3. Whether orange steps inward on a timer: it steps when awake and half its sectors are held.
4. Per-ring list of colours beyond orange: only names (`BandName`), no behaviour difference.

## Verified
x20 run in the editor (slot 9, deleted afterwards, other sessions were also restarting games in the same editor so two series interleave): anger 0.00 -> 0.52 over ~1100 game s. Start: red 11-12 hills, orange 24-39, blue 32-47, bands 1-2 asleep with all their hills raid-blocked, raids 2-3. After anger 0.30 (t~700 s) orange woke: raids 3 -> 56 by t=1029, blue still asleep, 4 hives built in the blue band, queens heading to bands 1 and 2. Save round trip: `CaptureState`/`RestoreState` keeps anger; version-0 saves rebuild time anger from `GameTime` on the first tick (only checked at game time 0).

## Known gaps
- Balance untested by a human; wake thresholds, ramp, and 2400 s / 700 kills are guesses. In the run red hills did not grow (11 -> 11): its queens need supplies; "settlements near the player" is slow.
- No per-band role override or per-band colours in the world/minimap; no map overlay of the bands.
- The orange "step inwards" only started after waking in the run; not seen at length.
- `hiveOuterOnly` removes hives from non-outer towns that used to qualify: fewer hives than before.
- Starting far towns in villages ignore the band weights.

## Process notes
- No scene rebuild needed (new settings fields take their defaults on the existing asset). `AnthillSettings.asset` was not touched.
- I recompiled while the editor was already in Play Mode (another session's run) - that broke that run; restart Play Mode after compiles.
- Not committed: other sessions' hunks in `DebugOverlay.cs` / `DebugOptions.cs` (weapon stepper) were left out of the index; they stay in the working tree.

## Implementation log
- 2026-10-17: designed from the sketch, built `AnthillSystem.Rings.cs`, wired into spawn / expedition / raid / save / debug, x20 test.
