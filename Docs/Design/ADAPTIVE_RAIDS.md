# Adaptive pooled raids

Status: implemented 2026-10-28; compiles (checked 2026-11-01 release audit), NOT play-tested.

Code: `Assets/Scripts/Game/Ants/AnthillSystem.Musters.cs` (muster logic, `RaidMuster`), hooks in `AnthillSystem.cs` (`TryLaunchRaid`, `MoveRaid`, `UpdateRaids`, `SimTick`), fields on `Anthill`/`Raid` (`AntGroups.cs`), tuning in `AnthillSettings` "Adaptive pooled raids", save field `AnthillSave.raidTarget`.

## Behaviour
- A hill that is ready to raid (old checks: `MayRaid`, band roll, spare soldiers/workers for one level raid) does not launch its own raid. It puts ants into a **muster** near it (hills within `musterRadius` pool into the same muster), as many level-raid "units" as the muster still needs and the hill can spare (guard, shield quota respected). Ants wait at the hill as a member `Raid`.
- While gathering, the muster actively requests reinforcements within `musterReinforceRadius` (1200 m, never below `musterRadius`). Existing contributors can top up; each hill is recorded once for outcome adaptation. Requests bypass only the random band launch roll, retaining ring/band eligibility, director range/relax/budget and reserve checks. Contributions use whole level-raid units and cannot round above the remaining director budget. Existing fill thresholds and gather/disband deadlines remain unchanged.
- Muster target size = the hill's `raidTarget` (first raid 20 = `raidBaseSize`, or the level raid if bigger). Leaves when full, or after `musterGatherTime` if at least `musterMinFill` full (else up to 3x the time).
- Staging groups approach the ring on their current bearing, then follow short perimeter chords to their sector rather than cutting across the base. Assault begins when all groups arrive, or `musterStageWait` (45 s) after first arrival; `musterStageMax` (600 s from departure) remains a separate travel failsafe. `muster_assault` records ready/total groups, target, and trigger (`ready`, `arrival-wait`, `travel-timeout`). Adaptive growth and post-wave recovery tuning are unchanged.
- On leaving it is split into K = total/`musterAntsPerGroup` (2..4) sub-raids on different bearings (360/K apart, first bearing = the biggest member's own side, +-10 deg jitter). Members walk to staging points at `siegeRadius + musterStageMargin` from the base centre (outside the auto-siege radius), wait until all are in place or `musterStageWait` after the first arrival, then all switch to Siege and converge on their own side (existing `SiegePoint`).
- Base judgment: at the assault moment the pooled strength is compared with `live towers * baseJudgeStrengthPerTower`; too weak -> everybody retreats (counts as failure). At the size cap it storms anyway.
- Outcome: success = somebody got inside the walls; failure = all members wiped/retreated/aborted without a breach, or timeout (`musterOutMax`) with under 50% left; timeout with 50%+ left = neutral. Failure: contributors' target x `raidGrowth` (1.2) up to `raidMaxSize` (200). Success: x `raidSuccessDecay` (0.9), not below base. A hill with no raid for `raidCalmReset` s resets to base.
- Not affected: giants / abomination hives (direct raids, giants don't run), expedition escorts, ruin raids, hunters, debug spawns. `legacyRaids = true` restores the old per-hill raids.
- Members do not merge with other raids while in a muster; truck chase / leash / retreat rules are unchanged (a member that retreats leaves the muster as an ordinary raid).
- Debug overlay (F1) has one extra line "Сборы рейдов".

## Decisions / deviations
| Decision | Why |
|---|---|
| Target is always the base (trucks are still chased by normal tactics) | raids already drift to the base and chase trucks they meet |
| Muster state is not saved; only `raidTarget` per hill | old saves fine, no Version bump; members of a saved muster load as ordinary roaming raids |
| Size adapts per hill, pooled with max(own, muster) | one number to save, still shared across hills |
| Settings have zero-safe readers (`RaidBase`, ...) | old settings asset may deserialize new fields as 0 |

## Known gaps / risks
- Staging follows the configured ring; this is not tower-range-aware navigation, and intercepted/slow groups can still trigger the arrival wait or travel failsafe.
- Sub-raids below `siegeMinSize` still storm (forced at the assault moment).
- Hills near the base (inside `siegeRadius`) gather but then walk out to staging first.
- Not play-tested (compiles).

## Implementation log
- 2026-10-28: first version (pooling, adaptive size x1.2 to 200, 2-4 bearings, staged assault, save field, debug line).
- 2026-11-08: giants no longer raid alone (they used to go 1-3 at a time and storm at any size). Giant / abomination hives stay home; when an ordinary muster sets off (`BeginStage`), `JoinGiantLeaders` adds giants from hives within `giantJoinRadius` (1200 m) as extra members that stage and storm with the wave. Per hill: `giantWaveBase` (1) giants, +1 per 2-4 failed waves (`giantStepFailsMin/Max`; fractional `raidTarget`, floor sent), at most `giantWaveMax` (6) per wave and one per `giantLeadEvery` (20) ants. Giants do not count toward the muster target or the director budget; hills still obey `MayRaid` ring/band gating. Lone giant raids only exist with `legacyRaids`. Compiles offline, not play-tested.
- 2026-11-10: small groups no longer reach the base on their own (user: small raids still rushed after bigger ones were killed). (1) Orphan raids (a hill's raid in no muster: survivors of a finished wave, loaded save, escorts) never self-storm any more; they walk into the nearest hill (`IsOrphanRaid`, `AnthillSystem.cs` UpdateRaids) and are sent again in the next muster. Hunters, giants, chasers and `sourceId == 0` raids (debug, secret sites) keep the old rules. (2) A muster leaves only at >= 90% of target (`musterMinFill` 0.5 -> 0.9); after 5x the gather time it leaves at >= 60%, below that it is disbanded and the ants go home (`DisbandMuster`). (3) The assault starts only when every sector is on the staging ring (the "45 s after first arrival" shortcut is gone; the 600 s `musterStageMax` stays as the failsafe). Compiles (offline Roslyn check); not play-tested.
- 2026-11-10 (later): playtest logs showed 0 attackers for 50 min. Cause: director range gate `DirRaidRange` 1200 m barred nearly every hill (start hills sit 2000-3000 m out). Now 2800 m. Muster fill 0.9 -> 0.7; the 50% fallback leaves after 3x gather time (was 60% after 5x), below that it disbands after 3x. Session log gets `muster_start` / `muster_go` / `muster_disband`. Not play-tested.
