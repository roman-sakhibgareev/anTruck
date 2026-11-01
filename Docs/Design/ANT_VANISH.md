# Ants vanishing while chasing the truck

**Status:** fix written 2026-10-17 in `AnthillSystem.Materialize`; compiles (checked 2026-11-01 release audit); NOT play-tested (originally written while the editor was in Play Mode with the user's running game, so the lock/recompile was deliberately not taken). Root cause is from code reading; logs held nothing (Player.log/Editor.log are stubs, no exceptions).

## Symptom
Ants chasing the truck suddenly disappear; earlier (a few versions back) ants appeared "out of nowhere" behind the truck.

## Root cause
`Materialize()` decides per **group** whether its ants exist, using the distance from the nearest truck to the group's **anchor** (`g.position`), enter 280 m / leave 305 m. For a hill the anchor is the hill itself and never moves, while its ants chase up to `leashRadius` 130 m (`huntLeash` 300 m when the hill was shot). Truck 310 m from the hill with chasers 130 m out (about 180 m from the truck, in view) means anchor distance is over 305, so `desired = 0` and every ant of the group is despawned (40 per frame) in plain sight. They are folded back into the hill's numbers. When the truck turns or the anchor distance drops under 280 m they are spawned again from the hill entrances, which from the truck's point of view is "behind" it. Raids already avoided this via `FollowAnts` (anchor follows its ants); hills and other fixed anchors did not.

## Fix
`AntGroup.holdAnts` (AntGroups.cs). In `Materialize()`: a group whose anchor is out of range but that has materialized ants and whose nearest ant is within the leave radius is kept as a candidate with `holdAnts = true`: `desired = Materialized`, it is skipped by the despawn and spawn loops (nothing new spawns at the far hill, nothing near the truck is removed). It falls out as soon as all its ants are beyond the leave radius. `playerDistance` of such a group becomes the nearest-ant distance (sort order for the budget).

## Decisions
| Decision | Why |
|---|---|
| Hold instead of moving the anchor or enlarging the radius | Minimal; keeps spawn behaviour and budget logic unchanged. |
| No new spawns for held groups | Otherwise the whole remote hill population would materialize at a hill 300 m away. |
| Budget counts only the materialized ants of a held group | They are the only ones that exist. |

## Known gaps
- Other possible causes were not found but not excluded: the 800-ant cap cutting the group with the farthest anchor first; ant healing/last stand (ants run into the hill, by design).
- Not play-tested (compiles). Test at the polygon: hill + truck driven to 310+ m from it with ants in pursuit; watch `AliveCount` stays stable.

## Implementation log
- 2026-10-17: analysis, fix in `Materialize`, this doc.
