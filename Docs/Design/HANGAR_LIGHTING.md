# Hangar lighting

**Status:** sun fades out while the camera is inside the hangar; interior is lit by the hall lamps and ambient. Verified in Play Mode with camera rotation (2026-10-09).

## Where the code is
- `Assets/Scripts/Game/Base/Hangar.cs`: `UpdateSun`, `OnDisable` (restores the sun), fields `sunBaseIntensity`, `sunFade`, `sunFaded`.

## Decisions and deviations
| Choice | Why |
|---|---|
| Fade `RenderSettings.sun` intensity to 0 over 0.4 s when the main camera is inside the hall (`IsInside`) | Bug report: floor flashed between dark and light gray while driving or rotating the camera, calming after ~5 s. Reproduced: stripy sunlit patches popped in at the edges of the hall. The roof shadows the whole interior from the sun, and that shadow map shimmers (4 cascades, 40 m, huge roof caster). The interior was already dark (roof blocks the sun), so removing the sun changes the look very little. |
| Did not tune cascades / bias | Global URP settings affect the whole map; the interior does not need sun shadows. Root cause of the shimmer is not identified. |

## Known gaps
- Root cause (cascade/caster culling) not confirmed, only the symptom removed.
- Exterior shadows seen from outside the hangar are untouched. Fade is based on the camera, so a camera outside looking in at a truck inside still has the sun.
- Not checked against the truck-driving-in transition by eye, and the sun intensity is changed at runtime (anything else setting it would fight with this).

## Process notes
- No scene rebuild needed.

## Implementation log
- 2026-10-09: added sun fade inside the hangar.
