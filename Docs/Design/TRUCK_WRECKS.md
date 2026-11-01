# Truck wrecks

Status: DONE, tested in Play Mode on the test polygon (2026-11-01). When the player's truck dies it leaves a burnt, crumpled copy where it died. You can destroy the wreck by ramming it fast, by shooting it, or with explosions. Wrecks are saved.

## Where the code is
- `Game/Truck/TruckWreck.cs`: building the wreck, damage (`Shot`, `Blast`, `Ram`, `Break`), save (`Capture`, `ResetWorld`), registry `All`.
- `GameManager.OnTruckDied` -> `TruckWreck.SpawnFrom(truck)` (runs before the truck's renderers are hidden). Save/load: `GameManager.CreateSaveData` / `StartGame` (`SaveData.wrecks`, `WreckSave`).
- Hooks: `TruckDamage.RamWreck` (from `OnCollisionEnter`), `ProjectileSystem` scenery hit (`TruckWreck.Of(collider).Shot`) and `Explode` (`TruckWreck.Blast`), `CommandCenter` nuke blast.
- Fire/smoke emitters come from `TruckDamageFx.MakeSmoke/MakeFire/SetRate`. These were turned into static helpers so the wreck can reuse them.
- Debug (F1, group "Обломки и руины"): "Остов моего грузовика в 14 м впереди" spawns a copy of the current truck as a wreck; "Убрать все остовы" removes all wrecks.

## Decisions
| Decision | Why |
|---|---|
| Wreck is generated at runtime from the dead truck's own renderers, not 8 hand-made models | every chassis is covered, and the wreck keeps that truck's guns, upgrades and dents |
| Burnt look: material copy with `_BaseColor`/`_Color` turned to soot (70%) or dark rust (30% of parts), emission off; cached per source material | keeps the texture detail and a trace of the paint |
| Body meshes: Perlin crumple (8 cm), 4-7 crush dents on the hull faces (0.25-0.55 m), cab roof sags 0.18-0.4 m | readable as wrecked at game camera distance |
| 75% chance one wheel is gone (model leans 2.5-3.5° toward it); tyres lean out and drop; 30% of small body bits (lamps, mirrors) vanish; gun barrels droop 8-28° around their `_Pitch` pivot | guns and stands are never dropped, otherwise guns float |
| See-through materials (renderQueue >= 3000: glass, glows) are dropped | burnt-out windows |
| Deterministic from a saved `seed` | a reloaded wreck keeps its dents and lost wheel |
| One BoxCollider (model bounds, x 0.92 / z 0.95, bottom raised 12 cm so flat tyres sink in) + Rigidbody (chassis mass, damping 0.3/1.5) on layer `Scenery` | bullets already test that layer; the truck can shove it at low speed |
| HP 400, armour 8 mm, same `PropDamage(cal)` formula as props | 7.62 mm: 76 hits, 12.7 mm: 25, 30 mm: 5, 80 mm+: 1 |
| Ram: approach >= 45 km/h smashes it (truck keeps 70% of its speed, takes 35% of the crash damage); 4-45 km/h chips `mass*speed/400` hp | "destroy by ramming at high speed" |
| Wreck uses its own pre-step velocity (`FixedUpdate`) for the ram speed | in the collision callback the solver has already pushed the wreck, so a 79 km/h hit only read as a chip |
| Blasts: damage falls off to half at the edge, `AddExplosionForce` if it survives | explosions near it count |
| Collisions with the dead truck's colliders are ignored until it respawns | the dead truck stays in place, kinematic, during the death screen |
| Break: up to 7 biggest parts thrown via `GibPool.ThrowPiece`, `DebrisSystem.Burst(Vehicle)`, smoke puff, small explosion sound | reuses pooled debris |
| Max 8 wrecks; the oldest is removed silently | bounded cost (each wreck is ~50-85 renderers) |
| Fresh wreck burns 35 s, smokes 120 s; loaded wrecks don't burn | |

## Known gaps
- A wreck loaded from a save is rebuilt from the bare chassis model: guns and upgrades are not saved.
- Trailers are not included (they live outside the truck hierarchy).
- Ants ignore wrecks (no pathing around them, no cover use).
- No minimap marker.
- Each wreck is ~50-85 separate renderers (not combined). This is fine with the cap of 8, but it could be merged into one mesh per material if it shows in profiling.
- Hand-made Blender wreck models were not made; the procedural copy covers every chassis. If wanted later, add a `Docs/Blender/REQUESTS.md` row.
- Debug dummy trucks (PlayerId 0) also leave a wreck.
- Bullet hits went through `Shot()` in the test, not a real fired round. The collider is on the scenery layer that `ProjectileSystem` linecasts against, and that linecast was checked to hit the wreck.

## Implementation log
- 2026-11-01: built and tested on the test polygon in a temporary slot 2 (deleted afterwards). Checked: death spawns a burning wreck where the truck died; the dead-truck collision ignore clears on respawn; save -> reload keeps the hp (310); all 8 chassis render; ram at 32 km/h chips 47 hp and shoves the wreck 1.5 m; ram at 61 km/h smashes it and the truck keeps ~10 m/s with no damage; shots need 76/25/5 hits (7.62/12.7/30 mm); a 30 mm HE blast 3 m away does 328. Fixes made during the test: fire moved to the `EngineFx` marker, darker rust, gun stands are never dropped (guns floated), ram uses the wreck's pre-step velocity.
