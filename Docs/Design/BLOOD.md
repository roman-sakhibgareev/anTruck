# Blood splats: permanent, merged by area

**Status:** built; checked with 80 scripted pools (≈300 splats → 40 stored). Not stress-tested in a real fight.

## Where the code is
`Assets/Scripts/Game/Blood.cs` — decals live in 3 m cells (`Cell`), drawn with instancing within 220 m of the camera.

## Decisions and deviations
| Decision | Why |
|---|---|
| Decals no longer wrap around a ring buffer (oldest overwritten) | Splats should not disappear. |
| 8 splats in one cell merge into one stain: area-weighted centre, size = 0.75·√(Σsize²), max 5 m | Keeps quad count proportional to the *area* stained, not the number of kills. |
| A cell holding a full 5 m stain swallows small drops landing on it | Otherwise it would keep growing quad counts under a long fight. |
| `MaxDecals` (F1 stepper, default 12000) still caps the total; when hit, the cell farthest from the camera is dropped | Hard memory bound; the only case where old blood disappears. |

## Known gaps
- Merged stains reuse the same blob texture, so a very large stain is a stretched blob (looks fine at game camera distance, not inspected up close).
- Cell borders: splats just across a 3 m border are not merged with their neighbours.

## Implementation log
- 2026-10-09: saved with each slot together with the tyre tracks (`Assets/Scripts/Game/Save/WorldMarks.cs`).
- 2026-10-09: permanent splats with per-cell merging.
