# Debris and ruins for destroyed props

Status: code written 2026-10-28; compiles (checked 2026-11-01 release audit), NOT play-tested. Per-kind pooled debris, dust/smoke, persistent low-poly ruins and saved destroyed state. Procedural placeholder meshes; optional Blender meshes are picked up from `Resources/Debris`. Extends [DESTRUCTIBLE_PROPS.md](DESTRUCTIBLE_PROPS.md).

## What happened before
Break = `ImpactFx.Hit` bursts + up to 14 plain cubes through `GibPool` (shared 160 cap with ant gibs, one Rigidbody + BoxCollider each) + a sound; houses/sheds left a box-built ruin with SOLID wall stubs (capped 300, not saved). Destroyed state was lost on reload.

## Where the code is
- `Game/Map/DebrisSystem.cs`: recipes per `DestructKind` (shape x material x count), procedural meshes (box, jittered octahedron chunk, wedge shard, 8-sided log/wheel), pool, flight/bounce/settle/sink sim, flat-coloured material copies of the scenery material (`ColorMat`).
- `Game/Map/RuinBuilder.cs`: one combined mesh per ruin: foundation, rubble chunks + planks, charcoal beams, wall stubs with jagged tops. No colliders. Seeded by position (same look after load).
- `Game/Map/DestructibleChunk.cs`: `Break` -> `NoteBroken` + `SpawnDebris` (-> `DebrisSystem.Burst`) + `SpawnRuin`; `ApplyDestroyed` (load), `Revive` (new game).
- `Game/Map/MapDestructibles.cs`: saved set (`broken`), `CaptureDestroyed`, `ResetWorld(saved)`, `ClaimRuin`, debug helpers.
- `Weapons/ImpactFx.Puff`: big dust/smoke billboards (dust system cap 260).
- Save: `SaveData.destroyedProps` (`long[]`, packed `cx<<48|cz<<32|index`, null in old saves; `SaveSystem.Version` not bumped). `GameManager.StartGame` calls `ResetWorld(null)` (new game) / `ResetWorld(data.destroyedProps)` (load); `CreateSaveData` captures.
- Debug (F1 "Обломки и руины"): kind stepper, debris burst + ruin 14 m ahead, break nearest real prop (kind / any), restore all props (cleanup).

## Decisions
| Decision | Why |
|---|---|
| Own light sim, no Rigidbody/Collider: Euler step + one downward raycast per flying piece, `hit.rigidbody == null` only (trucks ignored) | 150 chunks with PhysX bodies cost more; resting pieces cost one timer |
| Separate pool, `MaxActive` 150, oldest recycled; life 9 s (down to 4.5 s when the pool is full), last 1.6 s shrink + sink | CPU-bound game; short lifetimes |
| Spawn only within 140 m of the camera and 60 pieces per frame (`DebrisBudget`) | far breaks cost nothing |
| Planks/slabs reuse the broken object's own material (houses keep colours); other parts use a flat-coloured copy of a scenery material | matches the PS1 look, one material per colour, cached |
| Recipes: fence/gate/crate planks + splinters; tree logs + twigs + leaves; rock stone chunks + shards; house planks + brick + concrete slabs + splinters + glass; shed planks + rusty sheet; car panels + wheels + metal + glass; barrel metal panels + ring; bush twigs + leaves; haystack straw | per request |
| Dust per kind via `ImpactFx.Puff`; dark smoke for cars and barrels | cheap particles, no new system |
| Ruins have NO colliders, no shadows | the truck drives over them; solid stubs only stuck trucks and dealt ram damage |
| Destroyed set is global statics keyed by chunk coords; applied when a chunk registers in the live scene (`liveScene` handle) | survives scene reload; stale statics from an earlier session never leak into a new scene |
| Shoved (`Detach`) props are NOT saved | their new position is not tracked; they return to their spot after a load |
| Ruins are rebuilt from the saved list (one per object via `ClaimRuin`), no debris on load | cheap restore |

## Known gaps
- Not run (compiles): F1 > "Обломки и руины" for each kind, then ram a house, save, load.
- Resting debris is not saved and does not follow a moving truck it landed on (trucks are ignored by the ray, so it falls to the ground).
- Debris lies where it settled: no collision with other debris; pieces thrown inside geometry can sink until the pool timeout.
- Ruin cap stays 300 (oldest removed; they come back after load only while under the cap).
- No Blender models yet: placeholders only. Optional hooks: `Resources/Debris/Debris_Box|Plank|Chunk|Shard|Log` (unit-sized, origin centre) replace the procedural meshes; request row in `Docs/Blender/REQUESTS.md`. `Debris_Wood/Stone/Dirt_A..C` from bullet impacts are not used here.
- Large saved lists: every smashed fence is one `long`; thousands are fine, tens of thousands would grow the save.

## Implementation log
- 2026-10-28: first version (see above). No editor access in this pass: the lead must compile and playtest.
- 2026-11-03: props broken beyond the debris budget (far away, e.g. shelling from range or the nuke) now give a dust/smoke puff (`MapDestructibles.FarDust`, up to 1800 m, 12 per frame) instead of vanishing. Recipes for ConcreteWall/DirtMound.
