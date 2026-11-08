# Manual fire (T)

**Status:** built and compiles; not yet play-tested in the editor (see Known gaps).

Truck weapons normally pick targets themselves. **T** switches them to manual: they aim at the
camera crosshair (screen centre) and fire while the left mouse button is held. T again returns to auto.

## Where the code is
- `Assets/Scripts/Game/Weapons/WeaponController.cs` — `manual` branch in `Update`, `ManualAimPoint`, `TriggerHeld`.
- `Assets/Scripts/Game/Weapons/TruckWeapons.cs` — static `ManualAim` flag (PlayerPrefs `weapons.manualAim`).
- `Assets/Scripts/Game/LocalTruckInput.cs` — the T key.
- `Assets/Scripts/Game/GameUI.cs` — crosshair "+", "РУЧНОЙ ОГОНЬ" label, help line.

## Decisions and deviations
| Choice | Why |
|---|---|
| Aim at the screen centre, not the cursor | The cursor is locked for mouse-look during play (`CameraFollow`), so the crosshair is the only pointer. |
| Aim point = where the camera ray meets the ground (march 1 m + bisect on `AntManager.GroundHeight`) | Ants have no physics colliders; the terrain height function is what the sim uses. |
| Snap to an ant within 3 m of that ground point (led by its velocity), or to an anthill dome if the point is inside its radius | Hitting a moving ant from a raw ground point would be very fiddly; the weapon still has to turn and be inside the spread cone to fire. |
| Fire only while `Cursor.lockState == Locked` | Same condition as the camera's mouse control, so clicking in menus/garage/pause/level-up/debug overlay never shoots. |
| Applies to `truckWeapon` controllers only | Base towers stay automatic. |
| Manual mode ignores `CanEngage`/range for aiming | The barrel clamps itself to the elevation limits; projectiles already die at range. |
| Flag is saved in PlayerPrefs | The choice survives restarts. Not part of the save slot. |
| Manual mode changes the camera (`CameraFollow`): orbit pivot 2.4 m above the truck, view direction = orbit direction, pitch floor -35° instead of 5° | The normal camera looks down at the truck, so the crosshair could only ever hit the ground near it. Now the player can aim at the horizon and above. |
| Vertical mouse inversion setting (`GameSettings.InvertVertical`, default ON, row in Settings) | Requested: the old direction (mouse up = look up) is the "off" state. Default flipped for everyone, including existing installs. |
| Manual camera has its own invert (`InvertVerticalManual`, default OFF = mouse up looks up) and its own sensitivity (`MouseSensitivityManual`); the orbit ones keep their names and defaults | The orbit camera direction felt right, the aim view felt backwards with the same flag: they are different cameras. Four rows in Settings (two steppers, two toggles) and the layout was re-spaced. |
| Camera position is clamped to terrain height + 0.6 m, in both modes (`CameraFollow.minHeightAboveGround`) | The aim view with negative pitch swung the camera under the ground. Only the position is lifted; the view direction is untouched, so the crosshair still aims where the player points. |
| Aim camera sits closer (default 3.5 m, range 1.5–12) and zoom is remembered per camera (PlayerPrefs `cam.distanceOrbit` / `cam.distanceManual`, saved on scroll) | Orbit and aim views want very different distances; the wheel changes whichever camera is active. |
| Scope = right mouse button toggles it while in manual mode (`CameraFollow.Scoped`): camera 5 cm behind the pivot above the cab, FOV 22° (wheel 8–40°, not remembered), mouse sensitivity scaled by FOV/base FOV | A true first-person scope needs no new weapon code: `ManualAimPoint` already uses the screen-centre ray. Leaving manual mode, opening a menu/pause/garage, or losing focus drops the scope. |
| Orbit "follow" auto-swing is off in manual mode | It would drag the aim away from where the player points. |
| Which weapons go manual is chosen per mount in a small panel at the top right of the pause menu (`MenuUI.RefreshManualPanel`, `TruckWeapons.IsManualMount`, PlayerPrefs `weapons.manualMount<i>`, default all manual) | Requested. Mounts left on "авто" keep auto-targeting while the others follow the crosshair. Keyed by mount index, not weapon, so it holds when a weapon is swapped. The panel is rebuilt each time the pause menu opens. |
| Key T | Free; F/E/R/M/Space/WASD are taken. |

## Known gaps
- Not play-tested: aim feel, the 3 m snap radius, and whether projectiles hit ants when aimed at the ground are unchecked.
- Aiming at the sky just follows the ray (barrel clamps to max elevation).
- Several mounts all aim at the same point (parallax between mounts is not compensated).
- Camera change in manual mode untested: pivot height / pitch floor / the swing when toggling are guesses.
- Scope has no overlay (plain crosshair); the cab/weapon may clip into the view at 5 cm from the pivot; untested.
- Per-mount panel untested; the garage only offers mount 1 today, so only one row shows in practice. If every mount is "авто", T only changes the camera.
- No gamepad support; no rebind UI.

## Process notes
- No scene rebuild needed (code and runtime-built HUD only).

## Implementation log
- 2026-10-09: per-mount manual switches in the pause menu (top right).
- 2026-10-28: manual fire no longer waits for the barrel to line up with the crosshair (`error <= FireTolerance` gate removed): the trigger always fires and shots go along the barrel's current direction while it slews. Untested in Play Mode.
- 2026-10-28: aim camera now sits on top of the turret: pivot = centre of the truck's own mounts (`CameraFollow.ManualPivot`, trailer guns excluded) + 0.7 m, default back-offset 0 (wheel can still pull it back to 12 m); remembered zoom key renamed `cam.distanceManualTurret` so the old 3.5 m value is dropped. Supersedes the "pivot 2.4 m above the truck / 3.5 m" row above. Untested in Play Mode.
- 2026-10-09: aim camera zoom closer + remembered zoom per camera, scope on RMB.
- 2026-10-09: separate manual camera invert + sensitivity, camera kept above terrain.
- 2026-10-09: manual-mode camera + vertical invert option (Settings).
- 2026-10-09: added manual-fire toggle (T), crosshair HUD, doc.
- 2026-10-28: manual-fire flag for trailer guns is keyed per trailer (weapons.manualTrailer<N>) and read through WeaponController.ownerWeapons; F4 cycles slow motion x1/x2/x5/x10 (multiplies F2 speed). Untested in Play Mode.
- 2026-10-28: per-gun mode defaults to auto; pause panel button shows the gun's current mode (АВТО / РУЧНОЙ).
- 2026-10-30: T now takes every truck gun, including ones set to manual in the pause menu. The menu switch only stops auto-fire for that gun (`WeaponController`: a manual-mounted gun holds fire only while T is off). Previously, a gun on auto ignored T. Compiled, not play-tested.
- 2026-11-08: in manual mode digits 1-9 pick one mount (`TruckWeapons.ManualMount`, index N-1; only that gun fires on LMB, the rest still aim); same digit again = all; T toggle resets it. 0 is not used (x2 game speed). Ctrl+digits stay the auto-target modes. HUD hint and pause Help updated. Trailer mounts follow the mount order after the truck's. Not play-tested.
