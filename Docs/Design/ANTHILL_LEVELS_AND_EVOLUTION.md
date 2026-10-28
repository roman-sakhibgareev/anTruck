# Anthill levels 5-9 and evolution progress

Status: implemented, not compiled/verified in the editor.

## Where
- `AnthillSettings.levels` (9 entries), `PlacementLevels`, `MaxDiameter`, `TopDiameter`; `AnthillSystem.CanGrow`/`AddSupplies`; `AntAssetBuilder.SetupAnthillLevels`.
- `Evolution.Progress/HillKills/NotifyHillKill`; `AnthillSystem.AnthillsDestroyed` (already saved) is the hill-kill counter.

## Decisions
| Topic | Decision |
|---|---|
| Models L5-L9 | Own Blender models `H06..H10_Anthill_L5..L9` (diameter 71/83/94/106/118 m, height 25/29/34/38/42, scale 1); L4 x1.2-2.0 only as fallback if a model is missing (`SetupAnthillLevels`). |
| Stats | Continue the curve (health 12k-38k, caps 140/110 .. 270/220, faster production, supplies 4200/6500/9500/13500; L4 now needs 2600 to grow). |
| Spacing | `MaxDiameter` = L4 size (site planning unchanged, hill density same). Hills grow past L4 only if no living hill overlaps the bigger dome (`CanGrow`); otherwise the bar waits full. |
| Saves | Hill level is saved as an int; old saves (level <= 4) load unchanged. Arrays `shieldQuota`/`moundSlots` clamp, so an old settings asset keeps working. Builder resets the level table once (length changed), which drops inspector tuning of levels. |
| Hive | Abomination uses `settings.abomination`/`hiveModels`, unaffected. |
| Evolution | Progress = max(kills + hill kills, kills x 2); thresholds unchanged (360/1350/3300). Queen kill still counts 10 kills. Hill kill = 1. Debug overlay shows both. |

## Known gaps
- L5-L9 models are procedural (not hand-sculpted) and not yet seen in Play Mode; no LODs, no `_QueenSeat` (same as H04).
- Level-5+ hills only appear by growth (spawns planned at L<=4).
- Kills x2 makes pure ant-killing evolve twice as fast as before (intended).

## Implementation log
- 2026-10-28: levels 5-9, CanGrow, evolution progress rule.
- 2026-10-28: H06..H10 models (Intact/Damaged/Ruins/Collider/Collider_Ruins + 10-14 Hole/HoleIn/Spawn/Ground markers; first pass had terraces/arches/palisade, since replaced (see next lines); ~7-11k tris Intact). Source `Docs/Blender/scripts/hills_l5_l9.py`; postprocessor accepts `H10_`; builder skips missing FBX and falls back to scaled L4.
- 2026-10-28: look redone to match L1-L4 (the terraces, spires, arch "mouths", gate arches and palisade of the first L5-L9 pass are gone): smooth dome with the H04 profile, small rimmed round holes, needles/twigs/pebbles. Same marker names and counts (10-14 holes), same collider. Abominations A/B/C: giant maw tubes and the flesh "tongue" strips removed from Intact/LODs/Damaged, replaced by small round holes high on the dome (`Docs/Blender/scripts/abomination_holes.py`; Hole/HoleIn markers moved onto them, Spawn/Ground unchanged). Not yet seen in Play Mode.
- 2026-10-28: fix: L5-L9 Collider now smaller than the dome (was poking out as a grey cone); abomination FBXs re-exported with root rotation 0 (they stood on edge, 90 deg X, after the Blender round trip). Showcase rebuilt.
- 2026-10-28: L5-L9 v3: holes at random angle/radius (best-of-80 spacing), lumpy outline, patchy soil/needle zones, much more random debris (dark rocks, flat light stone plates, thin twigs/needles). Abominations: floating tooth arcs left over from the maw removal deleted. L1-L4: overlapping entrances separated by rotating craters about the vertical axis (L2 hole 1, L3 holes 2/5, L4 holes 1/2/4/5/7/9; markers moved along, craters re-seated on the dome). Showcase rebuilt.
