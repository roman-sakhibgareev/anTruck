# Repository Guidelines

Unity 6000.6.1f1, URP, Input System. Truck driving and combat against ants.

## Always apply
- Reply in English; comments, docs, and commits in English. Keep Russian player UI and existing keys/ids intact.
- Read/write text as UTF-8; use `Get-Content -Encoding UTF8` in PowerShell.
- Start from the known file/symbol or current conversation; use the project map only when the location is unknown or a content-registration recipe is needed. Do not reread supplied instructions, completed checks, setup/history docs, or whole system guides by default. Read only the relevant design section before extending a system.
- Scope searches to the relevant system: find filenames/symbols first, then read small relevant ranges. Bound and filter output before calling tools to avoid truncation. Expand only if the first scope misses. Never read a file over 30 KB in full. Avoid scene YAML, generated assets, unrelated logs, full working-tree dumps and tool catalogs.
- Finish edits before one verification cycle: compile when needed and run the minimum focused checks. Repeat only after a failure, subsequent code change, or concrete unresolved behavior risk; reuse successful evidence. No broad suites, redundant checks, extra test infrastructure, or automatic Play Mode. Documentation/preferences-only edits need no Unity/session/compile checks. Preserve mandatory UI audits and shared-Editor checks.
- Resolve the implementation approach from the responsible code before editing; for performance work, identify the actual work/cost first. Do not introduce templates, caches, abstractions, or speculative infrastructure without a concrete need. Finish the requested task and stop; no unrelated cleanup, fixes, audits or follow-up work. Update only documentation made inaccurate by the change; preserve required changelog/Help/UI rules below.
- Use one agent by default. Delegate only when at least two substantial, independent implementation tasks justify the startup/context cost; this remains authorized without asking. Give each subagent a short bounded brief, necessary paths/facts, and no full conversation history by default. Avoid duplicate investigation and overlapping edits; one coordinator owns integration and shared Unity operations. Handle small read-only searches directly.
- The Unity Editor is shared. Check other sessions before recompiles, tests, builds, or Play Mode. Never kill Unity or edit C# during Play Mode.
- Never use player saves for testing, even with backups. Use fresh agent-owned saves under project `Temp`; clean up only test-owned data after stopping Play Mode. Before any live test, read the test-mode and cleanup rules linked below.
- Do not add AI attribution to commits, PRs, docs, or code comments.

## Read only when relevant
- Unknown code location or new content registration: `Docs/PROJECT_MAP.md`, relevant route only. A known file/symbol needs no index tour. Gameplay: `Assets/Scripts/Game/`; driving physics: `Assets/Scripts/CarController.cs`. UI and much scene content are generated in code.
- Change code/content/UI, docs, bindings, or releases: applicable section of `Docs/Design/AGENT_WORKFLOW.md` (documentation, large-file maintenance, Russian changelog, UI audit, Help, release rules). Read the relevant system design doc before extending it.
- Live Unity work: installed `unity-cli` and `unity-pipeline` skills. Pin commands with `--project-path "F:/unity/My project"`. For live tests, first read the shared-Editor, test-mode, and testing bullets in `Docs/Design/AGENT_WORKFLOW.md`.
- Focused compile/console checks: `Docs/Design/DEVELOPMENT_WORKFLOW.md`. Read-only report: `powershell -NoProfile -File Tools/unity_check.ps1`. Sandbox discovery failure does not prove Unity is closed; use narrowly scoped escalation.
- Blender work: `Docs/Blender/BLENDER_MCP.md`; inspect addon and scene before changes. Use available Blender MCP tools.
- Tool setup/troubleshooting only: `Docs/Design/CODEX_SETUP.md`. Unity skills: `C:/Users/GigaPC/.agents/skills/`.
