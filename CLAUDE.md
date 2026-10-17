# Project rules

## Document design decisions as you build

Every feature, enemy, affix or system change leaves its reasoning in the repo, not only in the chat.

- Design docs live in `Docs/Design/<TOPIC>.md`. If a new system has no doc yet, create one. Each doc keeps a short status line at the top and an **Implementation log** section at the bottom.
- Before the final summary of a piece of work, update the doc and commit it together with the code:
  - **Status:** one or two lines. Do not append to a growing paragraph.
  - **Where the code is:** files, roles/ids, settings headers.
  - **Decisions and deviations:** a table row for every non-obvious choice, every place the build differs from the plan, and why.
  - **Known gaps:** what was not verified, what is untested or unbalanced, limitations of the approach. Say so plainly.
  - **Process notes:** anything the next person must do (scene rebuild, asset step, files deliberately left out of the commit, test setup).
- If something said earlier in the conversation turns out to be wrong, correct it in the doc and tell the user.
- Update the matching memory note (`MEMORY.md` index) so future sessions find the doc.
- Keep the plan sections of a doc honest: when the build overrules the plan, mark it in the log instead of leaving both versions unexplained.

## Track Blender needs

When a requested feature needs new models/assets made in Blender (or an existing one changed), add a row to `Docs/Blender/REQUESTS.md` in the same piece of work: feature + design doc link, asset, naming/sockets/size notes, what placeholder Unity uses meanwhile, status, date. Put long briefs in `Docs/Blender/<NAME>_BRIEF.md` and link them. Build the feature with a placeholder so it isn't blocked, and mention the new request in the final summary. Update the status when the asset arrives or is integrated.

The Blender agent can only see `blenderAgentDirectory/`, so every new or changed row in `REQUESTS.md` must also be mirrored in `blenderAgentDirectory/REQUESTS_FROM_UNITY.md` (summary row + link to the brief). Put the agent's copy of a long brief in `blenderAgentDirectory/<category>/BRIEF_FROM_UNITY_<NAME>.md`, self-contained (no links outside that folder), and keep both lists' statuses in step.

## Use Blender directly via MCP

Blender MCP is set up (see `Docs/Blender/BLENDER_MCP.md`; do not reinstall). For new/changed models, load `mcp__blender__*` via ToolSearch, check `get_addon_status`, and build/export the asset yourself when Blender is running; otherwise use a placeholder and leave the request open. Still log it in `REQUESTS.md` and its mirror.

## Keep the Help page current

When adding or changing a key/mouse binding, add it to the pause menu's Help page in the same piece of work (`MenuUI.HelpDriving` / `HelpCombat` / `HelpInterface`). Do not add new always-on tip lines to the HUD.

## Unity lock (shared editor)

Several sessions drive the same Unity editor; take the lock before touching it (recompile, Play Mode, eval, menu builds, tests). Full details: `Docs/Design/UNITY_LOCK.md`.

- One command: `bash Tools/unity-lock.sh run <session-name> -- unity command ...`
- A whole sequence (edit -> recompile -> play -> test -> stop): `bash Tools/unity-lock.sh acquire <session-name>` ... `bash Tools/unity-lock.sh release <session-name>` (lease 20 min, re-run `acquire` to extend; always release, also on failure).
- `bash Tools/unity-lock.sh status` shows who holds it. Waiting is automatic (default 15 min); never `--force` release another session's live lock, never kill Unity.
- Read-only things that do not touch the editor (editing .cs/docs, git) need no lock, but do not edit .cs files while someone else holds the lock in Play Mode.

## Test away from the base (test polygon)

Never test things that are not about the base at the base. Use the test polygon (F1 overlay button "→ полигон (плоская сетка)", `TestPolygon.cs`, `DebugOptions.TeleportTruck`; see `Docs/Design/TEST_POLYGON_AND_FIXES.md`) or open ground far from the base for combat, ammo, skills, ants, effects, driving and HUD tests. Only base features (gates, garage, hangar, towers, walls, fuel, slot machine) are tested at the base.

Clean up after every test: remove everything you spawned or left behind (ants, orbs, projectiles, test props, debug-granted bio/XP/weapons/ammo/skills, extra save slots, `Temp` folders) and leave the base, hangar and the scene as you found them. Do not commit test leftovers or `SampleScene.unity` changes made by testing.
