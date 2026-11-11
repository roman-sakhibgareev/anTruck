# Blood splats: permanent, merged by area

**Status:** built; checked with 80 scripted pools (≈300 splats → 40 stored). Not stress-tested in a real fight.

## Where the code is
`Assets/Scripts/Game/Blood.cs` — decals live in 3 m cells (`Cell`), drawn with instancing within 220 m of the camera.

## Decisions and deviations
| Decision | Why |
|---|---|
| Decals no longer wrap around a ring buffer (oldest overwritten) | Splats should not disappear. |
| 8 splats in one cell merge into one stain: area-weighted centre, size = 0.75·√(Σsize²), max 5 m | Keeps quad count proportional to the *area* stained, not the number of kills. After the merge the cell keeps that one stain and further drops only grow it (area adds up, rotation fixed, centre drifts slightly); a splat >= 2.4 m wide opens a cell as a stain at once. |
| A cell holding a full 5 m stain swallows small drops landing on it | Otherwise it would keep growing quad counts under a long fight. |
| `MaxDecals` (F1 stepper, default 12000) still caps the total; when hit, the cell farthest from the camera is dropped | Hard memory bound; the only case where old blood disappears. |

## Known gaps
- Merged stains reuse the same blob texture, so a very large stain is a stretched blob (looks fine at game camera distance, not inspected up close).
- Cell borders: splats just across a 3 m border are not merged with their neighbours.

## 2026-10-17: "green splash and ground splats are gone" investigation
- **Editor Play Mode:** works. Direct `Blood.Hit` gave particles + ground splats; real fights piled up decals (count rose to 39+). The PS1 shader/fog (6b191ae), ground (42fa14b), orb merge, ammo packs (7d85dcf) and far-ant culling did not touch Blood.cs or its call sites (`ProjectileSystem` lines still call `Blood.Hit`/`Explode`, `AntManager` calls `Blood.Pool`).
- **Most likely cause (not proven):** in a player build. Blood draws with `Graphics.DrawMeshInstanced` on materials created at runtime with `Shader.Find`; Unity strips alpha-clip + instancing variants unless a material *asset* uses them in the build. I could not reproduce the old failure (no old build kept), so the cause is an inference.
- **Fix:** `Assets/Scripts/Editor/BloodMaterials.cs` creates `Assets/Resources/Blood/BloodSpray.mat` and `BloodDecal.mat` (URP Unlit, alpha clip, instancing); `Blood.cs` loads them (runtime fallback kept) and sets textures/colours at runtime. Verified: fresh player build contains `BloodSpray`, and `TruckAnts.exe -quickstart -bloodtest` showed green particles and splats on the floor (`blood_test.png` in persistentDataPath, log line `[Blood] selftest`).
- **`-bloodtest` flag:** player self-test in `Blood.cs`; harmless otherwise.
- **Fading not added:** splats stay permanently by an earlier decision (see table above), capped by `MaxDecals` (12000) with per-cell merging; drawn only within 220 m. Particles are a fixed array (2500), no allocations. Say if you want time fade.
- **Gaps:** if the user's problem is something else (e.g. old build, a specific weapon path), not covered. Not tested with real turret kills in the player. `BloodMaterials` `delayCall` did not create the assets on its own once; they are now committed.

## Implementation log
- 2026-10-17: material assets for player builds, `-bloodtest`, investigation notes.
- 2026-10-09: saved with each slot together with the tyre tracks (`Assets/Scripts/Game/Save/WorldMarks.cs`).
- 2026-10-09: permanent splats with per-cell merging.
- 2026-10-28: ant blood spray/decal recoloured olive (crushed-bug look).
- 2026-11-06: a merged cell keeps one stain that only grows (no new small splats beside it, no re-rolled rotation); before, every merge re-rolled the stain and small splats kept reappearing. Checked: 120 hits on one spot gave 1 -> 3 -> 5 splats, then 1 stain.
- 2026-11-09: the queen spills her own trail-coloured blood (spray, drops, ground splats) when hit; `Blood.Hit(..., queen)`. Impact splashes are skipped beyond 400 m and become one tiny puff beyond 120 m.
- 2026-11-12: pools. A capped 5 m stain (3 m cell) flows into a 12 m-cell pool (`Blood.pools`, up to 14 m, fuller `MakePool` texture, lift 0.025) and the cell restarts, so lasting fights merge into puddles/lakes instead of repeating identical stains. Pools are appended to the save after the stains (old saves still load). Not play-tested.
