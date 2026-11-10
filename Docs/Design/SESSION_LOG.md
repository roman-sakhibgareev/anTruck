# Session log (balance telemetry)

**Status:** built 2026-11-07, compiles, writes in the editor (snapshots checked); kill / pickup / wave events not yet seen in a real session.

## Where it is
- `Assets/Scripts/Game/SessionLog.cs` writes `session_<date>_<time>.jsonl` to `<persistentDataPath>/sessions/` (Windows: `%USERPROFILE%\AppData\LocalLow\DefaultCompany\anTruck\sessions\`), in every build. A new file per run / load (`GameManager.StartGame` closes the log).
- Hooks: `GameManager.OnAntKilled` (kill: role, tier, elite, killer id, `mine`, position, distance to base `d`, bio / xp dropped), `GameManager.OnAnthillDestroyed` (hill), `BiomassSystem.LogPickup` (pickup: kind, amount, `src` = kill / hill / other, position), `OnUnloaded` (unload), `OnTruckDied` (death), `AnthillSystem.DirectorWaveEnded` (wave: size, outcome), `GameManager.TickSessionSnap` (snap every 10 s: position, speed, hp, level, cargo, fuel, truck dps, director pressure / stress / dominance / rating, attackers, budget, hills, ants, totals).
- `Tools/analyze_session.py <file> [--base-zone 80] [--near-zone 400]`: income by source and zone, kills by zone / killer / role, loot per kill, time per zone, progress per 10 min, waves, deaths.

## Decisions
| Decision | Why |
|---|---|
| Kill of a non-truck source (`mine` false) inside the base zone = tower kill | ants carry no weapon id; towers / skills / fire all report killer 0. Good enough to see "towers feed the economy" |
| Orb source tag via `SessionLog.DropSource` read once by `BiomassSystem.Drop` | orbs lose their origin otherwise; town / mission loot shows as `other` |
| Always on, tiny text file | a friend can mail the file; no UI |

## Known gaps
- No per-weapon damage / kill attribution, no spending log (garage purchases), no town / mission reward tags (all `other`).
- Zones are distance bands from the base centre (base < 80 m, near < 400 m); change them with the script flags.

## Implementation log
- 2026-11-07: built; snapshot lines verified in a short editor run.
- 2026-11-07: logs moved next to the .exe (`SessionLogs/`), user request.
- 2026-11-07: snapshots every 5 s (the truck path); analyzer prints TRIPS (each outing from the base: length, farthest point, kills, bio, xp) and `--svg map.svg` draws a top-down map: path coloured blue -> red over time, kills (yellow = the truck, red = towers / others), bio pickups, hills, deaths, base zone. Map checked only on a 4-point test log.
- 2026-11-08: `hurt` event (truck damage summed per second by kind ram/bite/spike/impact/other; tag passed to `WorldActions.ApplyDamage`) and `buy` event (`BaseController.TrySpend` logs the calling method name, price, bio left). Analyzer not extended yet. Not play-tested; offline compile OK.
- 2026-11-09: hill build log. `hill_built` (x, z, d, how = expedition / young-queen-hive / timeline / queen-escape / secret-site / debug, parent, hive, level, id) and `exp_start` (target, why, parent, from, escort) / `exp_fail` (how = killed / killed-by-player / stalled / radiation, progress). Start-of-game hills are not logged.
- 2026-11-10: raid telemetry. `muster_go` now has `from` ("x:z:ants;..." per source hill) and `d` (distance of the first hill to the base); new `muster_assault` (ants, sectors, staging time) and `muster_end` (launched, left, breached, outcome, duration). Analyzer prints a RAIDS section. Offline compile OK, not play-tested.
- 2026-11-10: `dir` event each snap (5 s): every Pressure term (dom, rating, camp, style, poi), night / anger / difficulty multipliers, kill / hill heat, hurt, deaths, speed / ram / still, stress, budget, attackers out, wave size and gap, musters, provoked, `gate` (open / relax / wavegap / unprovoked / budget = why raids may or may not set off). Analyzer prints a DIRECTOR table. Offline compile OK, not play-tested.
- 2026-11-10: file name is now `session_v<version>_save<seed>s<slot>_<date>_<time>.jsonl`. `start` event now has `save` ("<worldSeed>_s<slot>"), `seed`, `slot`, `gameTime` (game time the session starts at). Same `save` in several files = one save, several sessions; a new game in the same slot gets a new random seed (unless the fixed-seed option is on). Analyzer prints it. Offline compile OK.
- 2026-11-10: `raid_skip` event (after each `dir` line, only when non-zero): `why` = counts of hills that tried to raid since the last line, per gate: ok (joined/started a muster), ring, giant, range (>2800 m), band (colour-band roll), spare (not enough soldiers/workers), giantcap, relax, wavegap, budget, unprov (not provoked yet), room (budget room < base size), units. To see why nothing launched for long stretches. Offline compile OK.
