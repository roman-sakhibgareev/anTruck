# Find the GAZ-53 quest

**Status:** built, compiles; data path checked in Play Mode (scratch slot: task line + marker position). HUD look and map marker not eyeballed.

## What it does
From the first minute the tracker (HUD), journal (L) and map show "Найти ГАЗ-53" with distance + compass to the hidden truck and a pulsing cyan ring/star on the minimap and full map. Once the truck is found (tarp lifted) the line says to tow it to the base; the quest disappears when the truck is unlocked at the base.

## Where
`Quests/FindTruckQuest.cs` (state derived, nothing saved); task line added in `TownSystem.ActiveTasks` (mission id -2); hide toggle in `TownSystem.ToggleTaskHidden` (session only); `TaskLine.timeLeft < 0` = no timer (tracker + journal); marker in `MinimapUI`.

## Decisions
| Decision | Why |
|---|---|
| Exact truck position shown | user asked to show the location |
| Done when unlocked, not when revealed | reveal state is not saved; unlock is, so no new save field |
| No reward | not asked; the truck is the reward |

## Implementation log
- 2026-11-04: quest added.
- 2026-11-04: the whole task tracker (HQ missions + this quest) moved from the top right to the left, under the opening quest board; all quests live on the left.
- 2026-11-04: tracker restyled like the opening quest board (28 pt amber heading font "ЗАДАНИЕ: ...", 18 pt muted body detail, up to 4 slots); map marker is a new truck-silhouette icon (`MapIcon.Truck`) in a cyan ring.
