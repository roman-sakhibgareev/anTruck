# Fuel tanks (3 tiers x 8 trucks) and the fuel station: brief for the Blender agent

Feature: `Docs/Design/FUEL.md`. Unity already draws placeholder boxes/cylinders, so nothing is blocked; each model that arrives replaces its placeholder by exact name.

## 1. Truck fuel tanks: `FT_<TruckId>_T<n>.fbx` (24 models)
`<TruckId>` is the Unity chassis id: `GAZ_AA, GAZ_53, GAZ_66, ZIL_130, ZIL_131, Ural_4320, KamAZ_5320, KrAZ_255`. `<n>` = tier 1..3. Each tier is the **complete set of added parts** for that tier (T2 repeats T1's left tank etc.), because Unity shows exactly one tier model at a time.

- **Origin and axes: the truck's own** (ground under the centre of the truck, same export as `01_GAZ_AA.fbx` etc.), so Unity drops the model in at zero position/rotation/scale. Unity: z forward, x right; Blender: front -Y.
- Must clear the wheels, the frame, the towing eyes / pintle and the weapon platform. Tanks live between the axles and at the rear; keep them inside the truck's body box (`trucks_dims.json`).
- **Realistic Soviet look** (these are real field mods):
  - **T1 "Бак увеличенный"**: one large rectangular/oval steel saddle tank on the left frame rail beside the stock one, two hold-down straps, a filler cap with a chain, a fuel line to the frame. About x1.4 the stock tank volume, so size it to the truck (GAZ-AA about 0.9 x 0.3 x 0.45 m, KrAZ much bigger).
  - **T2 "Два боковых бака"**: a saddle tank on **each** side of the frame (both bigger than T1's), straps, caps, a crossover line, a small guard bar.
  - **T3 "Баки дальнего рейса"**: the T2 saddle tanks plus a **cross-mounted cylindrical tank** under the rear of the bed on brackets (filler on the right) and **two jerrycans** strapped to the left side of the bed behind the cab; optionally a siphon hose coiled on a hook.
- Palette: dull olive/grey steel (shared `P_*` palette), dark straps, brass caps, olive jerrycans; a bit of rust/dirt colour is welcome. Low poly, flat shading, readable from a ~30 m top-down camera. Under 800 tris per model.
- Wheel clearance matters most on the 6x6 trucks (GAZ-66, ZIL-131, Ural, KamAZ, KrAZ): the tank must not sit inside the rear bogie's wheel travel.
- Deliver to `fromBlender/` (or `blenderAgentDirectory/Trucks/FuelTanks/`); Unity moves them to `Assets/Models/Trucks/FuelTanks/`.

## 2. Fuel station: `FuelStation*.fbx` (one model or several, names must start with `FuelStation`)
Placed in the base yard at a fixed spot. Local axes: **truck lane along Z, pumps and the tank on +X**. Footprint about 15 x 18 m; the truck parks in a lane ~4 m wide next to the pump island.
- Concrete apron + kerbed pump island (~1.6 x 8 m) with **two pumps** (old Soviet column pumps: dial window, hose on a hook, nozzle).
- **A canopy over the pump island only** (not over the lane: the camera looks from above and a roof there hides the truck). Steel columns, flat roof with a hazard-stripe edge.
- A fuel tank behind the pumps: horizontal steel cylinder ~2.4 m diameter x 6.8 m on two concrete saddles, ladder, manhole, pipework to the pumps.
- Props: a few oil barrels, a sign board (blank or red star, no text needed), wheel stops.
- Colliders: `COL_<name>` empties exactly like the hangar (box, scale = half size) for pumps and tank; no collider on the apron.
- Deliver as FBX; Unity assigns by name prefix `FuelStation` from `Assets/Models/Base/FuelStation/`.
