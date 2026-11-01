# Release audit

Status: in progress (started 2026-11-01). Pass 1 (release gating, allocations, statics, saves) and pass 2 (per-system review + Play Mode smoke test) done; balance and long-session play-testing still open.

## Where the code is
- `Game/Core/DevMode.cs`: gate for developer tools.
- Changes touched: `DebugOverlay.cs`, `GameManager.cs`, `UI/TuningPanel.cs`, `UI/MenuUI.cs` (help), `DebugOptions.cs`, `GameUI.cs`, `UI/DriveGauges.cs`, `UI/KillStreakHud.cs`, `UI/StartQuestHud.cs`, `Base/BaseController.cs`, `Truck/EngineVisuals.cs`, `AntManager.cs` (`Shock`), `Ants/AnthillSystem.cs` (`Materialize`), `Truck/Surfaces.cs`, `Save/SaveSystem.cs`, `Base/Hangar.cs`, `Weapons/ProjectileSystem.cs`.

## Decisions / fixes
| Area | Finding | Fix |
|---|---|---|
| Release gating | F1 overlay (cheats, teleport, grants), F2/F4 time speed, F3 tuning, F5 coords worked in release builds | Was: `DevMode.Enabled` = Editor, Development build, or `-dev` arg. Now always on (see log 2026-11-01) |
| Release gating | `DebugOptions` cheat flags are serialized in the scene; one saved on would ship | Cleared in `Awake` when not `DevMode` (scene values were all 0) |
| Surfaces bug | `Surfaces.building` stayed true when the build coroutine died with its owner (scene reload for New game/Load, destroyed truck) -> map never rebuilt, every point read as Grass (road grip lost) | Build counts as alive only while it advances each frame; generation counter drops superseded builds |
| Saves perf | Menus parsed whole saves (80-270 KB) 6-12 times per refresh | Small `SaveHeader` parse, cached by file time + size, cleared on save/delete; `TryLoad` still does the full parse |
| HUD GC | `GameUI.Update` formatted ~10 strings every frame | Text at 10 Hz, bars per frame; hint chain moved to `HintText()` |
| HUD GC | Gauges, kill streak, start quest rebuilt strings every frame | Change detection (rpm shown to nearest 10) / 4 Hz quest text |
| Per-frame allocs | `BaseController` `new bool[]` per frame; `EngineVisuals` string key + `GetComponent` per frame per truck; `AnthillSystem.Materialize` `new HashSet` per frame; `AntManager.Shock` list + closures per electric hit | Reused scratch buffers / cached fields; `Shock` keeps a nested-call guard |
| Saves | No timed autosave: a crash in the field lost everything since the last base visit | `GameManager.TickAutosave`: every 300 s of real play (not paused/dead/garage); loads at the base like the save on quit |
| Projectiles perf | Every round cast an extra all-layer ray per frame to find the hangar | Only when the segment's bounds touch a hangar (`Hangar.All`, `OuterBounds`) |
| Polygon bug | `Hangar.IsInside` / `BaseController.IsInside` ignored height: on the test polygon (above the base) the truck was InGarage + AtBase, guns refused ants outside the hangar footprint, cargo unloaded, free repair | Height limits (`WithinBaseHeight`, hangar local y); verified guns fire on the polygon |
| Docs | ~15 docs said "NOT compiled" | Updated: all compile (checked 2026-11-01), play-testing still open |

## Checked, no change needed
- No TODO/FIXME, no LINQ, `Find*` calls only at init/settings, `Debug.Log` only on errors or behind log toggles.
- Save writes are atomic (tmp + `File.Replace` with `.bak`), corrupt main falls back to `.bak`.
- Per-game statics (`EntityIds`, `FogOfWar`, `Evolution`, `StartQuest`, `CommandCenter.TargetingRequested`, `MinimapUI.BigMapOpen`) are reset on start/load.
- `optics_*` parts exist and are in `PartCatalog` (WEAPON_RANGES.md said the builder still had to run).

## Smoke test 2026-11-01 (Play Mode, scratch slot 3, cleaned up)
New game; polygon: rocket pod 24 / top-attack ATGM / rail missiles given, tracked wheels, ammo belts, soldiers + lights + spitters + hoppers + giant + elites, nuke launched (killed 22 of 27); village: 5 props smashed, debris of 6 kinds, surface map = Dirt, black tier (4) ants killed by missiles; save, scene reload from save: game time, kills, command center + warhead, 5 smashed props restored, surface map rebuilt after the reload. 0 errors / warnings in the console throughout.

## Known gaps (release risk)
- Smoke-tested only (no errors, not judged by a human): nuke, debris & ruins, heavy rockets, tracked wheels, black tier. Not exercised: adaptive raids and hill mega evolution (need long sessions), anthill L5-L9 visuals, worker courage, ant vanish, gibs, giant hive progression, gun SFX by ear.
- Balance is untested across the board (docs list the guesses).
- Reviewed for logic/perf: projectiles, weapon targeting, ant main loop, driving, base towers/gates/hangar, saves. Garage/menu UI code (UI only, not per-frame) only skimmed.

## Process notes
- Offline compile check without touching the shared editor: Unity's bundled Roslyn (`Editor/Data/DotNetSdk/dotnet.exe` + `sdk/8.0.318/Roslyn/bincore/csc.dll`) with the file list and references from `Assembly-CSharp.csproj` (new files added by hand).

## Implementation log
- 2026-11-01: pass 1 (table above).
- 2026-11-01: pass 2: timed autosave, hangar-ray culling, polygon height bug, Play Mode smoke test.

- 2026-11-01: DevMode.Enabled is now always true (user decision): F1-F5 work in every build, test zips go to friends. -dev arg no longer needed.
