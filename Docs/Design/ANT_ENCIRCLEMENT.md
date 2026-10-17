# Ant encirclement, scattered hills, floating-hill fixes

**Status:** SUPERSEDED (incl. the 24 scattered hills at start) while `bandsEnabled` (2026-10-17) by the multi-band model in ANT_RINGS.md; this single tightening ring stays as the legacy path (`bandsEnabled = false`). Was: BUILT, compiles (0 errors), scene rebuilt, one x20/x40 run in the editor (see "Verified"). Balance (ring speed, scatter count, raid gate) untested by a human; the floating bug was NOT reproduced, the fixes are for the suspects found by reading code.

User report (x40 run): hill spots had "haunted ground" floating in the air that could be noclipped; ants only built towns; they raided from the map border instead of surrounding the base starting at the border; wanted some single hills from the start, some near the middle.

## Where the code is
- `Ants/AnthillSystem.Encircle.cs` (new): ring state (`RingRadius`), `UpdateRing`, `TightenRing`, `MayRaid`, `FindRingSpot`, `EncircleReport`.
- `Ants/AnthillSystem.Colonies.cs`: `AntColony.solo`, `GenerateScatteredHills`, `CreateSoloColony`, `PlanExpedition` (ring spots), far-town distance now linear.
- `Ants/AnthillSystem.cs`: `TryLaunchRaid` calls `MayRaid`; `SimTick` calls `UpdateRing`; `SunkViewPosition` (used by `CreateAnthill` and `StartBuilding`); save/restore of `solo`, `ringRadius`, `ringPatienceTimer`.
- `Ants/AnthillSettings.cs`, header "Encirclement": `scatteredHills`, `scatterMinDistance`, `ringEnabled`, `ringStart`, `ringBand`, `ringStep`, `ringMin`, `ringSectors`, `ringCoverage`, `ringHold`, `ringPatience`, `ringMaxTravel`, `raidReach`. Flag `ringV5Migrated` (sets `colonyStartDistance` 1100, `maxAnthills` 220) in `Editor/PrototypeSceneBuilder.cs`.
- `Save/SaveData.cs`: `ColonySave.solo`, `AntWorldSave.ringRadius/ringPatienceTimer`.
- Floating/noclip: `Ants/AnthillSystem.Mounds.cs` (`CreateMound` fits heaps to the ground), `Ants/AntMound.cs` (collider from rise > 0.3), `Ants/AnthillView.cs` (dome collider from rise >= 0.5), `Truck/TruckEntity.cs` (ContinuousDynamic).
- Debug: F1 button "Кольцо осады: сузить на шаг"; `DebugOptions.EncircleReport()` (static, for eval).

## How it works
- **Scattered hills:** `scatteredHills` (24) one-hill "solo" colonies at game start, bearings by golden angle, distance uniform from `scatterMinDistance` (700 m) to the map edge. A solo hill never grows into a town; its young queens found another single hill on the ring.
- **Ring:** `RingRadius` starts at `ringStart` (3000 m; the map edge clips it per bearing). 16 compass sectors. A hill within `[ring - 2*band, ring + band]` covers its sector. When >= 70% of sectors are covered for `ringHold` (60 s) the ring tightens by `ringStep` (350 m); it also tightens after `ringPatience` (900 s) regardless, so a stuck ring cannot freeze the game. Final ring `ringMin` = 450 m (the siege).
- **Founding:** young queens (solo hills and full towns) go to the empty ring sector nearest in bearing to their own hill, within `ringMaxTravel` (1400 m); the new hill is a solo colony. Towns still fill themselves up to `townMaxHills` and still use the "town in front" step; the old "found a new town one step towards the base" is now only the fallback when no ring spot exists.
- **Raid gate:** a hill may launch raids only if it is within `max(ring - band, ringMin + 2*band) + raidReach` of the base. Hills outside (border, the ring still being built) hold their soldiers. Hills the ring has moved past and hills close to the base raid. At the final ring everything may raid.

