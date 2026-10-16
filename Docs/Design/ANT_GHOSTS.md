# Ghost ants at the base

**Status:** fixed 2026-10-17. The "3 undying, untargetable ants standing at the base" were not game ants at all: stray ant models baked into the scene. Safeguards added; the runtime sweep is untested.

## Cause
`Assets/Scenes/SampleScene.unity` (working copy, not the committed one) contained 4 root-level `Ant_Worker` GameObjects (Animator + LODGroup + AntLimbRig, no prefab link) at (-7/-4/-1/2, 0, -10), i.e. right at the base start point. They run the idle animation and nothing else. They are not in `AntManager.alive`, so no weapon, tower or truck ever sees or damages them. Observed in a fresh game: `AntManager.AliveCount = 0` while 4 active `Ant_Worker` objects stood at the base (the `Ants/Ant_Worker` pooled children were elsewhere). The user confirmed: "not aggressive, just models with idle animation".

Probable origin (not proven): an editor test or an interrupted `AntAssetBuilder.BuildAntPrefab` instantiated the FBX in the open scene (the destroy step is skipped if anything throws in between) and the scene was then saved. The committed scene has none, so this was only ever in the uncommitted working scene.

I first suspected game-state bugs (hill healing `inside`, burrow, legless ants from 8f01a8a); none of them can produce visible, idle, untargetable ants and no such ant existed in a fresh game. They are covered by the audit below only as a precaution.

## Fix
- Removed the 4 stray objects from the open scene and saved it (the scene file itself carries other sessions' uncommitted rebuild diff and is **not** part of this commit).
- `AntAssetBuilder.BuildAntPrefab`: `try/finally` so the temp instance is always destroyed.
- `PrototypeSceneBuilder.Build`: before saving, destroys scene-root `Ant_*` objects with an `AntLimbRig`.
- `AntManager.Awake -> RemoveStrayAntModels()`: same sweep at runtime (logs a warning per object). Game ants live under the `Ants` root, so they are untouched.
- `AntManager.Audit.cs`: `AuditTick` every 2 s over live ants: invalid/NaN/far-below-ground position -> despawn; hidden inside a hill > 90 s or underground (burrow 2/3) > 45 s -> forced out. Each fix logs `AntManager audit: ...`.
- Debug: `AntManager.Instance.AuditReport(center, radius)` (CLI eval) lists ants with hidden/inside/burrow/visual/group/legs flags, orphan pooled models and stray root models.

## Decisions
| Choice | Why |
|---|---|
| Sweep by name `Ant_` + `AntLimbRig` at scene root | Menu backdrop workers are `MenuWorker` under their own root; anthills/gibs don't match. |
| No audit rule for "visible ant with disabled visual" | Shield/queen/thief states legitimately toggle visuals; would risk false kills. |
| Timeouts 90 s / 45 s | Healing and a dive+tunnel+heave are each far shorter. |

## Known gaps
- Runtime sweep (`RemoveStrayAntModels`) not exercised: the scene was already clean. The audit timeouts never fired in the short test (no stuck ants found).
- Origin of the strays unproven.
- Commit excludes `SampleScene.unity` (other sessions' diff); the next Build Scene or commit of the scene by its owner keeps the clean state.

## Implementation log
- 2026-10-17: reproduced (fresh game, 0 game ants, 4 root `Ant_Worker`), cleaned scene, added safeguards, verified no `Ant_Worker` at base after restart.
