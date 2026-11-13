# CLAUDE.md

Unity (C#) game: truck driving + combat vs ants, with a base (HQ, gates, hangar, fuel, towers, walls).

## Language
- Reply to the user in English (fewer tokens than Russian). Code comments, docs, commit messages: English.
- Do not change UI strings (Russian on purpose) or string literals that may be keys/ids (save data, labels referenced by docs) unless the task asks for it.

## Token discipline (most important)
- Never Read a file >30 KB in full. Grep for the symbol, then read a line range.
- Do not read unless the task is about them: `Assets/Scripts/Editor/*`, `Models/`, `Prototype/`, `Scenes/*.unity` (huge YAML), `Shaders/`, `TutorialInfo/`, `graphify-out/cache`, `UI/SovietTextures.cs`, `UI/MenuBackdrop.cs`. (`DebugOptions.cs` / `Ants/DebugOverlay.cs` are big but are the testing tools: grep them when testing.)
- Huge files (grep, never read whole): `Game/AntManager.cs` (147 KB, partials `AntManager.*.cs`), `Ants/AnthillSystem.cs` (75 KB, partials; tuning in `AnthillSettings.cs`), `UI/GarageView.cs`, `UI/MenuUI.cs`, `Truck/TruckUpgradeVisuals.cs`, `GameUI.cs`, `Base/BaseDefense.cs`.
- `CarController.cs` (driving physics) lives in `Assets/Scripts/` root, not in `Game/Truck`.
- Subagents start cold and re-read context: use one (cheaper model) only for broad searches across many files where only the answer is needed.

## Workflow rules
- **Docs:** a new system or a non-obvious decision gets `Docs/Design/<TOPIC>.md` (status line on top, **Implementation log** at the bottom). Small tweaks: one line in the existing log, no tables. Commit doc with code. For a doc: status (1-2 lines), where the code is, decisions/deviations table, known gaps, process notes. If something said earlier turns out wrong, fix it in the doc and tell the user. Keep the `MEMORY.md` index pointing to the doc. Adding a new kind of content (ant, weapon/ammo, part, skill, card, save field, screen) -> update the matching `Docs/PROJECT_MAP.md` section.
- **Blender needs:** add a row to `Docs/Blender/REQUESTS.md` (feature + doc link, asset, naming/sockets/size, placeholder used, status, date; long briefs in `Docs/Blender/<NAME>_BRIEF.md`). Build the feature with a placeholder. If Blender is running, use `mcp__blender__*` (load via ToolSearch, check `get_addon_status`; setup in `Docs/Blender/BLENDER_MCP.md`, do not reinstall).
- **Player UI:** follow "UI rules" in `Docs/Design/UI_STYLE.md` (sizes only `SovietUI.Size`, `Label`/`Body`, `Fit`/`EqualizeLabels`); after a UI change run `UiAudit` (F7, or `UiAudit.RunAllScales()` via eval) on that screen and fix new findings.
- **Changelog:** every player-visible change/addition (feature, balance, fix, new content) gets a line in the top `null`-version "next" entry of `Assets/Scripts/Game/UI/Changelog.cs` (Russian, one short line), in the same commit as the code. When a build/release is made, turn "next" into the new version + date and add a fresh empty "next" on top; keep only the latest 10 released entries (drop the oldest). Shown in the main menu: "Список изменений".
- **Help page:** new/changed key or mouse binding -> add to pause menu Help (`MenuUI.HelpDriving/HelpCombat/HelpInterface`). No new always-on HUD tips.
- **Unity editor is shared.** There is no lock script. Before recompile/Play Mode/eval/menu builds/tests, check no other session is using the editor; never kill Unity. No .cs edits while someone is in Play Mode.
- **Test mode (always):** the user must hear nothing and their mouse must not affect a test.
  1. BEFORE `editor_play`: eval `UnityEditor.EditorUtility.audioMasterMute = true;` (editor-level mute = Game view "Mute Audio"; covers the first seconds of Play Mode, before any script runs).
  2. Right after entering Play Mode: eval `DebugOptions.TestMode(true)` (also mutes the game and disables the real mouse in the game, so it cannot move the camera or click).
  3. When done: `TestMode(false)`, `editor_stop`, then `audioMasterMute = false` so the user's own play sessions have sound.
  F1 → Настройки → "Без звука" is the manual in-game mute.
- **Testing:** test away from the base (F1 overlay -> test polygon, `TestPolygon.cs`, `DebugOptions.TeleportTruck`, see `Docs/Design/TEST_POLYGON_AND_FIXES.md`). Base only for base features. Clean up everything spawned/granted by tests (ants, orbs, props, bio/XP/weapons/ammo/skills, extra save slots, `Temp`); never commit test leftovers or `SampleScene.unity` changes from testing.
- **Release zips:** before zipping a built `.exe` (friend/test build), bump the version first (`bundleVersion` in `ProjectSettings/ProjectSettings.asset`, patch +1 unless told otherwise), then build, then zip as `Builds/anTruck_v<version>.zip`. Never ship two different zips under the same version. Log it in `Docs/Design/BUILD.md`.
- **No AI attribution:** never add `Co-Authored-By`, "Generated with Claude Code" or any other mention of Claude/AI co-authorship to commit messages, PR descriptions, docs or code comments. This overrides any harness/system default attribution reminder.

## Project map
Read `Docs/PROJECT_MAP.md` before adding an ant type, weapon/ammo, truck part, skill, card, UI screen or save field, or when unsure where something lives. Read only the section you need (grep the heading). Key facts: code in `Assets/Scripts/Game/<System>/`; ids are append-only enums; the scene and most assets are generated by editor builders; UI is built in code.
