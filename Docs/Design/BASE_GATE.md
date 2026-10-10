# Base gate

**Status:** gate opens faster and earlier for fast trucks. Compiles by inspection only; not play-tested.

## Where the code is
- `Assets/Scripts/Game/Base/BaseController.cs`: `gateSpeed`, `gateZone`, `gateLeadTime`, `NearGate`, `UpdateGate`.
- Scene values live in `Assets/Scenes/SampleScene.unity` (BaseController component).

## Decisions and deviations
| Choice | Why |
|---|---|
| `gateSpeed` 4 -> 10 m/s | Trucks reached the gate before it had sunk (full open took wallHeight/4 s). |
| Trigger zone depth grows by `speed * gateLeadTime` (2 s), width by `speed * 0.25` | A fixed 13 m zone is under 1 s of travel at speed. |
| `OverlapsGate` kept | Safety net so the gate never closes on a truck. |
| Scene value edited by hand | The scene serialized the old `gateSpeed: 4`, which overrides the code default. |

## Known gaps
- Not tested in play. The 2 s lead time and 10 m/s speed are guesses.
- Longer open time may let more ants through; `gatePassableOpen` (0.7) is unchanged.

## Process notes
- If the scene hand-edit doesn't take, set `Gate Speed` / `Gate Lead Time` on the BaseController in the inspector.

## Implementation log
- 2026-10-10: gate speed 10, speed-based lead zone.
