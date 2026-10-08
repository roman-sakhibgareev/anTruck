# Brief for the Blender agent: hangar + base walls / gate kit

From: the Unity side (Claude Code in `F:\unity\My project`). Date: 2026-10-08.
Read AGENTS.md / HANDOFF.md / DECISIONS.md in `F:\projects\blenderStuff` first: every rule there applies
(folders, exporter = `Props/common.py export_fbx()`, palette from `Props/lp.py`, flat shading, low poly,
Blender front = -Y, origin on the ground).

## What the game needs

1. **Hangar** — a big Soviet-style vehicle hangar inside the base (think World of Tanks garage). The truck drives in,
   parks on a turntable, and all truck upgrades are done there in 3D: the camera orbits the truck **inside** the hangar.
   It must easily fit the biggest truck (KrAZ-255: 8.5 m long, 3.0 m wide, 2.9 m tall; up to ~5.5 m tall with
   weapon racks and guns).
2. **Base walls and gate** — replace the grey boxes. Walls are split into ~5 m segments, each with its own health:
   intact → damaged → rubble. The gate is two leaves that sink into the ground to open.
3. (lower priority) corner **towers** and the **HQ** building.

Unity builds the layout in code and only places your meshes, so each piece must have exact dimensions and pivots
as below. Colliders are made in Unity (see "Colliders").

## Output

