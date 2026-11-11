# Base security cameras

**Status:** Built and compiles (offline Roslyn check); not run in the editor yet. Placeholder primitive poles.

## What it does
Garage -> Base -> Command tab: "Камеры наблюдения", 2 tiers. P switches the **main** camera from the truck to the next base camera, and after the last one back to the truck. Mouse pans +-80 deg / +-25 deg around the mounted direction, wheel zooms FOV 18..80. Works anywhere on the map. A small OnGUI overlay shows "ЗАП <name> (i/n)".

| Tier | Price (bio, x Balance) | Cameras |
|---|---|---|
| 1 | 300 | 4 corners (NE, NW, SW, SE), looking diagonally outward |
| 2 | 525 | + north gate, south gate, east and west sides |

## Decisions
| Item | Decision / why |
|---|---|
| Picture-in-picture | **Not done.** A second world render is roughly a full extra frame (this game is CPU-bound); switching the one camera costs nothing. |
| Key | P (the only free letter). Listed in pause Help (Interface). |
| Mounts | Poles 9 m, 6 m inside the inner wall face; gate cameras offset 9 m from the gate line so the drive lane stays clear. |
| Auto exit | Defeat, pause-less game end, tier reset, garage orbit (garage view wins), a missile in flight (K camera wins). |

## Where the code is
- `Game/Base/BaseCameras.cs` — component (tier, poles, P key, `Step`, overlay). `BaseDefense.Cameras`.
- `CameraFollow.cs` — `BaseCameras.Step` after the garage check in `LateUpdate`; mouse/wheel routed in `Update`.
- `BaseUpgrades.CameraPrice/MaxCameras`, `WorldActions.TryUpgradeCameras`, `BaseState.cameraTier`, `BaseWindow.CamerasCard`, F1 button "Камеры: ур.".

## Known gaps
- Not play-tested: ants far from the truck may be culled/animated by distance to the truck or main camera (`AntManager` uses `Camera.main`, so should follow the view); fog may hide the far field; ground height at poles.
- Overlay is IMGUI, not SovietUI; no UiAudit run.
- Blender request row 44 (camera pole + head).

## Implementation log
- 2026-11-11: built (2 tiers, P cycling, save field, garage card, help, changelog).
