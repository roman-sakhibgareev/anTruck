# Command center and mini-nuke

Status: implemented, NOT compiled or run (written without the Unity editor). Needs a compile pass and F1 testing.

## Where the code is
- `Base/CommandCenter.cs`: state, placeholder building (bunker, radar dish, antenna, silo hatch), launch, flight, blast, debug helpers.
- `Base/NukeFx.cs`: flash, shockwave, mushroom cloud, fire/smoke, scorch mesh, siren, trail.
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

## Known gaps
- Unmaterialized (abstract) ants give no XP/bio.
- Craters/fire not saved; in-flight missile not saved.
- Placeholder primitives, no Blender model.
- Prop-blast performance spike untested; damage-number spam possible; siren loop may click.
- Truck can drive into the radius during flight and will be hit.
- Base is never in radius, so no base damage.

## Implementation log
- 2026-10-28: first implementation (uncompiled).
