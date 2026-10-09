# Projectile models (Blender P01-P10)

**Status:** wired for the weapons that exist (W01-W04, W07-W10 + tower MG). Compiles, models import, scene rebuilt. Not seen flying in a real shot yet (see Known gaps).

## Where the code is
- Models: `Assets/Models/Projectiles/P01..P10_*.fbx` (copied from `blenderAgentDirectory/Projectiles/`; the Blender sources stay there).
- `WeaponDefinition.projectileModel` (new field). Empty = old stretched tracer box.
- `ProjectileSystem`: per-model pools (`projectilePools`), `CreateModel`, model branch in `PlaceTracer`.
- `PrototypeSceneBuilder.BuildWeapons`: `WeaponSpec.projectile` -> `def.projectileModel` (always follows the spec, like `model`). Tower weapon copies the HMG's.
- `PropModelPostprocessor`: `Assets/Models/Projectiles/` gets the static-prop import settings, plus `OnPostprocessMaterial` that turns `P_TracerGlow` emissive (orange x3).

## Mapping
| Weapon asset | Model |
|---|---|
| spas12, spas12_twin | P01_Pellet (one per pellet, 8 per shot) |
| hmg127, hmg127_twin, tower_hmg127 | P02_Bullet_HMG |
| cannon20, cannon20_twin | P04_Shell_20mm |
| cannon30, cannon30_twin | P05_Shell_30mm |
| P03 Minigun, P06 50 mm, P07 canister, P08-P10 | no weapon in the game yet; FBX imported and ready |

## Decisions and deviations
| Decision | Why |
|---|---|
| Model nose = local +Y, visual rotation `LookRotation(dir) * Euler(90,0,0)` | Blender +Z imports as local +Y (checked: mesh long axis is Y, no root rotation). Kept the Blender agent's convention instead of asking for +Z. |
| Model is centred on the projectile position, not stretched | Models already contain the tracer tail. `tracerLength/tracerWidth` are ignored when a model is set (still used by the fallback box). |
| `tracerWidth/Length` not removed | Fallback for weapons without a model. |
| Emission set by an importer hook, not a shared material | FBX materials are per-file; hook sets `_EMISSION` + HDR colour on any material named `*TracerGlow`. |
| Shadows off, colliders stripped on projectile instances | Same as the old tracer box. |
| Pool key = model EntityId (`GetInstanceID` is obsolete in this Unity) | Weapons with different models share one pool each. |

## Known gaps
- Not verified visually in flight: my test shots hit the hangar roof/walls (spawned inside the base) and the capture missed them. Verified only: import orientation, emission on the material, instances spawn/pool with `up` = flight direction.
- Sizes are the Blender agent's exaggerated ones (30 mm shell ~0.94 m long); old tracer boxes were 1.6-2 m long. May need a scale factor if shells read too small/large from the 30 m camera.
- Shotgun: 8 pellets per shot means 8 models; fine for pooling, perf untested.
- Original tail glow was a long box; now a short cone, so fast bullets (120 m/s) may look like dots at low frame rates.
- Twin guns share the single gun's round (Blender agent made one per caliber).
- Testing note: `GameManager.NewGame()` from an eval deletes the current slot's save.

## Process notes
- Blender agent reports two stale lock files in `blenderAgentDirectory/.git` (`stale-HEAD-lock`, `stale-maintenance-lock`); safe to delete, not touched.
- `blenderAgentDirectory/` and `fromBlender/` are still untracked; only `Assets/Models/Projectiles` was added.
- Scene was rebuilt via Tools > Truck Prototype > Build Scene (SampleScene.unity changes are the rebuild).

## Implementation log
- 2026-10-09: imported P01-P10, added `projectileModel`, per-model pools, emissive tracer hook, wired 4 calibres.
