# Bullet impacts

**Status:** Implemented in Unity (code only, no Blender assets). Compiles; NOT yet looked at in play mode.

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

## Known gaps
- Not seen in-game: sizes, colours and counts are untuned.
- No persistent bullet-hole / scorch decals; no impact sound variety per surface (reuses `Sfx.Id.Hit`).
- Timed-out shots (max range) make no effect.
- Truck/vehicle surfaces are deliberately not hit (see ProjectileSystem header).
- Scenery Linecast costs one physics query per projectile per frame; not profiled with many projectiles.

## Process notes
- No scene rebuild needed.

## Implementation log
- 2026-10-09 (5): pause-menu friendly-fire toggle (layout position untested on screen).
- 2026-10-09 (4): hangar impacts, friendly fire on base structures.
- 2026-10-09 (3): manual mode reaches 700 m.
- 2026-10-09 (2): base structures now stop bullets and show impacts; distance scaling.
- 2026-10-09: added ImpactFx, hooked ground/hill/scenery/shell impacts, scenery collision for bullets.
