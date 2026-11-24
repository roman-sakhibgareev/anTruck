# Ant group movement: wavy march, straight charge, strafing

**Status:** Crowd-steering and distant-movement fix implemented, compiled and measured in isolated Play Mode on 2026-11-16. Original wave/dodge tuning and large-population performance remain unverified.

## Behaviour

- Perimeter routing coverage (2026-11-16): `BaseDefense.Route` routes outside-to-outside paths around expanded perimeter corners instead of assuming a clear straight line. Pursuit, travelling formation slots, returning defenders and abstract group anchors consume those waypoints. `Tools/AntNavigationChecks.cs` verifies four opposite-side routes and group-anchor convergence without wall crossings, rejection of entry through intact walls, and stopped-truck cooldown/interception release. Isolated live corner pursuit passed with soldier/worker bite samples 191/161 over 2,653 frames. `AntTacticsChecks.Transitions` passed acquisition, 1,000 retreat updates, cooldown expiry, forager return and inside-base verdict transitions. Test shooting was disabled and the truck invulnerable; cleanup restored settings and removed the isolated saves. Moving-truck restart dynamics, breach widths for giant bodies and all siege target combinations remain outside this focused coverage.

- Near-base pursuit correction (2026-11-16): stopped trucks release interception slots and do not remain excluded by an earlier futile-chase pause. Outside the walls, base avoidance uses the radial distance to the rectangular footprint instead of a circumscribed circle; obstacle turns keep the side indicated by the ant's heading. Isolated Play Mode verified an anthill soldier reaching 2.22 m hull distance with 129 positive bite-timer samples, then disengaging when the truck entered the base and returning from 114.44 m to 16.31 m from its hill. The ant remained alive in the same group; towers/truck fire were disabled and the truck was invulnerable. This is targeted coverage, not exhaustive AI verification.
- Travelling groups (roam raids, expeditions, foragers, reinforcements) snake sideways as a whole and each ant's slot breathes/wobbles, so the formation is never fixed.
- Aggro charge at truck/base is unchanged: straight (`Approach`, flank spread only).
- Retreat and storming stay straight.
- Intact base walls constrain abstract group travel and materialization offsets as well as walking ants; walking collision also sweeps the whole displacement before body push-out. A worker committed to a truck keeps chasing through the active encounter; group disengagement, healing and futile-chase pauses still apply. Healthy hill defenders return to guarding outside the dome; wounded eligible ants can enter to heal.
- Detection/pursuit correction (2026-11-16): peaceful anthill sight is 25% smaller; raid sight and leash tuning are unchanged. A raid's chase leash follows its moving anchor instead of the original encounter point. Searching groups reacquire visible trucks without the marching direction filter, and search prediction is limited to one second / 20 m beyond the last sighting. Compilation and isolated chase verification are required for this change.
- Dodging (v3): a charging ant (farther than 3x attack reach) sidesteps only if (a) its group or it was hit by a truck in the last `dodgeAlertTime` s, (b) it has the reflex (`dodgeChance` share by id hash, soldiers +0.15), and (c) it stands within `dodgeRadius` of a truck weapon's live aim line (muzzle + barrel direction, live 0.4 s after each shot; `ProjectileSystem.NoteShot/Incoming`). It checks every ~`dodgeCheckInterval` s (reaction time), leaves the line to the nearer side, keeps that side `dodgeHold` s, and runs `dodgeAngle` off straight with speed boosted by 1/cos. Not shot, or shot elsewhere = no dodging.

