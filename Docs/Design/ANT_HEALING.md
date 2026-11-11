# Ants heal at their anthill (and fight to the death when it is low)

**Status:** built, compiles (no CS errors); NOT play-tested, all numbers are first guesses.

## Behaviour
- A hill ant (`a.group is Anthill`) below `healBelow` (60%) HP, within `healSeekRadius` (150 m) of its hill, with no truck within `healSafeRadius` (25 m), drops what it does and runs to the hill door. On arrival it goes **inside**: hidden (like a tunnelling burrower: no visual, out of the grid, not targetable, takes no damage) and heals `healPerSecond` (8%) of max HP per second.
- It comes out through a hill entrance (`Anthill.SpawnSpot` + `Emerge`) at `healDoneFrac` (95%).
- **Last stand:** hill HP <= `lastStandFrac` (30%) -> `Anthill.lastStand`; nobody seeks healing and everybody inside comes out at once and fights. Ends above `lastStandResume` (40%) (hysteresis).
- Excluded: queen, shield ants (wall), exploders (role or affix), spitters, burrowers, giants, commander elites, thieves carrying loot, ants mid-jump/emerge, feral ants, ruins, abomination hives, enraged hills, and everything that is not in an `Anthill` group (raids, foragers, hunters).

## Where the code is
- `Assets/Scripts/Game/AntManager.cs`: `Ant.inside/healTick`, `Hidden`, `CanHeal`, `WantsHeal` (called from `GroupIntent` right after the shield branch), `UpdateInside`, `ReleaseInside`, hook in `UpdateAnt`, guard in `Damage`.
- `Assets/Scripts/Game/Ants/AnthillSystem.Tactics.cs`: `UpdateLastStand` (called per hill in `SimTick`); `AntGroups.cs`: `Anthill.lastStand`.
- `Assets/Scripts/Game/Ants/AnthillSettings.cs`: header "Healing at the hill".
- Debug: F1 toggle "Муравьи лечатся в холме" (`DebugOverlay.cs`), `DebugOptions.TacticsReport` shows `lastStand` and `inside` per hill.

## Decisions and deviations
| Choice | Why |
|---|---|
| Per-ant `inside` flag, not a new `AntTactic` | Tactics are group-level; there is no per-ant state machine. |
| "Sit near the hill and heal" and "enter the hill" are one behaviour (go inside) | Simpler, and an ant sitting visibly would still be shot at. |
| Healing = materialized + hidden, HP not stored | A despawned ant comes back at full HP anyway; if the player drives away, hidden ants simply reappear whole. |
| Truck within 25 m -> fight on | A wounded ant turning its back on a truck at its door looked wrong and would drain the defence. |
| Only `Anthill` group ants | Raid survivors that retreat to a refuge hill join it and heal there; columns/raids are not reworked. |
| Plan's `healNearRadius` and `healEscapeDelay` dropped | Folded into `healSeekRadius` / `healSafeRadius`; the escape delay made hit ants stay and unhit ants run. |

## Known gaps
- Not run in Play Mode: pathing into the door, release through entrances, last-stand flip, balance (heal rate, thresholds) all unverified.
- Limb loss is not healed, only HP (`UpdateCondition` is re-run so the "hurt/dying" pose can recover).
- Ants inside still count as materialized (cap `maxMaterializedAnts`).
- Hill damage while many ants are inside: the hill's own HP does not regenerate; last stand only reads it.
- A graphics swap (`SwapVisuals`) keeps inside ants hidden (handled), other visual refreshes were not checked.

## Process notes
- No scene rebuild or asset step. New fields have C# defaults (the `.asset` picks them up as they were missing).
- Left out of the commit: `AntAnimator.controller`, `.mcp.json`, BuildInfo, `blenderAgentDirectory/`, other untracked files.

## Implementation log
- 2026-10-10: first version (rules above).
- 2026-11-09: ants piled up at a hill door and could not go in. A retreating raid (`r.destination` = refuge hill) walked its anchor to the hill's exact centre, but ants are kept out of the dome (`KeepOutOfCircle`), so the column stood at the edge until the anchor arrived. `MoveRaid` now joins the hill when within `HillRadius + 4` (same distance foragers already use). Suspected cause from code reading, not reproduced in Play Mode.
- 2026-11-12: stuck-at-the-dome fix: hill guards' `guard` radius now counts from the dome edge (`HillRadius + guardRadius`, was from the centre: smaller than big hills, ants ran into the solid dome and slid left/right), and `Wander` never picks a point inside a hill dome.
