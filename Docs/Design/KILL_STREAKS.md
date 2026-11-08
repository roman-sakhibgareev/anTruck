# Kill streaks (Devil May Cry style)

**Status:** code committed; compiles in Unity (checked 2026-10-17), never seen in Play Mode. Balance untested.

A streak counts kills by the local truck. Each kill refreshes an 8 s timer (was 4 s, doubled on request 2026-10-17); no kill in 8 s ends the streak. Ranks D..SSS appear from 5 kills and give a bonus to the XP orb of each kill (not to bio).

## Where the code is

| File | Role |
|---|---|
| `Assets/Scripts/Game/Core/KillStreak.cs` | Logic + tuning tables (thresholds, letters, words, XP multipliers, `Window`). Plain class, events `Killed` / `RankChanged`. |
| `Assets/Scripts/Game/UI/KillStreakHud.cs` | HUD block (badge, word, counter, "x1.4 опыта", timer bar), pop/shake animation. Built by `GameUI.Build`, updated in `GameUI.Update`. |
| `GameManager.OnAntKilled` | Feeds the streak, multiplies the XP orb value (`xpBonus`), updates `Stats.bestStreak`. `Update` ticks the timer (scaled time: pauses stop it). `OnTruckDied` and `StartGame` reset it. `GameManager.Streak` exposes it. |
| `WorldStats.bestStreak` (`GameState.cs`) | Best streak, saved in `SaveData.stats`; old saves lack the field and read 0. Shown on the Stats screen ("Лучшая серия убийств"). |
| `GameSettings.KillStreakHud` | Graphics page toggle "Серия убийств" (PlayerPrefs `ui.killStreak`). Hides the HUD only; the XP bonus stays. |

## Rank table

| Rank | Letter | Word | Kills | XP multiplier |
|---|---|---|---|---|
| 0 | – | Серия | 2-4 | x1.0 (not shown) |
| 1 | D | Неплохо | 5 | x1.1 |
| 2 | C | Хорошо | 10 | x1.2 |
| 3 | B | Жарко | 20 | x1.35 |
| 4 | A | Бешено | 35 | x1.5 |
| 5 | S | Сокрушительно | 55 | x1.7 |
| 6 | SS | Беспощадно | 80 | x1.85 |
| 7 | SSS | Мясорубка | 120 | x2.0 |

Tune in the static arrays at the top of `KillStreak.cs`. The multiplier is applied to the XP orb value at drop time (before `xpDropMultiplier` and the XP-gain card, which both still apply on pickup/drop as before).

## Decisions and deviations

| Decision | Why |
|---|---|
| Only kills where `TruckEntity.Find(killerId) == localTruck` count. Guns and ramming pass the truck id, so both count. | Matches how `State.kills` is already attributed. |
| Base towers do not count. | Their kills have no killer truck (id not a truck); counting them would reward standing in the base. Trivial to add later in `OnAntKilled`. |
| Suicide ants (burst on a truck) do not count. | `OnAntKilled` already returns early for them. |
| Timer is a flat 8 s (doubled from 4 s), not shorter at higher ranks. | Simplest; the table could grow a per-rank window. |
| Timer uses scaled `Time.deltaTime`; animation uses unscaled time. | Pause/level-up/menu must not burn the streak; pops still play at any game speed. |
| Streak is not saved. | It lasts seconds; a load starts at 0. |
| HUD appears from 2 kills, fades in/out. Under the cargo bar at top-left. | Out of the way; one kill is not a streak. |
| No new sound: rank-up reuses `Sfx.Id.LevelUp` pitched up. | Sfx clips are procedural; a new clip not worth it. |
| Help page not changed. | No key or mouse binding was added. |
| Bonus shown as "x1.4 опыта" (multiplier, 2 decimals max). | Task asked for the 'x1.4 XP' form. |

## Known gaps

- Not captured in Play Mode: run the debug test below to see the HUD.
- Nothing here was balanced; +100% XP at 120 kills in a row may be too much or too little.
- Layout of the extra Graphics row and the extra Stats row not checked on small resolutions.
- Rank-up sound is the level-up beep, quieter and higher; not listened to.
- Orb merging (see ORBS.md) combines orbs; the multiplier is baked into each orb's value, so nothing changes there.

## Process notes

- No scene rebuild needed (HUD is created in code).
- Debug test: `GameManager.Instance.Streak.RegisterKill()` in a loop drives the HUD without real kills (no XP effect).

## Implementation log

- 2026-10-17: KillStreak logic, HUD, XP bonus, bestStreak stat, graphics toggle, doc.


## Change 2026-10-17

`Window` 4 s -> 8 s in `KillStreak.cs` (user asked for x2 time to keep a streak). Not play-tested; balance untested.

## Change 2026-10-17: HUD overlap fix

The green "x1.35 опыта" text was drawn on the same line as "Убито подряд: N" (bonus right-aligned from x=220, counter overflowing past it), so the two overlapped. Now each has its own row: word, counter, bonus (left-aligned under the counter), timer bar. Panel height 116 -> 150 (root offsets `-334..-184`). Rows are stacked, so no value length (longest word "Сокрушительно", any count) can collide; the panel scales as one canvas element, so UI scale does not change the relationship. Captured in Play Mode (rank B, 25 kills): lines clean. Not checked at other UI scale values; the lower edge of the panel (34 px lower than before) not checked against other HUD elements besides the top-left cargo/storage text.
- 2026-11-08: S+ tier now downgrades one tier when its timer runs out instead of vanishing; each consecutive downgrade fades faster (item 28).
