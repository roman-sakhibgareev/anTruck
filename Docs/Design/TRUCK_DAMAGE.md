# Truck damage and deformation

Status: Phases 1, 2 (placeholder parts), 3 and 4 DONE and tested in Play Mode (2026-10-28). Phase 5 (destroyable map objects) DONE, see [DESTRUCTIBLE_PROPS.md](DESTRUCTIBLE_PROPS.md).
Code: `Game/Truck/TruckDamage.cs` (collisions, zones, handling factors), `Game/Truck/TruckDamageFx.cs` (smoke/fire/scrap), `Game/Truck/TruckDent.cs` (vertex dents), `GibPool.ThrowPiece` in `Ants/AntLimbRig.cs`, factors read in `CarController.cs` (`DamagePower`, `DamageGrip`). Both components are auto-added in `TruckEntity.Awake`.

## Goal
Carmageddon-style truck damage: visible dents, parts falling off, smoke/fire, and a mild gameplay penalty. Later: destroyable map objects reusing the same debris system.

## Findings (what exists)
| Area | Fact | Where |
|---|---|---|
| HP | `TruckHealth.TakeDamage(amount, sourceId)`, event `Damaged`; all callers go via `WorldActions.ApplyDamage` | `Game/TruckHealth.cs:62`, `Game/Core/WorldActions.cs:32` |
| Hits on truck | Ants poll distance to the hull box (no `OnCollisionEnter` anywhere); bite `AntManager.cs:1319`, ram `:1357`, spit `Elites.cs` | `AntManager.HandleTruckContact` |
| Static hits | No truck collision callback exists for walls/props/terrain | to add |
| Meshes | All 8 truck FBX have `isReadable: 0`; vertex dents need Read/Write on | `Assets/Models/Trucks/0*.fbx.meta` |
| Parts | Upgrade pieces attach to sockets; no separate body parts (hood, doors, bumpers) | `TruckUpgradeVisuals.cs`, `TruckChassis.cs` |
| Debris | `GibPool` (pooled rigidbodies, copies any mesh), `ImpactFx` (Metal surface) | `Ants/AntLimbRig.cs:168`, `Weapons/ImpactFx.cs` |
| Handling hooks | `powerMultiplier`, `SetGrip`, `cardTopSpeed` in `CarController` | `Assets/Scripts/CarController.cs:40,236` |

## Plan
Phase 1, hit detection and HP zones (new `TruckDamage` component on the truck)
- `OnCollisionEnter` on the truck: impact = relative speed along the normal, ignore below a threshold, send damage to `TruckHealth`.
- Zones (front, rear, left, right, roof) each hold a damage value 0..1; ant bites and rams map to the zone nearest the contact point.

Phase 2, visuals
- Smoke at <50% HP, fire at <20% (new particle system, pooled).
- Detachable parts (bumper, hood, doors, mirrors) as separate meshes thrown out through `GibPool`. Needs Blender split pieces: add a row to `Docs/Blender/REQUESTS.md`, use box placeholders meanwhile.
- Paint darkening/scratches via material property.

Phase 3, vertex dents
- Enable Read/Write on the truck FBX. Per-body mesh instance copy, push vertices near the contact point inward with falloff and a per-vertex cap.
- Low-poly bodies may need subdividing in Blender around hood/fenders/bumpers.
- Visual only; colliders and `CarController` physics stay untouched.

Phase 4, gameplay penalty (mild, as requested)
- Front damage: up to -15% engine power. Side/wheel damage: up to -10% grip and slight pull to one side. Optional: repair in the hangar for bio.
- Never below a floor, so the truck always stays drivable.

Phase 5, destroyable map objects (separate task)
- Intact prefab to broken prefab/chunks via pooled debris, capped count, active near the player only.

## Decisions
| Decision | Why |
|---|---|
| Deformation is visual only | Keeps driving physics stable |
| Penalty is mild and floored | User asked for gameplay effect but "not critical" |
| Truck first, map objects later | Debris and impact code are reused by the map objects |

## Known gaps
- Split truck body parts need Blender work.
- Memory/perf cost of per-truck mesh copies not measured.

