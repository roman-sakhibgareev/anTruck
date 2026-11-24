# Persistent PS1 Renderer Features

**Status:** Fixed and compiled on 2026-11-15. Driving, combat, and purchase smoke checks passed in muted Play Mode. Two Play/Stop cycles and a subsequent script compilation preserved valid renderer references; no new console errors were captured after repair. Player-build verification remains open.

## Where the code is

- `Assets/Scripts/Game/Ps1PostFeature.cs`: persistent URP feature; post/night-vision rendering behavior is unchanged. `Create()` now releases old materials before recreating them.
- `Assets/Scripts/Editor/Ps1PostFeatureSetup.cs`: Editor migration, `Tools/PS1/Repair Post Features`, and build preprocessor.
- `Assets/Settings/PC_Renderer.asset` and `Mobile_Renderer.asset`: each contains one persistent `Ps1Post` subasset.
- `Tools/GameSmokeChecks.cs`: external Pipeline script for controlled smoke checks and save/preference backup/restore. It is outside Assets so calling it does not recompile game code.

## Cause

The previous runtime initializer added an unsaved `ScriptableObject` feature directly to each renderer asset's serialized feature list and appended a zero local id to its map. The references survived in the asset while the temporary objects did not survive reloads. Null entries accumulated; URP's validation then logged `PC_Renderer is missing RendererFeatures`.

The earlier claim that runtime injection left renderer assets untouched was incorrect. This change replaces that approach and removes its reflection-based initializer.

## Decisions and deviations

| Decision | Reason |
|---|---|
| Store the feature as a renderer subasset | Stable reference across Play/Stop, script reloads, and builds; no per-run append. |
| Repair only null entries with zero/missing local ids | Remove abandoned transient references while retaining unresolved nonzero ids for diagnosis. Other features and renderer settings are preserved. |
| Run setup on Editor load and before builds | Existing checkouts migrate and builds cannot silently omit setup. An explicit repair menu is also available. |
| Recreate materials safely in `Create()` | URP may call it repeatedly when validating or rebuilding a renderer. |
| Back up save files and test-touched preference keys | Normal garage purchase logic saves automatically; testing must not alter the user's progression. |

Unity reserialization also upgraded the mobile renderer asset's stored URP version/default fields. Its existing rendering options were not deliberately retuned.

## Verification

- Unity compilation: zero errors and warnings; a requested compilation/domain reload after repair also completed cleanly.
- Both renderers: exactly one persistent PS1 feature, no null entries, verified before and after repeated Play/Stop.
- Driving on the raised test polygon: 120.4 m displacement, 57.0 km/h measured speed, 1,037 advancing frames.
- Combat: existing `weapon_maxim` killed all three temporary low-health worker ants through normal weapon fire.
- Garage on polygon: opened successfully; `cargo_large` purchase rejected with no funds, succeeded for 60 biomass, installed the part, and rejected a duplicate without deducting more funds.
- Driving and garage screenshots were inspected; both rendered with the normal game/UI appearance. Temporary screenshots and generated folder metadata were removed afterward.
- Console cursor checks: no errors during the gameplay/lifecycle checks after repair. The final Editor console error count was zero.
- Cleanup: Play Mode stopped, test input released, Editor unmuted; 13 original save/backup/marks files restored with matching SHA256 hashes and the same file set. Seven preference keys touched by the test (save slot and bestiary) were restored. `SampleScene.unity` and project Player Settings were not changed by testing.

## Known gaps

- No standalone player build, mobile runtime test, full night-vision visual test, or exhaustive garage-page audit was performed.
- Low-health targets verify the combat path, not damage balance or AI difficulty.
- Follow-up: the recorded ant stack overflow was traced to recursive retreat/reacquisition and fixed with targeted Play Mode checks; see `ANT_BASE_JUDGMENT.md`. It was unrelated to renderer persistence.

## Process notes

The external helper runs via `unity command run_script --project-path "F:/unity/My project" -- --file Tools/GameSmokeChecks.cs --entry GameSmokeChecks.<Method>`. For a gameplay run, use `Preflight`, enter Play Mode, then `Begin`, `Drive`, `Brake`, `Combat`, `CombatResult`, `Purchase`, `EndPlay`; stop Play Mode and call `Restore`. Allow frames between the driving and combat steps. Always check both the CLI envelope and the nested script result for success, and always stop/restore after a failed step. `Preflight` requires a compatible save and refuses to overwrite an existing backup. Keep the Editor muted and isolate real input throughout testing.

`MenuBegin` and `MenuResult` support a separate menu-only lifecycle check after `Preflight`; use the same stop/restore sequence. `Renderers` validates persistence without changing assets. `RepairRenderers` explicitly runs the Editor repair.

## Implementation log

- 2026-11-15: Replaced runtime feature injection with persistent subassets, repaired the accumulated null entries, made material creation idempotent, added a Russian changelog entry, and completed the muted smoke/lifecycle checks with save restoration.
