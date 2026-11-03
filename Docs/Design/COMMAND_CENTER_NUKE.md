# Command center and mini-nuke

Status: implemented and play-tested 2026-11-03 (launch, siren, missile camera, blast, cooldown rush).

## Where the code is
- `Base/CommandCenter.cs`: state, placeholder building (bunker, radar dish, antenna, silo hatch), launch, flight, blast, debug helpers.
- `Base/NukeFx.cs`: flash, shockwave, mushroom cloud, fire/smoke, scorch mesh, siren, trail.
- `Base/NukeCam.cs`: missile follow camera (K in flight); `CameraFollow.LateUpdate` hands the camera to it while active.
- Siren clip: `Resources/Sfx/nuke_siren.ogg` (public domain, see SFX_AND_LICENSES.md); the old synthesized siren stays as fallback.
- `Ants/AnthillSystem.Nuke.cs`: hill and ant group damage in radius.
- `Base/BaseUpgrades.cs`: constants (prices, cooldown, radius). `Core/WorldActions.cs`: `TryBuildCommandCenter`, `TryBuyWarhead`, `TryLaunchNuke`.
- `UI/BaseWindow.cs`: tab "Штаб". `Ants/MinimapUI.cs`: targeting on the big map. `Ants/DebugOverlay.cs`: 3 debug buttons.
- Save: `BaseState.commandCenter`, `nukeWarheads`, `nukeCooldown` (no version bump).

## Decisions
| Topic | Decision |
|---|---|
| Price | Building 5000, warhead 1800 (max 2 held), cooldown 600 s |
| Radius | 160 m; target >= 300 m from base and every truck |
| Flight | dist/220 clamped 12-45 s, 3 s pre-launch with siren; arc apex 250-1200 m |
| Ants | non-giants die; giants lose 90% (centre) to 40% (edge) of max HP via normal ApplyDamage (XP/bio/stats flow) |
| Hills | core (65%) loses all population, outer keeps 40%; hill HP damaged; mounds splashed |
| Props | `MapDestructibles.Blast` |
| Truck | takes 1.5x..0.6x max HP in radius |
| Key | K at base (truck within 12 m), or BaseWindow button; map click then ПУСК |
| Siren | recorded civil-defence waver siren (60 s), 0.8 volume, 35% 3D, fades out over 1.6 s at blast |
| Missile camera | K while the missile flies (toggle). Mouse orbits, wheel = distance 20-300 m. When the descending missile is < 650 m above the target the camera stops and parks 760 m from the target, 170 m up, looking at it; mouse still orbits. Returns to the truck 14 s after the blast or on K |
| Cooldown rush | Штаб tab card "Ускорить": 90 bio per remaining minute (full 10 min = 900 bio, x Balance price multiplier, min 5) -> cooldown 0. `BaseUpgrades.NukeRushPrice`, `WorldActions.TryRushNukeCooldown` |

## Known gaps
- Unmaterialized (abstract) ants give no XP/bio.
- Craters/fire not saved; in-flight missile not saved.
- Placeholder primitives, no Blender model.
- Prop-blast performance spike untested; damage-number spam possible.
- Missile camera ignores terrain/buildings in its path (it parks high, so in practice nothing blocks it).
- Truck can drive into the radius during flight and will be hit.
- Base is never in radius, so no base damage.

## Implementation log
- 2026-10-28: first implementation (uncompiled).
- 2026-11-03: play-tested. Siren replaced with a recorded public-domain siren; missile camera (K in flight, NukeCam.cs); cooldown rush for bio (Штаб tab). Tested: siren plays and fades, camera follows, parks ~740 m away at ~350 m height and frames the mushroom, returns to the truck; rush at 450 s left cost 675 bio and zeroed the cooldown. UiAudit: the rush card has only the findings every BaseWindow card has (card helper sizes 26/23/<size=21>, pre-UI-rules).
