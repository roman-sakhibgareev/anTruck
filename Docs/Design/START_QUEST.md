# Opening quest (start quest)

**Status:** BUILT, compiles, Play Mode tested (see Verified). Reward balance is a first guess. Follow-up quests (2026-11-02): compile only, not play-tested.

## Game concept (target)
> **The opening quest keeps the player entertained while the real threat grows in the distance.**
> At game start the map is almost empty (1-3 hills in the red ring, a few towns further out, see ANT_RINGS.md). The anger timeline (time + kills) slowly wakes the orange and blue bands. The player needs something to do in those first minutes besides waiting: the quest gives clear, small goals close to the base (hit the nearest hill, break up a few raid and forager squads) and pays enough XP/bio to start the upgrade cards and the garage. By the time it is done, the outer bands are waking and the player has a truck that can face them.

There is no README or Docs/Design index in the repo; this section is the project's "Game concept" note for now. Linked from [ANT_RINGS.md](ANT_RINGS.md).

## The quest
Given at the start of every **new** game (`GameManager.StartGame`, new-game branch, after `anthills.Initialize` and `FogOfWar.Reset`). Title on the HUD: "ЗАДАНИЕ: РАСЧИСТИТЬ ПОДСТУПЫ".

| Objective | Rule |
|---|---|
| Destroy the nearest anthill | Nearest living, non-abomination hill to `AnthillSystem.BaseCenter` at game start (that is one of the `startRedHills` 1-3 red-ring hills). Done on `AnthillSystem.AnthillDestroyed` for that hill id (also if its ruins are gone / it vanished: `Poll`) |
| Kill 2 "capture squads" | A **Raid** (`Raid`, `Raid.IsRaidSquad`, excluding hunters, hatched broods, reinforcements and hill remnants) whose last ant dies. The game has no group called "capture squad"; raids are the ones that march on the base to take it |
| Kill 2 gatherer squads | A **Forager** column (workers carrying supplies + escort) whose last ant dies |

A squad counts when its `Population` reaches 0 through a kill (`AntManager.GroupWiped`, raised in `AntManager.Kill`), by any killer (truck guns, ramming, base towers: towers defend the player's base, so they count). A squad that is despawned or merged does not count. Squads of any size count, so a 1-ant leftover raid is a "squad" (known gap).

**Opening attacks:** the selected hill dispatches two scripted four-soldier attacks at 60 s and 150 s of a new game, directly towards the player base, bypassing director/muster gates. If the hill is destroyed first, its remembered position is used. `StartQuestSave.openingRaids` and `openingRaidAt` preserve dispatch progress across save/load; older unfinished quests receive their scripted launches from the next tick. No further scripted attacks are launched after the opening quest finishes. Their saved Raid.openingQuestRaid flag prevents merging with each other or ordinary raids, preserving two separate squads for the objective.

**Map hint:** at the start `FogOfWar.RevealDisc(hill, 380 m)` reveals the hill's surroundings (the big map and the minimap), and `MinimapUI` draws a pulsing amber ring + star on it until the hill is down (ignores the fog like the base marker). The HUD text names the compass direction from the base (north = +Z, the map's "С") and the live distance to the target.

**Reward (reworked 2026-10-17, level-scaled, three stages):** full reward = `XP 10 x level` and `bio 120 + 2 x level`, read at payout. It is paid in three equal parts, one per stage (hill / capture squads 2/2 / forager squads 2/2): each stage pays `round(XP/3)` and `round(bio/3)` **when that stage finishes, at the player's level at that moment** (`StartQuest.StageXp/StageBio`). Completion of the quest pays nothing extra, so there is no double pay; the sum of the three parts is about the full reward (rounding and level-ups between stages shift it by a few points: leveling up from the first payout makes later thirds slightly bigger). XP goes through `Experience.Add` (XP-gain card applies), bio to base storage. Payout state is the `paid` bitmask in the save so a load never pays twice. Old numbers (flat 30 XP + 120 bio, first 150 XP) are superseded. Example at level 5: stage = 17 XP + 43 bio. XP is cheap at low levels (XP to next level 2 + 0.7*(L-1)^1.3), so 10 x level is a few levels early, little later; bio is modest next to a queen kill (160 bio).

