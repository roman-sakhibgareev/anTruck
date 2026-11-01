# Garage: slowed world time and list scrollbar

**Status:** built and checked in Play Mode (time scale, pause, close, death); scrollbar drawn and wheel-synced, mouse dragging of the handle NOT tested (no way to inject a mouse press from the editor CLI).

## What it does
1. While the garage is open the world runs at 0.2x (`Time.timeScale`), instead of full speed. Ants, towers and the base keep moving, slowly.
2. The garage option list (`GarageView`, 9 rows) has a visible scrollbar on its right edge when it has more options than rows. The header count ("5–13/19 ↕") stays.

## Where the code is
- `GameManager.cs`: `GarageTimeFactor` (0.2), `WantedTimeScale()` = `IsPaused ? 0 : TimeSpeed * (garage open ? 0.2 : 1)`, `ApplyTimeScale()`; `SetDrivingEnabled` (called by `GarageUI.Open/Close`) re-applies it; `Update()` re-syncs `Time.timeScale` every frame and closes the garage if the truck died or the base fell.
- `GarageView.cs`: `scrollTrack` / `scrollHandle`, `UpdateScrollbar()` (from `RebuildOptions`), `HandleScrollbar()` (press on the track starts a drag; a press off the handle centres it there), rows shortened on the right (-10 -> -34) to make room.
- `DebugOptions.cs`: speed readout now `x0.2` instead of `x0`.

## Decisions and deviations
| Choice | Why |
|---|---|
| Single formula `WantedTimeScale()` used by pause, F2 speed and the garage | Pause wins (0), F2 debug speed multiplies (x5 in the garage = 1.0), nothing can leave the scale stuck |
| Per-frame re-sync in `GameManager.Update` | Any close path (E, Esc, exit button, death, defeat, truck leaving the hangar) restores the scale within a frame |
| Garage is closed by `GameManager.Update` when the truck is dead / defeated | A dead truck cannot buy anyway; keeps the scale honest |
| No change to UI/camera code | The garage camera (`CameraFollow.GarageOrbit`), the hotspot pulse and the input system already use unscaled time; the garage UI has no `deltaTime` animation |
| `QuitToMenu`, `ReloadFromSave`, `RestartAfterDefeat` still set 1 before the scene reload | New scene starts paused (Menu) and the garage view is rebuilt closed, so it cannot start slowed |
| Scrollbar is a hand-rolled track + flat amber handle, not a `ScrollRect` | The list is 9 pooled rows re-bound by `listScroll`, not a content rect; a custom bar reuses that index |
| Only one list in the garage scrolls | Every place (weapons, platform, wheels, armor, cargo, fuel, chassis, ammo) reuses the same 9 rows, so all of them get the bar. The base window and the level-up cards panel do not scroll |

## Known gaps
- Mouse drag of the handle (and clicking the track) is untested; wheel scrolling and the handle position were checked by setting `listScroll`.
- Physics runs at 0.2x too (`fixedDeltaTime` scales): a truck driving/sliding in the garage would be slow, but driving is disabled there.
- Anything on unscaled time in gameplay (not in the garage UI) keeps full speed.
- Not tried: loading a save and going to the menu while the garage is open (both reload the scene with scale 1; the Esc path closes the garage first).

## Process notes
- No scene rebuild.
- Test saves: a debug `NewGame(1)` was used, so `save_slot1.json` in the persistent folder is a test world; the earlier game is `save_slot1.json.after-stop-ruined-towns`.

## Implementation log
- 2026-10-17: slowed garage time (0.2x), list scrollbar.
- 2026-11-01: garage now pauses the world (`GarageTimeFactor = 0`); hangar sun fade on unscaled time; hangar servicing waits while the menu is open.
