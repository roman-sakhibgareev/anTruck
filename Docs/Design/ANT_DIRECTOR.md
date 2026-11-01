# Ant Director and counter-mutations

**Status:** built 2026-11-02. Compiles; short Play Mode eval check (inputs, relax, provocation, budget, adaptation tick). Not play-tested by hand; all numbers are first guesses.
Replaces the raid timers on **Стандартная / Очень легко** (`Difficulty.Directed`). **Хардкор** keeps the old grace timer and raids whenever soldiers are spare.

## Why
User: "fucking timers is stupid.. enemies should react to what player does". On Standard the raids started at 15 min and never stopped (grace, per-hill rest and wave break were all timers). Based on the director/manager diagrams in `FromUser/` (Game State Analyzer -> Difficulty/Intensity Director -> Spawn Budget; Population/Evolution managers).

## Where the code is
- `Assets/Scripts/Game/Ants/AnthillSystem.Director.cs`: the director (inputs, pressure, budget, relax, provocation, save, debug).
- `Assets/Scripts/Game/Ants/AntAdaptation.cs`: counter-mutations (damage kinds, shares, resistances, counter affixes, toasts).
- Hooks:
  - `AnthillSystem.SimTick` -> `UpdateDirector`
  - `TryLaunchRaid` -> `DirectorAllowsRaid`
  - `TryMusterRaid`: a new muster needs provocation and budget room, and its size is capped by the room
  - `EndMuster` -> `DirectorWaveEnded`
  - `GraceLeft`: provocation instead of the timer
  - `UpdateBands`: anger spread x`DirectorSpreadMul`
  - `UpdateMega`: no mega evolution while held
  - `Evolution`: `KillScale`, `Hold`, `RawTier`, `Poll`
  - `AntManager.Damage`: records the damage kind and applies the resistance
  - `ApplyElite`: elite chance x`EliteChanceMul`
  - `Elites.Roll`: picks the counter affix
  - raid shield chance + `RaidShieldBonus`
- Save: `AntWorldSave.directorProvoked`, `directorPeakRating`, `adaptation[]`, `adaptTotals[]`.
- Debug: the F1 overlay ant page shows the `director:` and `adapt:` lines. `AnthillSystem.DebugProvoke / DebugDirectorRelax / DebugDirectorStress`, `AntAdaptation.DebugSet`.

## How it works
| Input | Meaning | Decay (half-life) |
|---|---|---|
| truck damage / max HP | stress | 45 s |
| base structure damage / its max HP (x0.8) | stress | 60 s |
| truck deaths (x0.7; 1 while dead) | stress | 150 s |
| ant kills (80 = full) | dominance | 90 s |
| hills destroyed (x0.3) | dominance | 240 s |
| truck rating: 60% weapon DPS on a log scale 30..1500, 20% max HP 100..1000, 20% armour tier /4 | rating | recomputed every 5 s |

- `Pressure = clamp01(0.15 + 0.45*dominance + 0.4*rating) * (1 - stress)`, then x0.7 on Very easy.
- **Attack budget** = lerp(30, `RaidMax` (120 on soft), pressure). Attackers are all non-retreating raids from hills (`sourceId != 0`). A raid or muster share starts only if it fits into budget − attackers.
- **Relax:** entered when stress ≥ 0.6, or when a muster wave that set off ends (longer after a bigger wave). It lasts lerp(60, 180 s, peak stress) and ends only once stress < 0.15. While relaxing: no new raids, no evolution tier rise, no mega hives, no adaptation rise.
- **Provoked** (saved) after 25 kills, any hill destroyed, or truck rating ≥ 0.35. Before that the grace is on: no base assaults, no hunters, no musters. Expeditions, foragers and bands go on as before.
- **Anger** (band wake-up / map fill) while left alone grows at x0.5 of the old rate and x(1 − stress). Kills add anger as before.
- **Evolution** (soft difficulties): kills count x(1 + 0.5 * peak rating). Peak rating never drops, so the tier does not fall when you swap weapons.

### Counter-mutations (all difficulties)
- Kinds:
  - **Ram:** `ramKill`.
  - **Explosive:** `ExplosiveDamage` or the Explosion context.
  - **Fire / Poison / Electric:** from `DamageNumbersFx.Context`.
  - **Kinetic:** everything else.
