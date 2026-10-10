# Ant group movement: wavy march, straight charge, strafing

**Status:** built and compiles (no CS errors); NOT play-tested, numbers are first guesses.

## Behaviour
- Travelling groups (roam raids, expeditions, foragers, reinforcements) snake sideways as a whole and each ant's slot breathes/wobbles, so the formation is never fixed.
- Aggro charge at truck/base is unchanged: straight (`Approach`, flank spread only).
- Retreat and storming stay straight.
- Dodging (v3): a charging ant (farther than 3x attack reach) sidesteps only if (a) its group or it was hit by a truck in the last `dodgeAlertTime` s, (b) it has the reflex (`dodgeChance` share by id hash, soldiers +0.15), and (c) it stands within `dodgeRadius` of a truck weapon's live aim line (muzzle + barrel direction, live 0.4 s after each shot; `ProjectileSystem.NoteShot/Incoming`). It checks every ~`dodgeCheckInterval` s (reaction time), leaves the line to the nearer side, keeps that side `dodgeHold` s, and runs `dodgeAngle` off straight with speed boosted by 1/cos. Not shot, or shot elsewhere = no dodging.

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
| Dodge only in `Approach` (> 3x reach) | Close range stays straight so ants still bite. |
| v1 strafe (group `lastHurt` trigger, random left/right flip) was WRONG | Play-test: whole charging packs weaved whether or not shots were aimed at them, and the zigzag only slowed them (ants move along their heading, a diagonal costs speed). Replaced by trajectory-based dodge with committed side and speed boost. |
| Ants may briefly exceed RunSpeed by ~1/cos(35°)=1.22x while dodging | Otherwise dodging = slower = more bullets taken. |
| Settings are `AntManager` inspector fields, not `AnthillSettings` | That is where `flankSpread` lives. |

## Known gaps
- Not seen running: wave amplitude, strafe strength vs. the player's damage, and the look of 50+ ants strafing are untested.
- Wave ignores obstacles (walls, domes) beyond the existing `AvoidCircle`; large amplitude near props may snag.
- Dodge cost is O(checking ants x weapons) every ~0.15 s, independent of bullets; not measured.
- Aim lines are flat (height ignored), truck weapons only (towers are not dodged), and ignore spread: the line is the barrel axis, bullets scatter around it. Line keyed `ownerId*32+mountIndex`, max 16 lines.
- `dodgeChance`/`dodgeRadius` are guesses; no hit-rate measurement done.
- Not added to the F3 sliders.

## Process notes
- Scene serialized `AntManager` picks up new field defaults; no scene rebuild needed.
- Perf not measured (a few sin/cos per travelling ant).

## Implementation log
- 2026-10-10: wavy march, slot drift and strafe under fire added.
- 2026-10-10: strafe replaced by projectile-trajectory dodge (settings `dodge*`; `ProjectileSystem.Incoming`).
- 2026-10-10: v3 - dodge reads the weapon aim line instead of scanning bullets, gated by "recently hit", reaction interval and a per-ant reflex share. Removed `dodgeLookAhead`/`dodgeMinTime`; added `dodgeAlertTime`, `dodgeChance`, `dodgeCheckInterval`.
