# Ant truck blocking

**Status:** BUILT + anti-abuse fix (ants give up on a faster truck), compiles (0 errors). Not play-tested; balance untested.
A share of the ants chasing a truck run round to an arc in front of it and stand in its way, slowing it.

## Where the code is
- `Assets/Scripts/Game/AntManager.Blocking.cs`: planner (`UpdateBlocking` / `PlanBlocking`), slot arc (`BlockSlotPos`), blocker movement (`BlockIntent`), settings header "Truck blocking", `BlockReport()`.
- `AntManager.cs`: `Ant` fields `blockSlot/blockTruck/chaseTruck/blockUntil/lastChase`; `Chase()` calls `NoteChase` and `BlockIntent`; `Update()` calls `UpdateBlocking()`; reset on spawn next to `lastDamaged = -100f`.
- `Ants/DebugOverlay.cs`: F1 line "Blocking: N blockers (M in the way) of K chasers".

## How it works
- `Chase` marks each chasing ant (truck + time). Every 0.4 s per truck the planner scans only the grid cells within 45 m, takes ants that chased in the last 0.3 s (workers/soldiers, not exploders, not jumping/carrying).
- Quota: `clamp(round(K*0.35), 0, 24)`, capped at `K - 10`. 10 or fewer chasers: nobody blocks; 11: 1; 20: 7; 100+: 24. The 10 non-blocking chasers nearest the truck are never eligible, so the surplus further out blocks.
- Slots: arc ahead of the truck (along its velocity, hull forward when slow), distance `clamp(speed*0.8, 6, 14)`, index 0 straight ahead then alternating right/left in 13° steps, 11 per row, further rows 1.6 m out. Slot index alone fixes the angle, so a changing quota does not shuffle the others.
- Assignment: sitting blockers keep their slot for at least 1.5 s; free slots go to the nearest free chaser. Blockers run at 1.1x run speed and push away from the hull within 4 m so they go round it, not through.
- Effect: blockers within 9 m ahead and about a truck width to each side count as "in the way"; `ApplySlow(max(0.45, 1 - 0.05*n), 0.6 s)`. Reuses the existing acid-slow path, no physics changes. Blockers can still be run over (roadkill).

## Decisions and deviations
| Decision | Why |
|---|---|
| Slow via `ApplySlow`, not a physical push | Ants have no colliders and the truck is a WheelCollider rigidbody; a shared slow factor is stable and cheap. Side effect: the HUD shows "ЗАМЕДЛЕН" while blocked. |
| Blockers picked by nearest to slot, not "from behind" | A truck faster than the ants cannot be overtaken anyway; rear ants join naturally when it slows or turns. No explicit rear-flank rule. |
| Candidates found through the existing grid, chasers marked in `Chase` | No extra loop over all ants, no per-ant allocations. |
| Cap 24 blockers, scan cap 160 | Bounds planner and per-frame cost for hordes. |
| Feasibility gate: block only if truck speed < 0.85 x ant sprint, or the ant is already ahead (<25 m) | Fix 2026-10-10: blockers jogged alongside a fast truck forever. |
| Blocker futility: no 1.5 m progress to the slot in 3 s -> quit, banned from blocking 10 s | Same bug; checked on the planner tick. |
| General futile-chase give-up (`CheckChaseProgress`): >3 reach away and closing < 0.3 m/s for 5 s -> `giveUpUntil` +12 s, `TryChase` false (group ants go home, feral wander) | Ants endlessly trailing a faster truck. Affects all chases, not only blocking. |
| `Approach` flank fan-out scaled to 0 as truck speed reaches ant run speed | Fast truck gets straight pursuit (a tail), not a parallel line. |
| `blockMinChargers = 10` replaces `blockMinPack`: the nearest 10 always charge, only the 11th+ may block | 2026-10-11: 2-4 ants blocking while they could bite looked stupid. Blockers keep their job even when near the truck (they stand in front of it), the reserve is computed over non-blockers only. |
| Roadkill unchanged | Blocking is a trade-off: plough through and kill them, or slow down. |

## Known gaps
- Not play-tested: slot distance, sprint, quota share and slow numbers are guesses.
- Ants on the other side of walls/hills ignore terrain when running to a slot.
- Slowed HUD tag also shows for blocking.
- Abstract (non-materialized) groups never block.

- Give-up numbers (5 s / 12 s / 0.3 m/s) and the 0.85 catch margin are guesses; ants that quit may re-aggro the same truck later through the group.

## Process notes
- No scene rebuild or Blender assets needed. All numbers are public fields on `AntManager` (inspector).

## Implementation log
- 2026-10-10: built planner, slots, effect, F1 line; recompiled with 0 errors.
- 2026-10-10: anti-abuse fix (feasibility gate, blocker futility, futile-chase give-up, no fan-out when outpaced); recompiled with 0 errors, not play-tested.
- 2026-10-11: min 10 chargers, only the surplus blocks; recompiled, not play-tested.
- 2026-11-10: turn-away fix. Cause: the arc follows the truck heading, so a turn flipped the slots and chasers behind/beside the truck ran round the hull ("turn and leave"). Now only ants ahead of the truck (slack 12 m for sitting blockers) may block, and the arc heading is turn-rate limited (35 deg/s). Also `groupSpacing` (x3 body size) in `AntManager.OverlapPush` for ants of one aggroed/travelling group. Not play-tested.
- 2026-11-10: ant brains pass. Search state (`AntGroup.searchUntil/lastSeenPos`, 9 s: soldiers walk to where the truck left the leash, then wander round it), field of view (`AntManager.InFieldOfView`: ~110 deg blind wedge behind, bypassed when truck is within 45% of sight, faster than 6 m/s, or just shot the group; group-level check only for travelling groups via travelDir), bimodal `FlankSide` (a third hold the front, the rest flank). Not play-tested.
- 2026-11-12: group spacing push now fades to body spacing within ~8-22 m of the truck (`Ant.chaseDist`, `OverlapPush`): the wide push shoved ants out of bite range and made them stumble. Truck-search after a lost leash heads to `lastSeenPos + lastSeenVel*4` and sniffs there. Compiled? no; not play-tested.
