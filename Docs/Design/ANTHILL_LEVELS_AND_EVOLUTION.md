# Anthill levels 5-9 and evolution progress

Status: implemented; compilation and all 36 model-state previews checked 2026-11-23 without Play Mode. All 162 authored ordinary-anthill entrance rays have nearby backing; ruined models/colliders stay at or below 0.35 m above flat ground. Driving on uneven terrain is not play-tested.

## Where
- `AnthillSettings.levels` (9 entries), `PlacementLevels`, `MaxDiameter`, `TopDiameter`; `AnthillSystem.CanGrow`/`AddSupplies`; `AntAssetBuilder.SetupAnthillLevels`.
- `Evolution.Progress/HillKills/NotifyHillKill`; `AnthillSystem.AnthillsDestroyed` (already saved) is the hill-kill counter.

## Decisions
As of 2026-11-17, delivered supplies advance the hill level bar at 0.5 per supply. Food and young-queen progress still receive the full delivery; `QueenNeed` uses the level's queen cost times the existing crowd factor (removed the previous x2). At equal deliveries, upgrades take twice as long and young queens cost half as much. Saved progress is preserved.

| Topic | Decision |
|---|---|
| Ground placement | Every level and hive variant is sunk by 5% of its scaled height, including state meshes, colliders and entrance markers. |
| Ruins | Meshes and matching colliders are flattened vertically to leave at most 0.35 m of rubble above flat ground after the placement offset. Imported FBX axis rotations are preserved. |
| Models L5-L9 | Missing soil bodies rebuilt from `Docs/Blender/scripts/hills_l5_l9.py`; original L1-L4 entrances have recessed opaque backing. Imported soil shells render from both sides; no runtime sphere overlay. Own Blender models `H06..H10_Anthill_L5..L9` (diameter 71/83/94/106/118 m, height 25/29/34/38/42, scale 1); L4 x1.2-2.0 only as fallback if a model is missing (`SetupAnthillLevels`). |
| Stats | Continue the curve (health 12k-38k, caps 140/110 .. 270/220, faster production, supplies 4200/6500/9500/13500; L4 now needs 2600 to grow). |
| Spacing | `MaxDiameter` = L4 size (site planning unchanged, hill density same). Hills grow past L4 only if no living hill overlaps the bigger dome (`CanGrow`); otherwise the bar waits full. |
| Saves | Hill level is saved as an int; old saves (level <= 4) load unchanged. `shieldQuota` clamps; perimeter mounds are retired and old mound state is cleared during synchronization. Builder resets the level table once (length changed), which drops inspector tuning of levels. |
| Hive | Abomination uses `settings.abomination`/`hiveModels`; the same ground offset and low-rubble rule apply. |
| Evolution | 5 tiers. Tier reached by EITHER ant kills alone OR fewer kills + anthills destroyed: green 1000 or 500+10 hills, blue 3000 or 1500+20, red 8000 or 3000+30, black 16000 or 6000+40. Queen kill = 10 kills. HP x 1/1.6/2.5/4/6, damage x 1/1.4/2/3/4 (black values are a guess, not specified). Old rule max(kills+hills, kills*2) dropped: hills never counted in practice. |

## Known gaps
- L5-L9 models are procedural (not hand-sculpted) and not yet seen in Play Mode; no LODs, no `_QueenSeat` (same as H04).
- Level-5+ hills only appear by growth (spawns planned at L<=4).
- Black (tier 4) uses the dark tint; mega hives still cap at tier III; hunter/leafcutter/burrower tables clamp to their last entry for tier 4.

