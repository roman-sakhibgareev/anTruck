## Current product name

The game is named untruck. New Windows builds use Builds/untruck/untruck.exe and release archives use Builds/untruck_v<version>.zip. On Windows, save and settings migration checks anTruck first and then My project. It skips save migration when the destination already contains saves and skips settings migration when the destination already contains preferences.

# Windows player build

**v0.6.3 (2026-11-17):** patch bump from 0.6.2; fresh Windows player build succeeded (1147 MB, 0 errors). `Builds/anTruck_v0.6.3.zip` (400 MiB) includes `README_TEST.txt`; backup folders, DoNotShip and SessionLogs excluded. 7-Zip integrity test passed; archived player version verified as 0.6.3. Built from the current working tree. Not smoke-tested.

**v0.6.1 (2026-11-16):** patch bump from 0.6.0; fresh Windows player build succeeded (1147 MB, 0 errors). `Builds/anTruck_v0.6.1.zip` (399.9 MiB, 196 files) includes `README_TEST.txt`; backup folders, DoNotShip and SessionLogs excluded. 7-Zip integrity test passed; embedded player version verified as 0.6.1. Built from the current working tree. Not smoke-tested.

**Rename (2026-10-17): the game is now "anTruck".** New builds go to `Builds/anTruck/anTruck.exe`, zips are `Builds/anTruck_v<version>.zip` (`README_TEST.txt` is hand-written before zipping, use the new name in it). Older entries below keep the old `TruckAnts` names on purpose (history). Not built or run yet after the rename; compile and menu title unchecked.

**Status:** Phase A done. Mono release build at `Builds/TruckAnts/TruckAnts.exe` boots to the main menu (PS1 look) on this PC, no exceptions in the player log. Phase B done: gameplay checked in the player, `Builds/TruckAnts.zip` made (253.6 MB). Not tested on another PC.
**Rebuild 2026-10-17 (v0.1.2 zip):** after the parallel feature merges: Build Scene, fresh player build (no compile errors), new zip `Builds/TruckAnts.zip` (253.8 MB, 214 entries) with `README_TEST.txt` inside.

**v0.1.3 (2026-10-17):** tag `v0.1.3` (annotated) on the version-bump commit; fresh build + `Builds/TruckAnts_v0.1.3.zip` (253.7 MB, 214 entries, README_TEST.txt inside). Smoke-tested in slot 2 only, no exceptions; gameplay not looked at on screen.

**v0.1.4 (2026-10-17):** tag `v0.1.4` (annotated); `Builds/TruckAnts_v0.1.4.zip` (254.1 MB, 214 entries, README_TEST.txt inside). Smoke-tested in slot 2 only (~2.5 min, no Exception/Error), gameplay not looked at.

**v0.1.6 (2026-10-17):** tag `v0.1.6` (annotated, on `d9ffc4e`); `Builds/TruckAnts_v0.1.6.zip` (243.1 MB, 214 entries, README_TEST.txt inside). v0.1.5 was zipped (`TruckAnts_v0.1.5.zip`) but never tagged. Smoke-tested in slot 2 only, no Exception/Error; the game window was covered by another app, so the menu version and visuals were not seen this time (BuildInfo and player data do carry 0.1.6 / d9ffc4e).

**v0.1.7 (2026-10-17):** first build after the anTruck rename. Tag `v0.1.7` (annotated, on `38aca4f`); `Builds/anTruck_v0.1.7.zip` (246.3 MB, 214 entries, README_TEST.txt inside). No compile errors, Build Scene + `PlayerBuild` succeeded (862 MB). Smoke test: menu seen on screen (title anTruck, corner v0.1.7, window title anTruck); quickstart ~90 s, no Exception/Error. Note: prefs/saves now live under `HKCU\Software\DefaultCompanynTruck` and `LocalLow\DefaultCompanynTruck`; the test save created there was deleted. Built from working tree: uncommitted `SampleScene.unity`, URP assets, line-ending-only diffs in AntManager/GameManager/GameUI, BaseDefenseSettings, etc. Gameplay not looked at.

**v0.2.0 (2026-11-01):** tag `v0.2.0` (annotated) on the version-bump commit; `Builds/anTruck_v0.2.0.zip`. No compile errors, Build Scene + `PlayerBuild` succeeded (1112 MB). Smoke test: exe to main menu only (40 s, no quickstart, saves untouched), no Exception/Error in the log; menu not looked at, gameplay not played. Built from the working tree (scene and Build Scene-regenerated `Assets/Prototype/*` assets uncommitted).

