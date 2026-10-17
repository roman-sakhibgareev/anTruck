# Brief from Unity: hangar with two exits (drive-through), a little bigger

From: the Unity side. Date: 2026-10-17. Design doc: `Docs/Design/BASE_LAYOUT.md`. Replaces the old single-door `Hangar.fbx` when delivered. (The agent copy of this brief is `blenderAgentDirectory/Base/BRIEF_FROM_UNITY_HANGAR_TWO_EXITS.md`.)
Every rule of AGENTS.md / HANDOFF.md / DECISIONS.md applies (flat FBX, names exact, palette, flat shading, Blender -Y = Unity +Z, origin = floor centre).

## Why
The base is now a 1:2 rectangle with a gate in each short end (north and south). The garage (hangar) stands in the middle, in line with the gates, and the truck drives straight through it. Until this model exists, Unity stretches the old model and mirrors its front wall to the back (looks stretched, windows and props are distorted).

## What
Same hangar as `Hangar.fbx` (same object names, same style, same markers), but:
- Footprint **28 m wide (X) x 38 m deep (Z)** (was 24 x 30), eaves 10 m, ridge ~12.5 m.
- **Two door openings**, one in each short wall (+Z front, -Z rear), each **14 m wide x 9 m tall**, centred.
- Door leaves for both ends: `Hangar_Door_L`, `Hangar_Door_R` (front, +Z) and `Hangar_Door_RL`, `Hangar_Door_RR` (rear, -Z), each 7.1 x 9.1 x 0.25 in the closed position just outside its wall, pivot = bottom centre of the leaf. Rails: `Hangar_DoorRail` (front) and `Hangar_DoorRail_Rear`.
- Walls: `Hangar_Wall_Front` and `Hangar_Wall_Rear` (both with the opening); **no** `Hangar_Wall_Back`. Keep `Hangar_Wall_L`, `Hangar_Wall_R`, `Hangar_Roof`, `Hangar_Floor` (top y = 0.06), `Hangar_Lamps`, `Hangar_Crane`, `Hangar_Props`.
- `Hangar_Turntable` (O 11 m, top y = 0.12) now in the **middle** of the hall: centre (0, 0, 0). `Hangar_Spot` at (0, 0.12, 0).
- Props only along the side walls: the lane from door to door (14 m wide) and a 9 m circle around the turntable stay free. No props or columns across the doors.
- Markers: `Hangar_Light_1..N` (8-12 lamps, spread over the longer hall), `Hangar_Entry` is no longer needed.
- Colliders: Unity makes the wall colliders itself; only keep `COL_Prop_*` empties (box, scale = half size) for the props.
- Floor markings: arrows pointing both ways along the lane.
- Budget: <= 36 k tris.

Deliver to `blenderAgentDirectory/Base/Hangar/Hangar.fbx` (overwrite). When wired: `Hangar.modelSize` = (28, 38), and the runtime stretch/mirror in `Hangar.AdaptModel` becomes a no-op (set modelSize = outerSize).
