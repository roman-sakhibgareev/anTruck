# Base security cameras

**Status:** Built; camera ant-loading fix compiled in Unity on 2026-11-16. Not play-tested. Placeholder primitive poles.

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
| Mounts | Poles 16 m, 1 m inside the inner wall face, pitched 40 degrees down to show the wall foot; gate cameras offset 9 m from the gate line so the drive lane stays clear. |
| Auto exit | Defeat, pause-less game end, tier reset, garage orbit (garage view wins), a missile in flight (K camera wins). |

## Where the code is
- `Game/Base/BaseCameras.cs` — component (tier, poles, P key, `Step`, overlay). `BaseDefense.Cameras`.
- `CameraFollow.cs` — `BaseCameras.Step` after the garage check in `LateUpdate`; mouse/wheel routed in `Update`.
- `BaseUpgrades.CameraPrice/MaxCameras`, `WorldActions.TryUpgradeCameras`, `BaseState.cameraTier`, `BaseWindow.CamerasCard`, F1 button "Камеры: ур.".

## Known gaps
- The selected camera is an additional ant materialization viewpoint (`BaseCameras.TryGetViewpoint` -> `AntManager.DistanceToPlayers`), alongside trucks and missile targets. It uses the existing loading radius, hysteresis and global ant cap; returning to the truck removes this viewpoint. Implemented 2026-11-16; not play-tested.
- Not play-tested: distant camera rendering/animation, fog in the far field and ground height at poles.
- Overlay is IMGUI, not SovietUI; no UiAudit run.
- Blender request row 44 (camera pole + head).

## Implementation log
- 2026-11-11: built (2 tiers, P cycling, save field, garage card, help, changelog).
