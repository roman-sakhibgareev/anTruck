# Ammo packs: Blender brief

Feature: [Docs/Design/AMMO_PACKS.md](../Design/AMMO_PACKS.md). Tracker row: #9 in [REQUESTS.md](REQUESTS.md).

The player buys up to **4 ammo packs** in the garage and bolts them on the truck bed. Each pack holds 100 rounds of one special ammo kind. Unity already shows primitive placeholders (boxes/cylinders), so nothing is blocked. This brief replaces them.

## What to make

**Minimum (preferred, cheapest): a shared kit of 4 models**, one per ammo kind. Unity scales them to each chassis (`halfWidth / 0.97`, the GAZ-AA is the reference) so they look right on all 8 trucks.

| File | Look | Notes |
|---|---|---|
| `AP_Explosive.fbx` | Olive-drab wooden/steel shell crate with a yellow band and a rope handle | ~0.5 x 0.34 x 0.36 m, lid hinge detail |
| `AP_Piercing.fbx` | Steel ammo can with a belt of long pointed rounds looped over the front | ~0.5 x 0.26 x 0.3 m plus the belt, white-silver round tips |
| `AP_Poison.fbx` | Upright green drum, ring bands, stencilled skull/droplet, strap | dia ~0.34 m, height ~0.55 m |
| `AP_Fire.fbx` | Red cylinder tank lying across the bed, brass cap, two straps | dia ~0.3 m, length ~0.6 m |

Each model:
- **Pivot = the mount point on the bed floor** (centre of the footprint, y = 0 at the bottom), `+Y` up, nose/long side along the truck's X (across the bed).
- Mirrored slots: Unity does not mirror, so keep the model symmetric enough to sit on either side.
- < 500 tris, one material, a small texture (256-512 px). Style as the trucks: worn Soviet military.
- Tint: Unity does not recolour the packs, so the kind must read from the model (colour of the bands and the stencil).

**Optional upgrade: per-truck, per-slot models** `AP_<TruckId>_S<1-4>_<Type>.fbx` (e.g. `AP_GAZ_AA_S1_Poison.fbx`), origin = the truck origin (like the fuel tanks), only if the shared kit does not sit right on some bed shapes (side boards, tool boxes). Unity prefers these over the shared one when they exist.

## Slot positions (truck local space, Z forward, X right)

From `TruckSpec` (`AmmoPackVisuals.SlotPosition`):

| Slot | Where | x | y | z |
|---|---|---|---|---|
| 1 | front left of the bed | `-(halfWidth - 0.45)` | `platformHeight` | `cabRear - 0.65` |
| 2 | front right | `+(halfWidth - 0.45)` | `platformHeight` | `cabRear - 0.65` |
| 3 | rear left | `-(halfWidth - 0.45)` | `platformHeight` | `zRear + 0.65` |
| 4 | rear right | `+(halfWidth - 0.45)` | `platformHeight` | `zRear + 0.65` |

Check the real positions against `truck_sockets.json` in `blenderAgentDirectory/Upgrades/` (the bed corners `BedFrontL/R`, `BedRearL/R` there match these slots). Keep other bed upgrades (`UP_Util_AmmoCrateStack` etc.) in mind: they share the bed corners, so keep packs low (< 0.6 m).

## Naming and delivery
- Put the files in `fromBlender/Trucks/AmmoPacks/` (or tell Unity where). Unity moves them to `Assets/Models/Trucks/AmmoPacks/`.
- Names exactly as in the tables (`AP_` prefix).
- Update `Docs/Blender/REQUESTS.md` row #9 when delivered; delete the copy of this brief in `blenderAgentDirectory/Trucks/` when done.
