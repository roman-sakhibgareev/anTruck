# Ant Director and counter-mutations

**Status:** built 2026-11-02. Compiles; short Play Mode eval check (inputs, relax, provocation, budget, adaptation tick). Not play-tested by hand; all numbers are first guesses.
Replaces the raid timers on **Стандартная / Очень легко** (`Difficulty.Directed`). **Хардкор** keeps the old grace timer and raids whenever soldiers are spare.

## Why
User: "fucking timers is stupid.. enemies should react to what player does". On Standard the raids started at 15 min and never stopped (grace, per-hill rest and wave break were all timers). Based on the director/manager diagrams in `FromUser/` (Game State Analyzer -> Difficulty/Intensity Director -> Spawn Budget; Population/Evolution managers).

## Where the code is
- `Assets/Scripts/Game/Ants/AnthillSystem.Director.cs`: the director (inputs, pressure, budget, relax, provocation, save, debug).
- Extermination stops colony expansion and new hunters, while surviving hills still send normal raids. `SimTick` continues updating the director so its budget, attacker count, stress recovery and wave pauses remain live.
- `Assets/Scripts/Game/Ants/DrivingStyle.cs`: recent damage / ram share for the style readings, `StyleFast` / `StyleStatic`, the style elite affix pick.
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
- Save: `AntWorldSave.directorProvoked`, `directorPeakRating`.
- Debug: the F1 overlay ant page shows the `director:` line. `AnthillSystem.DebugProvoke / DebugDirectorRelax / DebugDirectorStress`.

## How it works
Raid eligibility has no base-distance cutoff. Awake bands can contribute from across the map; band wake/ramp, spare troops, provocation, stress recovery and the shared attack budget still apply (2026-11-17).

| Input | Meaning | Decay (half-life) |
|---|---|---|
| truck damage / max HP | stress | 45 s |
| base structure damage / its max HP (x0.8) | stress | 60 s |
| truck deaths (x0.7; 1 while dead) | stress | 150 s |
| ant kills (80 = full) | dominance | 90 s |
| hills destroyed (x0.3) | dominance | 240 s |
| truck rating: 60% effective DPS on a log scale 30..2200, 20% HP 100..1000 (truck + half of each trailer), 20% armour (truck tier/4 averaged with trailer tiers/3, +0.08 per dozer tier) | rating | recomputed every 5 s |
| camping: truck at base or in garage fills it over 240 s (4x slower at night) | camping | 90 s once out |
| style fast: 65% average speed /22 m/s + 35% ram share of damage x3 (field only) | style | 40 s smoothing |
| style static: share of time standing (< 3 m/s) while dealing damage (field only) | style | 40 s smoothing |
| night (`DayNightCycle.Night`) | night | live |

- **Effective DPS** (`AnthillSystem.TruckDps`), per mount incl. trailer mounts: card damage x pellets x card rate, x(1 + 0.35·min(splash, 8)) for the gun's own splash, x(1 + piercingChance), x burst/(burst + reload) for magazine weapons (rocket pods, MLRS), x the belt's average ammo factor (explosive 1.6 / shotgun 1.21 / none on splash guns, piercing 1.5, poison/fire 1 + min(1.5, DoT per hit / hit damage), electric 1.9, frozen 1.15). Blocked ammo counts as 1.
- `Pressure = clamp01((0.15 + 0.45*dominance + 0.4*rating + 0.3*camping + 0.15*fast) * night * 1.5) * (1 - stress)` (1.5 = `DirAnger`), then x0.7 on Very easy. `night = 1 + 0.25·night·(1 − camping)`: bolder ants while the truck is out, not when it shelters.
- **Hiding at base:** camping also raises the anger spread back toward full speed (x lerp(0.5, 1, camping)), provokes at 1.0, and shows the toast "Муравьи осмелели: грузовик засиделся на базе" at 0.8 (once per stay).
- **Driving style counters:** each elite affix roll first takes a style counter with chance 0.35·max(fast, static): fast → Berserker / Exploder, static → Burrower / AcidBlood (`DrivingStyle.PickAffix`). Fast driving also adds pressure.
- **Attack budget** = lerp(30, `RaidMax` (120 on soft), pressure). Attackers are all non-retreating raids from hills (`sourceId != 0`). A raid or muster share starts only if it fits into budget − attackers.
- **Relax:** entered when stress ≥ 0.6, or when a muster wave that set off ends (longer after a bigger wave). It lasts lerp(60, 180 s, peak stress) and ends only once stress < 0.15. While relaxing: no new raids, no evolution tier rise, no mega hives.
- **Provoked** (saved) after 25 kills, any hill destroyed, or truck rating ≥ 0.35. Before that the grace is on: no base assaults, no hunters, no musters. Expeditions, foragers and bands go on as before.
- **Anger** (band wake-up / map fill) while left alone grows at x0.5 of the old rate and x(1 − stress). Kills add anger as before.
- **Evolution** (soft difficulties): kills count x(1 + 0.5 * peak rating). Peak rating never drops, so the tier does not fall when you swap weapons.

