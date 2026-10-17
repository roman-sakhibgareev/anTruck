# Target switch (Tab)
**Status:** built, compiles (0 errors); range-drop rule added 2026-10-17, only partly play-tested (see gaps).

## Behaviour
Tab (automatic mode only; ignored in manual-fire mode T) sets one chosen ant as the target of all truck weapons. Each press steps to the next ant, nearest first, among ants (alive, not hidden/in a hill) that at least one truck weapon can engage. Every weapon that can reach it shoots it; a weapon that cannot (range, elevation limits, hangar) keeps its own nearest pick. The choice ends by itself when the ant dies, hides, or no weapon can engage it any more (range +10%, elevation limits, hangar/base walls); normal auto-targeting then resumes. A red pulsing ring on the ground marks the target.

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
| Drop = no truck weapon `CanTarget(ant, 1.1)` (common range x1.1, elevation, hangar gate, base wall LOS), checked once per frame in `TargetSwitch.Current` | Selection used to persist after the ant walked out of range and pulled weapons / blocked auto-target. The 10% hysteresis stops flicker at the range edge; it applies to the drop only, selection still needs exact range |
| Never re-selected automatically after a drop | Per request; the player presses Tab again |
| Base towers unaffected | Truck feature (Tab is the player's key) |

## Known gaps
- Not play-tested: marker look (ring size/colour/visibility over terrain), cycling feel with many ants.
- Cycle order is recomputed each press from the truck position, so the list can shift as ants move; with the previous target gone the next press picks the nearest.
- Hills are not selectable (ants only). Marker is a ground ring, not a screen-space icon.
- Saved key conflict: players used to Tab for turret select must use X.

- Range-drop verified in Play Mode only at logic level: `CanTarget` at 42 m (range 40) = false at x1.0, true at x1.1. The full end-to-end run (select, teleport ant to 1.3x range, observe clear) was disrupted by parallel sessions recompiling/killing ants; not seen cleanly. Marker disappearing is by construction (`Current` null in LateUpdate).

## Implementation log
- 2026-10-17: built as above.
- 2026-10-17: out-of-reach drop: `WeaponController.CanTarget(ant, rangeScale)`, `TargetSwitch.Current` re-checks reach (x1.1) once per frame and clears.

> 2026-10-17: the ammo keys Q / Shift+Q / X mentioned above were removed by the ammo belt (AMMO_BELT.md). Tab is still the target switch.