## Decisions and deviations
| Decision | Why |
|---|---|
| Ring = hills of one ring raid only after the ring has moved inward | "surround first, then storm", from the user's wish; avoids raids from the border |
| Hills inside the ring (random scattered ones, near towns) may raid from the start | user said some random hills near the middle are fine |
| Patience timer (900 s) tightens the ring even if coverage is low | coverage of 70% may never be reached when queens are slow/blocked |
| Floor on the raid gate (`ringMin + 2*band` = 950 m) | first test: at ring 550 m the gate was 300 m and ALL 181 hills were blocked; fixed after the run |
| Far starting towns now uniform in distance (not sqrt-biased to the border), `colonyStartDistance` 1700 -> 1100 | filled the 1100-1700 m hole; the border is covered by the ring and singles |
| `maxAnthills` 150 -> 220 | the 24 singles + ring hills would hit the cap and waste young queens (`TryExpedition`) |
| Solo colonies count as shields (`CountShields`) | not changed; singles in front of a town now help trigger abomination hives. Not tuned |
| Correction to my earlier statement: there is no `ANT_COLONIES.md`; colony design is in `ENEMIES_ELITES_AND_NEW_TYPES.md` and the header of `AnthillSystem.Colonies.cs` | |
| Floating fix is by suspects, not by a reproduced root cause | see Known gaps |

## Floating / noclip hill parts (suspects fixed)
1. Dirt heaps were one long box placed at one ground sample, level: now sampled at both ends and both sides, tilted along the slope and sunk to the lowest point (`CreateMound`).
2. Heap collider was off until rise > 0.6; now from 0.3, with `Physics.SyncTransforms()`.
3. Construction view had no footprint sinking and no collider until built; now `SunkViewPosition` (centre + two rings of 8) and the dome collider from rise >= 0.5 (also kept off by `ApplyState` until then).
4. Truck rigidbody was Discrete: at x40 it can pass through a dome or heap in one physics step. Now `ContinuousDynamic`.

## Known gaps
- The floating/noclip report is not reproduced. A coarse audit (28 heaps, all colliders on, worst hang 0.7 m by AABB corner samples) does not prove the visual is right. Check by eye at x1 and x40.
- Not tested: the truck driving into domes/heaps at x40 after the change; save/load round trip of `solo`/`ringRadius` (code written, not run); old saves load with ring at `ringStart` and no solo hills.
- Test run (x20/x40, 1 seed): ring went 3000 -> 450 m in about 2400-4000 game s; the cap of 220 hills was reached; 1013 raids launched by t=4061. That is faster than I would like for x1 play; tune `ringPatience`/`ringHold`/`ringStep`.
- Coverage counts only living built hills; hills under construction only block double-founding.
- The first ring is covered ~10/16 at the start by the random hills already in the band, so the first step normally comes from the patience timer.
- Not balanced: raid strength from hills near the middle at the start (they raid from t=0 after the grace period).

## Process notes
- Rebuild the scene (Tools > Truck Prototype > Build Scene) so the `ringV5Migrated` migration applies to `AnthillSettings.asset` (already done in this session's editor).
- New fields have field-initialiser defaults for existing assets.
- Committed together with some small earlier uncommitted hunks in `AnthillSystem.cs`, `DebugOptions.cs`, `AntMound.cs` (`[NonSerialized]`) and `TruckEntity.cs`; unrelated files (day-night, base gate, scene, menu) were left out. `Assets/Scenes/SampleScene.unity` was rebuilt by the scene builder and is not in the commit.
- No Blender assets, no new key bindings.

## Implementation log
- 2026-10-10: designed with the user (ring tightens, singles). Built scattered hills, ring, raid gate, floating fixes. First x20/x40 test showed the raid gate blocking every hill at ring 550 m; added the 950 m floor.
