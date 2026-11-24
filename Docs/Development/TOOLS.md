# Development tools and code navigation

Code paths are relative to `Assets/Scripts/Game/` unless stated otherwise. Search the relevant symbol before editing.

- Read-only Editor/compile/console check: `powershell -NoProfile -File Tools/unity_check.ps1`; incremental cursor/session usage and exit codes in [DEVELOPMENT_WORKFLOW](../Design/DEVELOPMENT_WORKFLOW.md).
- Save capture/restore mappings and migration-sensitive truck restoration: `GameManager.Persistence.cs`; startup order and save I/O entry points remain in GameManager.cs. See [field ownership/restore phases](../Design/SAVE_OWNERSHIP.md).
- Garage quote rules (weapon/part costs, ancestor credit, repair/engine/trailer tier sums): `Core/GaragePricing.cs`; WorldActions keeps its quote facade and state-changing transactions. See [pricing boundary](../Design/GARAGE_WEAPONS.md#pricing-boundary).
- Ant ammo/skill statuses and damage-over-time ticks: `AntManager.StatusEffects.cs` (`ApplyStatus`, `ApplyBleed`, `ApplyBurn`, `ApplyStun`, `ApplyDaze`, `ApplySlow`, `Shock`, `UpdateStatus`). Ant state, shock scratch fields and damage handling stay in `AntManager.cs`; see [status contract](../Design/AMMO_PACKS.md#ant-status-development-contract).
- Ant weapon queries (`FindNearest`, `FindByHealth`, `CollectNearest`, `QueryRadius`, `SweepTest`), segment math, and grid rebuilding: `AntManager.Queries.cs`. Related fields stay in `AntManager.cs`; search the focused partial before reading the main class.
- Pure ant formation/wave/phase math: `Ants/AntFormationMath.cs`; manager wrappers supply refreshed travel direction, current time and tuning. See [calculation contract](../Design/ANT_MOVEMENT.md#formation-calculation-contract).
- Ant crowd steering and distant behaviour-decision caching: `AntManager.Movement.cs`; actual movement in `AntManager.cs`; animation in `AntManager.Animation.cs`. See [ANT_MOVEMENT](../Design/ANT_MOVEMENT.md).
- Ant visual placement, animation states/rates, attack/alert playback and tinting: `AntManager.Animation.cs`; fields and gameplay crawl-speed/bite-interval helpers remain in `AntManager.cs`. See [animation contract](../Design/ANT_ANIMATION_FIX.md#development-contract).
- Ant loot pooling/carry/forager piles: `AntManager.Loot.cs`; corpse expiry/sinking/release: `AntManager.Corpses.cs`. Fields and update/death/reset callers stay in the main file; see [lifecycle contract](../Design/ANT_LOOT_AND_CORPSES.md#development-contract).
- Ant targeting/retreat/base judgments: `Ants/AnthillSystem.Tactics.cs`; rules and regression procedure in [ANT_BASE_JUDGMENT](../Design/ANT_BASE_JUDGMENT.md), helper `Tools/AntTacticsChecks.cs` (outside Assets).
- PS1 post/NVG feature persistence: `Ps1PostFeature.cs`, installed into PC/mobile renderer assets by `Assets/Scripts/Editor/Ps1PostFeatureSetup.cs`. Muted smoke-test helper: `Tools/GameSmokeChecks.cs` (outside Assets); procedure and results in [RENDERER_FEATURE_LIFECYCLE](../Design/RENDERER_FEATURE_LIFECYCLE.md).

- Balance session telemetry: `SessionLog.cs` + `SessionLog.Telemetry.cs`; schema/sharing/limits in [SESSION_LOG](../Design/SESSION_LOG.md); analyzer `Tools/analyze_session.py`, regression fixtures `Tools/test_analyze_session.py`, isolated live helper `Tools/TelemetryChecks.cs`.
