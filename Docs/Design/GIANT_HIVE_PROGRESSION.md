# Giant hive progression

Status: SUPERSEDED for hive building by HILL_MEGA_EVOLUTION.md (edge-spawn hives are off by default; the giant raid rules below still apply). Was implemented by code reading only, not tested in the editor (2026-10-28); compiles (checked 2026-11-01 release audit). Balance untested.

Code: `AnthillSystem.Colonies.cs` (HiveCap, HiveProgress, WantedHiveKind, CanBuildHive, FindHiveSpot), `AnthillSystem.Rings.cs` (HiveProtected, BandRaidAllowed), `AnthillSystem.cs` (TryLaunchRaid cap, NextWaypoint giants, merge cap). Tuning: `AnthillSettings` "Giant hive progression" header. Debug: F1 overlay line "Мерзости по видам".

## What was wrong (audit)
- Hives were allowed only in the OUTERMOST band (radius ~2700 m on the 6400 m map), so they clustered at the map edge forever.
- Kind (Brute/Titan/Horror) came from a hash of the position: no link to time, distance or toughness.
- No time gate (hives appeared as soon as cover hills existed), and `maxAbominations` was a flat cap with no growth.
- Giant raids were allowed only after their band woke (anger > 0.55 + ramp) and walked a slow random walk (bias 0.45, ~1.3 m/s net, ~40 min from the edge to the base).
- Rebuild after the player destroyed a hive was immediate (no cooldown); no cap on giant raids or on giants merging.

## Decisions
| Topic | Decision |
|---|---|
| Progress | `HiveProgress` = play time / hiveRampSeconds (4200 s) + up to 0.5 from kills (AngerKills). Derived from saved values, no new save state. |
| Cap | 0 before hiveFirstSeconds (1200 s); then lerp(hiveCapStart 2, maxAbominations 20) over 1200..4200 s (kills speed it up). ~7 at 30 min, ~16 at 60 min, 20 by ~70 min. |
| Where | Outer band as before (cover rule). From progress 0.5 the EXPANSION bands also build hives (own band awake, town of >= minHills+1). Red band never. |
| Kind | Chosen when the spot is picked: hardness = 0.5 progress + 0.5 nearness to the base, +-0.5 jitter. Titan from progress 0.2, Horror from 0.5. FindHiveSpot scores spots whose position-hash variant equals the wanted kind (+100000), so saves / models keep using the hash (no save field). |
| Rebuild | A town whose hive died waits hiveRebuildCooldown (300 s, not saved). A global hiveBuildInterval (90 s) spaces hive starts. |
| Giant raids | Hive raids bypass the band wake/ramp gate. Walk with giantBaseBias 0.85. Max maxGiantRaids (10) live at once, merged giant raid <= giantRaidMax (8). Hives still skip the adaptive musters. |

## Known gaps
- Not play-tested (compiles). Hive needs a young queen from a town in an eligible band, so real counts depend on supplies; the cap is an upper bound.
- Only 3 bands on the 6400 m map (900/1800/2700): inner hives sit in the middle band at best.
- Kind sampling is random-with-bias; with few hives a kind may be missing for a while.
- Cooldown timestamps are not saved (reset on load, harmless).
- Reaching the base takes ~15-25 min at bias 0.85 from the edge (untested).

## Implementation log
- 2026-10-28: progression, kind choice, cooldown, giant raid gate/bias/caps, overlay line, asset yaml values.
- 2026-10-28: hive building replaced by hill mega evolution (`legacyEdgeHives` off).

- 2026-11-05: fewer giants (late game flood): hiveLayMult 4 -> 14, hive soldierCap 10 -> 5, hive raidSoldiers 4 -> 1 (they leave one by one), maxGiantRaids 10 -> 6, giantRaidMax 8 -> 3. Untested balance.
- 2026-11-05: hive laying speed follows its own anger, `GiantAnger` = giants killed (`WorldStats.giantsKilled`, saved) / `giantAngerFull` (30), not the ordinary kill anger. Lay interval = lerp(`hiveLayMult` 14, `hiveLayMultAngry` 4, GiantAnger) x an ordinary queen interval. F1 overlay shows it.

- 2026-11-08: giants HP x0.2 (`AnthillSettings.giantHealthMult`, via `AntManager.RoleHealth`); hives still lay them as before.
- 2026-11-08: giants are no longer always elite (AlwaysElite = hunter || eliteBrood); they roll the normal elite chance.
- 2026-11-08: giant hives (abomination, mega tiers) and their raids are no longer all-giant: each soldier spawn is a giant with chance `hiveGiantShare` (0.1) x population / soldiers, so giants are ~10% of the whole population and the other soldiers are ordinary soldiers (`AntManager.HiveGiantChance`, `SpawnForGroup`). Group strength in tactics blends soldier and giant strength by that chance. Abstract fights still use the giant role for a giant group's soldiers. Not play-tested; hive pressure/Director budget not retuned.
- 2026-11-08: giants attack and defend: the giant leaders a hive sends to a muster are all giants (`AntGroup.allGiants`, `JoinGiantLeaders`, kept on split and merge), while the hill's own guards stay ~hiveGiantShare giants among ordinary soldiers. Raids are not saved, so the flag needs no save field.
- 2026-11-10: per-type caps (hiveKindMax 12/5/2 Brute/Titan/Horror, giantKindWaveMax 6/2/1; full type falls back to lighter one); lowered maxGiantRaids 6->3, giantRaidMax 3->2, maxAbominations 20->12 (code + AnthillSettings.asset). Not compiled/play-tested.
- 2026-11-12: storming giants leave the siege for a truck outside the walls within siegeGiantFocusRadius (170 m from the body centre) instead of siegeFocusRadius (60 m): the huge body made the lure work only 'under' them. Not play-tested.
