# Stats screen

**Status:** Built and compiled (2026-10-17). Counters hook into kill/death/pickup events and persist in the save; the screen itself has not been opened or looked at in play.

## What it shows
Lifetime totals of the current save (they survive truck deaths, reset on a new game): time in game, deaths, best run length, highest level, distance driven, biomass collected, XP collected, queens killed, total ants killed and kills per ant type (only types with at least one kill).

Opened from the pause menu ("Статистика", live numbers of the running game) and from the main menu (reads the slot Continue would load, so it is greyed out without a save).

## Where the code is
- `Core/GameState.cs` — `WorldStats` (already saved as `SaveData.stats`) got `deaths`, `killsByRole[]`, `distanceM`, `bioCollected`, `xpCollected`, `bestLevel`, `longestLife`, helpers `AddKill` / `KillsOf`.
- `GameManager.cs` — `OnAntKilled` (per-type kill), `OnTruckDied` (deaths, longest life, best level), `TrackDistance()` in `Update`.
- `Economy/BiomassSystem.cs` — `Track()` adds collected bio/XP of the local truck.
- `UI/MenuUI.cs` — `BuildStatsScreen`, `ShowStats`, `ShowStatsFromSave`; Esc closes it (`CloseTopScreen`); pause/main menu button columns re-spaced to fit the extra button.

## Decisions and deviations
| Decision | Why |
|---|---|
| Counters live in `WorldStats`, not a new save block | It is already saved, survives deaths, resets on new game, and old saves load with zeros (JsonUtility keeps field initialisers for missing fields). No save version bump. |
| Playtime = `GameTime` (already saved) | No second clock; it only advances while the game runs unpaused. |
| Distance: per-frame position delta of the living local truck, steps ≥ 60 m ignored | Respawn / flip / load teleports must not count. At very high timescale real driving above ~60 m per frame is lost (test-only). |
| Kills by type use `ant.Role` from `OnAntKilled`; ants that burst on a truck (`suicide`) and despawns are not counted | Same rule as the existing `antsKilled`. Kills made by towers count too (not only the truck's). |
| Bio counted as what the cargo actually accepted; XP as the raw pickup amount (before the XP-gain card bonus) | Overflow bio stays on the ground. |
| Existing saves: totals start at zero from the first load; `antsKilled`/`queensKilled` keep their old values, so the per-type list may sum to less than the total | Nothing to reconstruct from. |
| Main menu button exists, but it loads the save file each click | Cheap (one JSON); avoids a second cache. |

## Known gaps
- Screen layout/fit never viewed (two 520 px text columns, 28 pt; long kill lists with all 12 roles should still fit 560 px).
- Not tested: deaths increment, save/load round trip of the new fields, old-save load, main menu variant.
- Debug dummy trucks (PlayerId 0) are ignored for deaths.
- No per-weapon or per-run history; "best run" is the longest lifetime of one truck.

## Process notes
- No scene rebuild needed (UI is built in code).
- Pause menu buttons are now 64 px high at 70 px spacing; main menu column spacing 90 px.

## Implementation log
- 2026-10-17: first version (counters, pause + main menu screen).
- 2026-11-08: added a "Игровой день" row (`DayNightCycle.DayAt(gameTime)`).
- 2026-11-09: the HUD stats panel (I key, both short and full modes) now shows the in-game day ("День N", `DayNightCycle.DayAt`) on the clock line; short mode is one line taller (128).
