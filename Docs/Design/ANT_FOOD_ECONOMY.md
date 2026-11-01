# Anthill food economy: every ant is paid for with gathered food

**Status:** built and sim-tested on 2026-10-22 (fast-forwarded `SimTick`/`MoveGroups` in Play Mode on a new game, nearest hill). Not tested by driving into a fight yet.

## Problem (user report)
Even the first anthill was hard to destroy: ants kept coming back after the player cleared everything around the hill.

## How spawning worked before
- **Free timer production** (`AnthillSystem.Produce`): the queen laid one ant every `AnthillLevel.productionInterval` (L1 12 s, L2 9 s, L3 6 s, L4 4 s) up to `workerCap`/`soldierCap` (soldier numbers x `lightSoldierCountMult` = 2). It cost nothing. Gathered supplies only filled the level bar and the young-queen bar.
- **Queen emergency laying** (`UpdateQueen`): below `queenEmergeThreshold` (25%) hill HP and under attack, the queen came out and laid **one ant per second** (`queenSpawnInterval`), up to 1.5x the caps. Also free. This was the main source of "endless" ants while the player shot the dome.
- **Help calls** (`AnthillSystem.Tactics`, `helpRadius` 160 m): nearby hills and groups send existing soldiers to a fight. They move ants, they don't create them.
- Also free and not tied to one hill: lone hunters (`AnthillSystem.Elites`), new hills from the band timeline (`AnthillSystem.Rings`). Unchanged.

## What changed
- `Anthill.food`: a store per hill. Every forager delivery adds its supplies to it (in `AddSupplies`), **in addition to** the level and young-queen bars. Those bars are not reduced, so the growth and expansion pace stays the same.
- `Produce` and `UpdateQueen` pay for every ant. A worker costs `antFoodCost`. A soldier costs `antFoodCost x SoldierStrength`, because a light soldier is half an old soldier. The queen out of the hill pays `x queenSpawnFoodMult`. If there is not enough food, nothing is laid. The production timer waits at one interval and does not bank laying time.
- Every hill starts with `startFood`: a new game, a newly founded hill, and old saves without the field (`AnthillSave.foodSaved` false). The store is capped at `foodStorePerLevel x level`.
- Debug: F1 overlay "еда x/cap" on the nearest hill; the group intents view shows "еда".

## Tuning (AnthillSettings, header "Food store")
| field | default | meaning |
|---|---|---|
| `foodEconomy` | true | off = old free production |
| `antFoodCost` | 2 | per worker (soldier = 1 with the light-soldier mult 2) |
| `queenSpawnFoodMult` | 1 | emergency laying cost multiplier |
| `startFood` | 30 | start stock (about 15-30 ants) |
| `foodStorePerLevel` | 40 | store cap per level (L1 40, L4 160) |

Refilling an empty L1 hill to its caps costs 35x2 + 50x1 = 120 food. A full store refills about a third of that.

## Test results (new game, 10 hills)
- Natural economy over 10 sim minutes: no hill starved. The average store went 34 -> 51, and the nearest hill held its caps (W35 S64) with a full store. Intact hills are as strong as before.
- The nearest L1 hill was cleared (all ants at home and in columns zeroed) with a full store of 40. Over 5 min it regrew 12 guard soldiers + 13 workers, then the store hit 0 and it stopped laying. After that it only grows from what those new workers bring home.
- Queen emergency with 0 food: nothing was laid in 20 s. With 20 food: 10 soldiers, then it stopped.

## Known gaps
- A cleared hill's new workers start foraging again, so it slowly recovers if left alone. This is intended: kill the workers or the dome.
- Hives (abomination) pay too. Their workers easily cover a giant every 50 s.
- Night stops foraging, so hills live on the store at night.
- `AnthillSettings.asset` on disk has no food fields yet, so it uses the C# defaults until the asset is saved again.

## Implementation log
- 2026-10-22: food store added (AnthillSystem.Produce/UpdateQueen/AddSupplies, AntGroups.Anthill.food, SaveData.AnthillSave.food/foodSaved, AnthillSettings "Food store"). Defaults were 40/60 at first, then lowered to 30/40 after the first test.
- 2026-11-01: a fought-over hill lays in paid waves (x3 cost) instead of the drip/queen 1/s; the queen's squirt pays too. See BROOD_WAVES.md.
