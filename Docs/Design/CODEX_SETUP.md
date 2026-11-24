# Codex Development Setup

**Status:** Configured on 2026-11-15. After the client restart, all 13 Unity skills loaded and native Blender MCP addon status and scene inspection passed. Unity live Editor status also passed.

## Where the configuration lives

- Root `AGENTS.md` contains essential rules and task-specific links. Detailed procedures live in `Docs/Design/AGENT_WORKFLOW.md`; read only relevant sections. This setup/history document is for tool configuration or troubleshooting, not routine task startup.
- `C:/Users/GigaPC/.codex/config.toml` registers the `blender` stdio MCP server. Existing model, compaction, status-line, plugin, and sandbox settings were preserved.
- `C:/Users/GigaPC/.agents/skills/` contains the installed Unity skills and references.
- `Packages/manifest.json` already includes `com.unity.pipeline`; no package change was needed.

## Decisions and deviations

| Decision | Reason |
|---|---|
| Keep root `AGENTS.md` concise; load detailed procedures only when relevant | Reduce routine context while preserving project rules in `Docs/Design/AGENT_WORKFLOW.md`. |
| Use Unity CLI for Editor control | Reuses the existing installed CLI and Pipeline connection; no additional Unity MCP registration is needed. |
| Reuse the existing Blender virtual environment | Project `.mcp.json` identifies the working executable; no reinstall or addon update was needed. |
| Migrate the previously enabled Unity skills | Preserve the existing selection instead of enabling unrelated workflows. |
| Copy the Pipeline skill from the installed package | Makes the package's live Editor instructions discoverable outside `Library/PackageCache`. |

## Installed skills

The CLI skill was installed with `unity skill install codex`. The following eleven skills were copied, including supporting files, from the existing `Unity-Technologies/unity-agent-plugin` installation under `C:/Users/GigaPC/.claude/plugins/marketplaces/unity-agent-plugin/skills/`:

- `audio-setup-mixers`
- `generate-editor-search-query`
- `optimize-audio`
- `optimize-text-mesh-pro`
- `physics-3d-collision`
- `shader-graph-create-custom-node`
- `ui`
- `ui-ugui`
- `unity-package-management`
- `urp-postprocessing`
- `validate-urp-render-graph-renderer-feature`

The thirteenth skill, `unity-pipeline`, was copied from `Library/PackageCache/com.unity.pipeline@ab05e9cd7f74/.claude/skills/unity-pipeline/`. These are independent installed copies: changes to the original plugin or package do not automatically update them. Refresh the relevant copies when deliberately upgrading those tools.

## Verification and known gaps

- Unity CLI connected to this project on port 7800. `editor_status` reported Unity 6000.6.1f1, ready, not compiling, and Play Mode stopped.
- Blender MCP was tested through its stdio transport with the installed Python MCP SDK. Initialization, tool discovery, `get_addon_status`, and `get_scene_info` succeeded against localhost:9876.
- Blender reported 5.2.3 LTS, addon 1.8, and an up-to-date addon. External asset libraries and generators were off.
- Native Blender tool availability inside Codex was confirmed after restart on 2026-11-15: addon status and scene inspection both succeeded.
- Sandboxed Unity discovery could not read the Editor descriptor. The narrowly approved check outside the sandbox succeeded. Other Editor-driving commands may also require scoped approval.
- No Play Mode test, build, game-code change, scene change, or Blender object change was needed for this setup.

## Process notes

Use the CLI's command discovery for the installed version. Do not replace it with commands copied from newer skill examples without checking support. For Blender startup and operational rules, use `Docs/Blender/BLENDER_MCP.md`.

Project-only context settings live in `.codex/config.toml`. They disable office-document, Sites, and Pets plugins, plus optional helper skills and the duplicate personal skill creator. Unity skills, Blender MCP, ordinary code review, browser/computer use, visualization, and image generation remain available. Global settings and installed packages are unchanged. Restart Codex and start a fresh thread to verify the effective skill/tool catalog; configuration validation alone does not confirm runtime activation. Workspace-managed plugin states may override local preferences.

## Implementation log

- 2026-11-15: Consolidated project guidance under a concise root AGENTS.md, moved detailed procedures to AGENT_WORKFLOW.md, and removed the former separate instruction file. No gameplay verification needed.

- 2026-11-15: Set project-local `approval_policy = "on-request"` and `approvals_reviewer = "auto_review"` to persist Approve for me for new trusted-project sessions; sandbox scope remains unchanged. Current session already reports automatic review; fresh-session loading remains to be verified.

- 2026-11-15: Added project-only plugin and skill exclusions to reduce unrelated context; effective runtime activation remains to be checked after restart.

- 2026-11-15: Added the Codex repository entry point; installed 13 Unity skills; registered the existing Blender MCP server; verified both live connections; corrected the stale Blender executable path and version in the Blender setup document.
- 2026-11-15: Confirmed native tools after restart; routine verification and bounded-output guidance now live in `Docs/Design/DEVELOPMENT_WORKFLOW.md` and `Tools/unity_check.ps1`.
