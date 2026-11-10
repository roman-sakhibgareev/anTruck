# Tracked wheels (Wheels slot, tier 6)

**Status:** written 2026-10-28 without the Unity editor (another session owned it): compiles (checked 2026-11-01 release audit); NOT play-tested. Placeholder procedural visuals only; the Blender track model is optional and not started.

## Idea
Top of the tire ladder (`TIRES.md`): the wheels are replaced by tank tracks. Grip everywhere, strong pull and hill climbing, heavier ram, wide ruts; costs top speed, steering feel, fuel and weight.

## Where the code is
- `Truck/TruckPart.cs` `TireProfile`: new fields `topSpeedMul, torqueMul, gripMul, rollMul, steerMul, yawRate, bodyMass, markWidthMul`, `Tracked` (tier >= 6); garage `Summary()/Details()` lines.
- `Editor/PrototypeSceneBuilder.cs`: `wheels_tracks` part (re-seeded like the other tires); catalog weapon insert index 5 -> 6. **The scene/catalog must be rebuilt** (`Tools > Truck Prototype > Build Scene`) or the part does not exist.
- `CarController.cs` (small hooks): `SetTire` adds payload `"tracks"` (`bodyMass`); `power *= Tire.topSpeedMul`; torque `cardTorque * Tire.torqueMul`; `lockAtSpeed *= Tire.steerMul`; skid-steer yaw assist after the steering lines (`rb.AddTorque`); `StampTrack` passes `markWidthMul` and forces the heavy rut off-road.
- `Truck/DriveTuning.cs` `GripOf/RollOf(surface, tire)`: `gripMul`, `rollMul`.
- `Truck/TyreTracks.cs` `AddSegment(..., widthMul = 1)`.
- `Truck/TireVisuals.cs`: `BuildTracks/BuildUnit/AnimateTracks`: hides all wheel pivot renderers, builds one loop per side in car-local space from the wheel colliders' rest poses (+ `extraWheels`), links slide along a stadium path at the side's ground speed (yaw included), road wheels spin. Rebuilt on tier / wheel-mesh change, so chassis swaps, hidden trucks and the garage preview (same `Install` path) show it.
- Debug: `DebugOptions.GiveWheels(id)`, F1 buttons "Колёса: гусеницы / базовые".
- Blender: row 30 in `Docs/Blender/REQUESTS.md` (optional).

## Decisions
| Decision | Value / why |
|---|---|
| Price | 1200 (chains 480, armor_t4 900): most expensive tire |
| mastery / slowResist / wetKeep | 1 / 0.9 / 1: tracks ignore soft ground and rain |
| gripMul / rollMul | 1.25 / 1.15 over the road's grip; tracks roll a bit harder |
| topSpeedMul | 0.68 on every surface (task: 65-70%); also lowers torque since `power` feeds the torque curve |
| torqueMul | 1.6 extra on the engine torque (low speed pull, hills) |
| steerMul | 0.55 front lock; skid-steer assist `yawRate` 55 deg/s at standstill, fading to 25% by 12 m/s, drives the yaw by torque (gain 3); the stability layer only acts above 4 m/s and has 0.6 rad/s tolerance, so it only mildly competes |
| bodyMass | +900 kg payload (raises `Body.mass`, so ram/crush uses it; no separate ram code) |
| fuelMul | 1.15 |
| Ruts | width x1.6, always the dark "heavy" rut off-road; ruts are laid per wheel so each side gets a wide band |
| Slot / saves | no new slot; part id `wheels_tracks`, `TruckState.parts` unchanged; old saves unaffected |

## Known gaps
- Never compiled or run. Check: wheel suspension rest pose used for the loop height, loop fits each chassis (6-wheel trucks use min/max z over all wheels), no z-fighting with the body, hidden wheels really invisible (Renderer.enabled).
- Wheel colliders still steer and are the physics; the yaw assist is a torque hack, balance is a guess.
- No clank sound (engine audio untouched); no road-damage; links are ~50 boxes per side updated every frame in `LateUpdate` (cheap for one truck, not for many).
- Garage preview of tracks uses the same builder; trailers keep wheels.
- Blender track model not made (procedural fallback is the only path; no loader for an authored model yet).