## Implementation log
- 2026-10-28: design written after code survey.
- 2026-10-28: phase 1 written. `TruckDamage`: `OnCollisionEnter` -> speed change (impulse/mass) above 6 m/s -> up to 25% max HP; ground contacts ignored; 5 zones (Front/Rear/Left/Right/Roof) 0..1; `RegisterHit(point, dmg)` called from `AntManager` bite and ram; `Repair()` on `TruckHealth.Revive`. Zone damage is not saved (resets on load). Untested: compile + driving into a wall on the test polygon.
- 2026-10-28: phase 1 verified on the test polygon (25 m/s into a wall: -11 HP, front zone 0.44; 4 m/s bump: nothing). Phase 2: `TruckDamageFx` smoke below 50% HP, fire below 20% (verified: rates 23.6/17 at 10% HP), scrap panels shed at zone damage 0.5 and 1.0 (placeholder boxes in the body material; the real hood/doors stay on the model until Blender parts exist, row 27 in `Docs/Blender/REQUESTS.md`). Phase 4: `PowerFactor` = 1 - 0.15*front - 0.05*overall (0.84 with front full), `GripFactor` = 1 - 0.10*avg(left,right); both mild and never below ~0.8.
- Map-object survey (2026-10-28): scenery is baked into 320 m chunk meshes (`Chunk_cx_cz`, solid child with MeshCollider on layer 30, no per-object records kept). Only `AntMound` and base structures have health. Fences and poles have no collider. Cheapest path for phase 5: (a) record per-object triangle ranges + centre at build time and zero them at runtime, or (b) split only trees/fences/barrels into small separate objects. Needs a scene rebuild, so it is a separate task.
- 2026-10-28: phase 3 done. `TruckDent`: per-truck mesh copies of body-sized MeshFilters (wheels/upgrade pieces skipped), vertices within 0.9 m of a hit pushed toward the hull centre (0.035 m per damage point, falloff, Perlin crumple, cap 0.5 m per vertex); `Repair()` restores the shared meshes. Needed Read/Write on the 8 truck FBX (`Assets/Models/Trucks/0*.fbx.meta`, `isReadable: 1`). Verified visually: 3 wall hits at 25 m/s folded the GAZ-AA hood and fender. Flat-shaded low-poly bodies crumple chunkily, which fits the PS1 style. Not tested on the other 7 chassis. Dents are not saved.
- 2026-10-28: phase 5 done with approach (a) (per-object triangle ranges zeroed at runtime); details in `DESTRUCTIBLE_PROPS.md`.
- 2026-10-28: phase 5 round 2: momentum ramming, loose shoved props, houses/vehicles/bushes/gates, caliber-based weapon damage (see `DESTRUCTIBLE_PROPS.md`).
- 2026-10-28: round 3: all props destroyable (skip list), ruins, bullets hit collider-less props (see `DESTRUCTIBLE_PROPS.md`).
- 2026-10-28: garage repairs dents gradually (BaseController.dentRepairSeconds, TruckDamage.RepairStep -> Mending -> TruckDent.Mend). Rear wheels now emit wheelspin smoke/dust (CarController.EmitWheelSpin). Uncompiled.
- 2026-10-28: hard hits can tear the nearest upgrade piece off the truck (TruckUpgradeVisuals.OnDamageHit/Detach; tunables shed*); the garage repair restores them (Repaired -> Refresh). Tyre tracks darken at night (unlit material). Untested in play.
- 2026-11-01: smoke and fire come out of the engine (model marker `EngineFx`: hood top, or the grille on cab-overs) instead of the worst zone (TRUCK_UNDERSIDE.md).
- 2026-11-01: engine/wreck fire uses the layered `FireFx` look (tongues, glow, embers, soot, flicker light), see AMMO_VFX.md.
- 2026-11-05: TruckDent skips tank tracks (names with 'track', `TrackUnit_*`, `TirePlaceholder_*`) so tracked chassis no longer show artefacts when damaged.
- 2026-11-06: base truck HP x2 (100 -> 200, `Assets/Prototype/TruckDefinition.asset` + field default); one definition feeds every chassis, so all trucks double (chassis/part % bonuses stack on top). Damage taken, armor and ram damage unchanged, so effective toughness doubles. Not play-tested; check Director pressure if it feels too easy.
- 2026-11-07: real body parts (hood, grille, bumper, doors, fenders, mirrors, lamps, glass) break and fall off, see TRUCK_PARTS.md.
