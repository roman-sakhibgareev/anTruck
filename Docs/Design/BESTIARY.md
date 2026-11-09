# Bestiary

Status: implemented, compiled, main-menu page checked with UiAudit and a screenshot; discovery not yet play-tested in a real run.

Main menu and pause menu both have a "Бестиарий" button. Four tabs (Муравьи / Свойства / Эволюция / Муравейники), only entries the player has met.

Code: `UI/Bestiary.cs` (discovery flags + `BestiaryTracker` scan, twice a second), `UI/BestiaryScreen.cs` (page), hooks in `UI/MenuUI.cs` (buttons, Esc, pause close).

## Decisions
| Topic | Decision |
|---|---|
| Storage | PlayerPrefs (`bestiary.*` bit masks), one profile for all save slots, so the main menu needs no slot. Not in the save file. `Bestiary.Reset()` clears it. |
| "Met" | A living non-dummy ant within 120 m of the camera (300 m for queen and giants); a hill within ~260 m + 10 m per level. Seen evolution tier = highest `ant.tier` seen. |
| Evolution tab | Only tiers up to the highest one seen (green only until a blue ant is seen), values read live from `Evolution` arrays. |
| Hills | Levels seen (stats from `AnthillSettings.GetLevel`), mega hives by variant. Ruins do not count. |
| Texts | Ant descriptions are hardcoded in `BestiaryScreen.AntInfo` (index = `AntRoleType`); affix texts come from `Elites.Title/Hint`. New ant type: add a line there. |

## Known gaps
- Descriptions are short and not checked against every ant behaviour; no pictures yet.
- Mega hive names are "вид N".

## Implementation log
- 2026-11-09: created.
