# Truck suspension: weight transfer, ride gap, running gear, trailer wheels

**Status:** implemented 2026-11-01, tested in Play Mode on the test polygon (GAZ-AA brake run, Ural-4320 + small trailer renders). Not tuned by feel yet; uncommitted.

## Where the code is
- `CarController.ApplyWeightTransfer`: pitch / roll torque from the tyre forces (called each FixedUpdate after `ApplyStability`). `TyreAcceleration` exposes the smoothed ground-plane acceleration.
- `CarController.ClampToArch` + `wheelRestY` (captured in `Awake` from every `TruckChassis` variant): wheel meshes never drawn above their model height.
- `TruckChassis.RideGap(radius)` and `ApplyBody`: wheel colliders hang `RideGap` lower than the builder's positions.
- `TruckSuspensionVisuals` (added at runtime by `TruckChassis.Select`): procedural axles, leaf springs, shocks.
- `TruckTrailers.SkinWheels` / `WheelSignature`: trailer wheels drawn as copies of the truck's front wheels.
- Tuning: `DriveTuning.pitchTransferHeight` (1.6 m), `rollTransferHeight` (1.0 m).

## Decisions
| Topic | Decision | Why |
|---|---|---|
| Inverted pitch | Root cause: `centerOfMassY = -0.7` puts the centre of mass under the tyre contacts, so braking forces pitched the nose up. Kept the low CoM (anti-flip) and added torque `(-up*h) x F` for the tyre force F, as if the CoM sat `h` higher | Raising the real CoM would make trucks flip; the extra torque gives real weight transfer without changing roll-over stability much |
| Tyre force estimate | Measured acceleration minus gravity, projected on the ground plane (average wheel-hit normal), clipped to 12 m/s^2, 12 Hz low-pass, scaled by grounded wheels / 4 | A body tilted on its springs alone must read 0 (first version used the body frame and read 0.24 m/s^2 at rest); clipping keeps crashes / rams from kicking the body |
| Roll | 1.0 m: just past cancelling the old lean-into-turn, so the body leans slightly out | Effective CoM ~0.3 m above ground: roll-over needs ~3 g |
| Clipping wheels | Models have 0-15 mm between tyre and fender (measured from mesh vertices, Ural/KrAZ ~2 mm). Colliders hang `RideGap = clamp(0.25 r, 0.11, 0.16)` m lower, so the body rides that much higher; the wheel mesh is clamped 1 cm below its model height | Gives visible up-travel without clipping; past the clamp the tyre dips into the ground for a moment instead of into the body |
| Running gear | Primitives stretched between truck-local points each LateUpdate: beam axle per wheel pair (pumpkin on driven axles: rear always, front on AWD), leaf spring halves (3 leaves) from body hangers (1.6 r fore/aft) to the axle clamp, telescopic shock (cylinder + rod, fixed lengths, overlap) on single axles; a balancer spring per side between rear tandem axles | Cheap (~50 renderers, no shadows) and reads as moving suspension from the side; Blender kit requested (REQUESTS #33) |
| Trailer wheels | Copy of the truck's front-left / front-right wheel GameObject (with TireVisuals lugs / chains), uniform scale to the trailer's wheel radius, beside the hidden model wheel; re-copied when the truck wheel's signature (mesh + children) changes; spun in `SpinWheels` | Matches hub, tread and tyre tier; placeholder boxes are scaled, so copies are not parented under them |

## Test numbers (GAZ-AA, payload on the bed)
- Rest: front wheels 0.11 m below model height (= gap), rear 0.035 (payload sag 0.08). Pitch -1.3 deg (tail squat from the payload).
- Brake from ~40 km/h: pitch +2.3 deg (3.6 deg dive), front wheels at the clamp, rear extended 0.14.

## Known gaps
- Front axle beam is drawn even on trucks that really had independent front ends (none of the current Soviet trucks do).
- Tyre tier 6 (tracks): the axles / springs stay under the track units (not checked visually).
- Trailer suspension is unchanged (its own spring model in `TruckTrailers.Suspension`); trailers have no brake dive.
- Payload sag can still push the rear wheel to the clamp on light trucks with heavy loads (the tyre then sits a little in the ground).

## Implementation log
- 2026-11-01: weight transfer torque, ride gap + arch clamp, `TruckSuspensionVisuals`, trailer wheel copies. Leaf span raised 1.15 r -> 1.6 r so springs show past the tyres.
- 2026-11-01: baked axle gear removed from the FBX; springs now hang under the frame rails between model markers, shocks on the rail, driveshafts + tie rod added (TRUCK_UNDERSIDE.md).
