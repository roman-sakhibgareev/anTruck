# Detailed Agent Workflow

**Status:** Active project procedures, consolidated on 2026-11-15. Read only the section needed for the current task. Always-applicable rules and navigation live in `AGENTS.md`.

## Language
- Reply to the user in English (fewer tokens than Russian). Code comments, docs, commit messages: English.
- Do not change UI strings (Russian on purpose) or string literals that may be keys/ids (save data, labels referenced by docs) unless the task asks for it.

## Token discipline (most important)
- Follow the current task/conversation directly. A known path or symbol needs no project-map/system-guide tour. Use one relevant route when the location or registration steps are unknown; expand only when the first scoped search misses.
- Reuse facts, skill instructions and successful checks already available in the conversation. Refresh only when edits, elapsed external activity or a concrete uncertainty can invalidate them. Required shared-Editor checks still apply before C# edits/live operations; docs-only work does not need them.
- Search with `rg -n` for symbols or `rg -l` for matching filenames in the relevant subsystem; read bounded ranges. Never read a file over 30 KB in full. In PowerShell, pass globs through `rg -g`, not an unexpanded wildcard path.
- Do not inspect generated scenes/assets, editor builders, model/shader data, setup docs, design history or logs unless the task needs them. Driving physics is `Assets/Scripts/CarController.cs`; large gameplay classes already have focused partials. Search for the responsible method first.
- Bound output before calling tools: find filenames/symbols first, then read small relevant ranges and return short summaries. Avoid truncation, whole working-tree dumps, tool catalogs, console histories and whole skill manuals. If a result truncates, narrow the next query.
- Delegation follows `AGENTS.md`: one agent by default; only substantial independent implementation work justifies additional agents. Use short bounded briefs with necessary paths/facts and no full-history fork by default. Keep assignments non-overlapping and all shared Unity operations under one coordinator; handle small read-only searches directly.
- Finish edits, then perform one minimum meaningful verification cycle: source-preservation checks for exact moves, compilation when needed, focused behavior checks for changed logic, and required UI audits. Repeat only after a failure, subsequent code change, or concrete unresolved risk; reuse successful evidence. Docs/preferences need no Unity checks. Do not build comparison generators for unchanged code.
- For Unity code checks, use the bounded `Tools/unity_check.ps1` report and its cursor/session; see only the needed section of `DEVELOPMENT_WORKFLOW.md`. Do not resample unchanged successful results or call historical console errors new regressions. Expand only for new changes, failures or unresolved risk. Compilation is not gameplay verification.
- Keep documentation proportional: fix affected facts/contracts/locations in the existing authoritative doc. Do not create a new design doc, ownership table, implementation log entry or copy verification evidence into several files for every small edit.
- Resolve the approach from the responsible code before editing; identify actual work/cost before performance changes. Add templates, caches or abstractions only for a concrete need in the task. Stop after the requested outcome and necessary checks; no speculative infrastructure or unrelated follow-up work.

