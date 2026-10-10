# Display mode and resolution

**Status:** built, compiles, standalone build made (v0.1.2). Not run on a 2560x1440 or 1920x1080 monitor yet.

## Where the code is
- `Assets/Scripts/Game/ScreenSetup.cs` - first-launch default, resolution list/cycle, fullscreen toggle.
- `Assets/Scripts/Game/UI/MenuUI.cs` - Settings rows "Полный экран" and "Разрешение экрана" (`resolutionLabel`); row pitch 58 -> 54 to fit.

## Decisions and deviations
| Decision | Why |
|---|---|
| First launch (PlayerPrefs `screen.init` unset) sets borderless fullscreen at the monitor's native resolution | Players got a 1024x768 window with no way to change it. After that Unity stores the player's choice itself. |
| Resolution row cycles through `Screen.resolutions` (deduped, min 1024x576) on click | Matches the existing toggle-row UI; no dropdown widget exists. |
| Fullscreen off -> windowed at most 1920x1080 | Avoids a window larger than the screen. |
| Version bumped to 0.1.2 via `PlayerSettings.bundleVersion` through the editor | Editing `ProjectSettings.asset` on disk while the editor is open is overwritten by the editor. |

## Known gaps
- Not tested on real monitors; UI scale / layout at 1920x1080 vs 2560x1440 not checked.
- Existing saved Unity screen prefs on a machine that already ran an older build are not reset except via `screen.init` (unset there too, so they get the new default once).

## Process notes
- Set the version through the editor (`PlayerSettings.bundleVersion`), not by editing the asset file.

## Implementation log
- 2026-10-11: added ScreenSetup, resolution row, fullscreen default; v0.1.2 build.
