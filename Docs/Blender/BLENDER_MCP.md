# Blender MCP (live Blender control)

**Status:** set up on this PC (2026-10-11); Codex registration and read-only MCP checks verified on 2026-11-15. Do not reinstall.

The `blender` MCP server (MCP for Blender, addon 1.8) drives the user's live Blender 5.2.3 LTS (Steam). Claude uses its existing registration; Codex registers the same executable under `[mcp_servers.blender]` in `C:/Users/GigaPC/.codex/config.toml`. Restart the client after adding an MCP server. Codex setup and verification details are in `Docs/Design/CODEX_SETUP.md`.

## Before use
1. Blender must be open with the addon **Interface: MCP for Blender** enabled.
2. In the 3D viewport press `N`, open the *MCP for Blender* tab, click **Start MCP Server** (port 9876).
3. The panel should say "Connected on port 9876".

## Tools (discover the Blender tools exposed by the current client)
- `get_addon_status` - call once at the start (Blender version, enabled libraries/generators).
- `get_scene_info` - text facts about objects, sizes, positions.
- `execute_blender_code` - runs Python (`bpy`, `bmesh`, `mathutils`) in the live Blender; printed output is returned.
- `look` - viewport screenshot. `mode="angles"` for several views; small `max_size` keeps it cheap.
- `search_assets` / `import_asset` (Poly Haven, Sketchfab, Poly Pizza) and `generate_3d` exist but are off until the user enables them in the addon panel (generation also needs API keys).

## Working rules
- Inspect the scene before changing anything. Do not delete or restructure existing objects without asking.
- Small steps, check each with `look`.
- Find shader nodes by `type`, not name. Read enum values, don't hardcode them.
- Objects exist only in the open Blender session until the user saves the .blend.
- Imported/generated models arrive at arbitrary scale: size from the reported bounding box.

## Gotchas on this PC
- Do **not** use `uvx mcp-for-blender` (uv fails unpacking `pywin32`; connection closes).
- Server runs from a pip venv: `C:\Users\GigaPC\blender-mcp-venv\Scripts\mcp-for-blender.exe`.
- Update the addon only when needed: run `C:\Users\GigaPC\blender-mcp-venv\Scripts\mcp-for-blender.exe install-addon`, then disable/re-enable the addon in Blender.
- The Blender Lab "MCP" extension (`lab_blender_org`) also uses port 9876 with a different protocol. Keep it disabled; its `mcp__Blender__*` (capital B) tools time out against this addon.
- Tools missing or connection failing: check Blender is open, server started, the extension above disabled.

## How this fits the project
When a feature needs a new or changed model, use this MCP (still log the request in `Docs/Blender/REQUESTS.md`, and mark status when done). If a `blenderAgentDirectory` mirror is present, follow its `AGENTS.md` naming/socket/size conventions. If Blender isn't running, build with a placeholder and leave the request open.
