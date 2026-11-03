# Debug menu (F1 overlay)

**Status:** tabs, reset button, 3 preset slots and reset-on-new-game written; compile/play-test result in the log below.

## Where the code is
- `Assets/Scripts/Game/Ants/DebugOverlay.cs` — F1 panel. `Group("name")` starts a tab; every `AddButton/AddToggle/AddStepper` after it goes under it. Add an option = one line under the right `Group`.
- `Assets/Scripts/Game/DebugPresets.cs` — what counts as a "debug setting", reset to defaults, 3 slots (PlayerPrefs `debug.preset.1..3`, JSON).
- `Assets/Scripts/Game/GameManager.cs` `StartGame` — new-game branch calls `DebugPresets.ResetToDefaults()`.
- Tabs: Настройки (toggles, tuning, reset, slots, game save/load), Грузовик, Муравьи, Муравейники, База, Мир.

## Decisions and deviations
| Decision | Why |
|---|---|
| Presets cover only toggles/tuning (DebugOptions bools, NightMods, ForageSplit, forcedTier, Blood settings, AnthillSettings materializeRadius/maxMaterializedAnts) | One-shot actions have no state; Kills is save state; Sfx volume is a user setting |
| Defaults are hard-coded in `DebugPresets.MakeDefaults` (toggles off; ForageSplit 3, Blood x1, decals 12000, tier -1, radius 280, max ants 800) | First plan was capturing live values at start, but a play test showed stale tweaks (domain reload off, asset edits persist) became the "defaults" |
| Reset only on new game, not Continue/Load | Continue should keep the tester's setup |
| Slots in PlayerPrefs, not the game save | Debug setups are per machine and must survive new games |
| Tab bar shows one group at a time, 4 columns each | The single 85-button wall was hard to scan and to extend |

## Known gaps
- `AnthillSettings` steppers edit the asset itself (Editor), so tweaks stay in the asset until reset; if its base values are retuned, update `MakeDefaults`.
- If a new static debug setting is added, it must also be added to `DebugPresets.Values/Capture/Apply`.

## Process notes
- No scene rebuild needed (overlay is built at runtime).

## Implementation log
- 2026-10-10: tabs + reset + 3 slots + reset on new game.
- 2026-11-03: tab «Интерфейс» (UI audit now / at 0.6-0.8-1.2, 3 s delay to open the screen) and key F7 (audit what is on screen): `UiAudit`, rules in UI_STYLE.md.