## Where the code is
- `Assets/Scripts/Game/Ants/AntFormationMath.cs`: pure formation slot, wave offset and ant-phase calculations. `AntManager.cs` retains FormationSlot/WaveOffset/AntPhase wrappers, the travel branch of GroupIntent and Approach (strafe). Tunables under header "Wavy march / strafing": `waveAmp`, `waveFreq`, `slotDrift`, `strafeMemory`, `strafeMix`, `strafeFreq`.
- `Assets/Scripts/Game/AntManager.Movement.cs`: crowd steering (`SteerAroundAnts`, `Separation`, `OverlapPush`) and distant behaviour-decision throttling. `AntManager.UpdateAnt` caches the raw intent for one frame; steering, collision constraints and animation run every frame with only the current frame delta.
- `Assets/Scripts/Game/AntManager.Animation.cs`: visual terrain alignment, locomotion blend, state selection and near/far animator stepping. Main AntManager.cs retains CrawlSpeed and bite timing; see [animation contract](ANT_ANIMATION_FIX.md#development-contract).
- `Assets/Scripts/Game/Ants/AntGroups.cs`: `AntGroup.travelDir`, `wavePhase`, `UpdateTravelDir()`.

## Formation calculation contract

- **Entry points:** `Ants/AntFormationMath.cs` exposes Slot(offset, travelDirection, formationRadius, antCount, soldier), Wave(offset, travelDirection, time, groupPhase, antId, column, waveAmp, waveFreq, slotDrift), and Phase(antId).
- **Owned state:** none. The static helper receives value inputs, returns vectors/scalars and does not read Ant, AntGroup, manager/settings instances, Time or RNG. Dependencies are only UnityEngine Vector3/Mathf and scalar arithmetic.
- **Integration boundary:** AntManager.FormationSlot/WaveOffset still call g.UpdateTravelDir before supplying values. Manager fields retain tuning; Time.time is read by the wave wrapper. The Role == Soldier classification, materialized ant count, direction magnitude, offset height and column amplitude policy are unchanged. AntPhase still serves dodge selection through the shared phase formula; no pathing, steering, cache or targeting policy moved.
- **Focused check:** compare against the pre-edit formulas for radius clamps, population scaling thresholds, both role branches, zero/non-unit directions, out-of-range offsets, both column modes, zero/negative tuning, long times and signed/extreme IDs. The 2026-11-16 pass made 5,478 exact vector/phase comparisons using plain test-owned stand-ins and deterministic samples, then compiled and checked new console errors. This does not verify movement appearance or tuning; behavioral changes still need focused isolated checks under [current test rules](AGENT_WORKFLOW.md#workflow-rules).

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

## Legless ants and bigger cargo (2026-10-17)
**Status:** built, compiles; not play-tested or seen in a capture.

**Where:** `AntManager.cs`: `Legless(a)` (6 legs lost via `AntLimbRig.LegsLost`), used in `Steer`, separation push, `TryStartJump`, burrow; `CargoScale/CargoBob/CargoSway` consts remain there. `GetLoot` and `UpdateCarry` now live in `AntManager.Loot.cs`; see [loot/corpse contract](ANT_LOOT_AND_CORPSES.md#development-contract).

| Choice | Why |
|---|---|
| "Lost all limbs" = all 6 legs gone (not all 11 parts) | Antennae/mandibles/gaster do not move the ant; legs are what walks. Strictly a superset check would almost never trigger. |
| Legless ant: speed forced to 0, no separation push, no jump, no burrow; still turns in place and bites when a target is adjacent | Task allowed biting; it already is "dying" (4+ legs) so it dies anyway; a stationary biter makes the cripple state matter. Stun/Steer code path reused. |
| Cargo scaled x3 (`CargoScale`) when attached to `Carry_Socket`; pooled loot scale reset from prefab in `GetLoot` | Socket position/rotation untouched so the jaw attachment holds; scale reset avoids pooled items staying big (piles, thief loot stay normal size). |
| Bob (0.03) + sway (0.04) + 6 deg roll driven by time and ant id while carrying | Makes it read as heavy/moving; offset relative to socket, zeroed at grab/drop. |

**Known gaps:** 3x may clip the head or ground on large loot kinds (L01..L18 not individually checked); bob values are guesses; legless ants still block/get shot as before; thief loot (`thiefLoot`) not enlarged; Build Scene was run only to compile, scene files not committed.

## Harder limb loss, slowdown only under 25% HP (2026-10-17)
**Status:** built; compile check below; not play-tested.

**Where:** `AntManager.cs`: `limbChanceScale` (Limbs header), `LoseLimbs`, `CrippleSpeedHealth` const, speed cap in `Steer`.

| Choice | Why |
|---|---|
| Per-hit limb-loss chance x `limbChanceScale` = 0.5 (new field, base/factor untouched) | Limbs 2x harder to shoot off. Scene serializes `limbBaseChance 0.12 / limbDamageFactor 1.5`, so changing the code defaults would not apply; a new field takes its default without touching the scene. |
| Killing-blow limb tearing (`dead`) unchanged | It is the death flourish, not what slows live ants; halving it would make corpses look intact. |
| Crawl speed cap (`CrawlSpeed`) applies only if `condition > 0` AND HP < 25% of max | Above 25% lost legs no longer slow the ant. `condition` (animation set: limp/crawl, drop loot) is unchanged, so visuals still show the missing legs. |
| Legless (6 legs) rule kept: speed 0 at any HP | Required by 8f01a8a. |

**Known gaps:** above 25% HP a limping/crawl clip plays at the normal-walk speed (animator `MoveSpeed` multiplier speeds it up, feet may slide a little); the "dying" condition at 4+ legs still drops carried loot; 0.5 and 25% untested for feel.

## Implementation log
- 2026-11-16: Extracted stateless Slot/Wave/Phase calculations into AntFormationMath with explicit inputs, preserving manager wrappers and group refresh ordering. 5,478 exact comparisons against original formulas passed; Unity compile and incremental console checks passed. No Play Mode or player-save access; existing visual/performance gaps remain.
- 2026-11-16: Replaced sideways separation translations with speed-capped avoidance steering before obstacle avoidance; preserved jumps, immobile legless ants, dummy poses and external truck/weapon pushes. Removed velocity coasting and doubled movement time: only raw behaviour intent is cached on alternating distant frames, with cache reset on reuse and freshness limited to the previous frame. Compilation succeeded. Isolated muted Play Mode: normal 20-ant raid lateral displacement fell from 15.2% to 0.14%; 0/6,186 free-walking samples exceeded 10 degrees; raid advanced from 65.9 m to 5.0 m average truck distance in 12 seconds. Dense near/far groups measured 0.08%/0.02% lateral displacement, with zero free-walking samples above 10 degrees; distant cached frames no longer duplicated movement (largest measured one-frame displacement/speed ratio 1.051, including position quantization). Individual worker/soldier/shield and chasing giant checks passed; remaining lateral motion was at truck contact. Test saves/input/audio restored and temporary probes removed; player saves untouched. Large-population CPU cost, all obstacle layouts and wave/dodge feel remain unmeasured.
- 2026-10-10: wavy march, slot drift and strafe under fire added.
- 2026-10-10: strafe replaced by projectile-trajectory dodge (settings `dodge*`; `ProjectileSystem.Incoming`).
- 2026-10-10: v3 - dodge reads the weapon aim line instead of scanning bullets, gated by "recently hit", reaction interval and a per-ant reflex share. Removed `dodgeLookAhead`/`dodgeMinTime`; added `dodgeAlertTime`, `dodgeChance`, `dodgeCheckInterval`.
- 2026-10-17: legless ants cannot move; worker cargo 3x with bob/sway.
- 2026-10-17: limb loss 2x harder (`limbChanceScale`); leg slowdown only under 25% HP.
- 2026-10-17: all ants turn 2x as fast (`AntRole.TurnRateMultiplier`), shield ants excluded. See "Turn rate" below and [TRUCK_RAMMING.md](TRUCK_RAMMING.md).

## Turn rate x2 (2026-10-17)
**Status:** built, compiles; turning feel not judged by eye.
- `AntRole.TurnSpeed` = (role `turnSpeed` or `nativeTurnSpeed`) x `TurnRateMultiplier` (2), except `AntRoleType.Shield` (x1). One place, so workers, soldiers, hoppers, exploders, leafcutters, burrowers, spitters, queens, giants, hunters/elites and raid ants all follow; no per-role asset edits.
- Affects every `TurnTowards(..., role.TurnSpeed * dt)` caller: in-place turn, moving turn (`movingTurnFactor`), bite facing, hopper jump turn, shield wall slots (shield stays at the old rate).
- Not changed: `nativeTurnSpeed` (the Turn_L/R clip's native rate, used for animation speed `|w|/nativeTurnSpeed`, so the turn clip now plays up to 2x faster to match), the emerge `Slerp` (8/s, path-following), and ground-tilt `Slerp`.
- Gaps: charge/strafe/dodge (`Approach`) use heading only through the same `TurnTowards`, so they just track the wanted direction tighter; a 2x turn rate can make the dodge sidestep and the wavy march look snappier. Not play-checked for foot sliding at 2x turn clip speed.
- 2026-11-06: raid/expedition/walking-forager march is an oriented formation (`AntManager.FormationSlot`): soldiers a V-shaped vanguard (centre leads, outer trail), workers a block behind packed to the middle; scales with sqrt(heads/10) (0.8x-2.4x of `formationRadius`), turns with travel direction. Wave/breathing still added on top; forager columns unchanged. Not compiled or play-tested.

- 2026-11-13: sideways running fix: `Approach` flank fan now full only from 60 m, straight under 25 m, speed boosted by 1/cos(angle) (max 1.3); `surroundSpread` default 70 -> 40 (a scene/prefab-serialized value may still override it).

- Verification 2026-11-16: Editor compilation and focused fresh isolated Play Mode assertions passed for abstract wall clipping, formation spawning, long-step wall sweeps, active worker commitment renewal and stale-chase rejection.
