# Base upgrades screen redesign (garage "База")

**Status:** Rewritten 2026-11-12, compiles offline (Roslyn), NOT viewed in the editor. UiAudit (F7) not run yet.

## Where the code is
- `UI/BaseWindow.cs` — frame: header, group/page tabs, scroll list, detail strip, preview bar (unchanged logic), `Signature`/`Rebuild`.
- `UI/BaseWindow.Cards.cs` — card builder: `Card` (icon plate, title, state badge), `Line`, `Pips`, `Fill`, `Look`, `Buy`, `Pair`; `BaseHover` (hover/click -> detail strip).
- `UI/BaseWindow.Pages.cs` — content of every page; all purchases still call the same `WorldActions.Try*`.
- `UI/BaseIcons.cs` — 21 procedural 48x48 glyphs (no assets).
- `UI/BaseView.cs` untouched: spots still address the old page numbers (0..8); page 9 is the new overview.

## Structure
| Group | Pages |
|---|---|
| Обзор | Обзор (new): summary card (defence/development bars, repair-all), one row per upgrade with tier pips and "Открыть" |
| Оборона | Башни (gun + ammo per tower), Стены (wall tier, hangar, rings, spikes), Мины |
| Службы | Ремонт, Свет, Окраска |
| Штаб | Обнаружение (radar, cameras), Снабжение (giga magnet), Командный центр, Ракеты, Пуск |
| Посёлки | Заставы (+ survivors), Задания |

Header shows storage bio and the overall defence level. Card = icon plate tinted by state, title, badge (ДОСТУПНО / НЕ ХВАТАЕТ БИО / куплено / ЗАКРЫТО + reason), 1-2 short lines, tier pips or fill bar, buttons with the price always inside (red if short). The bottom strip shows the long text of the hovered card; click pins it. Sizes only from `SovietUI.Size`.

## Decisions / deviations
| Item | Decision |
|---|---|
| Tab numbers | Kept as page ids so `BaseView` and `SelectPlace` work unchanged |
| "Defence level" | Steps bought of walls, hangar, rings, spikes, mines over their maximum (tower guns not counted: no tier concept) |
| "Починить всё" | New convenience: runs the existing per-kind repair/rebuild calls for all four kinds |
| Radar text | Tier 2 now says it surveys the whole map by itself every 10 min (no L key) |
| Two-button cards | Stacked single-line buttons (`Pair`) to leave room for text |

## Known gaps
- Not run in the editor: card heights (124 px) assume at most two lines per `Line`; long Russian strings may need `Fit` tuning.
- Magnet / command pages still rebuild each second while a cooldown ticks (as before).

## Implementation log
- 2026-11-12: redesign (groups, overview page, cards with icons/badges/pips, detail strip, Size-scale fonts).
