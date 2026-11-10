# Design: ants at night

**Status (2026-10-09):** built and compiles; NOT play-tested. Request #7 (glowing eyes): Blender did nothing, Unity-side eye emission not built.

## Idea
At night the ants are **bolder near their hills and send smaller raids sooner; foragers stay home; hunters multiply**. Rationale: night is a short phase (20 min day), so it should be a tense, readable change that pushes the player to base or to light up the truck, not a new system to learn. Everything is a multiplier blended by `DayNightCycle.Night` (0 day .. 1 full night, smooth at dusk/dawn), so dusk is a gradual ramp, not a switch.

## Where the code is
| What | Where |
|---|---|
| All night maths in one place | `Assets/Scripts/Game/Ants/NightMods.cs` (`Factor`, `Sight`, `Leash`, `Speed`, `ForagingAllowed`, `RaidSoldiers`, `HunterMax`, `HunterRespawn`, `EliteChance`, `Report`) |
| Tunables | `AnthillSettings` header **Night**: `nightAggroMul` 1.25, `nightSpeedMul` 1.15, `nightForageStop` 0.6, `nightRaidSizeMul` 0.7, `nightHunterMaxMul` 1.5, `nightHunterRespawnMul` 0.6, `nightEliteChanceMul` 1.3 |
| Group sight (`UpdateTarget`) and leash (`InLeash`) | `AnthillSystem.Tactics.cs` |
| Per-ant sight (`GroupIntent`), raid ant speed, elite chance | `AntManager.cs` |
| Raid travel speed | `Raid.TravelSpeed` in `AntGroups.cs` |
| Foragers stay home | `TryDispatchForager` in `AnthillSystem.cs` |
| Smaller raids | `TryLaunchRaid` in `AnthillSystem.cs` |
| Hunters | `UpdateHunters` in `AnthillSystem.Elites.cs` |
| Debug | F1 toggle "Ночное поведение муравьёв", buttons "Время 22:00 / 09:00"; `DebugOptions.NightReport()` (CLI eval) |

## Decisions and deviations
| Decision | Why |
|---|---|
| Defaults chosen by Claude, not the user (the question dialog was declined) | Every value is a tunable; change the feel in `AnthillSettings` after playing |
| Night raids are **smaller but launch sooner** (`raidSoldiers` x0.7) rather than just more frequent | The launch rule is a population threshold, so a lower threshold gives both effects with one change |
| Foragers: no new columns while `Night >= 0.6`; columns already out finish and return | Simplest "ants sleep" without teleporting or cancelling groups mid-trip |
| Sight and leash scale together (`Leash` uses the same multiplier) | Otherwise ants would acquire a truck and drop it at once |
| Retreat speed and forager speed are not scaled | Night is about aggression; fleeing should not get faster |
| Speed bonus applies to `Raid` groups only (incl. hunters) | Hills and columns keep their pace; keeps the change small |
| `NightMods.Factor` is 0 when there is no `DayNightCycle` or the debug toggle is off | Ants keep working without the Environment object; easy A/B test |
| Reads `DayNightCycle.Night` only; no change in `Environment/` | That folder belongs to the day/night work; no night-start event exists |

## Known gaps
- **Not play-tested.** Compiled via `unity command recompile` with no errors. Unity was not put into play mode because the editor may be in use by the day/night work. The numbers above are guesses.
- Grace period (`gracePeriod` 600 s) is unchanged; night raids do not bypass it.
- The group-level sight check and the per-ant check both use the night multiplier, but `AnthillSystem.cs:1722` (editor gizmo) still draws the day radius.
- No visual change for ants at night (eyes request: Blender row 7, optional).
- Hunter max at a partial night is rounded, so it steps up around `Night` 0.3-0.5.

## Process notes
- New serialized fields on the existing `AnthillSettings` asset take the C# defaults; no scene rebuild is needed.
- Test: F1 -> "Время 22:00", then `DebugOptions.NightReport()` should show sight ~87 m (day 70), raid14->10, foraging=no. Spawn a raid ahead (`SpawnRaidAhead`) and compare approach speed with 09:00.

## Implementation log
- 2026-10-09: first version (settings, `NightMods`, wiring, debug menu, this doc).
- 2026-10-10: Request #7 checked: the agent left it open; ant eyes have their own material (`A_Eye`, hopper `A_MutEye`), no UVs, so the plan is to enable Emission on that material in Unity (see ANTS_README sect. 13). Not done in this pass.
- 2026-11-08: request #7 done Unity-side: Environment/AntEyeGlow.cs lights the A_Eye / A_MutEye / giant eye materials red by DayNightCycle.Night (emission confirmed set at 23:00; the glow on live ants not seen).
- 2026-11-10: AntEyeGlow now also matches runtime copies (`*_ps1`, `(Instance)`, `(2-sided)`); copies cloned at night kept the glow all day. Not play-tested.
