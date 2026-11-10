# Secret vehicles (Killdozer, BMP-2)

**Status:** written 2026-11-05, reworked same day (BMP-2 armament, left-behind trucks, Killdozer ram); compiles (offline Roslyn check), NOT play-tested.

The two finds at the secret sites (`SECRET_SITES.md`) are drivable. Walk/drive up (11 m), press **E**: the chassis is unlocked for good (`BaseState.unlockedTrucks`), the truck switches to it on the spot with a full tank, the parked model goes away. From then on it is in the garage chassis list (hidden from the list until found).

## Where the code is
- `Truck/TruckSpecs.cs`: `TruckSpecs.Secret[]` (own array, so hidden-truck sites/placer/builders that loop `All` are untouched), `Get()` searches both, `Listed(baseController)` = All + unlocked secrets (garage). New `TruckSpec` fields `secret`, `tracked`, `trackWidth`.
- `Map/Secret/SecretVehicles.cs`: `SecretVehicles.AppendVariants` (called from `TruckChassis.Awake`) builds the chassis variants at runtime from the SecretKit models (body boxes, 4 wheel colliders under the belts, hull) - no scene rebuild. `SecretVehicle` = the parked, boardable prop (E, HUD hint, hides itself when the id is unlocked, so new game/load just work).
- `SecretSites.Boardable` wraps the two hero props; `GameManager.ProcessActions` tries `SecretVehicle.TryBoard` first; `GameUI.HintText` shows the hint.
- Tracks: `TruckSpec.tracked` -> `TruckStats.SetChassisTire(TireProfile.Crawler)` (physics) + `TireVisuals.ForceTier(6, trackWidth)` (procedural animated belts); the model's flat `*_Track_*` meshes are hidden. Same system as the tier 6 part, see `TRACKED_WHEELS.md`.
- Weapons: `TruckPlatforms.Bed/PointsOf` special roof decks, 2 mounts each (main + ring). Killdozer: main on the low central cab roof, ring on the tall rear tower. BMP-2: main behind the turret, ring over it.

## Decisions
| Decision | Value |
|---|---|
| Unlock | boarding at the site (no towing); death resets to GAZ-AA like any chassis, the vehicle stays unlocked |
| Fuel | `Fuel.Fill()` on boarding (Killdozer 600 L, BMP-2 460 L) |
| Boarding outside the base/garage | allowed on purpose (garage swap rule is base-only) |
| Stats | Killdozer: 24 t, 320 hp, +1400% health (x3 of the first +400% on 2026-11-05); BMP-2: 14.3 t, 300 hp, +250% health; both +30% grip; crawler top speed = spec x 0.9 |

| Killdozer ram | `TruckSpec.ramSpeed` 2.5 m/s: hull rams hit ants from walking pace (damage/stun/self-damage computed as if 0.6 x `roadkillSpeed` when slower) |
| Truck left behind | Boarding at a site leaves a visual copy of the old chassis (solid box, no guns) where it stood, pushed 9 m clear of the new vehicle; E climbs back in (`SecretVehicle.left`, no refuel, no unlock). Not saved: gone after load. |
| BMP-2 armament | No deck pieces. Set 2 (3 mounts, not bought) is forced on the BMP-2 by `SecretVehicles.FitArmament` (called from `TruckLoadout.RefitMounts`): 2A42 30 mm (magazine 340) + PKT 7.62 (2000) on the turret roof, 9K111 Fagot (4 missiles) at the turret rear. Parts `bmp_2a42/bmp_pkt/bmp_fagot` are runtime clones of cannon30/hmg127/atgm_fagot (`TruckPart.secretOnly`, hidden from the garage shop; weapon ids unchanged so ammo/weights/sounds follow the originals). A mount holding a player-chosen gun is not overwritten. |
| Rotating tower | `BmpTurret` turns the model's own `BMP2_Turret`, `BMP2_Gun` and `BMP2_PKT` with the cannon's yaw (about the turret centre). The mounted weapon models are hidden (fire control only), so just the original turret shows. Mount points are inside the turret (`TruckPlatforms` bmpPoints); shot origin height/offset vs the model barrels is unchecked. |

## Known gaps
- Not play-tested: check model orientation/pivot, track belt size vs the model, collider fit, weapon mount heights, camera height on the 7 m Killdozer, armor plate scaling (scaled from the GAZ-AA box).
- Blade/ripper of the Killdozer are static (no dozer ram bonus). BmpTurret yaw sign/pivot unchecked in play; The garage platform page still lets the player pick set 0/1 on the BMP-2 (guns return on the next chassis change).
- Not in hidden-truck towing (they are not towable sites); wreck/lights markers absent (code is null-safe? unverified).

## Models
- 2026-11-05 detail pass in Blender (same part names, markers, materials; the original FBX files are in git history). The pass added geometry only, so pivots and orientation are unchanged. Bounds grew: Killdozer 5.7 x 7 x 9.2 m (blade lip and wings), BMP-2 3.6 wide (side skirts). Colliders and specs were widened to match.
- The generator script (`blenderStuff/Vehicles/scripts/special_vehicles.py`) is not in this repo, so the detail was added on top of the imported FBX; regenerating from that script would lose it.

## Implementation log
- 2026-11-05: first version (specs, runtime variants, boarding, crawler tracks, garage listing).
- 2026-11-05: Killdozer x3 health and ram from 2.5 m/s; BMP-2 built-in armament and rotating turret; the truck being left stays at its spot (E to swap back); tracks never dent (TruckDent).
- 2026-11-05: corrected: no weapon turrets on top of the BMP-2 any more (weapon models hidden, original turret rotates); real `BMP2_PKT` mesh added to BMP2.fbx in Blender.
- 2026-11-06: shots and flashes come from the model barrels (muzzle markers rotate with the turret); floating turret bits removed; BMP-2 end road wheels hidden (no z-fight).
- 2026-11-10: chassis health is now a Multiply modifier for every truck (cards/levels add a share of current HP); Killdozer health x7.5 (was x15, halved) with -35% ant damage, BMP-2 x1.75 (was x3.5, halved) with -20% (`TruckSpec.antResist`, applied in `TruckHealth.TakeDamage` for sourced hits).
