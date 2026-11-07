# Field raids

**Status:** built 2026-11-08, compiles offline, not play-tested. Standard / Very easy only (Hardcore keeps the old timers).

**Why:** session_20261107_222743 (43 min, died): 84% of the time and 96% of the kills were far from the base, director pressure was ~0.9 the whole run, yet kills/min stayed ~16. Raids only leave hills within `DirRaidRange` (1200 m) and march at the base, so a truck hunting far out met only hill guards and hunters.

## Where
`Assets/Scripts/Game/Ants/AnthillSystem.FieldRaids.cs` (`UpdateFieldRaids`, called after `UpdateHunters`); tuning in `AnthillSettings` header "Field raids".

## How
While the truck is >= 450 m from the base (and not in grace / director relax): every `fieldInterval` s (90 -> 35 over 40 min) a pack of soldiers appears 150-230 m ahead of the truck on free ground, walks at it. Size 12 -> 70 over 40 min, x(1 + 0.5 x truck rating), clipped to the director's `BudgetRoom` (min 6). Soldiers are taken from the nearest ordinary hill within 1000 m that has spare soldiers; none -> no pack (killing hills thins the ambushes). Logged as `field` events.

| Decision | Choice |
|---|---|
| Target late-game kill rate | ~3x the 16 kills/min measured (user: "make it hard") |
| Very easy | on (user said no to turning it off) |
| F1 balance tab | not added; tune via the AnthillSettings asset |

## Known gaps
Packs walk at raidSpeed (~3 m/s) to where the truck was; a fast truck outruns them, so they bite mostly when it stops or turns. No save field (packs are plain raids). Check on the test polygon, then a real run with the session log (`field`, `hurt`).

## Implementation log
- 2026-11-08: written.
