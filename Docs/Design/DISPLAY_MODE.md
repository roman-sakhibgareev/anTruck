# Display mode and resolution

**Status:** built, compiles, standalone build made (v0.1.2). Not run on a 2560x1440 or 1920x1080 monitor yet.

## Where the code is
- `Assets/Scripts/Game/ScreenSetup.cs` - first-launch default, resolution list/cycle, fullscreen toggle.
- `Assets/Scripts/Game/UI/MenuUI.cs` - Settings rows "Полный экран" and "Разрешение экрана" (`resolutionLabel`); row pitch 58 -> 54 to fit.

## Decisions and deviations
| Decision | Why |
|---|---|
| First launch (PlayerPrefs `screen.init` unset) sets borderless fullscreen at the monitor's native resolution | Players got a 1024x768 window with no way to change it. After that Unity stores the player's choice itself. |
| Resolution row is a dropdown: button opens a list (largest first) above the row, built in `MenuUI.ResolutionDropdown` from `Screen.resolutions` (deduped, min 1024x576) | Requested; no dropdown widget exists in SovietUI so it is hand-built from panel + buttons. |
| Fullscreen off -> windowed at most 1920x1080 | Avoids a window larger than the screen. |
| Version bumped to 0.1.2 via `PlayerSettings.bundleVersion` through the editor | Editing `ProjectSettings.asset` on disk while the editor is open is overwritten by the editor. |

## Known gaps
- Not tested on real monitors; UI scale / layout at 1920x1080 vs 2560x1440 not checked.
- Existing saved Unity screen prefs on a machine that already ran an older build are not reset except via `screen.init` (unset there too, so they get the new default once).

- Dropdown list layout was not seen on screen (the editor capture did not show the settings page); compiled and built only. 11-12 entries should fit above the row.

- Dropdown scrolls (6 rows visible, mouse wheel); list is filtered to the monitor aspect ratio (`Display.main.system*`, tolerance 0.02) plus the current size. Scroll and filter not seen working.

- Windows reports only 2-3 modes per monitor, so `ScreenSetup.Resolutions()` also generates standard heights (576..2160) at the native aspect, up to native height. `Screen.SetResolution` applies a frame later: `MenuUI.RefreshScreenLater` refreshes labels for 4 frames. Not seen on a real monitor.

## Process notes
- Set the version through the editor (`PlayerSettings.bundleVersion`), not by editing the asset file.

## Implementation log
- 2026-10-11: added ScreenSetup, resolution row, fullscreen default; v0.1.2 build.
- 2026-10-11: resolution row turned into a dropdown list.
- 2026-10-11: dropdown height limited with scroll; resolutions filtered to native aspect.
- 2026-10-11: generated standard resolutions (monitor listed only 2); label refresh after SetResolution.