## Implementation log
- 2026-10-28: levels 5-9, CanGrow, evolution progress rule.
- 2026-11-01: evolution rework: two-path thresholds (kills, or kills + hills), new black tier 4; `Evolution.Reached/NextGoalText`, `Progress/KillsToNext/EvolutionSlowdown` removed. Uncompiled.
- 2026-10-28: H06..H10 models (Intact/Damaged/Ruins/Collider/Collider_Ruins + 10-14 Hole/HoleIn/Spawn/Ground markers; first pass had terraces/arches/palisade, since replaced (see next lines); ~7-11k tris Intact). Source `Docs/Blender/scripts/hills_l5_l9.py`; postprocessor accepts `H10_`; builder skips missing FBX and falls back to scaled L4.
- 2026-10-28: look redone to match L1-L4 (the terraces, spires, arch "mouths", gate arches and palisade of the first L5-L9 pass are gone): smooth dome with the H04 profile, small rimmed round holes, needles/twigs/pebbles. Same marker names and counts (10-14 holes), same collider. Abominations A/B/C: giant maw tubes and the flesh "tongue" strips removed from Intact/LODs/Damaged, replaced by small round holes high on the dome (`Docs/Blender/scripts/abomination_holes.py`; Hole/HoleIn markers moved onto them, Spawn/Ground unchanged). Not yet seen in Play Mode.
- 2026-10-28: fix: L5-L9 Collider now smaller than the dome (was poking out as a grey cone); abomination FBXs re-exported with root rotation 0 (they stood on edge, 90 deg X, after the Blender round trip). Showcase rebuilt.
- 2026-10-28: L5-L9 v3: holes at random angle/radius (best-of-80 spacing), lumpy outline, patchy soil/needle zones, much more random debris (dark rocks, flat light stone plates, thin twigs/needles). Abominations: floating tooth arcs left over from the maw removal deleted. L1-L4: overlapping entrances separated by rotating craters about the vertical axis (L2 hole 1, L3 holes 2/5, L4 holes 1/2/4/5/7/9; markers moved along, craters re-seated on the dome). Showcase rebuilt.
- 2026-11-07: queen's construction site now has a dug rim of dirt clods, spoil heaps and pellets (Blender `AnthillSite_Dig`, Resources/Anthill) that grows in at build start, plus dust puffs while workers dig (`AnthillView.ShowSite/UpdateSite`, called from `StartBuilding`); removed with the expedition view. Not compiled or seen in Play; no fade-out when the hill completes.
- 2026-11-08: tier speed x1.1/1.2/1.3/1.5 (green..black; `Evolution.SpeedMult`, applied to target walking speed in `AntManager`) and kill reward (bio and XP) x1.1/1.2/1.3/1.5 (`Evolution.RewardMult`, `GameManager.OnAntKilled`). Before, tiers only scaled HP and damage. Not play-tested; Director not retuned (faster ants raise raid threat slightly, rewards are outside its budget).
- 2026-11-08: giants' hives (Abomination_* models) and thin hill materials (needles, twigs) were see-through from behind: `AnthillView.DoubleSideHoles` now makes every hive material double-sided and also Hole/Needles/Twig/Maw/Sac/Larva on any hill model (before only *Hole*). Same view code serves hills on town buildings, so both are covered. Not checked visually (no editor run); if it still shows through, the mesh normals need a Blender pass.
- 2026-11-09: L5+ placeholder models had almost no solid soil (only sticks/rubble), so hills looked see-through. AnthillView.BuildSoilDome adds a runtime soil-material dome (level diameter/height) to Intact and Damaged for Anthill_L5+. Seen from the shaded side the dome looks dark; not fully verified in daylight. Real fix = proper L5+ models (Blender).
- 2026-11-09: big hills get extra exits at runtime (`AnthillView.AddExtraEntrances`): total about diameter/4.5 (L5 71 m: 16, L9 118 m: 26, was 10-14), dark pit + soil rim discs on the dome with Spawn/Hole/HoleIn/Ground markers; hidden in ruins; abomination hives skipped. Not play-tested (check placement on the dome and that ants use them).
- 2026-11-09: giant ants (A/B/C) get a third of the normal evolution stripe coverage (`AntManager.TierBlock`, `GiantStripeShare`), they were fully covered. Elite giants with their own stripe block are unchanged. Not play-tested.
- 2026-11-10: ants walked straight through hills: commit 90b5458 (filed as a stripe tweak) had dropped the hill-dome avoidance and `KeepOutOfCircle` when ants were made to walk over props, and hills have no climb surface. Restored both for all hill sizes (queen still exempt). Not play-tested.
- 2026-11-10: ants climb and descend props at 0.75 x their run speed (`ClimbSpeedShare`), was a flat 9 m/s up / 12.6 down. Not play-tested.

- 2026-11-12: Evolution tiers 3 yellow (between blue and red) and 6 white (last); MaxTier 6, kill/hill thresholds lowered ~20% (faster build-up).

- 2026-11-12: hive LOD2 (all of Abomination A/B/C) has no soil body (loose triangles, spikes hanging in air, parts to -52 m underground), so far away hives looked broken: `AnthillView.DropHiveLod2` keeps LOD0 + LOD1 only. LOD0/LOD1 look fine. Known: B Collider is ~25 m taller than the model (130 vs 106 m), A/C colliders much lower; a proper LOD2 needs a Blender pass. Not play-tested.

- 2026-11-15: White combat multipliers/thresholds retained as intentional near-impossible endgame. Separate XP evolution multipliers and stronger heavy-ant payouts: ENDGAME_BALANCE.md; biomass evolution multipliers unchanged.
- 2026-11-23: removed the L5+ runtime sphere overlay, which hid the imported mound profile and entrances. All anthill materials now render both sides, including soil: views into entrances retain the inner/far wall instead of seeing through culled back faces. Source inspection only; compilation and visual verification are tracked by the current change.

- 2026-11-23: actual imported-model previews disproved the earlier source-only soil diagnosis: L5-L9 bodies were missing, and double-sided rendering alone did not close L1-L4 tunnels. Rebuilt all nine ordinary model prefabs from repaired FBX; added inset backs to original entrances and surface cuts/closed funnels to generated entrances. Retired perimeter wall mounds; applied the 5% height offset and low rubble to all nine levels and three hive variants. Editor-only previews and entrance rays passed; no player saves or Play Mode used.