**v0.2.0 rebuild (2026-11-01):** friend build after the hopper nerf and the maple-trunk fix; no version bump. Build Scene + player build, no errors; `Builds/anTruck_v0.2.0_2026-11-01.zip` (341.9 MB, 214 entries, README_TEST.txt inside). Not smoke-tested (user asked for no tests).

**v0.2.1 (2026-11-01):** tag `v0.2.1` (annotated) on the version-bump commit. Build Scene + `PlayerBuild` succeeded (1111 MB, 0 errors); `Builds/anTruck_v0.2.1.zip` (341.7 MB, 214 entries, DoNotShip excluded). Not smoke-tested (user asked for no tests). Built from the working tree.

**v0.2.2 (2026-11-01):** friend build. Build Scene + `PlayerBuild` succeeded (1112 MB, 0 errors); `Builds/anTruck_v0.2.2.zip` (342.3 MB, 213 entries, DoNotShip excluded, README_TEST.txt inside). Not smoke-tested. Built from the working tree (includes uncommitted truck lights / menu foliage / trailer work).

**v0.3.10 (2026-11-09):** version bump 0.3.9 -> 0.3.10, Build Scene + `PlayerBuild` succeeded (1113 MB, 0 errors); `Builds/anTruck_v0.3.10.zip` (342 MiB, made with 7-Zip: Git's GNU `tar -a` writes a plain tar, not a zip; DoNotShip/BackUpThisFolder/SessionLogs excluded). Not smoke-tested.

## Black screen: cause and fix
- **Cause:** `PC_Renderer` held a `ScreenSpaceAmbientOcclusion` renderer feature (inactive). URP's global settings had dropped the SSAO resource entries (inactive feature, so the editor did not serialize them). In the player `ScreenSpaceAmbientOcclusion.Create()` still runs, found no resources, threw NullReference, the render pipeline failed to create, and the screen stayed black after the splash. Player log: "Couldn't find the required resources for the ScreenSpaceAmbientOcclusion render feature" followed by ~800k "Blitter is already initialized" exceptions.
- **Fix:** removed the SSAO feature from `Assets/Settings/PC_Renderer.asset` (`m_RendererFeatures: []`). PS1 mode owns SSAO anyway (off); `GraphicsApplier`/`Ps1Atmosphere` iterate `FindObjectsOfTypeAll<ScreenSpaceAmbientOcclusion>()`, so with no feature they simply do nothing. The Settings "SSAO" toggle is now a no-op.
- Second fix: `Hangar.fbx.meta` had `isReadable: 0`, so the hangar floor/turntable MeshColliders could not be cooked in the player ("mesh marked as non-accessible"). Set to 1 (the postprocessor already asks for it; the meta was stale).

## Where the code is
- `Assets/Scripts/Editor/PlayerBuild.cs`: menu `Tools/Truck Prototype/Build Windows Player`; uses enabled Build Settings scenes, bakes foliage prototypes and includes runtime shaders, output `Builds/untruck/untruck.exe`; logs `[PlayerBuild] Succeeded` with size, error count and build duration.
- `Assets/Settings/PC_Renderer.asset`, `Assets/Models/Base/Hangar/Hangar.fbx.meta`.

## How to rebuild
Editor open on the project: `unity command --project-path "F:/unity/My project" menu --path "Tools/Truck Prototype/Build Windows Player" --detach` (not while compiling), then poll the returned job with `unity job status <id> --project-path "F:/unity/My project"` and confirm `[PlayerBuild] Succeeded` in the console. About 2-3 min incremental. Package with 7-Zip, excluding DoNotShip, BackUpThisFolder and SessionLogs; verify ZIP integrity and embedded version. Player smoke testing is separate and only needed when requested or justified by the changed scope.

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

## v0.1.3 release (2026-10-17)
- Versioning: `ProjectSettings.asset` `bundleVersion` bumped 0.1.2 -> 0.1.3 in its own commit (index-only, so the unrelated editor noise in that file stayed uncommitted); v0.1.1/v0.1.2 are lightweight tags, v0.1.3 is annotated with a grouped changelog.
- The same commit also took six finished script edits that were sitting uncommitted: HEAD's `GameManager.cs` had misplaced braces (would not compile; working tree held the fix), plus gibs ignoring truck colliders, `BaseInvincible`/`AntsIgnoreBase` debug options, `WeatherSystem.forced` NonSerialized.
- Build: `Build Scene` (no errors), then the Build Windows Player menu. Two classes bind that menu path (`Assets/Editor/BuildGame.cs` tracked, `Assets/Scripts/Editor/PlayerBuild.cs` untracked, adds always-included shaders); this time `PlayerBuild` ran: `Succeeded size=884MB errors=0`, log tag `[PlayerBuild]` not `[BuildGame]`.
- Smoke test: `-quickstart` 1280x720 windowed, slot 2 (pref `save.lastSlot_h948705604` set to 2, registry exported before and re-imported after, `save_slot2*` deleted; slots 1/3 untouched). ~4.5 min, log 33 lines, no Exception/Error; slot 2 autosaved.
- **Zip pitfall:** run `tar` from PowerShell (`C:\Windows\System32	ar.exe`, bsdtar). Git-Bash `tar` is GNU tar and `-a` silently writes an uncompressed tar named .zip (927 MB).

## Rename to anTruck (2026-10-17)
| What | Change |
|---|---|
| `PlayerSettings.productName` | `My project` -> `anTruck` (companyName stays `DefaultCompany`). Sets the window title and the data paths. `metroPackageName`/description left (UWP only). |
| Main menu title (`MenuUI`) | "ГРУЗОВИК ПРОТИВ МУРАВЬЁВ" -> "anTruck". Version label is unchanged (`BuildInfo`). |
| Build output | `PlayerBuild.cs` and `BuildGame.cs`: `Builds/anTruck/anTruck.exe`. |
| Save/settings path | Unity derives them from productName: `AppData/LocalLow/DefaultCompany/My project` -> `.../anTruck`, registry `HKCU\Software\DefaultCompany\My project` -> `...nTruck`. New `LegacyDataMigration.cs` (BeforeSceneLoad) copies the old files (not logs) and PlayerPrefs values on first start if the new location has no `save*` files / no prefs. Old data is left in place, never deleted. Applies to the editor too. |

Known gaps: migration and menu title not run yet; Quest/other UI texts mentioning the old Russian title were not found in code (grep), docs elsewhere may still say "Truck Ants" as a working name. Menu path `Tools/Truck Prototype/...` kept (internal). Unity project folder and namespaces unchanged.

## Implementation log
- 2026-10-16: diagnosed from the player log, fixed, rebuilt, menu confirmed by screenshot.
- 2026-10-16: phase B: player gameplay check, resolution settings, zip.
- 2026-10-17: rebuilt scene and player, smoke test, new zip + README_TEST.txt.
- 2026-10-17: v0.1.3 tag, rebuild, smoke test, `TruckAnts_v0.1.3.zip`.
- 2026-10-17: v0.1.4 tag, rebuild, smoke test, `TruckAnts_v0.1.4.zip`.
- 2026-10-17: v0.1.7 tag + zip (anTruck).
- 2026-10-17: v0.1.5 zip (no tag), v0.1.6 tag + zip; version bump committed index-only, build from working scene, Unity lock used.

## v0.1.4 release (2026-10-17)
- Editor pipeline was hung at first; after the user restarted the editor it answered. No compile errors (kill streak code from cca3f38 compiled clean after refresh).
- Version bump committed index-only (working-tree `ProjectSettings.asset` had `bundleVersion: 0.1.2` locally, set to 0.1.4 there too; other noise left uncommitted). Build Scene run (0 errors), then `PlayerBuild` succeeded 887 MB.
- Built from the working `SampleScene.unity` as it was (uncommitted, includes other sessions' edits; scene was regenerated by Build Scene). Not reproducible from the tag. Smoke test slot 2 only; slot 2 files deleted, registry restored.
- Unverified: kill streak HUD and other new features in the player; no other PC.

## Known gaps (v0.1.3)
- Not left uncommitted by choice: `MenuBackdrop.cs` (line-ending/overload churn), `PlayerBuild.cs`, `BuildInfo.txt`, scene/material/GraphicsSettings/URP asset noise, `ProjectSettings.asset` (preloadedAssets cleared, Standalone backend entry) and `TimeManager.asset` changes; the build uses them, so it is not exactly reproducible from the tag.
- Duplicate menu item path (BuildGame vs PlayerBuild) should be merged by someone.
- Nothing pushed; no other PC tested; new features unverified in the player.
- 2026-10-17: renamed game to anTruck (settings, menu title, build paths, save migration); not compiled or built.
- 2026-11-01: F1 debug overlay no longer stubbed out in release builds (`DebugOverlay.cs` gate removed), so friend builds have it. Rule added to AGENTS.md: bump `bundleVersion` before every zip.
- 2026-11-04: v0.2.7 friend build (`Builds/anTruck_v0.2.7.zip`, 345.6 MB): Build Scene + `BuildGame` succeeded (1177 MB, 0 errors); includes outposts, crit cards, calm night music. Not smoke-tested. Built from the working tree.
- 2026-11-02: v0.2.6 friend build (`Builds/anTruck_v0.2.6.zip`, 341.3 MB, 214 entries): v0.2.5 + ants x1.5 angrier (6ebf75f). Build Scene + `BuildGame` succeeded (0 errors). Not smoke-tested. Built from the working tree.
- 2026-11-02: v0.2.5 friend build (`Builds/anTruck_v0.2.5.zip`, 341.3 MB, 214 entries, README_TEST.txt kept): Build Scene + `BuildGame` succeeded (1162 MB, 0 errors), includes tyre tracks/gibs/blood + quests (85f9eda), per-truck guns (2737300), legs under 10% HP + queen flight (c95baea). Not smoke-tested. Built from the working tree.
- 2026-11-02: v0.2.4 friend build (`Builds/anTruck_v0.2.4.zip`, 341.3 MB, 214 entries, README_TEST.txt from the previous build kept): Build Scene + `BuildGame` succeeded (1162 MB, 0 errors), includes Ant Director work (860a021). Not smoke-tested. Built from the working tree.
- 2026-11-01: v0.2.3 friend build (`Builds/anTruck_v0.2.3.zip`): grass/crops/bushes finally draw in the player (baked foliage prototypes, FOLIAGE.md), dev tools always on, `-quickstart -dev -tp x z` player check. Grass and a road spot verified in the exe.
- 2026-11-04: v0.2.8 friend build (`Builds/anTruck_v0.2.8.zip`, 362.6 MB, 196 entries, DoNotShip excluded): `BuildGame` succeeded (1177 MB, 0 errors), no Build Scene step (no scene changes). Includes GAZ-53 quest + left task tracker, burning hills like ants, dummy ant, queen vanish fix, rear hangar lane cleared. Not smoke-tested. README_TEST.txt still says v0.2.0. Built from the working tree.
- 2026-11-05: v0.2.9 friend build (`Builds/anTruck_v0.2.9.zip`, 362.4 MB, 214 entries, BackUpThisFolder excluded, README_TEST.txt updated to v0.2.9): `PlayerBuild` succeeded (1122 MB, 0 errors), no Build Scene step. Includes new-game-after-death fix, directional shield discs, survivors on the roof, contracts in the journal, full-health revive, 30/50 mm on GAZ-AA, find-truck quest removed, burrower + giant-hive nerfs, and the tyre-track material asset (black tracks fix, UNVERIFIED in the player). Smoke test: -quickstart 60 s, 0 exceptions in the log; tracks not looked at. Zip made with Windows `tar.exe -a` (Git Bash tar writes a non-zip).
- 2026-11-07: v0.2.10 friend build (`Builds/anTruck_v0.2.10.zip`, 334 MB, 214 entries, BackUpThisFolder excluded, README_TEST.txt updated): Build Scene first (editor builder scripts had changed since the scene was saved: village roads, gun removals; 0 errors), then `BuildGame` succeeded (1154 MB, 0 errors). Includes the rain sound rewrite and hangar-floor depth-offset fix (both unverified in play), low-poly ants/hills. Not smoke-tested. Built from the working tree.
- 2026-11-07: v0.2.11 friend build (`Builds/anTruck_v0.2.11.zip`, 334 MB, 214 entries, BackUpThisFolder excluded, README_TEST.txt updated): `BuildGame` succeeded (1154 MB, 0 errors), no Build Scene step (no editor builder changes). Includes the weapon price rebalance and Director rating updates (deac70a, d152a39). Not smoke-tested. Built from the working tree. Zip made with Windows `tar.exe -a` from PowerShell (Git Bash tar writes an uncompressed non-zip).
- 2026-11-07: v0.2.11 zip rebuilt and replaced (first one shipped 0.2.10 inside: the editor held 0.2.10 in memory and overwrote the file edit of `bundleVersion`; set it via `PlayerSettings.bundleVersion` in the editor instead). Now includes the level-up-cards-on-top and tower-vs-hangar fixes. Verified `globalgamemanagers` contains 0.2.11.
- 2026-11-07: v0.2.12 friend build (`Builds/anTruck_v0.2.12.zip`, BackUpThisFolder excluded, README_TEST.txt updated): `BuildGame` succeeded (1175 MB, 0 errors), no Build Scene step. Includes pause-menu New game, tyre-track fog shader, poison number outline, reverse-to-forward fix, hill loot, F6 ant mood, ants blocked by POI buildings, rescue task kept on the HUD, level-up cards on top, towers not shooting through the hangar, burning-hill numbers. Version set via PlayerSettings in the editor (verified in globalgamemanagers). Not smoke-tested. Built from the working tree.
- 2026-11-07: v0.2.13 friend build (`Builds/anTruck_v0.2.13.zip`, 334 MB, BackUpThisFolder excluded, README_TEST.txt updated): `PlayerBuild.Run` succeeded (1100 MB, only the known PC_Renderer editor error), no Build Scene step. Includes weapon range ladder, independent ZU-23 coax PKTs, sequential x2/x4 barrel fire, per-barrel ammo HUD, garage DPS sort. Version set via PlayerSettings (verified in globalgamemanagers). Not smoke-tested. Built from the working tree.
- 2026-11-07: v0.2.14 friend build (`Builds/anTruck_v0.2.14.zip`, 334 MB, BackUpThisFolder excluded, README_TEST.txt updated): `PlayerBuild.Run` succeeded (1100 MB, only the known PC_Renderer editor error), no Build Scene step. Includes everything since v0.2.12 (ranges, ZU-23 coax, sequential barrels, per-barrel HUD, garage DPS sort), night fog / signal flare, ant glow fix, flat -15% overload torque, unload save deferral, F cruise, 0 = x2 speed, engine torque x2 / speed /2, no max-speed card, evolution stripes on all roles, director rework (waves, far hills, queen blood trail). Version set via PlayerSettings (verified in globalgamemanagers). Not smoke-tested. Built from the working tree.
- 2026-11-07: v0.3.0 friend build (`Builds/anTruck_v0.3.0.zip`, 334 MB, BackUpThisFolder and SessionLogs excluded, README_TEST.txt updated): `PlayerBuild.Run` succeeded (1100 MB, only the known PC_Renderer editor error), no Build Scene step. The version label is now on the HUD at all times (`GameUI.Build` calls `MenuUI.VersionLabel`), not only in the menus. Adds the session telemetry log (SessionLogs/ next to the exe), plus everything in v0.2.14. Version set via PlayerSettings (verified in globalgamemanagers). Not smoke-tested. Built from the working tree.
- 2026-11-08: v0.3.1 friend build (`Builds/anTruck_v0.3.1.zip`, 334 MB, 213 entries, BackUpThisFolder and SessionLogs excluded, README_TEST.txt updated): `PlayerBuild.Run` via eval, no Build Scene step. Fog/light/rain checked in the editor before the build, no fog code changes. Version set via PlayerSettings (verified in globalgamemanagers). Not smoke-tested. Built from the working tree (other sessions had uncommitted edits in it). Zip made with `tar.exe -a` from PowerShell.
- 2026-11-08: v0.3.2 friend build (`Builds/anTruck_v0.3.2.zip`, 334 MB, 214 entries, BackUpThisFolder and SessionLogs excluded, README_TEST.txt updated): `PlayerBuild.Run` via eval, no Build Scene step (only the known PC_Renderer editor error). Field raids removed (packs spawned out of nowhere in the open field). Version set via PlayerSettings (verified in globalgamemanagers). Not smoke-tested. Built from the working tree. Zip made with `tar.exe -a` from PowerShell.
- 2026-11-08: v0.3.3 friend build (`Builds/anTruck_v0.3.3.zip`, 334 MB, 214 entries, BackUpThisFolder and SessionLogs excluded, README_TEST.txt updated): `PlayerBuild.Run` via eval, succeeded (1100 MB, only the known PC_Renderer editor error), no Build Scene step. Includes towable parked trucks (leave a truck, tow it with another), found trucks return to their spot when left, and the truck-swap height ratchet fix. Version set via PlayerSettings (verified in globalgamemanagers). Not smoke-tested. Built from the working tree. Zip made with `tar.exe -a` from PowerShell.
- 2026-11-08: v0.3.4 friend build (`Builds/anTruck_v0.3.4.zip`, 334 MB, 214 entries, BackUpThisFolder and SessionLogs excluded, README_TEST.txt updated): `PlayerBuild.Run` via eval, succeeded (1100 MB, only the known PC_Renderer editor error). Heavy fog eased (longer range, darker day colour). Version verified in globalgamemanagers. Not smoke-tested. Built from the working tree.

**Script (2026-11-08):** `Tools/make_build.ps1` does bump + (optional Build Scene) + batchmode player build + zip + log line here. Unity editor must be closed. Not run yet.

- 2026-11-08: v0.3.6 friend build (`Builds/anTruck_v0.3.6.zip`, 336.8 MB, BackUpThisFolder and SessionLogs excluded, README_TEST.txt updated): `BuildGame` via editor menu succeeded (1175 MB, 0 errors), no Build Scene step. v0.3.5 was skipped (another session had bumped it uncommitted). Version verified in globalgamemanagers. Not smoke-tested. Built from the working tree (other sessions' uncommitted edits included). Note: `Tools/make_build.ps1` waits for a `[PlayerBuild]` log line but the menu item logs `[BuildGame]`, so it hangs after a successful build; fix the script or the menu path.

- 2026-11-08: v0.3.7 friend build (`Builds/anTruck_v0.3.7.zip`, 336.8 MB, BackUpThisFolder and SessionLogs excluded): `BuildGame` via `make_build.ps1` succeeded (1175 MB, 0 errors), no Build Scene step. Fixed raw newlines in `BaseWindow.cs` strings that blocked compilation. Script zip step used Git tar (not a real zip), so the zip was redone with `System32\tar.exe`; fix the script to call that path. Not smoke-tested. Built from the working tree.

**v0.3.8 (2026-11-09):** `make_build.ps1` build, `Builds\anTruck_v0.3.8.zip` (345.7 MB). Not smoke-tested. Built from the working tree.

**v0.3.9 (2026-11-09):** `make_build.ps1` build, `Builds\anTruck_v0.3.9.zip` (345.6 MB). Not smoke-tested. Built from the working tree.

**v0.3.11 (2026-11-09):** `make_build.ps1` build, `Builds\anTruck_v0.3.11.zip` (345.7 MB). Not smoke-tested. Built from the working tree.

**v0.4.0 (2026-11-10):** `make_build.ps1` build, `Builds\anTruck_v0.4.0.zip` (345.8 MB). Not smoke-tested. Built from the working tree.

**v0.4.1 (2026-11-10):** `make_build.ps1` build, `Builds\anTruck_v0.4.1.zip` (345.8 MB). Not smoke-tested. Built from the working tree.

**v0.4.2 (2026-11-10):** `make_build.ps1` build, `Builds\anTruck_v0.4.2.zip` (345.8 MB). Not smoke-tested. Built from the working tree.

**v0.4.3 (2026-11-10):** `make_build.ps1` build, `Builds\anTruck_v0.4.3.zip` (345.8 MB). Not smoke-tested. Built from the working tree.

**v0.4.5 (2026-11-10):** `make_build.ps1` build, `Builds\anTruck_v0.4.5.zip` (343.3 MB). Not smoke-tested. Built from the working tree.

**v0.4.6 (2026-11-10):** `make_build.ps1` build, `Builds\anTruck_v0.4.6.zip` (343.3 MB). Not smoke-tested. Built from the working tree.

**v0.4.7 (2026-11-10):** `make_build.ps1` build, `Builds\anTruck_v0.4.7.zip` (343.3 MB). Not smoke-tested. Built from the working tree.

**v0.4.8 (2026-11-12):** `make_build.ps1` build, `Builds\anTruck_v0.4.8.zip` (343.3 MB). Not smoke-tested. Built from the working tree.

**v0.5.0 (2026-11-12):** `make_build.ps1` build, `Builds\anTruck_v0.5.0.zip` (343.4 MB). Not smoke-tested. Built from the working tree.

**v0.5.1 (2026-11-14):** `make_build.ps1` build, `Builds\anTruck_v0.5.1.zip` (405.9 MB). Not smoke-tested. Built from the working tree.

**v0.5.2 (2026-11-15):** `make_build.ps1` build, `Builds\anTruck_v0.5.2.zip` (405.9 MB). Not smoke-tested. Built from the working tree.
- 2026-11-15: v0.5.2 release changelog finalized (10 released entries retained); compilation and PlayerBuild succeeded with 0 errors. ZIP inspected: executable, UnityPlayer.dll, data and updated README present; built globalgamemanagers contains 0.5.2; DoNotShip/BackUpThisFolder/SessionLogs excluded. Used existing saved scene and already-applied balance assets; no scene rebuild, Play Mode or smoke test.

**v0.5.3 (2026-11-15):** `make_build.ps1` build, `Builds\anTruck_v0.5.3.zip` (405.9 MB). Not smoke-tested. Built from the working tree.

- 2026-11-15: v0.5.3 release changelog finalized (ten released entries retained). PlayerBuild succeeded with zero errors; ZIP contents and embedded version verified, README updated; DoNotShip/BackUpThisFolder/SessionLogs excluded. Includes rocket pod end-face and S-68 x4 cradle fixes. Used saved scene and updated assets; no scene rebuild, Play Mode or smoke test.

- 2026-11-15: v0.5.4 release: PlayerSettings version 0.5.3 -> 0.5.4; finalized the Russian changelog and retained ten released entries. PlayerBuild succeeded (1146 MB, zero errors). Packaged Builds/anTruck_v0.5.4.zip with 7-Zip: 419102698 bytes (399.7 MiB), 214 entries. ZIP integrity, required runtime files, README and embedded version 0.5.4 verified; DoNotShip/BackUpThisFolder/SessionLogs excluded. Includes cluster camera lifetime, one-stage nuclear shockwave building damage, fractional per-magazine ammo capacity, matte spike/wire materials and corrected near-base grass exclusion. Used saved scene/current assets without a scene rebuild; no standalone smoke test or player-save access.

- 2026-11-15: v0.6.0 release: finalized Russian changelog (ten released entries retained) and updated README. PlayerBuild succeeded (1147 MB, zero errors, 36.8 seconds). Packaged Builds/anTruck_v0.6.0.zip with 7-Zip: 419306970 bytes (399.9 MiB). ZIP integrity, required runtime files, README and embedded version 0.6.0 verified; DoNotShip/BackUpThisFolder/SessionLogs excluded. Built from the current working tree and saved scene without a scene rebuild. No Play Mode, standalone smoke test or player-save access.

- 2026-11-16: v0.6.2 release attempt blocked: version set to 0.6.2 and changelog/README prepared, but the detached build returned no result and subsequent editor_status/console commands timed out. Packaging coordinator stopped; no v0.6.2 ZIP created. Unity left running; build completion unconfirmed.

- 2026-11-16: v0.6.2 release completed after saving SampleScene to dismiss the blocking dialog. PlayerBuild succeeded (1147 MB, zero errors). Builds/anTruck_v0.6.2.zip (400 MiB, 214 entries) packaged with 7-Zip; archive integrity, required runtime files, README and embedded player version 0.6.2 verified. DoNotShip/BackUpThisFolder/SessionLogs excluded. Changelog finalized with ten released entries retained. Built from the working tree; no Play Mode, standalone smoke test or player-save access.

**v0.6.4 (2026-11-24):** `make_build.ps1` build, `Builds\anTruck_v0.6.4.zip` (414.1 MB). Windows build succeeded (1169 MB, 0 errors). 7-Zip integrity test passed and embedded player version verified as 0.6.4. Not smoke-tested. Built from the working tree.

**v0.6.5 (2026-11-24):** Windows player build succeeded with zero errors. `Builds/anTruck_v0.6.5.zip` (414.1 MiB, 214 entries) includes `README_TEST.txt`. ZIP integrity, embedded version, and release exclusions verified. Built from the working tree. No gameplay smoke test.