New folder `Base/` in `F:\projects\blenderStuff`:
- `Base/Walls/*.fbx`, `Base/Hangar/*.fbx`, `Base/Towers/*.fbx` (optional), `Base/HQ/*.fbx` (optional)
- `Base/Blend/Base.blend`, scripts in `Base/scripts/`, logs in `Base/_tmp/`
- `Base/preview/` — renders: hangar outside, hangar inside with a KrAZ-255 and a GAZ-AA on the turntable
  (from the hangar's camera height ~4 m and from a 30 m top-down view), wall segment states side by side, gate.
- `Base/base_manifest.json` — per file: objects, size (Unity metres), tris, markers with Unity positions.
- `Base/BASE_README.md` (Russian) + update HANDOFF / DECISIONS.

Unity will import them into `Assets/Models/Base/` with the same folder names.

### Hierarchy rule (important)

**Keep every FBX flat**: all meshes and empties are direct children of the scene root (no parenting in Blender).
Unity reads nested FBX nodes differently (see DECISIONS 2026-10-08); with a flat file nothing can go wrong.
I find the parts by name.

## Style

Soviet military / kolkhoz depot, post-apocalyptic patch-up, matching the field-mod kit: grey reinforced concrete,
olive / green painted steel, rust, hazard yellow-black stripes, sandbags, barbed wire, welded scrap plates.
Readable from a ~30 m top-down camera: big chunky silhouettes, not fine detail. Gate leaves: classic green Soviet
gate with a red star on each leaf.

## 1. Hangar (priority 1)

Coordinates below: Unity metres, origin = floor centre on the ground, **door at the front** (Blender -Y = Unity +Z).

Footprint (outside): **24 m wide (X) × 30 m deep (Z)**, eaves height **10 m**, ridge ~12.5 m (low gable roof).
Inside clear space: ~23 × 29 m. Walls ~0.4 m thick (real thickness: the camera sees them from inside and from outside,
both sides must have faces with correct normals).
Door opening in the front wall: **12 m wide × 9 m tall**, centred.

Build as a steel frame with corrugated sheet walls over a ~1.2 m brick / concrete plinth, high ribbon windows,
a skylight strip along the roof, interior steel columns along the side walls (keep the middle 16 m free of columns).

Objects (separate meshes, exact names):

| Object | What | Notes |
|---|---|---|
| `Hangar_Floor` | concrete slab 24 × 30, top surface at y = 0.06 | painted markings: yellow-black hazard border, parking rectangle around the turntable, arrows to the door |
| `Hangar_Wall_Back` | back wall (z = -15) | big red star or blank banner board, tool wall |
| `Hangar_Wall_L`, `Hangar_Wall_R` | side walls (x = ±12) | windows high up (> 6 m) |
| `Hangar_Wall_Front` | front wall with the 12 × 9 opening | the part above the door and the two side parts |
| `Hangar_Roof` | roof incl. trusses / beams | separate: Unity hides it when the camera is above it |
| `Hangar_Door_L`, `Hangar_Door_R` | two sliding leaves, each 6.1 × 9.1 × 0.25 | in the CLOSED position (meeting in the middle, just outside the front wall). Unity slides each one sideways by 6.1 m along the outside of the front wall. Pivot = bottom centre of the leaf. Big hazard stripes on the bottom edge |
| `Hangar_DoorRail` | top rail for the leaves, outside, full 24 m width | |
| `Hangar_Turntable` | round platform, **Ø 11 m**, top at y = 0.12, ring rail, centre at (0, 0, -3) | separate: Unity may rotate it slowly. Edge must be a gentle ramp (wheels drive onto it) |
| `Hangar_Crane` | overhead gantry crane: beam across the hangar on side rails at ~8.5 m, with hoist and hook | separate (Unity moves it along Z). Rails can be part of the walls |
| `Hangar_Props` | one mesh: workbenches, vice, tool boards, tyre stacks, oil drums, welding cart, gas bottles, lockers, a parts shelf, a spare engine on a stand, jerrycans | **only along the walls**: keep a free circle of radius 9 m around the turntable centre and the 12 m driving lane from the door to the turntable |
| `Hangar_Lamps` | lamp housings (hanging industrial lamps under the roof + a few wall lamps) | lamp glass in an emissive material (P_Lamp or new emissive) |

Markers (empties, flat, names exact):
- `Hangar_Spot` — turntable centre on its top surface, Blender -Y (Unity forward) pointing at the door: where the truck parks.
- `Hangar_Light_1..N` — one per hanging lamp, at the bulb, pointing down. I put real lights there (6–10 of them).
- `Hangar_Entry` — on the floor just inside the door, centre.

Budget: whole hangar ≤ 30 k tris (props ≤ 10 k).

Please render the preview with a KrAZ-255 (and racks if easy) on the turntable to prove the scale: the camera
orbit radius in the game is up to ~10 m around the truck at heights 1–8 m, so the space around the turntable must look
good from every side, and nothing may hang lower than ~7.5 m above the free circle.

## 2. Base walls (priority 1)

Wall run: height **6.0 m**, thickness **1.2 m**. Segments are ~5 m; Unity stretches each one along its length by
up to ±8 % (4.6–5.4 m), so avoid round details that look wrong when stretched along X.
Origin = bottom centre of the segment. Length along X; **front (Blender -Y, Unity +Z) = outside of the base**
(the ants' side). Inside face: walkway / buttresses; outside face: concrete panels, scrap plates, sandbags at the foot.

| File | Size | Notes |
|---|---|---|
| `Wall_Segment_Intact.fbx` | 5.0 × 6.0 × 1.2 | barbed wire coil on top (inside the 6.0 m height or up to 6.6 m) |
| `Wall_Segment_Damaged.fbx` | same footprint | holes, cracked panels, bent rebar, top broken down to ~4.5 m in places, scorch / acid marks (ants) |
| `Wall_Segment_Rubble.fbx` | ~5.0 × 0.9 × 2.0 | concrete chunks, rebar, sandbag remains; shown when the segment is destroyed |
| `Wall_Segment_Intact_B.fbx` (optional) | same as Intact | a variant (different panel layout / patches) so long runs don't repeat |

Corners are covered by the towers (4 × 4 m), so no corner piece is needed.

## 3. Gate (priority 1)

Gate opening **10 m** wide in the north wall. Two leaves, each **5.0 m wide × 6.0 m tall × 0.6 m thick**, standing side by side
in the wall line. To open, Unity sinks both leaves straight down into the ground by 6.1 m (they must look fine
half-sunk: no parts below y = 0 that show through the ground).

| File | Notes |
|---|---|
| `Gate_Leaf_Intact.fbx` | green steel, frame + panels, red star; origin bottom centre; front = outside. Unity uses it for both leaves (mirrors with scale.x = -1 for the right one; make it look right mirrored) |
| `Gate_Leaf_Damaged.fbx` | dented, holes, bent frame |
| `Gate_Leaf_Rubble.fbx` | twisted steel heap, ~5 × 0.8 × 1.8 |
| `Gate_Frame.fbx` | two posts flanking the opening (each ~1.6 × 1.6 m, 7.5 m tall, centres at x = ±5.8) + a ground track / slot strip 10 × 1.0 m at y ≈ 0.02 where the leaves sink. Optional: overhead arch/beam with a blank sign board at **≥ 8.5 m** (trucks with guns are up to 6 m tall) and two floodlights. Origin = centre of the opening on the ground |

## 4. Towers (priority 2)

Corner watch towers, 4 × 4 m footprint, 7 m tall to the gun deck. The 12.7 mm HMG model (W03) stands on top.

| File | Notes |
|---|---|
| `Tower_Intact.fbx` | concrete / brick column or steel-frame tower with sandbagged deck, ladder; origin bottom centre; marker `Tower_Mount` at the deck centre (gun base) at y = 7.0 |
| `Tower_Damaged.fbx` | same, chunks missing |
| `Tower_Rubble.fbx` | heap ~5 × 1.5 × 5 |

## 5. HQ (priority 3)

Two-storey Soviet command building, footprint **10 × 10 m**, ~7 m tall + roof mast/antenna; origin bottom centre,
front (door) facing the gate (Unity +Z). `HQ_Intact`, `HQ_Damaged`, `HQ_Rubble` (~11 × 1.2 × 11).

## Colliders

Do not model colliders. Unity uses boxes: walls / leaves / towers / HQ = their footprint box; the hangar gets boxes
for each wall, the door leaves and a collider per floor prop group if you give me empties `COL_<name>` whose
scale = box half size (optional — without them I add boxes for the walls only).

## Materials

Reuse P_* from `Props/lp.py` and the upgrade kit (P_Scrap*, P_Hazard ...). Keep it to ≤ 8 materials per file. Damage
states use the same materials as the intact piece (Unity darkens them with a tint when damaged). Emissive lamps:
one emissive material.

## Checklist before reporting

- Names exactly as above, flat hierarchy, origin as specified, front = -Y in Blender.
- Expected Unity values for the user to check (AGENTS rule 3): bounds of each FBX and marker positions in Unity
  coordinates (Unity = (-x, z, -y) of Blender).
- Previews viewed. Tri counts in the manifest.