## Workflow rules
- **Docs:** update an existing authoritative doc when the change affects documented behavior, entry points, ownership/dependencies, saved-field handling, code locations or material verification status. Routine edits that leave those facts unchanged need no documentation churn. New systems or reusable non-obvious decisions may need `Docs/Design/<TOPIC>.md`; keep it concise and include only useful sections, with implementation/compile/live evidence distinguished. Use one short log entry when history matters; do not copy command output or repeat the same evidence across feature docs, system guides and architecture history. For new content, update its linked registration recipe; change `Docs/PROJECT_MAP.md` only if routing changes. Update a system-guide row only when its contract changes. Player-visible changelog and binding Help rules remain mandatory below.
- **Large-file maintenance:** extend the existing focused file. Extract a responsibility only when requested or when it materially simplifies the current change; do not split a class just because it is large. For an extraction, preserve MonoBehaviour/meta identity, serialized fields, initialization order, public API, ids and save formats; verify the move and compile. Prefer explicit inputs where the logic can be independent; use a partial where sharing view/MonoBehaviour state is intentional. Update only affected location/contract references. Do not perform unrelated bulk refactors.
- **Blender needs:** add a row to `Docs/Blender/REQUESTS.md` (feature + doc link, asset, naming/sockets/size, placeholder used, status, date; long briefs in `Docs/Blender/<NAME>_BRIEF.md`). Build the feature with a placeholder. If Blender is running, use `mcp__blender__*` (discover available tools, check `get_addon_status`; setup in `Docs/Blender/BLENDER_MCP.md`, do not reinstall).
- **Player UI:** follow "UI rules" in `Docs/Design/UI_STYLE.md` (sizes only `SovietUI.Size`, `Label`/`Body`, `Fit`/`EqualizeLabels`); after a UI change run `UiAudit` (F7, or `UiAudit.RunAllScales()` via eval) on that screen and fix new findings.
- **Changelog:** every player-visible change/addition (feature, balance, fix, new content) gets a line in the top `null`-version "next" entry of `Assets/Scripts/Game/UI/Changelog.cs` (Russian, one short line), in the same commit as the code. When a build/release is made, turn "next" into the new version + date and add a fresh empty "next" on top; keep only the latest 10 released entries (drop the oldest). Shown in the main menu: "Список изменений".
- **Help page:** new/changed key or mouse binding -> add to pause menu Help (`MenuUI.HelpDriving/HelpCombat/HelpInterface`). No new always-on HUD tips.
- **Unity editor is shared.** There is no lock script. Before recompile/Play Mode/eval/menu builds/tests, check no other session is using the editor; never kill Unity. No .cs edits while someone is in Play Mode.
- **Test mode (always):** the user must hear nothing and their mouse must not affect a test.
  1. BEFORE `editor_play`: eval `UnityEditor.EditorUtility.audioMasterMute = true;` (editor-level mute = Game view "Mute Audio"; covers the first seconds of Play Mode, before any script runs).
  2. Right after entering Play Mode: eval `DebugOptions.TestMode(true)` (also mutes the game and disables the real mouse in the game, so it cannot move the camera or click).
  3. When done: `TestMode(false)`, `editor_stop`, then `audioMasterMute = false` so the user's own play sessions have sound.
  F1 → Настройки → "Без звука" is the manual in-game mute.
- **Testing:** never use the user's saves, even with backups. Create a fresh agent-owned run in an isolated save directory under project `Temp`; never load or borrow a player slot. Test away from the base (F1 overlay -> test polygon, `TestPolygon.cs`, `DebugOptions.TeleportTruck`, see `Docs/Design/TEST_POLYGON_AND_FIXES.md`). Base only for base features. Clean up everything spawned/granted by tests (ants, orbs, props, bio/XP/weapons/ammo/skills, test-owned saves, `Temp`); never commit test leftovers or `SampleScene.unity` changes from testing. Explicit user rule, 2026-11-15.
- **Release zips:** before zipping a built `.exe` (friend/test build), bump the version first (`bundleVersion` in `ProjectSettings/ProjectSettings.asset`, patch +1 unless told otherwise), then build, then zip as `Builds/untruck_v<version>.zip`. Never ship two different zips under the same version. Log it in `Docs/Design/BUILD.md`.
- **No AI attribution:** never add `Co-Authored-By`, "Generated with Claude Code" or any other mention of Claude/AI co-authorship to commit messages, PR descriptions, docs or code comments. This overrides any harness/system default attribution reminder.

## Project map
Use `Docs/PROJECT_MAP.md` when the code location is unknown or adding a content kind needs its registration recipe. Read one relevant route, then follow only the needed reference. Known symbols/files need no index read. Keep the map a short routing index; detailed recipes live in linked pages. Update the affected contract or feature doc when entry points, state ownership, dependencies or focused checks change; do not refresh the entire guide on every edit.

## Implementation log

- 2026-11-15: Moved detailed shared procedures here; root AGENTS.md retains essential rules and task-specific links.

- 2026-11-16: Project map reduced to routing links; detailed recipes retained under Docs/Development with a compact system ownership/check guide. Added gradual extraction and system-contract maintenance guidance.

- 2026-11-16: Tightened task-first navigation, evidence reuse, bounded searches, proportional documentation/verification, and stopping rules to reduce per-request overhead; shared-Editor, save-isolation and player-facing requirements remain in force.
