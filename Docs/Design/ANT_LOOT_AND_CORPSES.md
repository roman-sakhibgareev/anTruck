# Ant loot and corpse lifecycle

**Status:** Method extraction implemented on 2026-11-16; exact source reconstruction and main script/meta preservation verified. Compilation evidence is recorded in [architecture maintenance](ARCHITECTURE_MAINTENANCE.md). No new live/visual verification.

## Where the code is

- `Assets/Scripts/Game/AntManager.Loot.cs`: LootKindOf, GetLoot/ReturnLoot, UpdateCarry, StoreLoot coroutine, DropLootNow, UpdateLootPiles/ClearLootPiles and lazy AnthillSystemRef lookup.
- `Assets/Scripts/Game/AntManager.Corpses.cs`: UpdateCorpses, ReleaseCorpse and AddCorpse.
- `AntManager.cs`: main-loop scheduling, kill/reset/visual release paths, all existing fields and tuning constants. AntManager.Animation.cs still owns state/flash transitions.

## Development contract

- **Entry points:** UpdateCarry runs from the existing ant update; UpdateLootPiles and UpdateCorpses retain their existing manager update call order. Attacks, damage/condition changes, thief behavior, death and resets keep calling the same pool/drop/release methods.
- **Owned state:** Ant owns carrying/grab/drop state, loot references, corpse age and vertical offset. Manager owns lootPool, lootPiles, staleScratch/pilesSeen, lootRoot, cached anthillSystem, corpses and ant pool. These fields, CargoScale/CargoBob/CargoSway, inspector tuning and prefab references remain in the main file at their original relative locations and initialization order.
- **Dependencies:** Forager state and AnthillSystem.Foragers; seeded manager RNG and distance/terrain queries for piles; carry sockets, animation states and timers for grab/drop; Unity time/coroutines for storage; ReleaseVisual and ant pooling for corpse release. These are shared-state partials, not independent gameplay services.
- **Focused check:** for exact moves, reconstruct the original main source, compare new method bodies verbatim, verify original meta/retained field ordering, compile and query the incremental console. Changes to pooling, coroutine/reset handling, carry timing or sinking additionally need a targeted isolated live check following [current test rules](AGENT_WORKFLOW.md#workflow-rules). Never use player saves.

## Decisions and deviations

| Decision | Reason |
|---|---|
| Keep separate loot and corpse partials | Carry/forager pooling and corpse expiry are distinct responsibilities with different callers. |
| Retain fields/constants and lifecycle callers in the main file | Preserve serialized identity, initialization order and the existing update/death/reset ordering. |
| Move existing methods without redesign | This pass improves navigation without changing item selection, pool behavior, grab/drop timings, coroutine lifetime or corpse limits. |

## Known gaps

Shared manager dependencies remain. No new claim about visual appearance, pool/coroutine edge cases, runtime performance or measured task token savings. Existing cargo clipping/bob limitations in [ant movement](ANT_MOVEMENT.md#legless-ants-and-bigger-cargo-2026-10-17) remain unverified.

## Process notes

No scene rebuild, new serialization, saved-ID changes, prefab edits or permanent test infrastructure are needed for this structural move. Preserve the public LootKindOf API and existing call sites when extending it.

## Implementation log

- 2026-11-16: Extracted 209 unchanged loot lines and 53 unchanged corpse lines. Original fields/constants and main script/meta preserved; focused source/compile evidence in ARCHITECTURE_MAINTENANCE.md.