## Implementation log
- 2026-10-28: tier 6 profile fields, part, CarController hooks, procedural track units, wide ruts, debug grant, docs (no editor available).
- 2026-10-28: belt direction fixed (bottom run moves backward relative to the hull, road wheels roll forward). Units follow the real wheel height each frame and sit on the cleat depth, so belts no longer sink. Skid steer reworked: front wheels stay straight, hull yaw is driven directly (pivot on the spot with the pedal released, gentler arc at speed), sideways grip and hold/engine brakes ease while pivoting. Yaw rate 55 -> 70 deg/s target (about 38 deg/s measured on the test polygon).
- 2026-10-30: road-wheel suspension. Each road wheel raycasts down (skipping the truck's own colliders), offset clamped to +-travel (clamp(r x 0.45, 0.12, 0.3); full droop in the air), smoothed. The belt's ground run follows the wheel offsets piecewise, and the front/rear arcs blend toward the end wheels. Tested in Play Mode: a 0.2 m beam under the left track lifts that road wheel by 0.24 m; other wheels and the right track stay within 0.04 m.
- 2026-11-06: tracked pivot turn fixed (BMP-2 / Killdozer barely turned, and not at all standing). `AddTorque` on the hull is swallowed by the wheel colliders, so `CarController` now sets the yaw rate directly (`MoveTowards`, 25 rad/s^2) toward `yawRate`; with the hull really yawing, `AnimateTracks` counter-rotates the belts. Measured: ~63 deg/s standing, 20-28 deg/s at 8-13 m/s (was 0 and ~10).
- 2026-11-10: tracked drive no longer goes through the wheel colliders (Killdozer/BMP-2 stuck with revs up, no motion): the drive torque is applied as a force on the hull at ground contact, capped by weight x grip; road wheels get no motor torque. Untested.
- 2026-11-10: engine brake is skipped for tracks while the throttle is down (wheels carry no motor torque now, so it locked them and the vehicle could not start from a stop). Old white wheel discs on the Killdozer: `GameManager.SetTruckActive` re-enabled the hidden model `KD_Track_*` renderers; they are now tagged `KeepHidden` (`SecretVehicles.Build`) and skipped there. Verified in a side-view capture. Hull drive still needs real driving tests.
- 2026-11-10 (root cause of "stuck, revs up"): the flat-bottomed 7 m `TrackL/TrackR` box colliders sit at the same height as the wheel rest position, so on slope changes the hull rides on the boxes and the four road wheel colliders hang in the air; the hull-force drive was gated on wheel contact and applied nothing (reproduced at x -30, z 160, pitch -7.6 deg, both directions pinned). Now `CarController.ProbeBelts` raycasts 5 points under each belt (own colliders skipped); contact count, normal and grip come from those probes, thrust is projected onto the ground plane, pivot turning needs belt contact instead of wheel contact, and the hull colliders get a frictionless material while the vehicle is tracked (restored when not). Verified in Play Mode: Killdozer and BMP-2 start from rest on that pose and on the test slab, pivot ~58 deg/s. Note for tests: fuel burns fast (timeScale 20), refill with `Fuel.Fill()` or the crawl clamp (thr 0.4) mimics a stall.
- 2026-11-10 (correction, real root cause of "cannot start without A/D"): the belt probes alone were not enough. A WheelCollider that gets zero motor torque at a standstill locks the hull (PhysX sticky tyre friction): with 191 kN of hull thrust and brakes at 0 the vehicle stayed at v=0 after it had stood for a few seconds (disabling the track boxes did not help, even +600 kN did not). A/D only worked because the direct yaw broke the lock. Fix: tracked wheels get a token 1 Nm motor torque while the pedal is down (the real drive stays the hull force). Verified: Killdozer stops, stands 7 s on hold brake, then W alone reaches 10 m/s in a second. `Report()` now shows `belt`, `thrust`, grounded wheels and wheel brakes for tracked vehicles. The earlier "stuck on slope" explanation (boxes carry the weight, no wheel contact) was also real, and both fixes are needed.
- 2026-11-10: Space no longer drifts tracks (`handbrakeBlend` stays 0 when `Tire.yawRate > 0`); service brake / Space / coasting (25%) apply a hull force along the ground against the travel, capped by weight x grip (the wheel brakes barely bite on the frictionless hull boxes). Tested: Space stops from 36 km/h in a few metres, x stays put.
