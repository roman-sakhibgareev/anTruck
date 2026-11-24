# More ants, ruined villages and dirt mounds

**Status:** built, compiled, scene rebuilt and checked in Play Mode (town placement, village looting, mound build/damage/rise, sim cost). Blender heap models integrated (2026-10-09). Balance not played through.

## What the user asked for (2026-10-09)
1. More ants on the map so more of them roam.
2. Abandoned villages become a good place to gather resources **and** to found anthill towns.
3. Roaming groups get better quality: more soldiers to defend.
4. Ants build heaps around their anthills that act as walls.
5. Note what is needed from the Blender agent.

## Where the code is
- `AnthillSettings.cs`: new headers "Ruined towns" and "Dirt mounds"; `VillageSite[] villages` (hidden, written by the scene builder); `antsV4Migrated`.
- `AnthillSystem.Villages.cs` (new): village lookup, loot spots (`PickVillageForageSpot`), hill spots in villages (`FindVillageHillSpot`), start towns (`TryVillageStartTown`), front towns (`FindVillageFrontSpot`), reports.
- `AnthillSystem.Colonies.cs`: `GenerateColonies` tries a village for the first `villageStartTowns` far towns; `PlanExpedition` tries a village before the open-ground `FindFrontSpot`.
- `AnthillSystem.cs`: `PickForageSpot` (village first), `DeliverForager` (loot multiplier), `SimTick` (`UpdateMounds`), `SetAnthillLevel` (`RemapMounds`), save/restore of `moundMask`/`moundProgress`, `SplashHills` also splashes mounds.
- `AnthillSystem.Mounds.cs` + `AntMound.cs` (new): the wall.
- `ProjectileSystem.cs`: a shot that stops on a heap damages it. `MapLayers.IsFreeGround` ignores heaps.
- `PrototypeSceneBuilder.cs`: `antsV4Migrated` block (the numbers below) and the village export after `HiddenTruckBuilder.Build`.
- Debug: F1 buttons "Насыпи вокруг ближайшего/ВСЕХ муравейников", "→ к ближайшей деревне"; `DebugOptions.MoundReport()`, `VillageReport()`; `ColonyReport()` tags village towns.

## How it works
**More ants.** `antsV4Migrated` sets: 18 starting towns (was 11), 3 near; 3-4 hills per town (was 2-3); `maxAnthills` 150 (was 90); start population 20-30 workers / 16-26 soldiers (was 15-25 / 10-20). Result in a test game: 59 hills at the start (was ~25), 64-66 after 13 game minutes, ~7000 ants in the abstract sim.

**Roaming quality.** Raid size per level 14/20/28/40 -> 18/25/35/50 soldiers (`soldierCap` raised 25/40/60/85 -> 32/50/75/105 so the hills can actually hold them); forager columns get 1 escort per 2 workers (was 4); expedition escort 5 -> 9 soldiers; hunters at most 3/4/6/8 by tier (was 2/3/4/6); `maxElites` 14 -> 20, `raidEliteFactor` 2 -> 2.5.

**Villages as ant ground.** The scene builder writes every village (centre, radius = street length/2 + 40, house count) into `AnthillSettings.villages`.
- *Loot:* with `villageForageChance` a forager column goes to a village within `villageForageRadius` of its hill (weighted by house count and nearness) instead of a random spot; it brings home `villageLootMult` x the supplies; the village is empty for `villageLootCooldown` s (not saved: resets on load). The multiplier is derived from the column's target spot, so no save field is needed.
- *Towns:* `villageStartTowns` of the far starting towns and, with `villageSettleChance`, the front line's new towns settle in a village (the colony centre = village centre, the first hill on the nearest free ground). Later hills of that town use the normal `FindTownSpot` around the centre.

**Mounds (retired 2026-11-23).** Perimeter walls are disabled for every level (`MoundSlots` returns zero). Synchronization clears old saved mound masks/progress and removes any instantiated walls; workers and debug commands cannot rebuild them. Serialized fields remain for compatibility. The following describes the previous system. Per hill: `moundSlots[level-1]` slots (5/8/11/14) on a ring `moundGap` from the dome; the workers at home (at most 10 count) add progress, `moundBuildSeconds` s per heap for 10 workers, not while the hill was hit in the last 10 s; the slot facing the player's base is built first. State is two numbers on the hill (`moundMask`, `moundProgress`), saved. Real heaps (`AntMound`: model + box collider on the scenery layer) exist only when a truck is within `moundViewRadius`. Trucks collide with them, shots stop on them and wear them down (`moundHealth` 260 x tier), blasts hurt them (60% of the damage); a destroyed heap clears its bit and the workers rebuild it. A level-up remaps the built heaps to the nearest slots of the bigger ring. Ants walk over heaps (ants are not physical in this game).

