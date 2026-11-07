# Driving fixes: throttle release and max-speed cards

Status: implemented by code reading only, NOT yet compiled or tested (lead to verify).

Code: `Assets/Scripts/CarController.cs` (FixedUpdate: power cap, pedal release, coast-down, engine brake scale, steering reference), `Assets/Scripts/Game/TruckStats.cs` (`SoftCap`, `TorqueCardMult`, `TopSpeedCardMult`, `TopSpeed`).

## Causes found
- Max-speed card: `TopSpeedCardMult = (1 + sum(Speed cards)) * Engine.speed` was uncapped. In CarController `power` (gearing top speed AND torque squared, so wheel torque ~ power) took it directly, and the motor cut-off `topSpeed * power * 1.03` rose with it. Dozens of cards by minute 80 (sum >> 1) gave several times the 22-26 m/s stock top speed. Horsepower cards were an uncapped linear sum too. Steering lock reduction used `topSpeed * power` as reference, so a boosted truck got a wider lock at the same speed.
- Throttle release (not reproducible by reading input: `LocalTruckInput` rebuilds commands every frame, no latch; drivetrain torque is proportional to throttle; no idle creep exists). Contributing causes that grow with upgrades: (1) throttle fell at only 4/s, leaving a 0.25 s tail of torque, and wheel torque scales with `power * cardTorque`; (2) engine braking was a fixed 160 Nm while power and top speed grew, and only drag slows a truck otherwise, so a fast truck barely coasts down (0.4 m/s^2 at 40 m/s); (3) nothing guaranteed deceleration at a closed throttle. Possible but unproven: stale key state after focus loss (Input System resets devices on focus loss by default, `runInBackground` is on).

## Decisions
| Item | Decision |
|---|---|
| Speed cards | `SoftCap(1+sum, knee 1.5, room 0.5)`: linear to x1.5, asymptote x2.0 (then x Engine.speed) |
| Horsepower cards | `SoftCap(1+sum, knee 1.6, room 1.0)`: asymptote x2.6 |
| Absolute top speed | `CarController.MaxSpeedMs = 42` m/s (151 km/h) applied to `power` after all multipliers; nitro `NitroMaxSpeedMs = 48` |
| HUD / garage `TopSpeed` | clamped to MaxSpeedMs |
| Steering | speed factor referenced to stock top speed (`min(power,1)`), so boosted trucks keep the high-speed lock reduction |
| Saves | unchanged (card ints/values untouched); capping is in the getters, no migration |
| Pedal release | released pedal falls at >= 10/s; motor forced to 0 at pedal <= 0.01 |
| Engine brake | multiplied by clamp(power * cardTorque, 1, 3) |
| Coast-down | at closed throttle, grounded rear wheels, speed > 2 m/s: extra 0.8 m/s^2 against motion (not with input disabled) |
| Card text | unchanged ("+X% к максимальной скорости" stays true up to the soft cap); no UI lists the cap |

## Known gaps
- If the friend's bug is a stuck key (Input System), it is not addressed; ask for repro details (gamepad? alt-tab?).
- Extra tail drag above stock top speed not added; the hard cap and motor cut-off do the job.

## Implementation log
- 2026-10-28: all of the above, code reading only.
- 2026-11-07: reverse -> forward stuck fix: `Drivetrain.Step` direction-switch window 0.8 -> 1.3 m/s (the 0.8..1 band applied forward-pedal torque in reverse gear, so the truck kept rolling backwards). Not play-tested with real input.
- 2026-11-07: F toggles cruise (full throttle forward, `LocalTruckInput.cruise`; S / Space / death / pause cancel it). F still flips the truck back onto its wheels when it is tipped over more than ~60 degrees. Help page updated. Not play-tested.
- 2026-11-07: F is cruise only; the F flip key is gone (U / Unstuck already rights the truck, upright at rest).
- 2026-11-07: key 0 (also numpad 0) toggles game speed x2 in every build (`GameManager.FastForward`, multiplies the F2/F4 debug speeds; toast "Скорость игры x2/x1"; ignored while paused; garage still freezes time). Help page updated. Not play-tested.