- Only damage from a truck counts.
- The share of each kind is a decayed total with a 6 min half-life. Adaptation needs 1500 decayed damage before it starts.
- Each kind's adaptation 0..1 moves toward `(share − 0.35)/0.65`. It rises at 1/600 per second and falls at 1/900 per second.
- **Resistance:** damage of that kind x(1 − (0.15 + 0.05·tier)·adapt), so full adaptation is −15% at tier 0 and −35% at tier 4.
- **Elites:**
  - Elite chance is x(1 + 0.6·max adapt).
  - Each affix roll takes the counter affix with chance 0.6·max adapt, picked by adaptation weight.
  - Counter affixes: kinetic → Armored, explosive → Shielded/Burrower, fire/poison → Regenerating, electric → Shielded, ram → Spiked.
- **Ram adaptation:** raid shield-ant chance +0.5·adapt.
- **Toasts:** "Муравьи привыкают к …" at 0.3 and 0.6, "почти невосприимчивы к …" at 0.95, "теряют стойкость к …" when it falls back to 0.

## Decisions
| Decision | Why |
|---|---|
| Hardcore untouched | User wanted the old progression kept for hardcore |
| Musters and lone raids share one budget instead of timers | Fights scale with how well the player is doing; a hurt player gets air |
| `RaidRest`, `WaveBreak`, `nextRaidAt`, `nextWaveAt` deleted | Pure timers; the relax phase replaces them |
| Budget floor 30 | An L1 raid is 28 soldiers; a floor of 12 could never fit one |
| Not provoked = no musters at all | A wave gathered in the first seconds of a fresh game in the test |
| Adaptation on every difficulty | It's evolution, not raid pacing |
| Counter-mutation skews existing affixes; no new ant types | No new art needed; uses the elite system |
| Peak truck rating saved, current rating not | Rating is recomputed from the truck in 5 s |
| **Correction:** giant hives are not on a timer | In the live config (`legacyEdgeHives = 0`) giant hives come only from mega evolution, which needs 4 min left alone. The time-based `HiveCap` is dead code. An earlier chat answer said they grow on a timer. |

## Known gaps
- Not play-tested by hand. Balance (budget range, relax lengths, provocation thresholds, adaptation speed) is untuned.
- "Player behaviour" only means damage, kills and hills. Hiding at base, driving style and night are not inputs.
- The truck-rating DPS is raw stats; ammo type, trailers' own modifiers and rocket burst reload are not modelled well.
- Only the local truck is read (no co-op).
- Hunters and enraged leftovers do not count against the budget.
- No HUD for pressure or relax; the player only notices through the adaptation toasts.
- Base damage from non-ant sources (own explosions) also counts as stress.

## Process notes
- Offline Roslyn check (new files passed by hand until the csproj refreshes), Unity recompile and a Play Mode eval test on a new game (slot 3).
- Results:
  - Before provocation: 0 attackers, grace on.
  - 70% truck damage: stress 0.7, relax 143 s, evolution held.
  - +60 kills: provoked, dominance 0.74.
  - 5000 kinetic damage: kinetic adaptation rising.

## Implementation log
- 2026-11-02: director, budget, relax, provocation, anger spread, evolution kill scale/hold, mega hold, AntAdaptation, save fields, F1 lines. Removed the soft-difficulty raid rest and wave break. Budget floor 12 -> 30 after the test.
- 2026-11-02: director readout is on screen by default in dev builds: `DebugOverlay.directorText`, at the left middle, refreshed every 0.5 s, hidden while F1 is open. F1 "Муравейники" has the toggle "Директор на экране" and the buttons "спровоцировать" and "передышка вкл/выкл". Checked on screen.
- 2026-11-02: readout now toggled by F6 (off by default), moved to top middle under the coords line. F1 panel layout fixed: canvas matches height (21:9 no longer cuts the grid), sort order 50 (above skills bar), dimmed backdrop, tabs+grid at the top-left, report wraps/best-fits in the right column (under the grid on narrow screens). F6 added to the Help dev keys. Not yet viewed on screen (editor busy).