## Decisions and deviations
| Decision | Why |
|---|---|
| "Abandoned cities" = the generated **villages** (74 of them) | the map has no other settlement kind; they already carry houses, some are "infested" visually |
| Runtime learns villages through an array in `AnthillSettings`, written at scene build | the generator is editor-only; saves nothing in the save file |
| A village town's hills sit on free ground in/around the village, with room for the biggest dome | houses are baked into chunk meshes and cannot be removed; a smaller reserved radius would let level 3-4 domes grow through houses. Cost: fewer village towns fit than the 5 asked for in dense villages (all 5 placed in the test) |
| Looting cooldown not saved | cheap; a loaded game may loot a village twice in a row once |
| Loot multiplier derived from the target position | avoids a save change on `ForagerSave` |
| Mounds are numbers + on-demand objects, not scene objects for every hill | 150 hills x up to 14 heaps = ~2000 colliders otherwise |
| Mound ring on the scenery layer | that is the layer shots and `IsFreeGround` already use; trucks collide with it by the default matrix. `IsFreeGround` skips heaps so a new town's hills are not blocked by old walls |
| Ants are not blocked by the walls | ant movement has no physics at all; real blocking would need pathing around the ring. The ring's gaps look like gates |
| Placeholder heap = squashed sphere in dirt colour | used only when `moundModels` is empty; the Blender models (`W01_Mound_A/B/C`, `_Worn`) arrived the same day and are wired by the scene builder (`moundModels`, `moundWornModel`); the worn model replaces the heap below 50% health |
| Hives (abominations) get no mounds | they have their own huge models |
| Looting rate (0.4 chance, x2 supplies, 240 s cooldown) was lowered after the first test | with 0.55 / x2.2 / 150 s, 59 of 74 villages were "looted" at the same time after 13 minutes |

## Known gaps
- **Balance not played.** More hills + village loot speed up expansion and levelling; the front-line pace over a full session, supply income and the 150-hill cap are untested. Raids of 18-50 soldiers are untested against the base defence.
- Mound placement checks only the ring centre height, not slopes; on steep ground heaps may float or sink a bit.
- Heap damage is by distance for blasts (no line of sight); hit points are not saved (a loaded game has full-health heaps).
- Village towns: `FindTownSpot` radius is the normal `townRadius` around the village centre; towns in dense villages may stay small (1-3 hills) and then the next queens go to the front instead.
- Not looked at in the game view: the village town's hills among houses (only the loot columns were seen), a truck driving into a heap, heaps on a hill during a fight.
- The minimap does not mark villages.
- The first `NewGame` of the test run deleted the user's slot 1 files; world file restored from a backup, its `.marks` (tyre tracks / blood) and `.bak` were lost.

## Process notes
- **Scene rebuild needed** after checkout (Tools > Truck Prototype > Build Scene): it fills `AnthillSettings.villages` and runs `antsV4Migrated`. The rebuilt `SampleScene.unity` and `AnthillSettings.asset` are committed; generated chunks stay ignored (see BIG_MAP doc).
- Left out of the commit as before: `AntAnimator.controller`, `.mcp.json`, `Assets/Editor/`, `blenderAgentDirectory/`, `fromBlender/`.
- Test recipe: new game, `timeScale 30`, then `DebugOptions.VillageReport()`, `MoundReport()`, `ColonyReport()`; F1 mound buttons for a visual check.

## Bug 2026-10-17: giant stretched "wedge" on the ground (heap scale applied twice)
User screenshot (night, hill fight): a huge dark-red wedge lying across the ground, "something the ants build, but not the hill". It was a **dirt heap**, 15-20 m long by design, drawn 200-350 m long.
- **Cause:** with a Blender model, `AntMound.Create` put the size `(length, height, depth)` on the instantiated model, but `Apply()` (heap rising) and `Damage()` (heap shot) overwrite `Visual.localScale` with the same size. Parent x child = size squared: 17 m -> ~290 m, 2.5 m -> 6 m high. Measured before the fix: `W01_Mound_A` renderer bounds 353 x 34 x 106 m. The worn-model path was already right (unit model, size on `Visual`), the ball placeholder too, so only fresh model heaps that rose or took a hit blew up. Night + P_MoundDry tint + horizon fog made it dark red; the yellow lines in the shot are the weapon range ring, not part of it.
- **Fix:** `AntMound.Create` keeps the model at scale 1 and sets the size on `Visual` only. Heap bounds after: 6-20 m.
- **Captures:** `Docs/Design/img/mound_squared_before.png` / `mound_squared_after.png` (temporary camera, day, same heap-ring kind of spot).
- **Gaps:** other heaps of the same ring that had not yet been hit looked fine before the fix, so only some were huge in a given fight. Not re-checked in a player build. No PS1 shader involvement (vertex snapping was not the cause), so PS1_STYLE.md is unchanged.

## Blender
Delivered and integrated (see log). Request row 5 in `Docs/Blender/REQUESTS.md`, brief `Docs/Blender/MOUND_BRIEF.md`: dirt heap models (3 variants + worn), optional village loot-pile prop. Nothing else is needed: village towns reuse the anthill models; ruined/infested house models already exist.

## Implementation log
- 2026-10-09 (later): Blender models integrated: copied to `Assets/Models/Props/Mounds`, `AntMound` swaps to `W01_Mound_Worn` below half health, builder wires `moundModels`/`moundWornModel`; seen in Play Mode. `P_Loot_Pile` still unused (no village marker yet).
- 2026-10-09: village export, loot and town founding; `AnthillSystem.Mounds` + `AntMound`; ants/escort/raid numbers (`antsV4Migrated`); debug buttons; scene rebuilt; Play Mode checks (18 towns, 5 in villages, 153 heaps built after 13 min, heap hit/blast/clear verified, SimTick 0.31 ms with 1300 groups); loot rate lowered after the test.
- 2026-10-17: fixed heap model scaled twice (giant wedge), see Bug section.
