# Worker courage: run only if you can get there, else fight

**Status:** code written; compiles (checked 2026-11-01 release audit), NOT play-tested; numbers are first guesses.

## Behaviour
- Soldier-less forager columns and weak/broken raids used to retreat at once, even from a truck they cannot outrun, and with no refuge ran 120 m away from it.
- Now a group retreats only if `TryEscape` says a safe place is reachable: the nearest living anthill (`Refuge`) or the nearest non-hill group with soldiers within `helpRadius`. It must be within `courageSafeDist`, or the ants must arrive (`retreatSpeed`) before the truck covers the gap (truck speed, floored at `courageTruckSpeedFloor`).
- Otherwise the group stays and fights: soldier-less columns go `AllHands` (workers attack), raids fall through to Assault.
- Workers count `workerStrength` (0.6, was 0.3) in `Strength`, so worker groups look weak less often.

## Where the code is
- `Assets/Scripts/Game/Ants/AnthillSystem.Tactics.cs`: `Strength`, `TryEscape`, `Plan`, `StartRetreat`.
- `Assets/Scripts/Game/Ants/AnthillSettings.cs`, header "Tactics": `workerStrength`, `courageSafeDist`, `courageTruckSpeedFloor`.

## Decisions and deviations
| Choice | Why |
|---|---|
| Removed the run-away-from-truck fallback | Pointless against a faster truck; fight instead. `LoneRetreatTime` still used for runs to a soldier group. |
| Run to soldier groups as well as anthills | Request: "soldiers nearby? try run to them". Done via `r.waypoint`, not joining them. |
| Plan step 5 (abort a retreat mid-run) NOT built | `Disengage` clears `aggro`, so `Plan` never re-runs for a retreating group; would need a new check in `UpdateTactics`. |
| Forager escape judged by nearest refuge, not its home hill | Simple; forager still walks home (`ForagerState.Return`). |

## Known gaps
- Not play-tested (compiles). Truck speed check is straight-line and crude. Retreating raid is not re-evaluated if the truck closes in.
- Mid-run retreaters still only bite what is in reach.

## Process notes
- Existing `AnthillSettings.asset` takes the new fields' code defaults; no rebuild needed.

## Implementation log
- 2026-10-10: added `TryEscape`, gated retreats, raised worker strength.
- 2026-11-12: workers commit to a fight for 6 s (`Ant.workerCommitUntil` in `AntManager.Fights`): the join condition (soldier contact < 2 s, hill door) lapsed mid-run and workers turned round. Not play-tested.
