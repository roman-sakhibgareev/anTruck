# Truck cabs: recognisable faces

**Status:** done 2026-11-01 for ZIL-130, ZIL-131, GAZ-53, KamAZ-5320 (Blender source + FBX). GAZ-AA, GAZ-66, Ural-4320 and KrAZ-255 were reviewed and left as they were.

## Where the code is
- Meshes: `<Truck>_Body` / `<Truck>_Glass` in `F:/projects/blenderStuff/Trucks/SovietTrucks.blend`, exported to `Assets/Models/Trucks/*.fbx` (node transforms unchanged, checked with `compare_raw.py`).
- The original build scripts are text blocks inside that .blend (`build_<Truck>.py`), but their core module `truckgen` is lost, so they cannot be re-run. Edits are mesh-level: each primitive is its own island, so parts were deleted and added island by island.
- References: `F:/projects/blenderStuff/refs/` (side profiles were traced from these; front views were not).

## Decisions
| Truck | Problem | Change |
|---|---|---|
| ZIL-130 | Split grille with a gap, black boxes round the headlights, flat windshield | One wide white grille (19 vertical bars) between the headlights, badge, black boxes removed; wrap-around glass strips on the windshield corners (panoramic screen); tow hooks lowered onto the bumper |
| ZIL-131 | Same split grille | One wide body-coloured grille with 15 vertical slots and a tie bar; tow hooks moved to the bumper face |
| GAZ-53 | Grille too small and low, blank panel above | Shield-shaped chrome grille (wider top, rounded bottom corners, 13 bars) sized from the blueprint front view, slot band above it |
| KamAZ-5320 | Windshield too shallow (63-94 % of the cab front height; blueprint 51-92 %) | Glass extended down to z 1.86 following the cab surface, centre post and wipers moved down |
| Others | Read correctly | none |

Unity `TruckSpecs` cab numbers (`cabRoof`, `cabRear`, `windshield`) are unchanged: the cab surfaces did not move.

## Known gaps
- Not seen in Play Mode yet (only Blender renders).
- ZIL-131 wings are still the rounded ZIL-130 shape (the real ones are flat-topped).

## Implementation log
- 2026-11-01: four cab faces reworked.
- 2026-11-09: ZIL-131 hood rear sunk into the cab front (closes the seam); KamAZ exhaust stack moved 0.22 m back off the front wheel, cab mask got a framed wide grille and upper-left vent louvres. Source blend + FBX re-exported (compare_raw: all nodes unchanged). Not seen in Play Mode.
- 2026-11-09: GAZ-53 hood top sunk 0.17 m into the cab front (visible gap closed); the unused turntable (square plate, posts, black bolt ring, 272 faces) deleted from all eight `<Truck>_Platform_Single` beds (the gun now stands on the deck, `TruckPlatforms.Points.Main` lowered to deck + 0.02). Source blend + 8 FBX re-exported (compare_raw: all nodes unchanged; backup in `Trucks/_backup_gaz53_hood/`). Not seen in Play Mode.
- 2026-11-09: GAZ-53 gap closed for real: fender and hood rear edges were 0.05-0.3 m short of the slanted cab front (the earlier 0.17 m sink only covered the hood top); their rear vertices now sink 0.07 m into the cab surface. Mirror arms/heads (4 islands per side) sat 0.1-0.45 m in front of the cab corner (floating); moved 0.25 m back onto the door edge. Edited headless in `SovietTrucks.blend`, FBX re-exported (backup `Trucks/_backup_gaz53_gap2/`). Not seen in Play Mode.