### Counter-mutations: removed
Per-damage-type adaptation (resistance, toasts, adaptation-weighted counter affixes, ram-adaptation shield bonus, elite chance bonus) was removed on 2026-11-04. Only the driving-style elite counters remain (`DrivingStyle.PickAffix`).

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
- Behaviour inputs (camping, style, night) are not saved; they rebuild within a few minutes after a load.
- DPS factors for splash and ammo are estimates (ants per burst, arcs finding targets), not measured.
- Skills (thunder, novas, caltrops) and the dozer's ram damage are not in the DPS rating.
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
- 2026-11-02: readout now toggled by F6 (off by default), moved to top middle under the coords line. F1 panel layout fixed: canvas matches height (21:9 no longer cuts the grid), sort order 50 (above skills bar), dimmed backdrop, tabs+grid at the top-left, report wraps/best-fits in the right column (under the grid on narrow screens). F6 added to the Help dev keys. Viewed on screen later the same day (fits on 21:9).
- 2026-11-02: behaviour inputs: camping at base, driving style (fast/ram, static), night; style counter-affixes. Truck rating: effective DPS (ammo belt, own splash, piercing, magazine reloads), trailer HP/armour, dozer. DPS scale top 1500 -> 2500. Readout gets a behaviour line. F1 captions best-fit, backdrop 0.85. Checked in Play Mode: camping rises at base, DPS 28 -> 56 with a special belt, F1 and F6 layout on screen.
- 2026-11-02: (not director) ant chatter stops the moment its ant dies: `Sfx.PlayStoppable` / `Sfx.Stop` handles with per-voice generations, `Ant.chatterSound`, stopped in `AntManager.Kill`.
- 2026-11-02: balance review of the day's requests (no code change): gore/blood/tyre tracks are visual; opening quest x1.5 and the two follow-ups pay more bio/XP, which the rating (live DPS/HP/armour) picks up as the truck gets stronger; "Разозлить их" (3 hills) feeds `dirHillHeat` and provokes, as intended; "Учимся обороняться" needs raids at the base, which come after the opening hill provokes the director, and waiting at base fills camping (bolder raids) - fits the quest. Per-truck guns: rating follows the driven truck, peak rating keeps evolution.
- 2026-11-02: ants x1.5 angrier: raw pressure x1.5 (`DirAnger`) inside the clamp; stress, relax, Very easy x0.7 and the 30-ant minimum budget unchanged. A fresh start now sits at 0.225 instead of 0.15; full budget is reached at raw 0.67 instead of 1. Map-spread anger not touched.
- 2026-11-03: new input, POIs held by ants: raw + `DirPoiWeight` (0.35) x `TownSystem.InfestedShare` (TOWNS.md). Untouched game: share 0 -> 0.2 (~20 min) -> 0.3 plateau, so about +0.16 pressure later on; clearing POIs removes it. Shown in `DirectorReport`.
- 2026-11-04: adaptation (resistance to damage types) removed completely; AntAdaptation.cs became DrivingStyle.cs (style only). Old saves ignore the dropped fields. Compiled offline, not play-tested.
- 2026-11-06: raids merge while chasing too (Roam<->Chase mix, Siege only with Siege, Retreat only with Retreat); merged raid becomes Chase if the absorbed one was chasing (`AnthillSystem.cs` raid merge loop). Not play-tested.
- 2026-11-07: Director check after the gun-family rework and today's weapon balance. **Fix (`TruckDps`):** x2 / x4 guns fire every barrel per shot, but the rating counted one projectile and a magazine that lasted n times too long, so a quad gun was rated at a quarter of its real DPS; now x barrels (muzzle nodes of the model, `BarrelsOf`) and burst = magazine / (barrels x rate). The ZU-23 coaxial PKTs (own belt and reload) are added. Rating examples (sustained, before ammo): start Maxim x2 33 DPS (rating 0.02), 2A11 x1 134 (0.34), 2A11 x4 505 (0.64, was 0.34 equivalent to a single), BM-21 270 with splash (0.50), TOS-1A about 1100 (0.82), Smerch 870 (0.76). The 30..2500 log scale still spans the ladder, so `DirDpsLow/High`, the 0.35 provoke rating, budget, relax and anger constants are unchanged. The weapon balance buffs (72-K, 61-K, S-68, DShK, big rocket reloads) flow in through the live definitions; the spread -25% and turn floors raise real hit rate (not in the rating), which the director sees through kills / dominance. Not play-tested; if fights feel too easy after the buffs, raise `DirAnger` first. Compiled in the editor (no new errors).
- 2026-11-07: audit of what `TruckDps` reads vs the `WeaponDefinition` damage fields (the director knows weapons only through it). Added: `pierceTargets` (ship cannon, x(1 + 0.5 n) like the piercing pack: 29 -> about 145 DPS) and distance falloff (SPAS-12, x0.65). Still not in the rating: knockback / crowd control, rocket guidance, skills (thunder, novas, caltrops), dozer ram damage, base towers (by design), accuracy (spread, turn rate). Compiled, not play-tested.
- 2026-11-07: rating now also counts the previously missing inputs. `HandlingFactor` per gun: spread (up to -18%), turret turn speed (x0.9..1.1 over 0..90 deg/s), knockback (+15%), guidance (homing +20%, top-attack +30%). `SkillDps`: thunder (8 ants), caltrops, fire nova, frost nova (control worth 40 DPS while it lasts) averaged over their cooldowns. `DozerDps`: 12 x ram damage multiplier by tier (tier 3 = 48). Towers still excluded by design. Director check: rating rises a little for skill and dozer builds (a few DPS to ~100 on the log scale, so about +0.02..0.08 rating); constants (`DirDpsLow/High`, 0.35 provoke, `DirAnger`) unchanged. Compiled, not play-tested.
- 2026-11-07: less tower defence (user: buying truck / ammo upgrades made the ants angrier, far hills prepared raids, raids never stopped). Truck strength weight in the pressure 0.4 -> 0.1 and a strong truck no longer provokes (`DirRatingWeight`, `DirProvokeRating = 2`). Hills farther than 1200 m from the base never raid on Standard / Very easy (`DirRaidRange`; giants and hives exempt), so they spend their ants spreading. Waves: after a wave ends there is a 300-600 s pause (by size) with no new raids (`DirWaveGapUntil`), and a FAILED wave of N ants makes the next one N x 1.2 (`dirWaveSize`, capped at RaidMax; a won wave lets it fall to 0.9 x). Wave size and pause are not saved. Not play-tested; check the pause length against how long the base can go quiet.
- 2026-11-08: DPS scale top 2500 -> 3500 after the caliber-damage pass (KPVT 9, ZU-23/AZP-23 12, ZK453 22, 2A11 28) and ship cannon x2: the strongest rapid-fire builds rose ~1.4-2x, which would have pinned the log scale. Rating weight (0.1) and pressure formula unchanged; not play-tested, so watch `TruckRating` in the F1 readout on a stacked build.
- 2026-11-08 (retune, corrects the 3500 entry above): measured per-gun effective DPS (TruckDps formula) old vs new from the assets: caliber-damage pass raised mid guns x1.4-1.8 (2A11 quad 505 -> 707, AZP-23 quad 306 -> 525, ZK453 quad 182 -> 334, KPVT 41 -> 68, ship cannon 144 -> 288) but blast falloff + caliber radii lowered the top rocket weapons x0.75-0.89 (TOS-1A 1112 -> 830, Uragan 912 -> 681, Smerch 871 -> 710). Top-3 stack 2895 -> 2247, so the log scale top goes 2500 -> **2200** (3500 was wrong: it would have under-rated stacked builds). Trailer HP in the rating counts only the trailer's own base (its max now includes half the truck's HP, which is already in the truck term). Not touched on purpose: rating weight 0.1, pressure formula, anger >100% (Director ignores AnthillSystem.Anger), tier speed and rewards (outside its budget), hive giant mix (hives raid only through JoinGiantLeaders). Not play-tested; watch `TruckRating` in the F6 readout.

