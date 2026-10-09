# Blender requests

Single list of every model/asset a feature needs from the Blender agent. Claude adds a row the moment a requested feature needs something that does not exist yet (see CLAUDE.md). Detailed briefs live next to this file (e.g. `HANGAR_BASE_BRIEF.md`); the row links to them.

**Status values:** `open` (not started) · `in progress` · `delivered` (files in `fromBlender/` or imported) · `integrated` (wired in Unity, tested) · `dropped`.

| # | Feature / design doc | Asset needed | Naming / sockets / size notes | Placeholder in Unity meanwhile | Status | Date added |
|---|---|---|---|---|---|---|
| 1 | Bullet impacts (`Docs/Design/BULLET_IMPACTS.md`) | *Optional:* debris chunk meshes (dirt, stone, wood splinters) | Low-poly, ~5-10 cm, 3 variants per material | Sprite particles in `ImpactFx.cs` | open (optional) | 2026-10-09 |
| 2 | Projectile models (`Docs/Design/PROJECTILE_MODELS.md`) | P01-P10 projectiles per caliber | Origin centre, nose +Z (Unity +Y) | Stretched tracer box | integrated for W01-W04, W07-W10 (not visually verified); P03/P06-P10 await weapons | 2026-10-09 |
| 3 | UI style (`Docs/Design/UI_STYLE.md`) | *Optional:* top-down ant sprites (2 walk frames, transparent PNG, ~64 px, head up) rendered from the existing ant model; later toggle switches / gauge dials / lamps rendered as button parts | Orthographic top-down camera, flat light, transparent background | Procedural 32 px ant in `SovietTextures.Ant` | open (optional) | 2026-10-09 |
| 4 | Shield ant (`Docs/Design/SHIELD_ANT.md`, brief `SHIELD_ANT_BRIEF.md`; copy for the agent: `blenderAgentDirectory/Ants/BRIEF_FROM_UNITY_SHIELD_ANT.md` (agent deletes it when done)) | `A09_Shield.fbx` + `_Limbs.fbx`: rigged ant with a 3.2 m flat disc head, clips Shield_Raise/Hold_Low/Hold_High/Hit/Lower/Break, Climb_Up/Down, plus the standard adult set; sockets `Perch`, `Disc_Front`; pyramid test scene (3-2-1) | Back saddle `Perch` at 2.4 m, disc coplanar wall at 3.0 m pitch / 2.4 m row pitch; all in the brief | Soldier model + grey cylinder disc, no climb clip | **integrated** 2026-10-09 (`Assets/Models/Ants/A09_Shield*.fbx`, role `Shield`, 3.5 m disc; pyramids of 6 and 15 seen in Play Mode) | 2026-10-09 |
| 5 | Dirt mounds / ruined towns (`Docs/Design/RUINED_TOWNS_AND_MOUNDS.md`, brief `MOUND_BRIEF.md`; copy for the agent: `blenderAgentDirectory/Props/BRIEF_FROM_UNITY_MOUNDS.md`, agent deletes it when done) | `W01_Mound_A/B/C` ridge-shaped dirt heaps (+ optional `W01_Mound_Worn`); optional `P_Loot_Pile` village junk pile | Unit 1 m box, origin centre on ground, X = along wall, Z = thickness, Y = up; Unity stretches to 6-12 x 4.5 x 2-3.5 m; < 400 tris | Squashed brown spheres (`AntMound`), `AnthillSettings.moundModels` empty | mounds A/B/C + Worn **integrated** (Assets/Models/Props/Mounds, wired by the scene builder, seen in Play Mode); `P_Loot_Pile` delivered, not used yet | 2026-10-09 |

## How to use
- One row per asset (or per kit when it is delivered together). Put anything longer than a cell into a brief file in this folder and link it.
- When the Blender agent delivers or the asset is wired in, change the status and note the file path in the row or the feature's design doc.
