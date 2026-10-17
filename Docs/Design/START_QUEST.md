# Opening quest (start quest)

**Status:** BUILT, compiles, Play Mode tested (see Verified). Reward balance is a first guess.

## Game concept (target)
> **The opening quest keeps the player entertained while the real threat grows in the distance.**
> At game start the map is almost empty (1-3 hills in the red ring, a few towns further out, see ANT_RINGS.md). The anger timeline (time + kills) slowly wakes the orange and blue bands. The player needs something to do in those first minutes besides waiting: the quest gives clear, small goals close to the base (hit the nearest hill, break up a few raid and forager squads) and pays enough XP/bio to start the upgrade cards and the garage. By the time it is done, the outer bands are waking and the player has a truck that can face them.

There is no README or Docs/Design index in the repo; this section is the project's "Game concept" note for now. Linked from [ANT_RINGS.md](ANT_RINGS.md).

## The quest
Given at the start of every **new** game (`GameManager.StartGame`, new-game branch, after `anthills.Initialize` and `FogOfWar.Reset`). Title on the HUD: "ЗАДАНИЕ: РАСЧИСТИТЬ ПОДСТУПЫ".

| Objective | Rule |
|---|---|
| Destroy the nearest anthill | Nearest living, non-abomination hill to `AnthillSystem.BaseCenter` at game start (that is one of the `startRedHills` 1-3 red-ring hills). Done on `AnthillSystem.AnthillDestroyed` for that hill id (also if its ruins are gone / it vanished: `Poll`) |
| Kill 2 "capture squads" | A **Raid** (`Raid`, not a lone `hunter`) whose last ant dies. The game has no group called "capture squad"; raids are the ones that march on the base to take it |
| Kill 2 gatherer squads | A **Forager** column (workers carrying supplies + escort) whose last ant dies |

A squad counts when its `Population` reaches 0 through a kill (`AntManager.GroupWiped`, raised in `AntManager.Kill`), by any killer (truck guns, ramming, base towers: towers defend the player's base, so they count). A squad that is despawned or merged does not count. Squads of any size count, so a 1-ant leftover raid is a "squad" (known gap).

**Map hint:** at the start `FogOfWar.RevealDisc(hill, 380 m)` reveals the hill's surroundings (the big map and the minimap), and `MinimapUI` draws a pulsing amber ring + star on it until the hill is down (ignores the fog like the base marker). The HUD text names the compass direction from the base (north = +Z, the map's "С") and the live distance to the target.

**Reward** (on the last objective, `Experience.Add` + `BaseController.Storage`): `RewardXp = 30`, `RewardBio = 120`. Numbers: ant XP orb = role xp x `xpDropMultiplier` 2 (worker 2, soldier 6, queen 120); bio orb = role biomass x 4 (worker 4, soldier 8, queen 160). XP to next level = 2 + 0.7*(L-1)^1.3 (level 1: 2, 5: ~8, 10: ~14), so cumulative XP to level 8 is ~37: 30 XP gives about 7 levels from a fresh start (a first 150 XP version gave level 15, far too much: correction after the test). A queen kill alone drops 120 XP. 120 bio ~ one cheap part. Both are before the XP-gain card multiplier (Experience.Add applies it).

**HUD:** `StartQuestHud` (top left under the kill-streak block, SovietUI panel): title, one "where" line, checklist `[ ]` / `[x]` with counts, reward line. After completion it shows "ЗАДАНИЕ ВЫПОЛНЕНО", stays 8 s and fades over 2 s. A save loaded with a completed quest shows nothing. A toast announces each squad / the hill; the final toast shows the reward.

**Save:** `SaveData.quest` (`StartQuestSave`: targetId, targetPos, hillDone, capture, gather, completed). `null` in old saves (and in new-game saves made before this build): `StartQuest.Restore(null)` leaves no quest, so old saves never get one, only `NewGame` does. Continue / Load / pause-menu load all go through `ApplySave`.

## Where the code is
- `Quests/StartQuest.cs` (new): static state, `Begin`, `Restore`, `Capture`, `OnHillDestroyed`, `OnGroupWiped`, reward, `DebugAdvance(step)`, `Report()`.
- `UI/StartQuestHud.cs` (new): the panel. Two lines in `GameUI.cs` (field/build/update).
- `AntManager.cs`: event `GroupWiped` + one line in `Kill`.
- `Ants/FogOfWar.cs`: `RevealDisc`. `Ants/MinimapUI.cs`: quest marker block. `Save/SaveData.cs`: `quest`.
- `GameManager.cs`: subscribe `GroupWiped`, `StartQuest.Begin` / `Restore` / `Capture`, `OnAnthillDestroyed` hook.

## Decisions and deviations
| Decision | Why |
|---|---|
| "Capture squads" = Raid, "gatherers" = Forager | no other group is called a capture squad in code or docs; Expedition (young queen founding a hill) was the other candidate but it is rare early and is a queen, not a squad |
| Count wiped groups by `Population <= 0` in `AntManager.Kill` | AntKilled fires after `ant.group` is nulled, so the group is not reachable from it |
| Any killer counts (towers too) | early on the base towers kill most raiders; excluding them would stall the quest |
| Hill must be the nearest at game start, id stored | survives save/load; the hill may be rebuilt as ruins, `Poll` finishes the objective |
| Quest only on new games | old saves have no `quest` field; a retrofit mid-game would contradict "opening" quest |
| Reward paid straight to XP and base storage (no orb) | simple, cannot be missed; bio goes to the base storage (what parts cost) |
| No autosave on completion | saving inside the AnthillDestroyed / AntKilled call stack would capture a half-updated world; the next autosave stores it |
| Quest panel under the streak block, own files | other sessions edit the HUD; footprint in shared files is a few lines |

## Known gaps
- Reward numbers untuned; a 1-ant squad counts.
- If the nearest hill is killed by a raid-ruin chain or hill-vs-hill logic it still completes the objective (by design).
- Panel placement checked in one capture at 1920x1080-ish game view only; overlap with streak block (shown only while a streak runs, ends at y=-334 vs panel at -350) not stress-tested.
- Not translated / no Help page entry: the quest has no key bindings.

## Process notes
No scene rebuild needed (HUD is built in code). New files: `Quests/StartQuest.cs`, `UI/StartQuestHud.cs` (+ .meta).

## Verified (Play Mode, 2026-10-17)
- New game: quest starts, nearest hill chosen (id, position), fog disc revealed (1.4% explored), HUD panel renders with checklist and reward; big map (M) shows the revealed disc with the amber ring + star on the hill.
- Hill killed through `Anthill.Kill`: objective ticks. Squads: `GroupWiped` fired by reflection with fresh `Raid` / `Forager` objects (the real `AntManager.Kill` trigger line was not exercised by killing real squads). Count 1/2 + 1/2, then 2/2 + 2/2: completed, reward paid (bio 0 -> 120, XP/levels up), toast, panel shows "ЗАДАНИЕ ВЫПОЛНЕНО" and fades.
- Save then `ContinueGame`: progress restored (hill done, 1/2, 1/2). Old-save path (no `quest` field -> no quest) is by construction (`Restore(null)`), not run on a real old file.
- Test caveat: `NewGame(9)` clamps to slot 3 (`SaveSystem.SlotCount`), so the test overwrote slot 3, the usual test slot.

## Implementation log
- 2026-10-17: built; first reward 150 XP gave level 15 in the test, cut to 30 XP; quest marker enlarged after the first map capture.
