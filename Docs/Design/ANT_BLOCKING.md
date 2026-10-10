# Ant truck blocking

**Status:** BUILT, compiles (0 errors). Not play-tested; balance untested.
A share of the ants chasing a truck run round to an arc in front of it and stand in its way, slowing it.

## Where the code is
- `Assets/Scripts/Game/AntManager.Blocking.cs`: planner (`UpdateBlocking` / `PlanBlocking`), slot arc (`BlockSlotPos`), blocker movement (`BlockIntent`), settings header "Truck blocking", `BlockReport()`.
- `AntManager.cs`: `Ant` fields `blockSlot/blockTruck/chaseTruck/blockUntil/lastChase`; `Chase()` calls `NoteChase` and `BlockIntent`; `Update()` calls `UpdateBlocking()`; reset on spawn next to `lastDamaged = -100f`.
- `Ants/DebugOverlay.cs`: F1 line "Blocking: N blockers (M in the way) of K chasers".

## How it works
- `Chase` marks each chasing ant (truck + time). Every 0.4 s per truck the planner scans only the grid cells within 45 m, takes ants that chased in the last 0.3 s (workers/soldiers, not exploders, not jumping/carrying).
- Quota: 0 below 3 chasers, else `clamp(round(K*0.35), 1, 24)`. 3 chasers: 1 blocker; 20: 7; 100+: 24.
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
| Roadkill unchanged | Blocking is a trade-off: plough through and kill them, or slow down. |

## Known gaps
- Not play-tested: slot distance, sprint, quota share and slow numbers are guesses.
- Ants on the other side of walls/hills ignore terrain when running to a slot.
- Slowed HUD tag also shows for blocking.
- Abstract (non-materialized) groups never block.

## Process notes
- No scene rebuild or Blender assets needed. All numbers are public fields on `AntManager` (inspector).

## Implementation log
- 2026-10-10: built planner, slots, effect, F1 line; recompiled with 0 errors.