- 2026-11-10: Director retune after the rocket/gun rebalance (HEAVY_ROCKET_WEAPONS.md). Rockets got +50-60% damage and +40% splash, so the top-3 stack (TOS-1A, Uragan, Smerch) rises from ~2250 to ~3750 DPS by the TruckDps formula (estimated by hand, not measured): `DirDpsHigh` 2200 -> 3700. The splash term now uses the real `ProjectileSystem.BlastEdge` (avg strength 0.63 for 12 m blasts, was a flat 0.75) and the ants-caught cap is 10 m (was 8). Rating weight (0.1), provoke and pressure constants unchanged. Gun x2/x4 price rises and the bullet range falloff do not touch the rating. Not play-tested; watch `TruckRating` in F1/F6 on a stacked rocket build.

- 2026-11-10: **Budget bug fixed.** Session logs of v0.4.6 (friend's two 90-min runs) showed 4-7 musters starting in the same tick at pressure ~0.9 (budget ~110-145) and launching 400-550 ants (3-5x the budget; e.g. 64.3 min: 104+80+112+112, 82.6 min: 7 hills ~550). Cause: `BudgetRoom` = budget - `dirAttackers`, and `dirAttackers` is only recounted in `UpdateDirector`, so every hill deciding in the same tick saw the same free room. `TryMusterRaid` now adds the sent ants to `dirAttackers` immediately. Not play-tested.

- 2026-11-10: **Skill scaling** (`AnthillSystem.Director.cs`, `SkillScaling` flag, default on). At every wave end `ease = killedFrac x (1 - damage) x (breached ? 0.3 : 1)` (killedFrac = share of the launched ants dead; damage = max truck stress / base hurt seen while a muster was out); `dirPerf` = lerp(dirPerf, ease, 0.6) (not saved, reset on new game); effective perf = dirPerf + 0.2 x recent hill kills. Gap after a wave = lerp(300, 600 s, size) x lerp(1, 0.5, perf) x (1 + 0.3 x damage x (1 - perf)). Growth after a failed wave = lerp(1.1, 1.5, perf) (was a flat 1.2). Attack budget, relax and the stress pause unchanged (hard caps). Logged: `wave` event now has left / breached / dur / killedFrac / damage / ease / perf / gapMul / growth / gap; `dir` has `perf`. Analyzer WAVES prints them. Constants: PerfGapMulBest, PerfGapMulHurt, PerfGrowthMin/Max, PerfSmooth. Not play-tested.

- 2026-11-15: TruckDps now includes crit expectation, reload-speed and magazine cards, and coax damage/crit scaling. Fire Nova rating uses its independent skill DPS. See ENDGAME_BALANCE.md for tuning and verification.

- 2026-11-15: Fixed extermination freezing UpdateDirector while TryLaunchRaid kept running with a stale budget/attacker count. Director updates now continue; ring/band/mega growth, hunters and new expeditions remain restricted. Balance revision 2026-11-15-director-3. Compiled; focused preview-scene Edit Mode regression passed for budget growth, 40-ant eligibility, occupied capacity, recovery and wave pauses, blocked-size diagnostics and an empty world staying empty. No Play Mode or real base assault was tested.
