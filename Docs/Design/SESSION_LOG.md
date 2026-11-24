# Session log (balance telemetry)

**Status:** schema 2 implemented, compiled and polygon play-tested 2026-11-15. Analyzer regression fixtures and a generated live session pass. Long normal-play balance runs are still needed.

## Where it is

- `Assets/Scripts/Game/SessionLog.cs`: local JSONL writer, escaping, file lifecycle, incoming-damage buckets. Files are next to the executable in `SessionLogs/` (Editor: project root), with fallback to `Application.persistentDataPath/sessions/` if the directory is unwritable.
- `SessionLog.Telemetry.cs`: deduplicated builds, combat/XP aggregates, card offers/picks, skill casts, progression and debug conditions. Hooks live in `GameManager`, `Experience`, `TruckStats`, `UpgradeSystem`, `ProjectileSystem`, `AntManager`, `TruckSkills`, `BaseController` and `WorldActions`.
- `Tools/analyze_session.py <file.jsonl> [--base-zone 80] [--near-zone 400] [--svg map.svg]`: builds, card rarity/selection, XP, rewards per HP, combat sources, skills, purchases, incoming damage, income, zones, trips, raids/director and optional map. Accepts old logs too; warns about partial or test/debug sessions. Session rates use elapsed time since the load, not the age of the save.
- `Tools/test_analyze_session.py`: standalone Python regression suite. `Tools/TelemetryChecks.cs`: live Editor checks, run through the save-preserving `GameSmokeChecks` procedure (outside Assets).

## Sharing a run

Play normally, then exit or load another run to close the file. Send the `.jsonl` file from `SessionLogs/`, or zip several files belonging to the same save. No new key or UI is required. The filename includes game version, world seed, slot, timestamp and a random suffix. `start.session` is a full unique ID; `start.save` groups seed/slot across sessions. Fixed seeds reused in the same slot cannot distinguish separate new runs.

## Schema 2

Existing events remain compatible: kill, pickup, hill, unload, death, wave, hurt, buy, snap, raids, director and hill construction. Snapshots remain every five seconds of game time.

| Event | Data |
|---|---|
| `start`, `end` | schema, unique session, executable version, wall time, save seed/slot, game-time origin, `Balance.Revision`, difficulty, Editor and test flags; end closes a clean file |
| Additional diagnostic fields | `start.buildGuid` identifies the executable build (`unity` records the engine version); conditions include quest active/kill-quest/all-done and extermination flags; progress includes evolution name, raw kills and hold state |
| `evolution` | exact tier, localized name and notification text from `GameManager.OnEvolved`, with raw/effective kills, hill kills and hold state; initial loaded evolution is still captured by `progress` |
| `raid_skip` additions | `requiredMin/Max` and `roomMin/Max` bound attempted sizes and available director room for blocked raid/muster checks since the previous sample; zero sizes mean no such block; counts are repeated checks, not distinct raids. `dir.extermination` records the expansion restriction |
| `conditions`, `test` | changed difficulty, forced evolution, price/anger multipliers, invulnerability/free purchases and other major debug toggles; explicit TestMode transitions |
| `build` | first observed build and changes: chassis, mounted/trailer guns, owned gun stock, parts, ammo belts/ownership, optics, engine stages, platform, trailers/armor, skills, Repair level, super bonuses, card counts/value sums/night counts by type and tier |
| `progress` | level, XP/next threshold, max HP, XP multiplier, Luck, damage/skill factors, regeneration, incoming-damage multiplier, evolution and effective/hill kills |
| `level`, `xp_gain` | each level reached; aggregated raw and actually granted local XP, including global/card bonuses and fractional carry |
| `card_offer`, `card_choice`, `card_gain` | per-session offer ID, level/Luck/XP multiplier, all offered card types/tiers/values/night/super flags; chosen index and automatic flag; each ordinary card granted by any source |
| `skill_cast`, `skill_effect`, `skill_end` | successful activation with owner/cooldown; eligible Frost/Fire/Thunder targets; Repair completion/interruption |
| `combat` | five-second aggregates by source kind/ID, owner, ant role and tier: effective HP removed, shell damage, overkill, damage applications and killing blows; `from`/`dt` identify the interval |
| `kill` additions | max HP and current damage-source context, allowing dropped XP/biomass per enemy HP comparisons |
| `buy` additions | exact item for guns/parts, ammo/optics, skills/Repair, engines, platforms and trailers; paid amount and remaining bio; free debug purchases marked explicitly |

