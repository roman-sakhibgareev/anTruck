# Base gate

**Status:** gate review 2026-10-17: speed x3 (30 m/s, ~0.2 s travel), E-hold / lock-flicker / zone-edge fixes, compiled-by-eye only. Earlier: gate opens faster and earlier for fast trucks; from the inside it now needs **E** and stays locked while enemies are near (2026-10-17). Not play-tested.

## Where the code is
- `Assets/Scripts/Game/Base/BaseController.cs`: `gateTravelSpeed`, `gateZone`, `gateLeadTime`, `NearGate`, `UpdateGate`.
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
| Review 2026-10-17: field renamed `gateSpeed` -> `gateTravelSpeed`, 10 -> 30 m/s | "3x faster". The scene serializes `gateSpeed: 10`; renaming drops that stale value without touching the (dirty, shared) scene file. |
| E reach counts as "near" for the hold | `gateInteractDepth` (14 m) was wider than the auto zone (13 m minus half wall); pressing E at the edge set the hold, which was cleared next frame, so the gate never opened though the prompt said it would. |
| Enemy lock hysteresis +10 m | Ants wandering on the 45 m edge flipped CanOpen/Blocked every 0.2 s (prompt flicker, E sometimes ignored). Lock releases at 55 m. |
| Zone +2 m while the gate is open/moving | A truck creeping on the zone edge toggled the gate open/closed. |

## Known gaps
- Gate lock untested in play. Enemy radius and E reach (14 m) are guesses. Ants that stand right outside while the player is outside still walk in behind the truck (unchanged).
- Raids parked inside 45 m of the gate for long periods keep it locked; the player stays locked in until the towers or the truck's guns clear them (no other exit). Intended, but may feel harsh.
- Not tested in play. The 2 s lead time and 10 m/s speed are guesses.
- Longer open time may let more ants through; `gatePassableOpen` (0.7) is unchanged.

- Reviewed, not changed: `OverlapsGate` keeps the gate open under a truck; ants only pass at `gatePassableOpen` 0.7 (now reached in ~0.14 s, so raids slip in faster behind a truck); gate state is not saved (starts closed after load, the next Update reopens it if a truck is near); no double trigger found (E handler chain returns on first match). Kinematic gate is moved in Update with interpolation, not FixedUpdate; not changed.
- Review not play-tested (shared editor busy with other sessions); only read through.

## Process notes
- If the scene hand-edit doesn't take, set `Gate Speed` / `Gate Lead Time` on the BaseController in the inspector.

## Implementation log
- 2026-10-10: gate speed 10, speed-based lead zone.
- 2026-10-17: E to open from inside, locked while enemies within 45 m / inside the walls, HUD prompt, Help page line.
- 2026-10-17 (review): gate speed x3, E-hold fix, enemy-lock hysteresis, zone margin.

## Auto-open from far, base gate and hangar door (2026-10-17)
**Status:** compiled; checked in Play Mode with a reflection harness (stationary trucks, many Update steps in one frame). Not driven at full speed through the gate.

- `BaseController`: `gateHalfWidth` 9, `gateApproachDepth` 28 (was 13 -> ~2x), `gateLeadSeconds` 1.5 (depth += speed x 1.5, width += speed x 0.25), `gateCloseDelay` 2 s. Opening stays 30 m/s (3x).
- Both inside and outside trucks now open the gate by themselves; **inside is locked while enemies are near** (45 m, hysteresis +10 m, or `Invaded`). Outside always opens.
- E no longer opens anything. `GatePromptFor` returns only `Blocked` (HUD "Ворота заперты — враги рядом") when the truck is within the approach depth of a locked gate; E just refreshes the check. Help page text updated.
- `Hangar`: `doorApproachDepth` 28 (was 14), `doorLeadSeconds` 1.5, `doorCloseDelay` 2.5 s, `doorOpenSpeed` 9 m/s (was 3), `doorEnemyRadius` 40 m (+10 hysteresis) or base `Invaded` locks it. A truck standing in the doorway keeps it open even when locked.

