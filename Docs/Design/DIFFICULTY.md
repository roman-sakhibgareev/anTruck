# Difficulty

**Status:** three levels, compiles. Ant-pressure curve (2026-11-01) not play-tested.
**Очень легко** (soft ant curve + player deals +20% damage), **Стандартная** (soft ant curve), **Хардкор** (the old Standard: ant settings exactly as tuned in `AnthillSettings`).

## Where the code is
- `Assets/Scripts/Game/Core/Difficulty.cs`: `GameDifficulty` enum (Standard = 0, VeryEasy = 1), static `Difficulty.Current`, `Name()`, `PlayerDamage(sourceId)`.
- Damage hooks: `AntManager.Damage` (ants), `AnthillSystem.DamageAnthill` (anthills), `ProjectileSystem` mound hit.
- Save: `SaveData.difficulty` (int; missing = 0 = Standard), `SaveSystem.SaveInfo.difficulty`; set in `GameManager.ApplySave`, written in `CreateSaveData`.
- `GameManager.NewGame(slot, difficulty)`.
- UI (`MenuUI`): difficulty toggle button on the New-game slot screen, difficulty in each slot's detail line, in the stats screen source line, and under the "ПАУЗА" title.

## Ant pressure (Standard / Very easy)
All in `Difficulty.cs` constants; Hardcore multiplies everything by 1 / rest 0.
- Grace (no base assaults) x1.5: 10 -> 15 min (`AnthillSystem.GraceSeconds`).
- Anger (band wake-up, map fill) from time and kills grows at 70% (`AnthillSystem.Rings`).
- Raid rest: after a hill launches a raid or its muster resolves, it does not raid again for `RaidRest` s: 300 s right after grace, smoothstep down to 75 s at 90 min (`Anthill.nextRaidAt`, not saved).
- Adaptive raid growth after a failed raid x1.2 -> x1.1, raid cap 200 -> 120 (`AnthillSettings.RaidGrowth/RaidMax` readers).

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
| Old saves: missing field deserializes to 0 | Loads as Standard, no save version bump. Old Standard saves now get the soft curve. |
| Hardcore = 2 appended, old Standard pressure | Ids append-only; user wanted current ant progression kept for hardcore. |
| Rest is per hill, not a global raid timer | Musters still pool several hills; rest stops the same hills feeding a new raid right after the last one. |
| Giants / hives also rest | Simplest; they produce slowly anyway. |

## Known gaps
- Not play-tested; UI positions (toggle at y=-240 on slot plate, label under pause banner) not viewed on screen.
- Damage numbers for anthill/mound hits show the unboosted value (ants show the boosted one).
- Pause-menu label is refreshed in `SetPauseMenuVisible`; main-menu Continue card does not show difficulty.
- Mound damage by non-projectile sources (`AnthillSystem.Mounds`, ants-side) not touched.
- Only damage dealt is changed; no effect on ant damage taken, xp or loot.
- `nextRaidAt` is not saved: right after loading a save, every hill may raid once without rest.
- Hill production, hive progression timeline and night mods are not difficulty-scaled.

## Process notes
No scene rebuild needed (UI is built at runtime). Committed only the files listed above.

## Implementation log
- 2026-10-17: added Difficulty system, hooks, save field, menu UI, doc.
- 2026-11-01: added Хардкор (= old Standard); Standard/Very easy get the soft ant curve (grace x1.5, anger x0.7, raid rest 300->75 s, growth x1.1, cap 120). Toggle cycles Very easy -> Standard -> Hardcore.
- 2026-11-01: global wave break on Standard/Very easy (user: nonstop raids at 15 min). After a muster sets off or a lone/giant raid launches, no new wave for `Difficulty.WaveBreak` (420 s after grace easing to 180 s at 90 min; Very easy x1.5; Hardcore none), and only one muster gathers at a time. `nextWaveAt` is not saved (resets on load). Not play-tested.