**HUD:** `StartQuestHud` (top left under the kill-streak block, SovietUI panel): title, one "where" line, checklist `[ ]` / `[x]` with counts and each open stage's payout at the current level, total line. After completion it shows "ЗАДАНИЕ ВЫПОЛНЕНО", stays 8 s and fades over 2 s. A save loaded with a completed quest shows nothing. A toast announces each first squad; each finished stage toasts its payout; the end toasts "Задание выполнено!".

**J key:** shows / hides the quest panel (`StartQuestHud.Visible`, default visible, remembered for the session only, not in prefs; ignored while paused). Listed on the pause menu Help page, Interface column. J was unused before.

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

## Verified (reward rework, Play Mode at the F1 polygon)
Level 5: stage = 17 XP / 48 bio; advancing the three stages paid bio +48, +52, +55 (level rose 5 -> 7 -> 9 -> 11 from the XP), quest completed. HUD shows per-stage payout and the full total; captured at the polygon. Not tested: loading a save mid-stage with `paid` flags (logic only; completed saves are forced to paid).

## Verified (J key)
At the F1 polygon a queued J key event hid the panel (capture shows no panel). Later injected presses did not toggle it again: key injection from the editor in the background proved unreliable (state showed pressed, no `wasPressedThisFrame`), so the show/hide-again path is untested by injection; the code is one line in `StartQuestHud.Update`. Test the key by hand once.

## Implementation log
- 2026-10-17: reward reworked to level-scaled thirds per stage (`paid` bitmask in the save), HUD shows payouts.
- 2026-10-17: built; first reward 150 XP gave level 15 in the test, cut to 30 XP; quest marker enlarged after the first map capture.
- 2026-10-17: J key toggle for the panel + Help line.
- 2026-11-02: reward x1.5 (`XpPerLevel` 10 -> 15, `BioBase` 120 -> 180). Two follow-ups open together right after the opening quest: «Учимся обороняться» = wipe `DefendGoal` 10 raid squads (not hunters) with the group within `DefendRadius` 350 m of `BaseCenter`; «Разозлить их» = destroy `HillsGoal` 3 anthills (any, abominations count). Save fields `defend`, `hills` (old saves start at 0, also when the opening quest was done earlier); paid bits 3/4; reward on completion: defend = 1x full opening reward, angry = 1.5x, at the level then. HUD: the opening quest's done board for 8 s, then «НОВЫЕ ЗАДАНИЯ» with both lines until both are done. `DebugAdvance(3/4)` steps them.
- 2026-11-08: chain after the opening quest is sequential: Учимся обороняться (6 raid squads near base, no hills) -> Разозлить их (3 hills + 3 queens) -> Будьте готовы (radar mk1, wall layer; per-goal + completion rewards) -> Сделаем базу снова великой (build Штаб) -> Ракетный удар (have a warhead, launch any). Hooks: GameManager.OnQueenKilled, CommandCenter.TryLaunch, StartQuest.Tick. See ROADMAP_2026_11.md items 14-18.
- 2026-11-09: Учимся обороняться and Разозлить их are given together again (`AngryOpen => Completed`); the HUD shows both under НОВЫЕ ЗАДАНИЯ. Level-up banner lost the "!" and shows НОВЫХ УРОВНЕЙ: N when several are pending.
- 2026-11-12: quest 5 «Добить их» (open after the rocket strike, `KillOpen`): stage 11 = no living hill or construction site (`AnthillSystem.LiveHillCount`), stage 12 = no ant left (`TotalPopulation + ants.AliveCount`) -> `GameManager.ShowVictory` (save, pause `PauseReason.Victory`, panel «ПОБЕДА» with Continue / Main menu). While it runs `AnthillSystem.Extermination` (not saved, re-armed by `StartQuest.Tick` each second) stops the director, ring/bands/mega growth, elite hunters, young-queen expeditions and queen-escape founding, otherwise the hills could never be cleared. The nearest hill / ant group is marked on the minimap (`MarkerPosition`) and its fog disc revealed. Save fields `killHills`, `killAnts`, `victoryShown` (old saves 0). `DebugAdvance(6)` fills the whole chain. Not play-tested: untested edge cases are ants stuck unreachable, boss/secret-site ants not counted in `TotalPopulation`.
