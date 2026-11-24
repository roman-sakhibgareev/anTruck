# Garage UI redesign
**Status:** built 2026-11-09, compiles, checked in Play Mode once (weapons page); other pages and UiAudit leftovers not walked through.

## Where
`Assets/Scripts/Game/UI/GarageView.cs` (`BuildTabs`, `UpdateTabs`, `UpdateLives`, `Groups`), `TruckHealth.Breaths`, HP bar text in `GameUI`.

## Decisions
| What | Why |
|---|---|
| Left place list removed; one right panel holds group tabs (ТЕХНИКА / ОРУЖИЕ / ЗАЩИТА И УМЕНИЯ), place chips, mount chips (Кр.1.., Пр.1..), title, list, details, buy | one column, no eye travel between two lists; the truck stays visible on the left |
| Armor and equipment pages got section headers (armor / dozer; magnet / second breath / night vision / optics) | lists were one undifferentiated run |
| Base button: big amber plate bottom-left | was a small top-bar button |
| "Второе дыхание: left / max" button in the top bar (opens Оснащение); HUD HP bar shows "Дыхание xN" | player had no indication of extra lives; count = bought charges + level-25 card charge |

## Known gaps
UiAudit still reports old garage findings (hotspot labels, option rows); only the top-bar uneven buttons were fixed. Place chips show no current-item subtitle.

## Implementation log
- 2026-11-09: first version.

- 2026-11-16: Moved 132 unchanged lines of passport/engine presentation to GarageView.Engine.cs; main script/meta, serialized fields, preview state and purchases remain in GarageView.cs. This partial depends on the existing Truck, sb, previewing and beforePerf view state. Structural validation is recorded in ARCHITECTURE_MAINTENANCE.md.
