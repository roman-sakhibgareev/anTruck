# Focused Development and Unity Checks

**Status:** Implemented on 2026-11-15. Live read-only reports and incremental cursor queries verified. Ant query extraction compiled with zero errors and warnings; the checker detected a recurring, previously documented renderer-feature error after reload. Gameplay behavior was not play-tested for this structural change.

## Where the code is

- `Tools/unity_check.ps1`: bounded Editor, last-compilation, and console-error report.
- `AGENTS.md`: essential rules and task-specific links; `Docs/Design/AGENT_WORKFLOW.md`: detailed procedures.
- `Assets/Scripts/Game/AntManager.Queries.cs`: weapon target selection, capsule queries, segment math, and grid rebuilding. Fields and their initialization remain in `AntManager.cs`.
- `AGENTS.md` and `Docs/PROJECT_MAP.md`: repository entry points. There is no repository `MEMORY.md` index to maintain.

## Decisions and deviations

| Decision | Reason |
|---|---|
| Default check is read-only | Safe to inspect the shared Editor without triggering a compile, Play Mode, focus change, console clear, or save. |
| Query at most 100 error entries; print at most three unique messages | Bound tool output while retaining counts, timestamps, and the latest console cursor. `-MaxErrors` supports 1–10 messages. |
| Preserve old logs and support cursor/session queries | Historical errors must not be reported as new regressions. |
| Keep compile results separate from console history | Old compiler errors can remain in the captured buffer after a successful compile. |
| Extract only coherent methods from AntManager | Existing partial-class pattern; no serialized-field moves or changes to logic, initialization order, ids, or public signatures. |
| Remove hardcoded file-size claims from guidance | Sizes change; measure current files rather than maintaining misleading estimates. |

## Commands

From the repository root:

```powershell
powershell -NoProfile -File Tools/unity_check.ps1
powershell -NoProfile -File Tools/unity_check.ps1 -Json
```

Exit codes: `0` = sampled scope has no errors and Editor is not compiling/reloading; `1` = compilation failure or error entries in the requested console scope; `2` = busy, unavailable, CLI failure, or invalid input. Play Mode is reported, never changed. A default check can return `1` for historical errors even when the current compile succeeded.

For a before/after check, capture the baseline before making changes and retain both cursor and session:

```powershell
$baseline = powershell -NoProfile -File Tools/unity_check.ps1 -Json | ConvertFrom-Json
# Make the authorized change; recompile separately after checking Editor availability.
powershell -NoProfile -File Tools/unity_check.ps1 -Since $baseline.cursor -SinceSession $baseline.session
```

The script resolves the project from its own location and passes `--project-path` on every CLI call. Each request has a 15-second timeout. A CLI failure is reported once; the script does not retry or choose another Editor. If sandbox access fails, request narrowly scoped execution outside the sandbox.

## Known gaps

- This is an Editor health report, not a build, gameplay test, or UI audit. Follow feature-specific verification and the existing muted test-mode rules when needed.
- Console samples cover at most the latest 100 matching errors, not every retained occurrence. Deduplicated counts describe only that sample.
- `cursorReset` or `entriesDropped` means coverage is incomplete. On reset, the server returns retained history instead of silently accepting the old cursor.
- Baseline on 2026-11-15: current compilation reported success, while the Editor console retained 45 errors. The sampled buffer included older stack-overflow, missing-renderer-feature, and already-resolved compiler messages. After recompilation, the incremental check found one `PC_Renderer is missing RendererFeatures` error. Follow-up: that renderer issue is now fixed and smoke-tested (`RENDERER_FEATURE_LIFECYCLE.md`); the historical ant stack overflow was subsequently traced to retreat/reacquisition recursion and fixed with targeted Play Mode checks (`ANT_BASE_JUDGMENT.md`). The checker never clears logs.
- Shared-Editor availability must still be checked before edits, recompiles, builds, eval, or tests. A status report is not an Editor lock.

## Process notes

Never use player saves for tests, even with backups (explicit user rule, 2026-11-15). `SaveSystem.SetTestDirectory` is Editor-only and restricts test storage to this checkout's `Temp`. `Tools/GameSmokeChecks.Preflight` enables isolation before Play Mode; `Begin` creates a fresh run, and `Restore` removes only the agent-owned directory after stopping. Save slots, autosaves and `.marks` all follow this isolated root; the player's last-slot preference is not updated while isolation is active. Older backup-and-load test histories are historical and must not be followed.

Start with the relevant project-map section, search that system for the symbol, and read a bounded source range. Summarize structured responses locally before returning them to the conversation. If an output truncates, reduce the query scope.

When touching a large class, extend an existing focused partial or move one coherent responsibility, with no unrelated refactor. Keep the main MonoBehaviour script and its `.meta` identity. Update affected code-location references, compile, and perform behavior checks appropriate to any actual logic change.

Documentation statuses must distinguish implementation, compilation, and play-testing. Date new evidence and preserve known gaps. Do not rewrite old feature statuses as verified merely because a project compile passes.

## Implementation log

- 2026-11-15: User explicitly prohibited player-save testing. Added Editor-only save routing restricted to project Temp and changed GameSmokeChecks to create fresh agent-owned runs without loading player saves. Verified isolation across recompilation/Play Mode, real test save/load and cleanup. An earlier backed-up-player-save test was stopped and originals restored with verified hashes; that procedure is superseded.

- 2026-11-15: Added bounded Unity health reporting, incremental console cursors, focused-search/output rules, evidence-based doc updates, and gradual large-file extraction guidance. Moved 174 unchanged lines of AntManager query/grid methods into a dedicated partial; verified lossless reconstruction against the pre-change file, including the existing unrelated edit.
- 2026-11-15: Unity recompilation completed with zero errors/warnings. Verified JSON and text reports, historical-error reporting, incremental detection of the recurring renderer error, and rejection of a session token without a cursor. No Play Mode run or scene/renderer-asset edit was performed.
