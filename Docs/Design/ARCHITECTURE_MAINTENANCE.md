# Architecture maintenance

**Status:** First focused pass implemented and compiled on 2026-11-16. Skill metadata equivalence and exact garage-source extraction verified. No Play Mode, gameplay, visual audit, scene rebuild or player-save access.

## Where the code is

- [Project map](../PROJECT_MAP.md): short routing index; ten detailed recipe pages under `Docs/Development/` retain the former map content.
- [System guide](../Development/SYSTEMS.md): entry points, state ownership, dependencies and focused checks for the main runtime systems.
- `Assets/Scripts/Game/UI/GarageView.Engine.cs`: passport, engine summaries/details and performance presentation, moved from GarageView.cs. The original MonoBehaviour file and meta identity remain.
- `Assets/Scripts/Game/Skills/SkillInfo.Definitions.cs`: one keyed metadata definition per skill. SkillInfo.cs keeps the public API, effect tuning, descriptions/cards and level-based repair data.
- [Skill contract](SKILLS.md#development-contract) and [workflow](AGENT_WORKFLOW.md): adding content and maintaining boundaries.

## Decisions and deviations

| Decision | Reason |
|---|---|
| Extract garage presentation to a partial | These methods intentionally share the view's Truck, StringBuilder, preview selection and cached performance. Moving state or introducing a service would expand this pass and its behavior risk. |
| Keep one keyed definition per skill | Replaces repeated name, short-name, key, price and color switches plus cooldown/ownership selection. Explicit enum values preserve the existing save bit positions and array indices; definition order does not assign identity. |
| Derive Repair price/cooldown from its existing level arrays | Preserves the source of truth and avoids static field initialization order across partial files. |
| Preserve detailed recipes rather than summarize them away | The routing index shrinks from 18,932 to 1,404 UTF-8 bytes (about 93%); all 53 original recipe bullets remain, with skill routing updated. Detailed pages are loaded only for the affected topic. |
| Consolidate one content group at a time | Skills and the eleven gun families now use shared definitions. Other weapons, ant and card registrations retain distinct behavioral and persistence contracts; this work does not claim universal registration. |

## Verification

- Source reconstruction confirmed all 132 extracted garage lines are unchanged; GarageView.cs differs from its pre-pass snapshot only by removal of that block and the partial modifier.
- Skill descriptions/card mappings are unchanged in source; all eight saved enum numbers match their previous implicit values. Existing local tuning edits were used as the baseline and retained.
- Temporary Editor-only comparison compiled the pre-pass SkillInfo source under a different class name and compared it with the refactor: **248 comparisons passed**, covering metadata, invalid enum fallbacks, descriptions, card ownership and clamped repair levels. The helper changed no gameplay state or saves and was not added to Assets or the permanent test infrastructure.
- Unity recompilation completed with failed=false and no compiler errors. Incremental console check from cursor 287313/session 4110d372506c40b7ad1820d7a5e4e967 returned zero sampled errors; Editor ready, Play Mode stopped.
- Local documentation link validation checks target files and heading anchors for the new routing/contract pages.

## Known gaps

- GameManager, AntManager and other large classes still share substantial state. A partial reduces navigation cost; it does not create a runtime dependency boundary.
- Definitions centralize metadata only. Skill input, activation, descriptions and card behavior still need intentional feature-specific edits.
- No claim of measured token savings per task or runtime performance improvement. The directly measured reduction is the routing index size.
- UI layout and gameplay were not changed or live-tested. Use the affected screen audit or isolated feature checks when making future behavioral changes.

## Process notes

Prefer a small class with explicit inputs when logic can own a responsibility independently. Preserve MonoBehaviour/meta identity, initialization order, serialized fields and saved IDs during extraction. Maintain only the affected system contract and route; avoid unrelated bulk refactors.

## Implementation log

- 2026-11-16: Shortened navigation, retained detailed recipes, added system contracts, extracted garage engine presentation, and centralized skill metadata. Focused structural/equivalence/compile checks passed; no Play Mode or player-save access.

- 2026-11-16: Extracted 171 unchanged status-effect lines into AntManager.StatusEffects.cs (ammo/skill applications, chain lightning, DoT ticks). Main file reduced from 187,749 to 179,478 UTF-8 bytes. Exact reconstruction against the pre-pass working-tree snapshot passed, preserving unrelated edits; original MonoBehaviour meta bytes and static scratch-field initialization location are unchanged. Unity recompile completed with failed=false and no compiler errors; incremental console since cursor 287334/session 4110d372506c40b7ad1820d7a5e4e967 sampled zero errors, Editor ready and Play Mode stopped. Updated ammo/skill code locations, status contract, tool routing and system guide. No gameplay changes, Play Mode, or save access.

- 2026-11-16: Extracted 257 unchanged visual/animation lines into AntManager.Animation.cs (placement, locomotion/state selection, near/far playback, attacks/alerts, flash/tint and role-stripe application). Main file reduced from 179,478 to 167,160 UTF-8 bytes. Exact reconstruction against the pre-pass working-tree snapshot and unchanged original MonoBehaviour meta passed. Camera/tint cache fields retain their initialization order; CrawlSpeed/GiantBiteSlow/BiteInterval remain in the main file. Unity recompilation completed with failed=false and no compiler errors; incremental console since cursor 287355/session 4110d372506c40b7ad1820d7a5e4e967 sampled zero errors, Editor ready and Play Mode stopped. Updated animation contract and affected tool/system/movement/tint references. No Play Mode, save access, or new visual verification.

- 2026-11-16: Extracted 209 unchanged loot/carry/pile lines into AntManager.Loot.cs and 53 unchanged corpse-lifecycle lines into AntManager.Corpses.cs. Main file reduced from 167,160 to 157,586 UTF-8 bytes. Exact reconstruction against the pre-pass working tree and unchanged original MonoBehaviour meta passed; all fields/constants and their relative initialization order remain in the main file. Unity recompile completed with failed=false and no compiler errors; incremental console since cursor 287376/session 4110d372506c40b7ad1820d7a5e4e967 sampled zero errors, Editor ready and Play Mode stopped. Updated lifecycle contract and affected navigation/movement/animation references. No Play Mode, player-save access, or new live/visual verification.

- 2026-11-16: Extracted formation slot, wave offset and deterministic ant-phase calculations into stateless Ants/AntFormationMath.cs with explicit value inputs. AntManager keeps its wrappers, group travel-direction refreshes, clock/settings reads, role classification and all callers, including dodge phase selection. Main file reduced from 157,586 to 155,862 UTF-8 bytes; reconstruction confirmed no main-file changes outside the replaced block and original meta bytes are unchanged. Temporary Editor-only comparisons using the original pre-edit methods with plain state/time stand-ins passed 5,478 exact vector/scalar comparisons (2,400 slot, 2,048 wave and 1,030 phase cases); test-owned System.Random did not touch Unity/game RNG. Unity recompilation completed with failed=false and no compiler errors; incremental console since cursor 287397/session 4110d372506c40b7ad1820d7a5e4e967 sampled zero errors, Editor ready and Play Mode stopped. No scene objects, Play Mode, saves or new visual/performance checks. Temporary comparison sources removed.

- 2026-11-16: Unified eleven gun-family stats/model inputs, price ladders/shop order and runtime fallback weights in Weapons/GunFamilyCatalog.cs. Builder tier generation and part creation consume the shared rows; WeaponDefinition.WeightKg uses them after the existing explicit override/suffix handling. Existing local builder changes and main script/meta identities preserved. Temporary original-source comparisons passed 3,187 checks covering 32 generated specs (all public fields and order), eleven ordered price/lookup rows and 1,584 weight cases, including Maxim and non-family fallbacks. Project recompilation completed with failed=false/no compiler errors; incremental console since cursor 287418/session 4110d372506c40b7ad1820d7a5e4e967 sampled zero errors, Editor ready/Play Mode stopped. Temporary baseline compilation emitted only unused-field warnings for spec fields that family generation does not assign. One transient test-owned WeaponDefinition was destroyed; no generated asset rebuild, scene/save access, Play Mode or new gameplay/visual verification.

- 2026-11-16: Separated 77 quote-rule lines from WorldActions into Core/GaragePricing.cs, keeping all public facade signatures, original transaction methods, registry/damage/base actions and original meta identity unchanged. Source reconstruction verified the main file changed only in quote blocks and helper source preserves all original bodies except WeaponUpgradeBase accessibility. WorldActions normalized UTF-8 source reduced from 31,979 to 29,485 bytes. Pricing owns no state directly but retains existing loadout/tuning dependencies; it does not spend/install/save. Temporary original-source comparisons passed 800 repair/engine/trailer cases through the real WorldActions facade; no live loadout/purchase test. Unity recompilation completed with failed=false/no compiler errors; incremental console since cursor 287439/session 4110d372506c40b7ad1820d7a5e4e967 sampled zero errors, Editor ready/Play Mode stopped. No scene objects, purchases or player-save access; temporary helper removed.

- 2026-11-16: Grouped 119 unchanged save capture/apply/truck-restore lines in GameManager.Persistence.cs, plus the original five late-world restore statements behind RestoreSavedWorld at their existing startup position. Exact reconstruction/statement-order and original GameManager meta checks passed; byte hashes confirm SaveData.cs, GameState.cs and SaveSystem.cs (including Version=3, schema/defaults and I/O) unchanged. Ownership guide covers all 26 top-level SaveData fields and distinguishes capture, writer/header policy and restore phases. Corrected an obsolete backup/player-save test pointer in the touched menu/save doc to the current isolation rule. Unity compilation completed failed=false/no compiler errors; incremental console since cursor 287460/session 4110d372506c40b7ad1820d7a5e4e967 sampled zero errors, Editor ready/Play Mode stopped. No save files, file round-trip, gameplay or migration execution; temporary snapshots removed.
