# Windows player build

**Status:** Phase A done. Mono release build at `Builds/TruckAnts/TruckAnts.exe` boots to the main menu (PS1 look) on this PC, no exceptions in the player log. Phase B (gameplay check in the player, zip) not done.

## Black screen: cause and fix
- **Cause:** `PC_Renderer` held a `ScreenSpaceAmbientOcclusion` renderer feature (inactive). URP's global settings had dropped the SSAO resource entries (inactive feature, so the editor did not serialize them). In the player `ScreenSpaceAmbientOcclusion.Create()` still runs, found no resources, threw NullReference, the render pipeline failed to create, and the screen stayed black after the splash. Player log: "Couldn't find the required resources for the ScreenSpaceAmbientOcclusion render feature" followed by ~800k "Blitter is already initialized" exceptions.
- **Fix:** removed the SSAO feature from `Assets/Settings/PC_Renderer.asset` (`m_RendererFeatures: []`). PS1 mode owns SSAO anyway (off); `GraphicsApplier`/`Ps1Atmosphere` iterate `FindObjectsOfTypeAll<ScreenSpaceAmbientOcclusion>()`, so with no feature they simply do nothing. The Settings "SSAO" toggle is now a no-op.
- Second fix: `Hangar.fbx.meta` had `isReadable: 0`, so the hangar floor/turntable MeshColliders could not be cooked in the player ("mesh marked as non-accessible"). Set to 1 (the postprocessor already asks for it; the meta was stale).

## Where the code is
- `Assets/Editor/BuildGame.cs`: menu `Tools/Truck Prototype/Build Windows Player`; forces Mono2x, scenes from Build Settings, output `Builds/TruckAnts/TruckAnts.exe`; exits with code when run in batchmode.
- `Assets/Settings/PC_Renderer.asset`, `Assets/Models/Base/Hangar/Hangar.fbx.meta`.

## How to rebuild
Editor open on the project: `unity command menu --path "Tools/Truck Prototype/Build Windows Player" --detach` (not while compiling), then poll `unity command console` for `[BuildGame] Succeeded`. About 2-3 min incremental. Test: run the exe with `-logFile <path> -screen-fullscreen 0` and grep the log for Exception.

## Decisions and deviations
| Choice | Why |
|---|---|
| Remove SSAO feature rather than restore its resource entries | Editor drops the entries again whenever the feature is inactive; removal is stable. |
| Mono, not IL2CPP | Fast build; IL2CPP was suspected of the earlier overlong build. |
| Output moved to `Builds/TruckAnts` (was `F:/unity/Builds/AntTruck`) | Matches existing folder. |

## Known gaps
- Only the main menu was checked in the player; gameplay, hangar, level-up, quality levels not verified.
- Player log still shows no errors in the first 25 s, but the menu was not left running longer.
- Uncommitted editor changes to `PC_RPAsset`, `GlobalSettings`, `GraphicsSettings.asset` (always-included shaders, render scale 0.5) were left as they were and are used by the build; they must be committed by their owner or the build is not reproducible from git.
- `Builds/` not committed. Existing `Builds/TruckAnts.zip` is from the broken build: do not ship it.

## Implementation log
- 2026-10-16: diagnosed from the player log, fixed, rebuilt, menu confirmed by screenshot.
