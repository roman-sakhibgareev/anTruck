# Ant sight x2 with leash and base-lure rules

**Status:** BUILT, compiles (0 errors), settings load 3 / 40 / sight 210 m on the live asset. NOT play-tested (no polygon run); balance untested.
Fighting ants (anthill defenders, raids, escorts) notice a truck from 2x farther (70 m -> 140 m by day (x2; first built x2 = 210 m, rolled back by request)), give the chase up 3x farther from home, and never start or keep a chase of a truck standing in the base's kill zone.

## Where the code is
- `Ants/AnthillSettings.cs`, header "Ant behaviour": `combatSightMul` (2), `baseLureMargin` (40 m).
- `Ants/NightMods.cs`: `Sight` multiplies `aggroRadius` by `combatSightMul` (non-enraged); the night x1.25 multiplier stacks on top (175 m at full night).
- `Ants/AnthillSystem.Tactics.cs`: `InLeash` (leash x `combatSightMul`, x night, x hurt as before; then the base-danger test), `InBaseDanger`, `LureExempt`, `InTowerRange(pos, extra)`, lure break-off in `UpdateTarget`, `CallForHelp` now uses `InLeash` for hills and escorts.
- `Ants/AnthillSystem.cs`: editor gizmo ring uses the new sight.
- `AntManager.GroupIntent` needed no change: it already reads `NightMods.Sight` and `InLeash`, so single ants waking their group use the same numbers.

## Rules
- Sight = `aggroRadius * combatSightMul * night`. Leash (give-up distance) for anthills / raids / escorts = `leashRadius | raidLeashRadius | escortLeash` x `combatSightMul` x night x hurt: 260 m / 240 m / 120 m by day. Leash >= sight everywhere, so no see-and-drop flicker (hill leash is 1.86x sight; raid leash is measured from where the fight began).
- **Base kill zone** = within live-tower range + `baseLureMargin` of any live tower, or within `baseLureMargin` of the base walls (`BaseDefense.NearBase`). A truck in it is outside every group's leash (`InLeash` false): no new aggro, an existing chase is dropped, and hill groups walk home. A raid that drops a *live* truck this way retreats (`StartRetreat`: joins a refuge, or walks away) and does **not** storm; the old "truck gone -> storm if strong" path only applies when the truck is dead/hidden.
- Exempt: storming raids and raids heading to a destination, enraged groups (ruins), giants and hunters (they do not run, as everywhere else).
- Unchanged on purpose: `enragedRadius` (150 m, ruins; already wide), `huntLeash` (300 m; below the new hill leash anyway, only matters when shot from afar and it is now just the floor), `helpRadius` (160 m) and refuge radius, workers' foraging, materialize radius (280 m, group-level aggro works beyond it).

## Decisions and deviations
| Decision | Why |
|---|---|
| One multiplier for sight and all leashes | Asked "give-up distance must grow"; sight above leash would mean no aggro at all (aggro needs the truck inside the leash). |
| Danger test lives in `InLeash` | All aggro paths (group tick, single ant, help calls, keep-target) already go through it; one place, no way to bypass. |
| Margin 40 m on top of tower range | Chasers form arcs ahead of the truck (ANT_BLOCKING) and are 20-40 m from it. |
| Lured raid retreats instead of storming | Strong raids chasing a truck into the guns was the lure to avoid; storming stays for dead/hidden trucks (ANT_BASE_JUDGMENT). |
| `huntLeash` and `enragedRadius` not scaled | See above. |
| No new query: `Nearest` over trucks is per ant/group already | Perf impact is only more groups aggroed at once (more ants chasing, `maxMaterializedAnts` 800 still caps) plus a few tower distance checks inside `InLeash`. |

## Known gaps
- Balance untested: 140 m sight means most hills wake as soon as the truck is in the materialize ring (280 m); fights get more frequent and the map more dangerous. `combatSightMul` is the single dial.
- The new fields on the existing `AnthillSettings.asset` take the C# defaults (2 / 40) unless the editor reserialised them as 0; check the inspector (see unity-cli-recipes note).
- Ants already beside the truck when it drives into the zone stay on it until their group drops the target (<= one frame for the group, individual ants then go home); stragglers inside tower range can still be shot.
- A truck parked just outside the margin still lets ants line up at the edge of the tower range.

## Process notes
- No scene rebuild, no assets.

## Implementation log
- 2026-10-17: code written; recompiled under the Unity lock (editor stopped, no errors); eval confirmed combatSightMul=3, baseLureMargin=40, Sight=210. Behaviour (lure break-off, leash) not exercised in Play Mode.
- 2026-10-17: rolled back x3 -> x2 (combatSightMul default 2); sight 140 m, leashes 260/240/120 m.
