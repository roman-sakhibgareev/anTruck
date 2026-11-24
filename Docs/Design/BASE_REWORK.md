# Base rework (128 x 128, tower guns, extra walls, paint, lamps, thorns, mines)

Status: implemented and smoke-tested in Play Mode (purchases, save fields, window tabs, lamps, rings). Not balanced, ants vs. the new defences untested. Blender models are placeholders.

## Where the code is
- `Base/BaseUpgrades.cs`: all numbers, prices, paint palettes, lamp looks (tune here).
- `Base/BaseTowers.cs`: 10 towers (4 corners, east/west middle, two on each gated N/S wall). Each has its own gun (any weapon part of the truck catalog) and one fixed ammo type.
- `Base/BaseDefense.cs`: two hidden extra wall rings (`Walls_Layer1/2`), toggled by `SetWallLayers`; `FarHalf*` = outer extent for `NearBase`/`LineBlocked`.
- `Base/WallThorns.cs`: spike/wire meshes, matte material conversion in `Piece`, ant-contact damage. `Base/BaseMines.cs`: minefield meshes, matte material conversion in `MakeLayer`, detonation and rearming. `BaseLamps.cs`, `BasePaint.cs`.
- `Core/WorldActions.cs`: `TrySetTowerGun`, `TrySetTowerAmmo`, `TryBuildWallLayer`, `TryUpgradeThorns`, `TrySetPaint`, `TryUpgradeLamps`, `TryLayMines`.
- `UI/BaseView.cs`: top-down base screen; labelled spots (hangar, 10 towers, walls, gates, spikes, lamps, paint, minefield) fly the camera there and select the BaseWindow tab/tower. `BaseWindow` is now a right-hand side panel; the garage UI is hidden while it is open.
- `UI/BaseWindow.cs`: tabbed base window (Ремонт, Башни, Стены, Свет, Окраска, Мины); `GarageUI` hosts it.
- Size: `PrototypeSceneBuilder.BaseInnerX/Z = 128` (scene rebuild needed); `BaseDefense.Build` upgrades an old serialized 64 x 128 base at runtime (incl. Pad).

## Decisions / deviations
| Decision | Why |
|---|---|
| Old standing lights (`BaseLights`) removed; lamps are a purchasable upgrade | Requested; lamps are low floor lamps (pool quad + bulb + a point light on every 3rd) |
| Tower gun = truck weapon part, half of truck list price per install (rounded up), with credit for an installed ancestor when upgrading; "all towers" button | Reuses `PartCatalog`; tower copies the definition with full elevation range |
| Ammo: one type per tower, bought once per tower, switching to owned is free | No belt on towers (`WeaponController.fixedAmmo`) |
| Tower fire rate x0.75 of the truck rate, range = `CommonRange` (40 m) | Keeps towers below a truck of the same gun |
| Each wall ring has its own two gates (`GateUnit.layer`, same size/HP as the perimeter gates) on the gate lines, gap 4 m between rings | Trucks open them like the perimeter gates (E opens all gates of that side); closed gates stop ants. `sidePassable` is per ring and side. Replaces the old 16 m open gap |
| Inactive rings skipped in health/repair/targeting (`BaseStructure.inactive`) | Ids and save indices stay stable |
| Thorns: 14 dps spikes, +9 dps and slow with wire, on every standing ring | Ants pressed against a wall take damage every 0.5 s |
| Mines: 96 in a band 12-30 m outside the outermost possible ring, 240 dmg, 4 m splash, re-arm 8 bio each; the truck never triggers them | Requested |
| Paint: 5 options (factory + 4 camo) via a cached tileable noise texture on the wall material | `BasePaint` |
| Old saves: structure count changed, so wall health resets; `towerTier >= 2` saves migrate to the twin gun on all towers | `BaseTowers.Restore` |

## Known gaps
- The tower weapon list includes every weapon (howitzer etc.); no filter yet.
- Ants routed to an inner breach may pile up at the outer rings.
- `baseJudgeStrengthPerTower` and tower coverage of the 128 m walls are not re-balanced for 10 towers.
- Lamp, spike, wire and mine models are placeholders (REQUESTS.md row).
- Night view is very dark; lamp brightness remains a balance tuning point.

## Implementation log

- 2026-11-15: Mine bodies and caps now apply `Ps1Style.ConvertHierarchy` before their tint blocks, matching walls and thorns and removing glossy URP/Lit highlights. Compiled successfully; incremental console check found no new errors. Appearance not play-tested.
- 2026-11-15: Spikes and wire now apply `Ps1Style.ConvertHierarchy` before their tint blocks, matching wall models; these runtime meshes bypassed the previous `BaseDefense.Model` fix and retained glossy URP/Lit materials. Compiled; isolated muted Play Mode checked 400 renderer instances across thorn tiers 1/2: matte shader, original tints and no shadows, source wall material untouched. Visual appearance not inspected.
- 2026-11-15: `BaseDefense.Model` converts spawned wall/gate/rubble materials through `Ps1Style.ConvertHierarchy` before tier/paint tinting; imported wall prefabs still carried glossy URP/Lit materials despite the removed runtime sweep. Compiled; isolated Editor checks passed for matte lit shader conversion, zero emission, and upgrade tint preserving lighting. Appearance not visually play-tested.
- 2026-10-27: first full pass: data layer, wall rings, towers, thorns, mines, lamps, paint, `BaseWindow`, 128 x 128 size, docs. Verified through a test slot: all purchases succeed, no console errors.
- 2026-10-28: preview for every base upgrade (`BasePreview.cs`, `BaseWindow.Look`): "Смотреть" on tower guns, wall tier/rings/thorns, lamps, paint, mines applies the upgrade temporarily, hides the window and garage UI, flies `CameraFollow` (`FocusGarage`, up to 260 m, drag/wheel orbit reused from GarageView) to 4-5 named views, bar with views / Купить / Назад. Restored before any purchase, save (`GarageUI.CancelPreview`) and Esc. Lamps glow by day while previewing (`BaseDefense.Previewing`). Not previewed: tower ammo (no visual), repair. Compiles; NOT yet run in Play Mode.
- 2026-10-28: ring gates (old rings had a 16 m gap and no gate); spikes = thorn level 1, spikes + barbed wire = level 2 (already so in `BaseUpgrades`, unchanged); lamp level 2 retuned from cold white to a soft warm white with a fainter, smaller pool and lower light/bulb strength (grey pools); `BaseView` top-down click-to-upgrade screen. Compiles clean; NOT yet run in Play Mode (ring gate opening, hotspot positions, side-panel layout need a look).
- 2026-10-28: fix: lamps lived on the base object itself, so `SetVisible(false)` (tier back to 0 after a lamp preview) deactivated every child of the base; lamps now sit under their own `Lamps` root. Not play-tested.
- 2026-11-16: lamp ground pools now modulate the floor texture through the existing fog-aware `Truck/TyreTrackMul` shader instead of covering dark texels with a pale alpha-blended layer. The premultiplied radial mask fades to neutral outside the pool and in fog. Real point lights are unchanged; night appearance still needs visual verification.
- 2026-11-04: 4 guard towers (indices 10-13) at the hangar corners, 7 m off its walls: wall towers are 65-90 m from the garage but gun range is 40 m, so ants biting the garage were untouchable. Old saves (10 guns) restore the first 10, the new ones get the default gun.
- 2026-11-08: Base window Towers tab: each ammo card got a "На все (N)" button (loads that ammo on every standing tower, buying where not owned); gun buttons unchanged.
