# Journal and task tracker

**Status:** built 2026-11-04; compiles offline; not seen in the editor, UiAudit not run.

## Where the code is
- `Towns/TownSystem.Journal.cs`: `ActiveTasks` (accepted HQ missions + automatically accepted survivor signals; rescues do not consume HQ contract slots), `ToggleTaskHidden`, finished/failed log (`TownJournalSave`, max 40, saved in `TownSave.journal`).
- `UI/TaskTrackerHud.cs`: HUD text under the ammo plate, top right, 4 Hz. Hidden tasks are skipped.
- `UI/JournalPanel.cs`: key L or pause menu "Журнал (L)". Left: active tasks (opening quest as a text-only row; missions with a "скрыть с HUD / показать на HUD" button). Right: finished / failed, newest first. Pauses the game (PauseReason.Cards); Esc / L close.
- Death screen: "Новая игра…" button -> `MenuUI.ConfirmNewGame` -> confirm dialog -> `NewGame(currentSlot, difficulty)` (replaces the slot's save).

## Decisions
| Decision | Why |
|---|---|
| Hide flag is per mission, saved | survives save/load; the unaccepted survivor signal can be hidden too |
| Opening quest not in the tracker | it has its own HUD board (J) |
| Only accepted missions are logged | offers that expire unseen are noise |

## Known gaps
- Active tasks and offered contracts show distance and compass direction from the truck. Rescue targets use the exact pickup point, then the base once aboard.
- Journal lists each rescue once as accepted; restored legacy rescue offers migrate to accepted.

## Implementation log
- 2026-11-04: first version.
