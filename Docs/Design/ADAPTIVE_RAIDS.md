# Adaptive pooled raids

Status: implemented 2026-10-28; compiles (checked 2026-11-01 release audit), NOT play-tested.

Code: `Assets/Scripts/Game/Ants/AnthillSystem.Musters.cs` (muster logic, `RaidMuster`), hooks in `AnthillSystem.cs` (`TryLaunchRaid`, `MoveRaid`, `UpdateRaids`, `SimTick`), fields on `Anthill`/`Raid` (`AntGroups.cs`), tuning in `AnthillSettings` "Adaptive pooled raids", save field `AnthillSave.raidTarget`.

## Behaviour
- A hill that is ready to raid (old checks: `MayRaid`, band roll, spare soldiers/workers for one level raid) does not launch its own raid. It puts ants into a **muster** near it (hills within `musterRadius` pool into the same muster), as many level-raid "units" as the muster still needs and the hill can spare (guard, shield quota respected). Ants wait at the hill as a member `Raid`.
- Muster target size = the hill's `raidTarget` (first raid 20 = `raidBaseSize`, or the level raid if bigger). Leaves when full, or after `musterGatherTime` if at least `musterMinFill` full (else up to 3x the time).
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
- Staging walks are straight lines; a sub-raid sent to the far side may cross the base's tower range.
- Sub-raids below `siegeMinSize` still storm (forced at the assault moment).
- Hills near the base (inside `siegeRadius`) gather but then walk out to staging first.
- Not play-tested (compiles).

## Implementation log
- 2026-10-28: first version (pooling, adaptive size x1.2 to 200, 2-4 bearings, staged assault, save field, debug line).
- 2026-11-08: giants muster too (they used to raid alone, 1-3 at a time, storming at any size). Giant-only waves counted in giants (`giantWaveBase` 2 .. `giantWaveMax` 12, +1 per failed wave, per-hill `raidTarget`), pool only with other giant hills, max `maxGiantMusters` at once, `giantWaveGap` pause after each; per wave either one big group from one side or (>=4 giants) 2-4 groups from all sides. Giant waves do not feed the ordinary `dirWaveSize`. Lone giant raids no longer storm (needs 2). Compiles offline, not play-tested.
- 2026-11-08 (later): giant waves start at 1 giant (`giantWaveBase` 1) and grow by one giant per 2-4 failed waves of the hill (`giantStepFailsMin/Max`; `raidTarget` is fractional for giants, wave size = floor). Cap 12.
