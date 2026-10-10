# Hangar lighting

**Status:** sun fades out while the camera is inside the hangar; interior is lit by the hall lamps and ambient. Verified in Play Mode with camera rotation (2026-10-09).

## Where the code is
- `Assets/Scripts/Game/Base/Hangar.cs`: `UpdateSun`, `OnDisable` (restores the sun), fields `sunBaseIntensity`, `sunFade`, `sunFaded`.

## Decisions and deviations
| Choice | Why |
|---|---|
| Fade `RenderSettings.sun` intensity to 0 over 0.4 s when the main camera is inside the hall (`IsInside`) | Bug report: floor flashed between dark and light gray while driving or rotating the camera, calming after ~5 s. Reproduced: stripy sunlit patches popped in at the edges of the hall. The roof shadows the whole interior from the sun, and that shadow map shimmers (4 cascades, 40 m, huge roof caster). The interior was already dark (roof blocks the sun), so removing the sun changes the look very little. |
| Did not tune cascades / bias | Global URP settings affect the whole map; the interior does not need sun shadows. Root cause of the shimmer is not identified. |

| Fade also when the local truck is inside, not only the camera | First version keyed on the camera only; the user saw no change because the garage camera sits behind the walls (outside the footprint). |

## Investigated and ruled out (2026-10-09)
Per-pixel additional lights + limit 8, 1 cascade, 4096 shadow map, higher bias, soft shadows off, shadowNearPlaneOffset 60, and disabling the cutaway toggling: none removed the sunlit patches (tested by capturing frames while rotating the camera). Only removing the sun did. All test edits to PC_RPAsset were reverted.

## Graphics settings
Pipeline asset (PC_RPAsset): MSAA off, a ScreenSpaceAmbientOcclusion renderer feature exists (not checked whether it is enabled), soft shadows on, 4 cascades / 50 m. There is no in-game graphics menu.

## Known gaps
- Root cause (cascade/caster culling) not confirmed, only the symptom removed.
- Exterior shadows seen from outside the hangar are untouched. Fade is based on the camera, so a camera outside looking in at a truck inside still has the sun.
- Not checked against the truck-driving-in transition by eye, and the sun intensity is changed at runtime (anything else setting it would fight with this).

## Process notes
- No scene rebuild needed.

## Implementation log
- 2026-10-09: added sun fade inside the hangar.
- 2026-10-10: floor z-fighting fix. The base `Pad` box (top y = 0.06, PrototypeSceneBuilder) runs under the hangar and `Hangar_Floor` has its top at the same height, so two grey surfaces flickered through each other. `Hangar.Build` now lifts `Hangar_Floor` and `Hangar_Turntable` by 0.02 m (placeholder floor raised the same). Not verified by eye in Play; the truck sits 2 cm higher. If it persists, check for another coplanar mesh inside the FBX.
