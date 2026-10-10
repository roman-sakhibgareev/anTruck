# Ant group movement: wavy march, straight charge, strafing

**Status:** built and compiles (no CS errors); NOT play-tested, numbers are first guesses.

## Behaviour
- Travelling groups (roam raids, expeditions, foragers, reinforcements) snake sideways as a whole and each ant's slot breathes/wobbles, so the formation is never fixed.
- Aggro charge at truck/base is unchanged: straight (`Approach`, flank spread only).
- Retreat and storming stay straight.
- When the group was hit by a truck (`lastHurt` within `strafeMemory`) or the ant itself was (`lastDamaged` < 1 s), charging ants weave sideways while farther than 3x attack reach; close in straight to bite.

## Where the code is
- `Assets/Scripts/Game/AntManager.cs`: `WaveOffset`, `AntPhase` (new), travel branch of `GroupIntent`, `Approach` (strafe). Tunables under header "Wavy march / strafing": `waveAmp`, `waveFreq`, `slotDrift`, `strafeMemory`, `strafeMix`, `strafeFreq`.
- `Assets/Scripts/Game/Ants/AntGroups.cs`: `AntGroup.travelDir`, `wavePhase`, `UpdateTravelDir()`.

## Decisions and deviations
| Choice | Why |
|---|---|
| Wave added to the ant's slot, not to the anchor path | Pathing, leash, `MoveTowards`, ground snap untouched. |
| Travel heading derived lazily from anchor delta in `UpdateTravelDir` (once per frame) | No change to `MoveGroups`/`MoveRaid`; plan listed editing `MoveGroups`, not needed. |
| Per-ant phase from id hash (`AntPhase`), no stored field | Plan said init in `AssignGroup`; hash needs no state and no save changes. |
| Forager columns get half amplitude | Keep the line readable. |
| Strafe only in `Approach` (> 3x reach) | Close range stays straight so ants still bite. |
| Settings are `AntManager` inspector fields, not `AnthillSettings` | That is where `flankSpread` lives. |

## Known gaps
- Not seen running: wave amplitude, strafe strength vs. the player's damage, and the look of 50+ ants strafing are untested.
- Wave ignores obstacles (walls, domes) beyond the existing `AvoidCircle`; large amplitude near props may snag.
- Strafe uses group-level `lastHurt`, so the whole group weaves when any member is hit.
- Not added to the F3 sliders.

## Process notes
- Scene serialized `AntManager` picks up new field defaults; no scene rebuild needed.
- Perf not measured (a few sin/cos per travelling ant).

## Implementation log
- 2026-10-10: wavy march, slot drift and strafe under fire added.
