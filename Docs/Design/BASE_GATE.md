# Base gate

**Status:** gate opens faster and earlier for fast trucks; from the inside it now needs **E** and stays locked while enemies are near (2026-10-17). Not play-tested.

## Where the code is
- `Assets/Scripts/Game/Base/BaseController.cs`: `gateSpeed`, `gateZone`, `gateLeadTime`, `NearGate`, `UpdateGate`.
- Scene values live in `Assets/Scenes/SampleScene.unity` (BaseController component).

## Gate lock and E prompt (2026-10-17)
- `BaseController`: `gateEnemyRadius` (45 m), `gateInteractDepth` (14 m), `GatePromptFor(truck)`, `TryOpenGate(truck)`, `RefreshEnemiesNearGate()` (every 0.2 s); E arrives from `GameManager.ProcessActions` (after hidden trucks and the garage); HUD hint in `GameUI`; Help line in `MenuUI.HelpDriving`.
- Truck **outside** the walls: gate opens by itself as before (a player fleeing ants must always be able to get in).
- Truck **inside** the base near the gate: the gate no longer opens by itself. Hint "E - открыть ворота"; E opens it and it stays open while a truck is in the gate zone.
- **Enemies near** = any live ant within 45 m (XZ) of the gate, or any ant inside the walls (`Invaded`). Then the hint reads "Ворота заперты - враги рядом", E does nothing, and an E-opened gate is cancelled (it closes once the opening is clear).

## Decisions and deviations
| Choice | Why |
|---|---|
| `gateSpeed` 4 -> 10 m/s | Trucks reached the gate before it had sunk (full open took wallHeight/4 s). |
| Trigger zone depth grows by `speed * gateLeadTime` (2 s), width by `speed * 0.25` | A fixed 13 m zone is under 1 s of travel at speed. |
| `OverlapsGate` kept | Safety net so the gate never closes on a truck. |
| Inside truck needs E, outside truck auto-opens | The request was "do not open with enemies near while the player is in the base"; keeping auto-open outside means a chased player is never locked out. |
| 45 m enemy radius, ants only | Beyond the wall run-up of a fast truck; towers shoot further, so ants farther away are not a threat to the gate yet. Guess. |
| Scene value edited by hand | The scene serialized the old `gateSpeed: 4`, which overrides the code default. |

## Known gaps
- Gate lock untested in play. Enemy radius and E reach (14 m) are guesses. Ants that stand right outside while the player is outside still walk in behind the truck (unchanged).
- Raids parked inside 45 m of the gate for long periods keep it locked; the player stays locked in until the towers or the truck's guns clear them (no other exit). Intended, but may feel harsh.
- Not tested in play. The 2 s lead time and 10 m/s speed are guesses.
- Longer open time may let more ants through; `gatePassableOpen` (0.7) is unchanged.

## Process notes
- If the scene hand-edit doesn't take, set `Gate Speed` / `Gate Lead Time` on the BaseController in the inspector.

## Implementation log
- 2026-10-10: gate speed 10, speed-based lead zone.
- 2026-10-17: E to open from inside, locked while enemies within 45 m / inside the walls, HUD prompt, Help page line.
