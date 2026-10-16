# Difficulty

**Status:** built, compiles (Unity CLI recompile + eval check of names). Not play-tested; UI layout not viewed.
Two levels: **Стандартная** (the game as it was) and **Очень легко** (player deals +20% damage).

## Where the code is
- `Assets/Scripts/Game/Core/Difficulty.cs`: `GameDifficulty` enum (Standard = 0, VeryEasy = 1), static `Difficulty.Current`, `Name()`, `PlayerDamage(sourceId)`.
- Damage hooks: `AntManager.Damage` (ants), `AnthillSystem.DamageAnthill` (anthills), `ProjectileSystem` mound hit.
- Save: `SaveData.difficulty` (int; missing = 0 = Standard), `SaveSystem.SaveInfo.difficulty`; set in `GameManager.ApplySave`, written in `CreateSaveData`.
- `GameManager.NewGame(slot, difficulty)`.
- UI (`MenuUI`): difficulty toggle button on the New-game slot screen, difficulty in each slot's detail line, in the stats screen source line, and under the "ПАУЗА" title.

## Decisions and deviations
| Decision | Why |
|---|---|
| Multiplier applied inside `AntManager.Damage` / `DamageAnthill` when `sourceId` is a truck | One choke point covers bullets, explosions, poison/fire DoT (`dotSource`), electric arcs, ramming. No per-weapon edits. |
| Ramming (roadkill) is also +20% | It is damage from the player's truck; simplest consistent rule. |
| Base towers NOT boosted | Their source is not a truck id; task said optional. Keeps "player deals more" about the truck. |
| Damage to base structures (friendly fire) and trucks not scaled | Only applies to ants/anthills/mounds. |
| Applied before leafcutter/shield/elite reductions | Multiplies raw player damage; those modifiers stack as before. |
| Difficulty chosen only when starting a new game; fixed afterwards | Stored in the save, not changeable mid-game. |
| `NewGame()` without arguments (after defeat, tests, PerfTest) keeps `Difficulty.Current` | Restarting after death stays on the same difficulty; static default is Standard. |
| Old saves: missing field deserializes to 0 | Loads as Standard, no save version bump. |

## Known gaps
- Not play-tested; UI positions (toggle at y=-240 on slot plate, label under pause banner) not viewed on screen.
- Damage numbers for anthill/mound hits show the unboosted value (ants show the boosted one).
- Pause-menu label is refreshed in `SetPauseMenuVisible`; main-menu Continue card does not show difficulty.
- Mound damage by non-projectile sources (`AnthillSystem.Mounds`, ants-side) not touched.
- Only damage dealt is changed; no effect on ant damage taken, xp or loot.

## Process notes
No scene rebuild needed (UI is built at runtime). Committed only the files listed above.

## Implementation log
- 2026-10-17: added Difficulty system, hooks, save field, menu UI, doc.
