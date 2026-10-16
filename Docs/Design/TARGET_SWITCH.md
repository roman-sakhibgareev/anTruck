# Target switch (Tab)
**Status:** built, compiles (0 errors); not play-tested.

## Behaviour
Tab (automatic mode only; ignored in manual-fire mode T) sets one chosen ant as the target of all truck weapons. Each press steps to the next ant, nearest first, among ants (alive, not hidden/in a hill) that at least one truck weapon can engage. Every weapon that can reach it shoots it; a weapon that cannot (range, elevation limits, hangar) keeps its own nearest pick. The choice ends by itself when the ant dies, hides or leaves every weapon's reach; normal auto-targeting then resumes. A red pulsing ring on the ground marks the target.

## Where the code is
- `Scripts/Game/Weapons/TargetSwitch.cs`: static selection (`Next`, `Current`) + marker (LineRenderer ring, built on first use).
- `WeaponController.Update`/`CanTarget`: truck weapons adopt `TargetSwitch.Current` when they can engage it.
- `AntManager.CollectNearest`: nearest-first candidate list.
- `LocalTruckInput`: key handling. `GameUI.UpdateAmmo` hint, `MenuUI.HelpCombat` Help page.

## Decisions and deviations
| Decision | Why |
|---|---|
| Tab = target switch; ammo turret select moved to **X**; **Shift+Q** cycles ammo kind backwards (`TruckAmmo.Cycle` already had a direction) | Tab was the ammo-turret selector. Q stays for ammo. X was unused. Help page and ammo HUD hint updated |
| "Within LOS" = `CanEngage` (range, elevation limits, hangar gate), no physics raycast | The game has no ant line-of-sight system; hangar gate is the only occlusion rule already used for targeting |
| Disabled in manual-fire mode | Manual mode aims at the crosshair; there is no auto target to switch |
| Forced target overrides only weapons that can engage it | Avoids a weapon turning toward an unreachable ant |
| Base towers unaffected | Truck feature (Tab is the player's key) |

## Known gaps
- Not play-tested: marker look (ring size/colour/visibility over terrain), cycling feel with many ants.
- Cycle order is recomputed each press from the truck position, so the list can shift as ants move; with the previous target gone the next press picks the nearest.
- Hills are not selectable (ants only). Marker is a ground ring, not a screen-space icon.
- Saved key conflict: players used to Tab for turret select must use X.

## Implementation log
- 2026-10-17: built as above.
