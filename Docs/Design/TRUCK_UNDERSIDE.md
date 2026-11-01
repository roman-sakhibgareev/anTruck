# Truck underside: running gear, exhaust, engine smoke

**Status:** implemented 2026-11-01 for all 8 trucks (Blender source + FBX + runtime code). Geometry checked by script in Blender (overlap and contact tests); Play Mode on the test polygon: all markers found on every chassis, low side renders show one set of gear, damage smoke anchor = `EngineFx`. Not driven over rough ground yet. Uncommitted.

## Where the code is
- Source models: `F:/projects/blenderStuff/Trucks/SovietTrucks.blend` (backup before this pass: `Trucks/_backup_cab_rework/`). Exported with `Props/common.py export_fbx`, root at the origin, `Sock_*` empties left out (Unity's FBX never had them). `Upgrades/scripts/compare_raw.py` showed only added nodes.
- Marker empties in each FBX (`<Truck>_<Name>`, looked up by suffix with `TruckChassis.Marker`):
  - `Gear_FrameBottom` / `Gear_FrameTop`: frame rail line (x = rail centre, y = bottom / top of the rail).
  - `Gear_Spring0_Fore/Aft` (front axle), `Gear_Spring1_Fore/Aft` (single rear axle): leaf spring hanger ends.
  - `Gear_Balancer`: rear tandem balancer pivot (3-axle trucks).
  - `Gear_DriveRear`, `Gear_DriveFront` (AWD only): gearbox / transfer case outputs.
  - `ExhaustTip`: tailpipe outlet. `EngineFx`: damage smoke/fire point.
- `TruckSuspensionVisuals`: springs under the rails between the hanger markers, brackets up into the rail, shocks on the rail's outer face, balancer at the marker, driveshafts (rear, tandem inter-axle, front on AWD) and a steering tie rod, all following the wheels. Without markers it keeps the old free-standing layout.
- `CarController.EmitExhaust`: puffs at `ExhaustTip`. `TruckDamageFx.Update`: smoke and fire at `EngineFx`.

## Decisions
| Topic | Decision | Why |
|---|---|---|
| Baked vs runtime gear | Removed from the bodies every part that moves with an axle: axles, diffs, springs, helper springs, shocks, kingpins, tie rods / drag links, radius / reaction rods, axle-side driveshafts. Kept engine, gearbox, transfer case, first shaft, tanks, steps | The runtime gear hung 0.11-0.16 m lower than the baked set and moved, so both sets showed and clipped |
| Spring length | Per axle side, the longest clear half-length up to 1.6 r, computed against every other part in the spring's volume (steps, brackets, tanks, spare wheels; tall cab/hood volumes ignored, they hide what is inside). Result 0.94-1.6 r | One fixed length hit step brackets and tanks on most trucks |
| Spring line | Under the frame rails (x = rail centre) | That is where the real trucks carry them; the old line hugged the tyres |
| Exhaust | Existing mufflers kept and hung from the rails (straps or brackets); downpipes from the engine side, routed under the rails and clear of spring ends; tailpipes bent down/back, or straight down where a box sits behind the muffler (ZIL-131, Ural, KrAZ). GAZ-66 had none: new muffler between the transfer case and the left rail | "Smoke out of nowhere", and several mufflers floated or clipped boxes |
| Engine smoke | Bonneted trucks: hood surface over the engine block centre. Cab-overs (GAZ-66, KamAZ): the grille in front of the engine | Smoke through the cab roof would look wrong |

## Fixed on the way (floating / clipping)
- Floating: spare wheels under the frame (GAZ-AA, ZIL-130) got a carrier; side tanks / battery boxes (GAZ-53, ZIL-130, KamAZ, KrAZ) got rail brackets; transfer cases (GAZ-66, Ural) got a mounting bar; KrAZ tow hooks moved onto the bumper; front-axle leftovers deleted.
- Clipping: Ural and ZIL-131 mufflers shortened (they ran into a box), KamAZ muffler moved behind its battery box, ZIL-131 / Ural / KrAZ downpipes no longer pass through the frame rail.

## Known gaps
- The builder's cab volumes reach below the frame top, so the frame and spring tops are inside the cab solid. That is invisible from outside, but means "nothing clipped" holds for what you can see, not for the hidden inside.
- GAZ-AA really had a transverse front spring; the runtime draws longitudinal ones like the other trucks.
- Contacts were tested with bounding boxes (1 cm) and BVH overlap at rest; runtime pieces at full travel (wheel at the arch clamp) were not checked against the body.
- `blenderStuff/Trucks/*.fbx` (socket versions) were not re-exported; Unity's copies are the current ones.

## Implementation log
- 2026-11-01: baked axle gear removed, markers added, runtime springs/shafts/tie rod, exhausts and floating/clipping fixes on all 8 trucks, exhaust puffs and damage smoke/fire on the markers.