| Choice | Why |
|---|---|
| Fields renamed (`gateZone`, `gateLeadTime`, `gateInteractDepth`, `doorTriggerDistance`, `doorSpeed`) | The scene serializes the old values and would override new defaults; scene file not touched (shared, dirty). Old serialized entries are dropped by Unity. |
| Lead 1.5 s, not 2 s | Opening takes ~0.2 s now, so the base 28 m already clears a truck at speed; the lead term is margin. |
| Close delay 2 s / 2.5 s | Leaves time for the tail and trailer; gate/door also never close under a truck (`OverlapsGate` / doorway check). |
| Hangar uses its own ant check, not the gate's | Door is ~60 m from the gate; a raid at the gate should not lock a truck out of an empty garage, one at the door should. |

Test results (stationary, dt 0.02): gate closed at 40 m and 60 m, open at 27 m and 12 m; closes 2.2 s after the truck leaves; inside at 15 m opens with no enemies; with 3 loose ants near the gate it stays shut and the prompt reads Blocked; hangar door open at 20 m, closed 4.5 s after leaving (with the scene's old 3 m/s; now 9 m/s so ~3.2 s).

**Known gaps:** speed term untested (rigidbody velocity set from eval did not register in `SpeedKmh`); no full-speed drive-through; hangar lock for a chased player inside the base means the garage is unavailable while ants are within 40 m of the door; 28 m gate approach may open the gate for trucks merely driving along the wall, letting ants in behind (the old "ants slip in" gap grows with the open time). Shared editor was restarted by another session during testing, so no continuous drive was observed.

## E manual open restored (2026-10-17)
**Status:** compiled; gate path tested in Play Mode with a reflection harness. Hangar door path compiled, not exercised.

Regression from a156b20: the E prompt was removed ("E no longer needed") and `TryOpenGate` only refreshed the enemy check, so with enemies near a truck inside had no way out except killing them. Restored:
- `BaseController.GatePromptFor` returns `CanOpen` when enemies lock the gate (`enemiesNearGate`), the gate is closed and the truck is **inside** the walls within the approach depth (outside trucks are never locked). `Blocked` removed (enum is now `None`/`CanOpen`). HUD: "E — открыть ворота (враги рядом)".
- `TryOpenGate` (E, via `GameManager.ProcessActions`) sets `gateManualTimer = gateManualSeconds` (8 s): the gate opens and stays open for that time even with enemies near, then follows the normal close delay (2 s) and the enemy lock again. A truck in the gate still holds it open (`OverlapsGate`).
- `Hangar.CanManualOpen/TryManualOpen` + `doorManualSeconds` (8 s): same for the door when `doorLocked`, for a truck outside the garage in the approach zone. HUD "E — открыть ангар (враги рядом)". Interact order: hidden trucks, garage close/open, hangar door, gate.
- Help page line (`HelpDriving`) says E at the gate/door opens it manually when enemies are near; no enemies = auto-open as before.

| Choice | Why |
|---|---|
| 8 s manual window, then re-locks | Long enough to drive through; ants should not get a permanently open gate. |
| Door E only when not `InGarage` | Inside the hangar E already opens the garage menu. |

**Known gaps:** a truck inside the hangar with ants near the door cannot open the door with E (garage menu takes the key); hangar door E untested in play; ants can follow the truck through during the 8 s window.
Test: truck 6 m inside gate, one ant 20 m outside: prompt CanOpen, E true, gate open = 1, prompt None. (The test ant was left in the shared editor's session.)

## Update 2026-10-17: new base layout
The base is now a 64 x 128 m rectangle with two gates, the HQ building is gone and the hangar (28 x 38 m, drive-through) is the ants' objective. Two gates (north and south), each with its own open state, enemy lock (45 m) and E key: `BaseController.GateRun`, `GateOpenAt(i)`. `GateOpen` is the larger of the two. The hangar has a door in each short wall, locked separately (40 m). See [BASE_LAYOUT.md](BASE_LAYOUT.md). Older text above that says "HQ", "square" or "24x30 hangar" is superseded.
