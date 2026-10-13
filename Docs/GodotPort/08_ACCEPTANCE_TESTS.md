# 08. Acceptance tests (measurable, headless)

Every test runs with `Godot_v4.7.2-stable_win64_console.exe --no-window --path . -- <flags>` (or `--headless --script <probe.gd>` for pure checks) and prints `PASS/FAIL name value expected`. A system counts as ported only when its tests pass; paste the output into the Godot repo's `PORT_STATUS.md`. Tolerances: ±10 % unless stated. Numbers come from `02`–`05` (Unity formulas and asset values).

The probes written for the audit (`07`) are a template: a `SceneTree` script that waits 2 frames (nodes must be inside the tree before `global_transform` is valid), then reads transforms and bone poses.

## A. Axes and import
| Test | Expected |
|---|---|
| A1 truck wheel centres (truck-root space) | z ≈ +1.67 (2 wheels) and −1.67 (2 wheels), y ≈ 0.42, |x| 0.70 / 0.80 |
| A2 GAZ_AA_WeaponMount after the nested fix | (0, 1.04, −1.32) |
| A3 hangar Door_L | x = −3.05 (Unity +3.05, mirrored) |
| A4 ant rest pose | Head z > 0 and y > 0.5; all six `Leg_*_Tarsus` y within 0..0.25; `Leg_L*` at x > 0 |
| A5 each ant model, Walk at 4 sample times | lowest skinned vertex y within −0.15..+0.05 (feet on the ground, no lift); head above gaster |
| A6 only one LOD visible per ant | count of visible MeshInstances per ant = 1 (+ disc for the shield ant) |

## B. Ant placement and animation
| Test | Expected |
|---|---|
| B1 ant on flat ground, idle | model origin y = terrain y (±0.02); lowest foot bone within 0.1 m of the terrain |
| B2 ant on a 20° slope | body up vector within 3° of the terrain normal after 1 s (`up` slerp 8/s) |
| B3 ant told to walk toward +X from heading +Z | turns in place first (angle 90° > 50°), position change < 0.1 m until |angle| < 50°, then moves only along its heading |
| B4 animation state vs speed (worker, native walk 1.6, run 3.5, sprint 9.45) | v = 0 → Idle; 1.6 → Walk at speed 1.0; 3.5 → Run 1.0; 6.5 → blend Run/Sprint; 9.66 (tuned run) → Sprint ×1.02 |
| B5 turning on the spot at 61 °/s | Turn_R / Turn_L (correct side!) at TurnSpeed 1.0 |
| B6 bite | truck within reach → Attack plays once (1.0 s), the ant stands still during it, truck HP −3 (worker, tier 0) every 1.0 s |
| B7 death | Death clip plays, corpse stays 5 s, sinks over 2 s, then disappears |
| B8 roadkill | truck at ≥ 10 m/s through a worker: 40 × v/10 damage, the worker dies |
| B9 materialization | anthill 250 m away → its ants appear; 330 m away → they despawn; live count ≤ cap |
| B10 perf | 200 / 400 / 800 animated ants on the test polygon: report ms per frame |

## C. Truck (GAZ-AA, flat road, no cards, tuning defaults)
| Test | Expected |
|---|---|
| C1 rest | origin y ≈ ground (±0.03), wheel centres at their modelled height ±0.03, no drift over 10 s with no input (< 0.1 m) |
| C2 full throttle from standstill | gear 1 → 2 → 3 → 4 in order, no gear hunting; top speed 70 km/h ±3; 0→50 km/h in 4–6 s |
| C3 slope hold | 15 % slope, no input: moves < 0.2 m in 10 s |
| C4 braking from 60 km/h (S) | stops; no reverse engagement until speed < 1 m/s, then S drives backwards; reverse top speed ≈ 21 km/h (0.3 × 70) |
| C5 low-speed full lock (A held, 3 m/s) | circle radius 5.5–6.5 m (rear axle centre); turns **left** for A and **right** for D |
| C6 full lock at 60 km/h | no spin (yaw ≤ 3 rad/s, body slip < 15° after 2 s) |
| C7 handbrake at 40 km/h + full lock | rear steps out (slip > 15°), no 360° spin within 3 s |
| C8 surface | same throttle test on field (grip 0.52, roll 0.065): lower acceleration, top speed lower due to rolling resistance |
| C9 telemetry | `Report()` line prints speed, gear, rpm, throttle, brake, surfaces, slips, mass, yaw, esc each step in `--log` mode |
| C10 6-wheel truck (KrAZ) | 4 physics wheels, 6 visual wheels rotate and follow the suspension; top speed 71 km/h ±3 |

## D. Camera
| Test | Expected |
|---|---|
| D1 start | camera behind the bed (truck −Z side), 8 m, pitch 23°, looking at truck + 0.5 m |
| D2 mouse right | view turns right; mouse up lowers the camera (pitch decreases) with invert off |
| D3 never below terrain | camera y ≥ ground + 0.6 everywhere on a hill drive |

## E. Base and gate
| Test | Expected |
|---|---|
| E1 closed gate | both leaves visible edge to edge across x −5..+5 (no gap > 0.05 m), collider matches the visual (raycast at x = 0, 2, 4 hits the leaf) |
| E2 truck approaching from outside at 10 m/s | gate starts opening when the truck is ≤ 13 + 20 = 33 m from the wall line, fully sunk (top ≤ −0.05 m) before the truck arrives |
| E3 truck drives through and stops 30 m inside | gate rises and is fully closed within ~0.6 s after the truck leaves the zone |
| E4 truck parked in the opening | gate stays open (overlap check) |
| E5 ants | a closed gate blocks ants; above 70 % open they pass |
| E6 spawn | truck appears on the hangar turntable facing the hangar door |
| E7 unload | entering the yard with cargo unloads it into storage once |

## F. Regression rule
After any change, rerun A–E. A port step that breaks an earlier test is not done.
