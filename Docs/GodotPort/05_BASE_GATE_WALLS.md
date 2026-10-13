# 05. Base: layout, gate, walls, HQ, towers, hangar

Unity sources: `Assets/Scripts/Game/Base/BaseController.cs` (gate, unload, repair), `BaseDefense.cs` (walls, gate segments, HQ, breaches, ant blocking, damage), `BaseDefenseSettings.cs` + `Assets/Prototype/BaseDefenseSettings.asset`, `BaseTowers.cs`, `Hangar.cs`, `FuelStation.cs`, `Assets/Scripts/Editor/PrototypeSceneBuilder.cs` (`BuildBase`, ~line 741). Models: `blenderAgentDirectory/Base/BASE_README.md`, `base_manifest.json`. Design: `Docs/Design/BASE_GATE.md`, `HANGAR_LIGHTING.md`, `FUEL.md`.

All coordinates below are **base-local Unity** (base root at world (0, 0, 0), +Z = north). For Godot negate X.

## 1. Layout
| Thing | Value |
|---|---|
| Inner yard | 80 × 80 m (`innerHalfSize` 40 × 40, scene value; code default 28 is overridden), flat concrete pad, counts as Road for grip |
| Walls | centre line at ±(40 + 0.6) = ±40.6; thickness 1.2, height 6; segments ~5 m (each run is divided into round(length/5) equal segments) with 3000 HP each |
| Wall runs | North (z = +40.6): west part, **gate**, east part, west→east; outer length 82.4 → each side part (82.4 − 10)/2 = 36.2 m. East (x = +40.6) north→south 80 m; South (z = −40.6) east→west 82.4 m; West (x = −40.6) south→north 80 m. Corners belong to the N / S runs |
| Gate | in the **north** wall, centred at x = 0, z = 40.6; width 10 m, 2 leaves of 5 m, 4000 HP each; frame model `Gate_Frame` at (0, 0, 40.6): posts 1.6 × 1.6 × 7.5 at x = ±5.8, beam underside 8.6 m |
| HQ | centre (0, 0, 0), 10 × 7 × 10 m box collider, 8000 HP; losing it ends the run (save slot deleted) |
| Towers | 4, on the wall corners (±40.6, ±40.6), 4 × 4 m, platform 7 m, 2500 HP, 12.7 mm HMG on `Tower_Mount` (0, 7, 0), levels 1–5 (asset `towerLevels`) |
| Hangar | centre (−22, 0, −22), door at its local +Z (facing north into the yard); outer 24 × 30 m, door opening 12 × 9 m; sliding doors (leaves 6.1 m, Unity Door_L slides +X, Door_R −X; 3 m/s; open while a truck is within 14 m of the door and |x| < 10) |
| Truck spawn | hangar turntable `Hangar_Spot` (0, 0.12, −3) hangar-local → world (−22, 0.12, −25), + 0.3 m up, facing +Z (toward the hangar door) |
| Fuel station | centre (24, 0, −8), pumps on its local +X, lane zone centre (−3.2, 0, 0) local, refuel when slower than 5 m/s inside the zone, full tank in 8 s, free |

## 2. Gate behaviour (`BaseController.Update` / `NearGate` / `OverlapsGate` / `UpdateGate`) — port exactly
The Unity gate **sinks vertically into the ground** (it does not slide sideways or swing).
```
gateHeight = wallHeight = 6
gateOpen ∈ [0, 1]  (0 closed … 1 fully sunk)
each frame:
  wantOpen = false
  for each truck:
      local = base.InverseTransformPoint(truck.position)
      if alive and (NearGate(local, truck) or OverlapsGate(truck)): wantOpen = true
  gateOpen = MoveTowards(gateOpen, wantOpen ? 1 : 0, gateSpeed / gateHeight · dt)     # gateSpeed 10 m/s → 0.6 s full travel
  gate root position = closedLocal + down · (gateHeight + 0.1) · gateOpen            # kinematic body, MovePosition
NearGate(local, truck):
  speed = truck km/h / 3.6
  depth = gateZone.y(13) + speed · gateLeadTime(2)
  return |local.x − gateX(0)| < gateZone.x(8) + speed·0.25
     and |local.z − (40 + 1.2·0.5)| < depth                 # both sides of the wall: inside and outside
OverlapsGate(truck):
  truck.HullBounds intersects (GateClosedBounds expanded by 0.5 on x and z)
  GateClosedBounds = centre (0, 3, 40.6), size (10, 6, 1.2)
```
Consequences the port must reproduce:
- The gate opens for a truck approaching from outside **and** from inside (the zone is symmetric about the wall line).
- It **closes again** as soon as no truck is in the zone and none overlaps the opening: drive 13 m (+2 s of travel) past it and it rises in 0.6 s.
- It never rises into a truck (overlap check).
- The gate's collider moves with it (it is a kinematic body); a sunk gate has its top 0.1 m below ground.
- Ants: an open gate (`gateOpen ≥ gatePassableOpen` 0.7) lets ants through; below that the closed gate blocks them like a wall (`BaseDefense.Block`, line ~452–484). Gate leaves can be bitten and destroyed like wall segments (then the opening is a breach).
- With ants inside the walls (`Invaded`) nothing is unloaded or repaired, but the gate logic is unchanged.

Gate models: `Gate_Leaf_Intact` 5 × 6 × 0.6 (origin bottom centre, symmetric; the second leaf is the mirror, scale.x = −1), `Gate_Leaf_Damaged`, `Gate_Leaf_Rubble`. Unity stretches leaf models to the segment length (`stretch = len / modelSegmentLength`, mirrored for odd leaves). Both leaves live under one `Gate` root; that root is what sinks.

## 3. Walls (`BaseDefense.AddWallRun`, `BaseStructure`)
- Each segment: `BaseStructure { kind Wall|Gate, side 0 N / 1 E / 2 S / 3 W, centre, half (len/2, t/2), height, maxHealth, outward }`, a box collider, a model (`Wall_Segment_Intact`, every 3rd `Wall_Segment_Intact_B`) stretched to the run's segment length.
- Damage: model swaps to `_Damaged` under a threshold (and scaled-box walls sink to 75 % height); at 0 HP → rubble model (`Wall_Segment_Rubble`, 0.8 m, no collision) and the run gets a **breach**. Breaches are runs of destroyed segments (or the open gate); an ant fits if the gap is wider than its hit radius + 0.5 m each side.
- `Block(ref position, radius)`: pushes an ant circle out of intact segments, the closed gate, towers and the HQ.
- Bullets stop on walls (friendly fire toggle: they damage them).
- Repair / rebuild in the garage "База" tab: 0.02 biomass per HP, rebuild ×2.5.

## 4. Unloading, repair, ammo refill (`BaseController.Update`)
Truck inside the yard (|x| < 40 and |z| < 40, base-local) and not invaded: on entering, cargo biomass is unloaded into storage; health repairs at `maxHP / economy.repairTime` per second; ammo packs refill. `InGarage` when inside the hangar bounds (E opens the garage).

## 5. Towers (`BaseTowers.cs`)
Always automatic; priorities queens → workers near the walls (12 m) → others; abstract fire when no player is near (`abstractHitChance` 0.6). Level modifiers in `BaseDefenseSettings.asset` (`towerLevels`: damage ×0.5 / 0.75 / 1 …, fire rate, range +0/5/10 m, turn speed, spread). Tower weapon = the HMG `WeaponDefinition` with deeper barrel depression.

## 6. Hangar lighting quirk
The sun fades to 0 while the camera or truck is inside the hall (roof shadow shimmer). `HANGAR_LIGHTING.md`.