## Decisions and limits

| Decision | Reason / limit |
|---|---|
| Aggregate damage, never log each hit | bounded dictionary (up to 256 keys before an early flush); write every five seconds and flush pending combat/XP/hurt on close |
| Effective HP and shell are separate from overkill | a 110-damage blow into 10 HP counts as 10 HP and 100 overkill; boss module/disc damage and fully blocked blows are outside these totals; test dummies excluded |
| Preserve existing shared DoT gameplay | pure fire/poison retain source ID; stacks fed by different sources and combined effects with different origins are conservatively `status:mixed`. The game's shared DoT owner remains the latest owner; attribution is not a per-stack damage ledger |
| Cast totals separate from damage | hits include DoT ticks, not unique ants; effect targets count eligible applications per cast, including shield targets that may resist stun. Utility skills need normal play to judge; Repair has explicit channel outcomes |
| Build snapshots are observed every five seconds | changes reverted inside that window can be missed; purchases/card grants still have individual events. Cooldown/fuel/HP fluctuations do not duplicate builds |
| Incoming `hurt` is raw requested damage | it is recorded before truck mitigation; do not compare it directly with health lost |
| Other-source kills stay unknown unless attributed | position near the base does not establish a tower kill. Owner ID distinguishes local truck weapons from tower/world weapons; legacy logs lack source context |
| Manual balance revision | bump `Balance.Revision` for subsequent tuning, even before the next executable release. This is not an automatic hash of every asset |
| Fail soft on disk errors | write failure disables logging for the process; gameplay continues. Crash/force-quit can lose the buffered tail and has no `end` marker |

Debug/test warnings are conservative, not proof that an unmarked file had no cheats: instantaneous debug grants or toggles reverted between observations may be missed. No save fields or gameplay tuning changed for telemetry.

## Verification procedure

Run `python Tools/test_analyze_session.py`. For live checks: shared Editor stopped, `GameSmokeChecks.Preflight` -> Play -> immediately `GameSmokeChecks.Begin` -> `TelemetryChecks.Run`. Parse/analyze the two generated paths, then `TelemetryChecks.Cleanup` -> `GameSmokeChecks.EndPlay` -> stop -> `GameSmokeChecks.Restore`. Cleanup validates absolute paths and removes only recorded test files; Restore verifies save SHA256 hashes/preferences and unmutes the Editor. A failed test still requires cleanup/restore.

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

- 2026-11-15: schema 2 adds build/progression/card/skill/source telemetry, exact major purchase IDs, reward max HP, aggregate effective XP, test markers, unique filenames, JSON escaping and close-time flush. Fixed resumed-save analyzer rates and unknown-source labels. Compile, five analyzer fixtures and muted polygon integration passed; long normal sessions remain unverified.

- 2026-11-15: Kill events now include group at death (defender/expedition/forager/hunter/enraged/base_raider/roaming_raid/feral/ungrouped), groupId, home hill ID and groupState. Captured in AntManager before detachment and queen callbacks; analyzer shows all and near-base categories. This is current membership, not spawn lineage; old logs report unknown. Abstract siege kills remain outside per-ant kill events. Implemented and compiled 2026-11-15; not play-tested.

- 2026-11-15: Added executable build GUID/Unity version, quest/extermination conditions, evolution names/raw kills/hold state and exact evolution notification events. Added aggregated blocked raid/muster size and available-room bounds; analyzer reports these and repeated gate checks. Compiled; six analyzer fixtures pass, including notification and block diagnostics. Director behavior passed a focused Edit Mode regression; the added runtime telemetry hooks were not Play Mode tested. Older logs cannot establish quest state or which evolution notifications appeared.
