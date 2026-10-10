# Tires brief (Blender request #11)

Feature doc: `Docs/Design/TIRES.md`. Agent copy: `blenderAgentDirectory/Upgrades/BRIEF_FROM_UNITY_TIRES.md`.

The garage sells a ladder of off-road tires (tier 1 stock .. tier 5 chains). Unity needs the look of tiers 2-5.

## Assets (shared kit for all 8 trucks, Unity scales per wheel)
| Name | Look |
|---|---|
| `TIRE_T2_Reinforced` | stock tyre, thicker sidewall, shallow tread, rim bolts visible |
| `TIRE_T3_Offroad` | blocky tread lugs, rounded shoulders |
| `TIRE_T4_Mud` | deep, widely spaced paddle lugs that wrap over the shoulder |
| `TIRE_T5_Chains` | the T4 tyre wrapped in a chain: cross links every ~15 degrees over the tread plus a ring link chain on each sidewall; slightly larger radius (+4%) |
Optional: `TIRE_T1_Basic` (stock tyre) so Unity can replace the truck's own wheel meshes for a consistent look.

## Spec
- Tyre only (tread + sidewall); no rim/hub. It is placed over, or in place of, the truck's own wheel tyre.
- Unit size: radius 0.5 m, width 0.35 m, axle along **X**, origin at the axle centre, no rotation baked in. Unity scales it uniformly to each wheel (radius from the collider mesh bounds).
- Tris: T2-T4 < 2000, T5 < 4000. One material per tyre (`Tire_Rubber`), chains a second material `Tire_Chain` (metal).
- Mirroring: Blender -X is Unity +X (HANDOFF.md). The tyre must be symmetric around the axle plane, so this does not matter.
- Delivery: `Upgrades/Tires/`, FBX, then Unity imports to `Assets/Models/Trucks/Tires/`.

## Placeholder meanwhile
`TireVisuals` builds boxes (black lugs, grey chain links) on the wheel pivots.
