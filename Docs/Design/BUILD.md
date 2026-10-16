# Windows player build

**Status:** Phase A done. Mono release build at `Builds/TruckAnts/TruckAnts.exe` boots to the main menu (PS1 look) on this PC, no exceptions in the player log. Phase B done: gameplay checked in the player, `Builds/TruckAnts.zip` made (253.6 MB). Not tested on another PC.
**Rebuild 2026-10-17:** after the parallel feature merges: Build Scene, fresh player build (no compile errors), new zip `Builds/TruckAnts.zip` (253.8 MB, 214 entries) with `README_TEST.txt` inside.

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

## Phase B: player check and zip
- 1280x720 windowed launch (`-screen-fullscreen 0 -screen-width 1280 -screen-height 720`): menu OK, Settings page shows resolution 1280x720, fullscreen off.
- New game in empty slot 2 (slots 1 and 3 untouched; test slot 2 deleted afterwards, PlayerPrefs registry key `HKCU\Software\DefaultCompany\My project` backed up and re-imported). Gameplay scene renders: base, walls, truck, terrain, HUD, gauges, minimap. W key (injected) engages gear 1, RPM 1800, fuel drops.
- ~3 min of play: player log has no exceptions.
- Zip: `tar -a -cf Builds/TruckAnts.zip --exclude "*_DoNotShip" --exclude "*BackUpThisFolder*" TruckAnts` run in `Builds/` (213 entries; Compress-Archive avoided because of backslash entries).
- Friend note: unzip, run TruckAnts.exe; Windows 10/11 64-bit with a DX11 GPU; controls in the pause menu Help page.

## Known gaps
- Not verified in the player: combat/ants, hangar garage, level-up cards, quality levels, saving; no other PC tested. Truck showed "БУКСУЕТ" (wheel spin) with speed 0 on the base apron for ~7 s of W; not investigated (could be the apron surface or injected-key timing).
- Player log warns that URP `GaussianDepthOfField`, `BokehDepthOfField`, `PaniniProjection` shaders are stripped (DoF/Panini post passes will not run). Harmless unless a Volume uses them.
- Uncommitted editor changes to `PC_RPAsset`, `GlobalSettings`, `GraphicsSettings.asset` (always-included shaders, render scale 0.5) were left as they were and are used by the build; they must be committed by their owner or the build is not reproducible from git.
- `Builds/` not committed. `Builds/TruckAnts.zip` is regenerated from the fixed build (phase B).

## Rebuild 2026-10-17 (test zip for a friend)
- Console cleared, `Build Scene` run first (carrot rod, slot machine and other new base objects only exist after it), no errors. `[BuildGame] Succeeded errors=0`, 929 MB build folder.
- Smoke test: exe with `-quickstart -screen-fullscreen 0 -screen-width 1280 -screen-height 720 -logFile`, slot 2 only (`save.lastSlot` pref set to 2, then back to 1, registry key exported and re-imported, `save_slot2*` deleted; slots 1/3 untouched). Ran ~3.5 min, no Exception/Error in the log; slot 2 got an autosave, so gameplay loaded. Gameplay was NOT looked at on screen (the game window was behind another app, no key input injected).
- `README_TEST.txt` is generated into `Builds/TruckAnts/` before zipping; it will be lost if the folder is rebuilt clean, recreate it.
- Known gaps: same as above, plus all features listed in README_TEST.txt are unverified in the player.

## Implementation log
- 2026-10-16: diagnosed from the player log, fixed, rebuilt, menu confirmed by screenshot.
- 2026-10-16: phase B: player gameplay check, resolution settings, zip.
- 2026-10-17: rebuilt scene and player, smoke test, new zip + README_TEST.txt.
