Status: done 2026-10-30 (uncommitted). Every truck / trailer / tower weapon is a rotating cradle on one fixed, solid pedestal. Checked on a truck in Play mode; trailer mounts not checked in play.

# Weapon mounts

## Where the code is
- `Game/Weapons/WeaponStand.cs`: the fixed pedestal (bolted foot flange, one tapered column, bearing ring), built at runtime per weapon and height, cached. Ring radius = `WeaponDefinition.standRadius`, material and UV patch taken from the cradle's paint.
- `Game/Weapons/TruckWeapons.cs` `ChooseStandHeight` / `ChooseTrailerStand`: pedestal height; `Slot.standHeight` replaces the old spacer stack.
- `Editor/GunBaseBuilder.cs`: W01-W19 FBX guns cut down to the yoke/cradle (`cut` per gun, just under the yoke's turntable disc or the pintle post) and dropped to y = 0, pitch node moved down with it. Prefabs in `Assets/Prototype/WeaponModels/`.
- `Editor/RocketWeaponModels.cs` `Cradle()`: the same cradle for every rocket weapon (turntable plate, two yoke cheeks to the trunnions, cross beam); FBX rocket models (R01, R10, R11) get it too in place of their FBX pedestal.
- `Editor/PrototypeSceneBuilder.cs` `FillMountData`: `barrelAxisHeight` (pitch height in the model), `baseProfile`, `standRadius` (widest vertex within 4 cm of the cradle's foot).
- `Base/BaseTowers.cs`: tower guns turn on a 0.4 m pedestal.

## Decisions
| Decision | Why |
|---|---|
| One pedestal family for all weapons, no tripods / struts / drums | User: pedestals "should be solid and consistent, not a bunch of shit piled up". The old setup stacked the FBX drum, a per-class stand and the spacer height. |
| Model = cradle only, pedestal belongs to the mount | The pedestal height depends on the truck; the cradle does not. |
| Height: lowest pedestal (>= 0.25 m) where the cradle clears the truck and the barrel plus a 10 m x 0.2 m firing lane past the muzzle clear it at level aim all round (`TruckWeapons.MaxLiftOverCab` = 0, `WeaponClearance.FireLaneLength`); bisection | Real truck mounts carry the barrel just over the cab roof. The old README rule (axis >= cab roof + 0.35 m) plus the dead-zone search gave 1.5-2.1 m columns; now 0.3-1.1 m. Without the lane, short launchers (RPG-7, ATGMs, S-5/S-8/S-13) cleared the cab with their body but sat aimed into it. |
| Over the cab the barrel must still depress 10° (`MaxLiftOverCab` = -10, capped by the weapon's `minElevation`) | At 0° (level only) most guns could not aim down over the cab at all: ants in front of the cab were in a 5-41 m (often unbounded) blind zone. Costs +0.2-0.45 m of pedestal. |
| Column capped (bottom 0.5 m, top 0.36 m radius, flange 0.85 m) under wide rocket turntables | A drum as wide as a BM-21 turntable reads as a barrel. |
| Mesh assets are deleted and recreated on rebuild (not `CopySerialized` in place); prefabs reimported after | The editor's GPU resident drawer kept drawing the old geometry of meshes changed in place (ghost drums / plates over the guns until a Unity restart). |
| ATGMs sit inside their tubes, unguided pods show only the nose tips, RPG-7 warhead out of the muzzle | Real Fagot / Kornet / Ataka travel in sealed tubes; S-5 / S-8 / S-13 blocks show the noses flush. |
| Grad / Uragan / Smerch / Ataka / Vikhr packages are separate tubes in frame bands, rockets inside; TOS-1A stays an armoured box | Matches the real launch packages. |
| Long MLRS packages pivot near the rear (`front` 0.7-0.75) | Like the real cradles; the tail does not swing into the turntable. |

## Known gaps
- `SpacerCatalog` / `SP_*` assets are still built and referenced but no longer used for the height.
- `rocket_pod_24` (S-24) still shows its rocket out of the FBX block.
- Trailer mounts and the garage preview height were not checked in play.

## Implementation log
- 2026-10-30: pedestal rework (this doc). Replaces the 2026-10-29 per-weapon `WeaponStand` styles and the `GunBaseBuilder` base styles.
- 2026-10-30: user: RK-5, RPG-7, S-5/S-8/S-13, Ataka, Vikhr, Fagot, Kornet pedestals too short, aimed into the cab on the base truck. The 8° over-cab lift is gone and the clearance now checks the line of fire past the muzzle; rest pose (`WeaponController.ResetAim`) respects the limit. Heights now: RPG-7 0.81, Fagot 0.73, Kornet 0.68, S-8 0.68, S-13 0.64, Ataka 0.64, S-5 0.60, Vikhr 0.68, RK-5 0.34 m on the base truck.
- 2026-10-30: clearance margin to the truck 0.05 -> 0.12 m (pods skimmed the cab roof). Base truck heights: UB-16 / UB-32 / S-8 0.77, RPG-7 / Fagot 0.86, Kornet 0.81, Vikhr / Ataka 0.73, S-13 0.68, MLRS 1.07 m.
- 2026-10-30: user: guns have a blind zone toward the cab. Height rule now needs 10° depression over the cab. Base truck, mount 0: pedestals 0.73-1.46 m (was 0.29-1.15), front dead zone 1.3-4.0 m beyond the hull (was 5-41 m or unbounded); measured with `ChooseStandHeight` per weapon in the editor (one weapon per eval, ~1 s each).
- 2026-10-31: neighbour guns are clearance obstacles (barrel lift / interlock), tail mounts use `ChooseTailStand`, pedestal height cached in `StandFor`. See WEAPON_PLATFORMS.md.
- 2026-11-01: neighbour-gun interlock and cab depression limit removed at runtime (guns fire 360°), see WEAPON_PLATFORMS.md.
