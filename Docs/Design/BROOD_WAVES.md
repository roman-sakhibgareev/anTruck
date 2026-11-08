# Brood waves, queen escape, level laying rate

**Status:** built 2026-11-01. Compiles (offline Roslyn check). Not play-tested yet.

## Problem (user report)
After you kill a hill's guard, one ant keeps coming out every `productionInterval` (12 s at L1, 2 s at L9). It never stops and you can't see when it will. It felt unfair. The user also wanted these changes:
- the queen gets her own laying limit, apart from the hill
- the queen who comes out runs to her allies, and if she is saved she plants a new hill in open ground
- higher levels lay only a little faster (L9 = 2x L1)

## What changed
- **Waves instead of a drip** (`AnthillSystem.Brood.cs`, called from `Produce`). While a hill is fought over (`aggro`, or its dome or ants were hurt within `broodSiegeMemory` = 20 s), normal production stops. Once the soldiers at home drop below one wave, a quiet timer runs (`broodWaveRest` 25 s at L1, -1 s per level, min 14 s). When it ends, a whole wave of soldiers is laid at once (`broodWaveSize` 4 at L1, +0.5 per level).
- **Laying under fire costs more:** wave ants cost x`broodSiegeCostMult` (3) food. A full L1 store (40) gives about 13 soldiers.
- **The queen's own brood** is separate from the hill's food. She can squirt `queenBroodBase` 6 x hill level (6 at L1, 54 at L9; was 12 + 4 per level) soldiers (L1 12, L9 44), at the old rate. It grows back at 0.1/s while she is inside and the hill isn't fought over. Her old free 1/s laying is gone. The field squirt (`AntManager.QueenLayDefenders`, 2-4 every 6-14 s within 60 m) takes from this brood. The amount left shows on her HP bar ("кладка N").
- **Queen escape** (`AnthillSystem.QueenEscape.cs`). Below `queenEmergeThreshold` (25%) she comes out and runs to the nearest living hill within `queenAllyRange` (1200 m since 2026-11-02; hills toward the truck count as farther). If there is none, she runs `queenFleeDistance` (250 m) straight away from the truck. She moves at x1.4 her walk speed and squirts soldiers behind her. She is **saved** once no truck is within `queenEscapeDistance` (130 m) or she reaches the ally. Saved, she leaves the old hill (it has no queen from then on and stops laying) and becomes an Expedition with `queenEscapeRetinue` (4) new workers. The Expedition walks to free open ground 40-220 m away (`IsFreeSite`, colony 0) and builds an L1 hill. Her HP there is capped at L1 HP. If the dome is destroyed while she runs, she keeps running from the ruins.
- **Queen size** grows with her hill: x(1 + `queenSizePerLevel` 0.1 per level above 1), so L2 = x1.1, L3 = x1.2, L9 = x1.8 (`SyncQueenAnt` -> `AntManager.SetSizeScale`, through `eliteScale`). Visual only; her hitbox uses the role size.
- **No queen = no spawns:** `Produce`, the waves and the queen laying already stopped without a queen. Shield-ant replacement now stops too. The brood bar reads "Нет королевы — не плодится".
- **Queen HP** was already equal to the hill's max HP (`SetAnthillLevel`). The `AnthillLevel.queenHealth` column is unused, and its tooltip now says so.
- **Laying rate per level** (`productionInterval`, C# defaults **and** `Assets/Prototype/AnthillSettings.asset`): 12, 10.7, 9.6, 8.7, 8, 7.4, 6.9, 6.4, 6 s. L9 lays 2x as fast as L1 (it was 6x).
- **Brood bar** under each hill's HP bar (`GameUI.UpdateBroodBar`): "Выводок N", "· волна через N с", or "Выводок иссяк".
- Hives (abomination) keep the old laying and never flee. `broodWaves = false` / `queenFlees = false` turn the features off.

## Decisions
| decision | why |
|---|---|
| Waves are soldiers only | they are defenders; workers come back from normal production once the fight ends |
| The rest starts only once home soldiers < wave size | kill the guard, then get a breather (L4D build-up/relax beat) |
| The food store is reused as the hill's brood | it already existed and is saved |
| The queen brood is not saved (`queenLaid`) | a reload refills her, which is minor |
| An escape is judged at her last seen position when she is dematerialized | the truck drove away, so she got away |
| A saved queen founds with colony 0 | "somewhere in open space", not part of a town's plan |

## Known gaps
- Not play-tested. Wave size/rest, the x3 cost and the escape distances are first guesses.
- A fleeing queen is not saved (`queenFleeing`/`queenOut` are not saved), so a reload puts her back inside.
- If she is dematerialized while a truck is still within 130 m of her last position, she respawns at the hill's entrance.
- The old hill after she escapes has no queen and only shows that on the brood bar; the model itself looks the same.
- There's no visual on the hill model for the brood (eggs/larvae); only the HUD bar.

## Implementation log
- 2026-11-01: brood waves + brood bar (AnthillSystem.Brood.cs, Produce hook, GameUI brood bar, AnthillSettings "Brood waves").
- 2026-11-01: queen's own brood instead of paying from the hill; queen escape and founding (AnthillSystem.QueenEscape.cs, QueenIntent flee branch, queen bar "кладка"); productionInterval L1..L9 = 12..6 s (asset too).
- 2026-11-01: queen brood x2 (12 + 4/level), regen 0.1/s; queen grows 6%/level; queenless hill: no shield replacement, brood bar says so.
- 2026-11-01: queen runs far before founding: `queenEscapeMinRun` 400 m from her old hill (allies closer are not flee targets), truck at least `queenEscapeDistance` 350 m behind, flee scan 450 m (asset too). Defender squirting checked in code (`AntManager.QueenLayDefenders`: 2-4 soldiers from her rear every 6-14 s while the truck is within 60 m, paid from her brood); not play-tested.
- 2026-11-02: user report: the queen ran away from the truck past a nearer hill, then turned. Cause: an ally had to be >= 400 m from the old hill and <= 500 m from her, a thin band. Now `queenAllyRange` 1200 m (asset too), a hill that lies toward a truck within `queenEscapeDistance` costs up to +600 m (`QueenTowardThreatCost`), and while running into open ground she re-checks every sim tick and turns to an ally as soon as one is in reach (`Anthill.queenFleeToAlly`, not saved). Compiles; not play-tested.
- 2026-11-02: user report: the soldiers the queen laid ran away, and the fleeing queen vanished. Causes: the laid soldiers were plain hill ants (hill leash from the hill centre, Retreat, go-home-to-heal, guard-radius run home), and on escape `TryFoundFromFlight` despawned her ant before the expedition spawned a new one. Now laid soldiers carry `Ant.queenGuard` (`AntManager.QueenGuardIntent`): while she is out they bite any truck within `queenGuardRadius` 90 m of her to the death, else run at her side; on escape the live queen ant and her surviving guards are reassigned to the new Expedition (guards become its soldiers) instead of despawning. Flag clears when she goes home/dies/the expedition builds. Compiles; not play-tested.
- 2026-11-04: user report: fleeing queen still vanishes while followed. Cause found by reading: when her hill's ruins timer ran out, `RemoveGroup` despawned the group's queen ant even though she was still running. Ruins now stay registered while `hasQueen && queenFleeing`. Compiles offline only; not play-tested (editor held by the user's running game).
- 2026-11-07: a materialized queen on the move leaves dark-blue blood drops behind her (`Blood.QueenDrop`, ring buffer of 256, `AnthillSystem.UpdateQueenTrails`). Not saved, not play-tested.
- 2026-11-08: queen size +10% per hill level (was 6%), queen's own brood = 6 x hill level (was 12 + 4/level; `queenBroodPerLevel` removed). Total brood of a L9 queen 54 (was 44), L1 halves 12 -> 6. Not play-tested; the queen collider/bite reach is not rescaled beyond `SetSizeScale`.
