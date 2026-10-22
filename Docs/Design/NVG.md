# Night-vision goggles (NVG)

**Status:** built 2026-10-22, compiles, verified in Play Mode at night (screenshots of both tiers). Prices and tint are a first guess, not played through.

## What it does
- Garage page "Оснащение": new part slot `PartSlot.NightVision`, one tier installed, full price per tier (like magnet/revive), lower tier shows "ниже":
  - `nvg_t1` "Ночное видение I", 500 bio: **green** image, **one** circular tube (monocular).
  - `nvg_t2` "Ночное видение II", 1500 bio: **green-blue** image, **four** overlapping circular tubes in a row (quad-tube).
- **X** toggles the goggles (Help page, "Езда"). Starts off after every new game / load / respawn.
- Effect: full-screen pass that boosts luminance (gain 3 by day, 24 at night, `DayNightCycle.Night`), tints, adds grain (re-rolled 24 times/s) and masks everything outside the tubes to black. Rim of each tube is darker. Fades in/out in 0.25 s.
- Off automatically when: no part, truck dead, truck in the hangar or garage preview. The key is ignored while paused (the image stays while paused).

## Where the code is
- `Truck/NightVision.cs`: runtime singleton (created `AfterSceneLoad`), key, state, fade, pushes `_Nvg_P` (intensity, gain, time, level) and `_Nvg_Tint`.
- `Assets/Shaders/Ps1/Ps1Nvg.shader` (`Ps1/Nvg`, also in the `PlayerBuild` shader list).
- `Ps1PostFeature.cs`: second pass ("Nvg") enqueued **before** the PS1 post, so the PS1 quantise/vignette run over the green image; works even with the PS1 post off.
- `Truck/TruckPart.cs` (`PartSlot.NightVision` appended, `nvgLevel`), `TruckLoadout.CommittedNvgLevel`, `Editor/PrototypeSceneBuilder.cs` (`NvgPart`, in `BuildPartCatalog`), `UI/GarageView.cs` (Equipment options, details line, text), `UI/MenuUI.cs` (Help).
- Save: no new field. The tier is a part id in `TruckState.parts` (indexed by `PartSlot`); old saves have a shorter array and get the default `nvg_none` (level 0).

## Decisions and deviations
| Decision | Why |
|---|---|
| Equipment part slot, not a skill or card | Same shape as magnet/revive: tiers, preview, save and death reset (loadout resets to `nvg_none`) come for free. |
| Post pass in `Ps1PostFeature`, not a UI overlay | Needs to read the scene to brighten it; the feature is already injected into the URP renderers at runtime. |
| NVG pass before the PS1 post | Boosting after the 4-bit quantise would show banding of crushed blacks. |
| Gain follows `Night`, little by day | Main benefit at night; by day the image just turns green and a bit brighter. |
| Level read from the committed part | Previewing a tier in the garage must not give it for free (the garage turns it off anyway). |
| Effect state is not saved | Always off after load. |

## Known gaps
- Tubes are flat circles (no bezel, no lens glare); the four tubes are on one line with the outer pair slightly lower.
- No HUD indicator (by design: no new always-on tips). Toggle gives a click sound only.
- Gain/tint/prices untuned; bright light (headlights, fire) saturates to white-green.
- `Assets/Settings/PC_Renderer.asset` shows as modified after Play Mode (runtime feature injection), not part of this work.
- The scene must be rebuilt (`Tools/Truck Prototype/Build Scene`) to put `nvg_*` into `PartCatalog.asset` (committed here, so only needed after a catalog change).

## Process notes
- Tested on a throwaway `NewGame(2)` (no save file written, slots 1 and 3 untouched); the part was installed in memory with `Loadout.Install(...)`, the toggle was set by reflection because queued keyboard events did not reach the unfocused editor. Truck teleported to (150, 150), hour 23.

## Implementation log
- 2026-10-22: NVG tiers 1-2, key X, shader + render pass, garage page text, Help line.
