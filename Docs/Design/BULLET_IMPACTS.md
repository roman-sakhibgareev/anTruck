# Bullet impacts

**Status:** Implemented; ant bites on base walls and the truck now also emit impacts (2026-10-10, uncompiled/unseen). Compiles; now also emits Blender mesh debris (stone/dirt); seen emitting (particle counts) in Play Mode, not eyeballed visually.

## Where the code is
- `Assets/Scripts/Game/Weapons/ImpactFx.cs` — self-installing (like `Blood`) shared particle systems: dust puff, dirt chips, sparks. API: `ImpactFx.Hit(point, normal, dir, Surface, strength)`; `ImpactFx.Enabled` toggle.
- `Assets/Scripts/Game/Weapons/ProjectileSystem.cs` — calls it on ground, anthill dome and scenery hits; shells also get it on top of the explosion sphere.

## Decisions and deviations
| Choice | Why |
|---|---|
| Unity particles, not Blender | Impacts are runtime spawn effects; Blender only needed for custom debris meshes. |
| `Sprites/Default` shader + generated soft texture | Works in any pipeline, no new asset files / scene rebuild. |
| Bullets now stop on Scenery-layer colliders (houses, trunks) via `Physics.Linecast` | Previously shots flew through buildings; "other surfaces" had no hit at all. |
| Scenery hit wins only if nearer than ant/hill/ground in the same step | Keeps ants in front of a wall killable. |
| Hill normal approximated as `(-dir + up)` | `SweepHills` returns no normal. |
| Strength = damage/40 clamped | Bigger weapons throw more debris. |

| Base walls/gate/towers hit via `BaseDefense.Raycast` (their colliders are on the default layer, not Scenery) | Linecast on the Scenery layer missed them; default layer also holds trucks, so structure colliders are tested directly. |
| Particle sizes scale by camera distance / 20 (1x to 30x) | Effects were sub-pixel at range. |

| Manual fire uses `ManualReach` = 700 m for projectile life and the crosshair ground search (was the weapon's auto range) | Shots beyond auto range expired mid-air with no impact. Falloff still uses the weapon's own curve. |

| Hangar hit via `Physics.RaycastNonAlloc` on all layers, keeping hits whose collider has a `Hangar` parent | Its colliders are default-layer; trucks share that layer so a plain linecast would hit trucks. Hangar has no health: effect only. |
| Friendly fire: bullets damage base walls/gate/towers/HQ (`ProjectileSystem.FriendlyFire`, default on, saved in PlayerPrefs `weapons.friendlyFire`; button in the pause menu under the manual-weapons panel, `MenuUI.cs`) | Requested. Shell splash does NOT yet damage structures (only direct hits). |

| Ant bites reuse `ImpactFx` with new surfaces `Wall` (grey stone dust + chips) and `Metal` (truck hull: sparks, little dust, no dirt) | Requested: ants hitting walls/truck showed nothing. Hooked in `AntManager.BiteStructure` / truck bite via `BiteFx`. |
| `BiteFx` skips bites farther than 120 m from the camera; strength = role scale / 4 | Many ants bite at once; far puffs are invisible anyway. |

## Known gaps
- Ant-bite, jump-landing, spiked-ram and spit-burst truck effects (`BiteFx` in `AntManager`, `Burst` in `Elites.cs`) compile but are not seen in-game; abstract (off-screen) raid sieges in `AnthillSystem` and acid puddle ticks emit nothing. Exploder blasts (`Detonate`) add a ground burst plus sparks on each truck hit, with no distance culling.
- Not seen in-game: sizes, colours and counts are untuned.
- No persistent bullet-hole / scorch decals; no impact sound variety per surface (reuses `Sfx.Id.Hit`).
- Timed-out shots (max range) make no effect.
- Truck/vehicle surfaces are deliberately not hit (see ProjectileSystem header).
- Scenery Linecast costs one physics query per projectile per frame; not profiled with many projectiles.

## Process notes
- No scene rebuild needed.

## Implementation log
- 2026-10-10 (4): exploder blasts emit a ground impact and Metal sparks on trucks in radius.
- 2026-10-10 (3): jump landing, spiked ram and acid spit hits on the truck also emit Metal impacts.
- 2026-10-10 (2): ant bite impacts on base structures (Wall) and truck (Metal).
- 2026-10-09 (5): pause-menu friendly-fire toggle (layout position untested on screen).
- 2026-10-09 (4): hangar impacts, friendly fire on base structures.
- 2026-10-09 (3): manual mode reaches 700 m.
- 2026-10-09 (2): base structures now stop bullets and show impacts; distance scaling.
- 2026-10-09: added ImpactFx, hooked ground/hill/scenery/shell impacts, scenery collision for bullets.
- 2026-10-10: Debris chunks (request #1) integrated: 9 FBX moved to `Assets/Resources/Debris/` (Resources so the self-installing `ImpactFx` can load them without a scene reference; importer rule in `PropModelPostprocessor`). `ImpactFx.BuildMesh` makes mesh-particle systems `ImpactMeshDirt`/`ImpactMeshStone` using the FBX material; hard ground hits (strength>0.6) throw stone half the time, else dirt; the old quad chips remain as fallback if models are missing. Wood chunks are delivered but unused (no wood surface yet). Chunk size is 5-10 cm times `sqrt(far)`: sizes untuned.
- 2026-11-06: gunplay feel: spent brass flecks (`ImpactFx.Casing`, 64-particle pool, 90 m cull, player guns below 76 mm, not rockets), light camera kick by caliber (>=20 mm, 80 ms throttle), crosshair hit/kill flash in manual aim (`ProjectileSystem.LastAntHitTime`). Compiles offline; not seen in-game.
