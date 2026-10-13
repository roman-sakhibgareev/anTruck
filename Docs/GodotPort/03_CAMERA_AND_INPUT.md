# 03. Camera and input

Unity sources: `Assets/Scripts/CameraFollow.cs` (269 lines), `Assets/Scripts/Game/LocalTruckInput.cs`, `Assets/Scripts/Game/Core/TruckCommands.cs`, `Assets/Scripts/Game/GameSettings.cs`, help text in `Assets/Scripts/Game/UI/MenuUI.cs` (`HelpDriving` / `HelpCombat` / `HelpInterface`, ~line 384).

## 1. Command layer
Only `LocalTruckInput` reads driving keys. It writes a `TruckCommands { throttle −1..1, steer −1..1, brake bool }` into the truck each frame, plus one-shot actions (Flip, Respawn, Interact). `CarController` only reads the commands. Keep this split in Godot: the debug autopilot and scripted test pedals write the same struct, which is how the driving tests work headless.

| Key | Command |
|---|---|
| W / ↑ | throttle +1 |
| S / ↓ | throttle −1 (brake while moving forward, reverse from standstill) |
| D / → | steer **+1 = right** |
| A / ← | steer −1 = left |
| Space | handbrake (`brake = true`) |
| F | flip back onto the wheels |
| R / Enter | respawn |
| E | interact (garage, fuel, hook/unhook a towed truck) |
| T | toggle manual fire (crosshair aim, LMB fires, RMB scope) |
| Tab | select turret (for ammo); Q cycles that turret's ammo kind |
| 1 / 2 / 3 (+ numpad) | pick a level-up card |
| H | headlights Auto / On / Off |
| I | stats panel mode |
| C | card viewer |
| M | big map |
| Esc | pause menu |
| F1 / F2 / F3 | debug overlay / game speed / driving tuning panel |
| Alt (held) | frees the mouse cursor |
| Mouse | orbit camera; wheel = zoom |

Rule carried over from Unity: every binding is listed on the pause menu's Help page.

## 2. Orbit camera (CameraFollow.LateUpdate)
Values (component defaults, check the scene for overrides):
- `distance` 8 m (zoom 3..30, wheel step `0.08 × ZoomSpeed` per scroll unit, remembered in settings), `pitch` 23° (5..80), yaw starts at the truck heading.
- Mouse: `degreesPerPixel` 0.4 × sensitivity; per-frame delta clamped to 150 px; the first frame after capturing the cursor is skipped. Vertical invert option. The cursor is locked only in live play (not in menus, garage, debug panels, or with Alt held). If the OS ignores the lock, the cursor is warped back to the centre when it nears 20 % from an edge (and that frame's delta is skipped).
- Follow mode (option): after 10 s without mouse movement the yaw swings back behind the truck at 90 °/s.
- Desired position = `pivot + Euler(pitch, yaw, 0) · (0, 0, −(distance + 2.5·speedFeel))`, pivot = truck position (origin on the ground); smoothed with `SmoothDamp` (0.15 s).
- Look direction = toward `truck position + 0.5 m up`, slerped at 8/s.
- Speed feel (physics neutral): `speedFeel = smooth(clamp01(kmh/100))` at rate 3; adds 2.5 m distance and 7° FOV at 100 km/h. Off when aiming / scoped.
- Never below terrain: camera y ≥ ground + 0.6 m.
- Shake on truck damage: amplitude 0.6, decays 3/s, offset = random_in_sphere · shake² · amplitude.

Godot notes (derived from the mirror X → −X between the engines: a rotation about Y flips sign, a rotation about X does not):
- Work in Godot space: `yaw_g` = the truck's `rotation.y` at start (equals −Unity yaw). Camera offset = `Basis(Vector3.UP, yaw_g) * Basis(Vector3.RIGHT, deg_to_rad(pitch)) * Vector3(0, 0, -dist)`; with pitch 23° this puts the camera above and behind (on the truck's −Z side, the bed).
- Mouse right in Unity adds to yaw (view turns right, clockwise from above). In Godot, turning right is a **negative** change of `yaw_g`: `yaw_g -= dx * k`.
- Tests: "at start the camera is behind the bed, looking at the cab"; "mouse right → the view turns right"; "mouse up → camera goes lower (pitch decreases) unless inverted" (Unity: `pitch += -dy·k`, i.e. moving the mouse up lowers pitch... check `dir` in `CameraFollow.Update`: non-inverted dir = −1).
- `Camera3D.look_at` (−Z toward the target) is correct for cameras.

## 3. Manual aim view (T)
- Pivot 2.4 m above the truck origin, distance 3.5 (1.5..12), pitch may go down to −35°, separate sensitivity / invert.
- Looks along the orbit direction itself (the screen centre is the crosshair), not at the truck.
- RMB toggles a scope: distance 0.05 (first person above the cab), FOV 22° (8..40 by wheel), mouse slower by FOV ratio.
- Aim point: ray from the camera through the screen centre to the ground, snapped to an ant within 3 m or to an anthill dome; manual reach 700 m. See `Docs/Design/MANUAL_FIRE.md`, `TruckWeapons.cs`, `WeaponController.cs`.

## 4. Garage orbit
In the hangar the camera circles the truck: pivot truck + 2.1 m, yaw/pitch by drag (0.35°/px, pitch −5..85), distance 3.5..16, kept inside the hall bounds shrunk by (1.2, 1.6, 1.2). `GarageView.cs`.
