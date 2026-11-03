# Map fog of war and zoom

> **2026-11-03:** the fog behaviour below (reveal-only, live markers on any explored cell, no fog on the minimap) is superseded by [MAP_INTEL.md](MAP_INTEL.md) (live vision + last-seen memory + radar). Zoom/pan/re-center are unchanged.

**Status:** built and compiled; fog, zoom, pan, re-center and the F1 "reveal all" toggle checked once in the editor (screenshots at zoom 1 and 4). Mouse drag, wheel and buttons not exercised by real input (driven through reflection). Save round trip tested on the grid class only.

## Behaviour

- **Fog (big map, M):** the terrain is a 200 x 200 grid (32 m cells on the 6400 m map). A cell is revealed when the truck gets within 200 m of its centre. Unexplored ground is drawn near-black; anthills, towns, raids, foragers, queens and other trucks on unexplored cells are not drawn. The base star/square and the player arrow are always drawn.
- **Corner minimap:** no fog. It is a local radar (700 m view) and shows what is around the truck.
- **Persistence:** `SaveData.fog` = base64 of a bit-packed grid (5000 bytes, 6668 characters). Old saves have no field: they start with an empty map (only the area around the truck is revealed on the first frame). New game resets it.
- **Zoom (big map):** 1x (whole terrain) to 16x (400 m across). Mouse wheel over the map, `+` / `-` keys (also numpad), on-screen `+` / `-` buttons.
- **Pan / follow:** opening the map follows the truck. Dragging with the left mouse button pans freely ("свободно"). `ЦЕНТР` button or `Home` goes back to following. The view is clamped to the terrain, so at 1x the map is always the whole terrain.
- **Mouse:** while the big map is open the camera does not steer and the cursor is free (`MinimapUI.BigMapOpen` checked in `CameraFollow.HasMouseControl`), so dragging and buttons work. The truck keeps driving; the game is not paused.
- **Debug:** F1 overlay toggle "Открыть всю карту" (`DebugOptions.revealMap`): fog off and all markers shown, the saved grid is untouched.

## Where the code is

- `Assets/Scripts/Game/Ants/FogOfWar.cs` – static grid, `RevealAround`, `Revealed`, `Encode` / `Restore`, `Reset`, `Version`, `Fraction`.
- `Assets/Scripts/Game/Ants/MinimapUI.cs` – terrain picture and fog texture are children of the masked map and are moved/scaled every frame (`UpdateFog` rebuilds the 200x200 RGBA texture only when `FogOfWar.Version` changes); input in `HandleBigMapInput`; buttons and label in `BuildLegend`.
- `GameManager.cs` – `FogOfWar.Reset()` on new game, `Restore` in `ApplySave`, `Encode` in `CreateSaveData`.
- `SaveData.fog`, `DebugOptions.revealMap` / `RevealMap`, `DebugOverlay` toggle, `CameraFollow.HasMouseControl`.
- Help page: `MenuUI.HelpInterface` (the M line).

## Decisions and deviations

| Decision | Why |
|---|---|
| Fog only on the big map, not the minimap | The minimap is a close-range radar; fog radius (200 m) is smaller than its half view (350 m) and hiding raids/hills there would hurt play. |
| Reveal radius 200 m, grid 32 m | Matches typical aggro distances; 5 KB per save and a 200x200 texture are cheap. Cells are revealed as a disc, not along the driven path only. |
| Dynamic markers (raids, queens, trucks) are also hidden on unexplored cells | Keeps the fog honest; they appear when the area was explored. |
| Fog alpha is fully opaque | At 0.93 the roads of the unexplored map showed through. |
| Home key for re-center (plus a button) | `C`, `R`, `F`, `Space` are taken by other bindings. |
| Mouse released while map is open | Needed for drag and buttons; no weapon fire from LMB since `WeaponController` requires the locked cursor. |
| Terrain picture 512 px when the alphamap is 1024+ | 256 px was too blurry at 16x. |
| Zoom is about the view centre, not the cursor | Simpler; with follow on the truck stays centred. |

## Known gaps

- Wheel zoom, drag, and the Home/+/- keys were not tested with real input; button clicks not clicked.
- Fog edges are bilinear on the 32 m grid, so they look soft/blobby when zoomed in.
- Terrain picture is still a 512 px sampling of the splat maps: blurry at 16x.
- Old saves lose nothing but start unexplored; there is no "explored" check on towns for the legend.
- The map canvas has no panning by keys; the ЦЕНТР button is the only mouse control for returning.
- Editor play mode was restarted once to test (it was in a broken state from domain reloads); a save slot 1 was loaded with Continue, not overwritten.

## Process notes

- No scene rebuild needed (everything is built in code).
- `Assets/Scripts/Game/Ants/FogOfWar.cs.meta` is committed with the code.
- Shared files also edited by other sessions (`GameManager.cs`): only the fog hunks were committed.

## Implementation log

- 2026-10-17: fog grid + save + debug toggle; big map zoom/pan/re-center; Help page line.
- 2026-11-03: fog model replaced by MAP_INTEL.md (truck reveal radius 200 -> 250 m, `RevealAround` removed).
