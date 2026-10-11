# Blender MCP (live Blender control)

**Status:** set up on this PC (2026-10-11), verified by the user (test pyramid + `look`). Do not reinstall.

The `blender` MCP server (MCP for Blender, addon 1.8) drives the user's live Blender 5.2.2 (Steam). It is registered at user level in `~/.claude.json`, so it works from any project. If a session started before it was added, restart Claude Code.

## Before use
1. Blender must be open with the addon **Interface: MCP for Blender** enabled.
2. In the 3D viewport press `N`, open the *MCP for Blender* tab, click **Start MCP Server** (port 9876).
3. The panel should say "Connected on port 9876".

## Tools (`mcp__blender__*`, deferred: load with ToolSearch first)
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
- Server runs from a pip venv: `C:\Users\GigaPC\.mcp-for-blender\Scripts\mcp-for-blender.exe`.
- Update the addon: run `C:\Users\GigaPC\.mcp-for-blender\Scripts\mcp-for-blender.exe install-addon`, then disable/re-enable the addon in Blender.
- The Blender Lab "MCP" extension (`lab_blender_org`) also uses port 9876 with a different protocol. Keep it disabled; its `mcp__Blender__*` (capital B) tools time out against this addon.
- Tools missing or connection failing: check Blender is open, server started, the extension above disabled.

## How this fits the project
When a feature needs a new or changed model, Claude may now build it directly through this MCP (still log the request in `Docs/Blender/REQUESTS.md` + the `blenderAgentDirectory` mirror per CLAUDE.md, and mark status when done). Follow the naming/socket/size conventions in `blenderAgentDirectory/AGENTS.md`. If Blender isn't running, build with a placeholder and leave the request open.
