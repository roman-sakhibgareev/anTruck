# Shield ant ("Щитоносец") and the sniper response

**Status (2026-10-09, later):** BUILT with the Blender model `A09_Shield`: role, wall (form / hold / follow the shooter / lower / break), cover and pool in `ProjectileSystem`, hill quotas, raid shield ants. Checked in Play Mode with debug spawns (pyramids of 6 and 15, the wall following a truck round the hill, cover and damage numbers by script). NOT checked with real shooting, over a full session, or with the hill's own fights. The "hill hunts a distant shooter" fix (section 1) is coded but still not play-tested.

**Overruled by the build (read this first):** one pyramid of any size instead of several of 6; the wall walks round the hill with the shooter instead of coming down to re-form; shield ants and the pool take 5% damage (user request, first 0.5%); quota 0/6/15/28 instead of 0/3/6/10; disc 3.5 m. See "Build log" at the bottom.
Builds on: `AnthillSystem.Tactics.cs`, `AntManager` (damage, variants), `ProjectileSystem`, `Docs/Design/ENEMIES_ELITES_AND_NEW_TYPES.md` (variant roll, conflicts), `Docs/Design/MANUAL_FIRE.md`.

## 1. Why the ants were passive against manual fire

Read from the code, not reproduced in play:
- Manual fire reaches 700 m (`WeaponController.ManualReach`). An anthill's leash is `leashRadius` 130 m (x1.4 = 182 m for 4 s after a hit).
- A bullet sets `group.aggro = true` (`AntManager.Damage`, `DamageAnthill`), but the next `UpdateTarget` asks `InLeash(truck)`, gets "no" and calls `Disengage`. The group is aggroed and un-aggroed every frame, so nobody leaves the hill. Even if they did, ants keep no memory of where the shot came from.

**Fix built (small):** `InLeash`: an `Anthill` hit within `huntMemory` (20 s) uses `huntLeash` (300 m) as its leash. Tunable in `AnthillSettings` > "Tactics". 300 m, not more, because groups beyond `materializeRadius` (280 m) from the player are only numbers and the "nobody chases across the map" rule from [ant-tactics] stays true. Sniping from beyond ~300 m remains safe on purpose; the shield ant (below) is the answer to the 130-300 m band where the hill cannot reach you fast enough.
Not changed: raids, columns, expeditions (their leashes are about their own escort/fight spot).

## 2. Concept

A defender that lives only in anthills. Real-world hook: door-head / plug-head ants (Colobopsis, Cephalotes "turtle ants") whose flat disc-shaped head plugs the nest entrance.

- Looks like a soldier with one huge flat **disc head** (the shield, ~3.2 m across) and weak jaws.
- Never raids, never sorties, never chases. Its only job: when the hill is shot at from range, **work out where from, form a wall of discs between the shooter and the hill**.
- Wall = triangle in a vertical plane: bottom row N ants side by side, each next row stands on the backs of two ants below (6 ants: 3-2-1; 3 ants: 2-1; 10 ants: 4-3-2-1).
- The combined discs are one cover surface and one health pool (section 5).
- Counterplay: drive round to the unshielded flank (wall needs seconds to re-form), explosives and arcing shots hit behind it, ramming, or kill the wall's ants one by one from a side angle.

## 3. Where they come from

| Choice | Value | Why |
|---|---|---|
| Origin | a new soldier variant (`AntVariant.Shield`, `AntRoleType.Shield` = 11, `GroupRole` = Soldier), rolled only inside anthills, never for raids, hunters, columns | "specifically living in the anthills" |
| Quota per hill level L1..L4 | 0 / 3 / 6 / 10 (`AnthillSettings.shieldQuota`) | exactly the pyramid sizes 2-1, 3-2-1, 4-3-2-1; L1 hills die too fast to matter |
| Counted as | soldiers (cap and production unchanged) | no new group arithmetic; a quota ant simply replaces a plain soldier on materialize |
| Elite affixes | none | the wall is already the "tank" element; Armored/Shielded on top would be double-dipping |
| Front-line towns | quota x1.5 (rounded down to a pyramid size) | danger rises toward the base, like elites |
| Persistence | counts live on the hill (`Anthill.shieldAnts`), not rolled per spawn | same rule as elites: driving out and back must not re-roll |

## 4. Behaviour (state machine per hill, `ShieldWall`)

| State | Trigger | What the ants do |
|---|---|---|
| Guard | default | stand in a ring at the hill door, discs lowered. A normal part of the ring of guards (`guardRadius`). |
| Sense | hill dome hit, or any of the hill's ants hurt by a truck | start `senseTime` (1.0-2.0 s random: "figuring out"); keep a smoothed **threat bearing** from the hill to the shooter. See below. |
| Form | sense over | pyramid slots computed; bottom row walks to its slots (Run), upper rows wait behind them then `Climb_Up` |
| Hold | all slots filled, `Shield_Raise` done | frozen in `Shield_Hold_*` clips, cover and pool active |
| Reform | bearing moved > `reformAngle` (25 deg) from the wall's, hysteresis 4 s | `Shield_Lower`, `Climb_Down`, back to Form on the new bearing. Costs about 4-5 s, which is the player's flank window. |
| Break | pool <= 0 | wall collapses; survivors stunned 2.5 s, then Guard/Sense again |
| Dissolve | no hit for `wallLinger` (12 s) | lower, climb down, Guard |
| Bash | a truck within 9 m of the wall | the nearest bottom-row ant does `Attack` (shield bash: knock-back + small damage), the wall stays up |

**Threat bearing ("figure out where they shoot from"):** the damage call already carries the shooter (`sourceId` -> `TruckEntity`), so no ray inference is needed. To make it feel like deduction and not wallhack: the hill stores the shooter's position at the hit, smoothed over ~1.5 s, with up to +-8 deg random error during `senseTime` that shrinks to 0. Several hills hit by one truck each keep their own bearing.

**Where the wall stands:** on the ground at distance `domeRadius + 2.5 m` from the hill centre on the bearing, wall plane perpendicular to it, facing the shooter (bottom row on a tangent arc, not a straight line, so a wide wall hugs the dome). The wall's centre line goes through the hill centre. Shots enter a dome low and near its edge on that bearing, so a wall sitting at the edge is what they cross first.

**Several pyramids:** one pyramid per 6 shield ants (a quota of 10 = one 10-pyramid, 12+ = two 6s side by side). Pyramids are placed side by side along the arc, one wall-width apart, centred on the bearing. For big hills the wall does not cover the whole dome (L3 is 40 m, L4 59 m wide; a 10-pyramid is ~12 m wide). That is intended: it protects the line of fire, not the whole hill.

**Slots for N ants:** `b` = smallest base width with `b(b+1)/2 >= N` (N=6 -> 3, N=10 -> 4, N=5 -> 3, N=4 -> 3, N=3 -> 2, N=2 -> 2 side by side, N=1 -> alone). Fill bottom-up: base row full first, then the next row (starting at the middle), so every ant above has two supporters. An incomplete top row is fine.

**Slot order and climbing:** the base row ants take slots nearest to their current position (avoid crossing). When a row below is complete, the next row's ants walk to a spot 3 m behind the wall (the hill side), then pivot is moved by code on a curve to the perch point (the midpoint of the two supporters' `Perch` sockets) while the `Climb_Up` clip plays (about 1.2 s). `Climb_Down` is the reverse.

## 5. Cover and health ("combined shields")

Ants have no physics colliders, so cover is geometric in `ProjectileSystem` (and for AntManager's own ranged hits, e.g. spitter globs, if ever shot at hills).

- Every ant in Hold state registers a **disc**: centre = `Disc_Front` socket, radius 1.6 m, normal = wall facing. The wall's cover is the union of its discs, 3 rows of them forming a stepped silhouette about 9 m wide and 8 m high for a 6-pyramid (numbers in the brief).
- A projectile path (segment from one frame's position to the next, per `ProjectileSystem`) that crosses a disc *before* it reaches anything behind (ants, the dome) is stopped there: damage goes to the wall, impact FX at the crossing point.
- **One health pool per wall**: `poolHp = sum(discHp) x (1 + 0.1 x (members - 1))`, with `discHp` ~ 160 (x ant `Evolution` tier health multiplier). Hits drain the pool, the visual hit reaction plays on the ant hit. So six ants hold much longer than six separate ants, which is the point of "combining". When the pool halves, discs show a `Cracked` variant; at zero the wall breaks.
- Pool is shared but the bodies are real: AoE damage (explosions, acid pools) hits ants individually and ignores the disc (disc covers the front only), so a mortar/cannon with splash, or an arcing shot, gets behind it.
- Shots hitting a disc from > 70 deg off the facing (flank) are not covered.
- Piercing weapons: ignore if `weapon.pierce > 0` (to be checked when implemented; no pierce today).
- Regeneration: pool refills at 5%/s while Guard, not while Hold.

## 6. Interactions with existing systems

- **Hill tactics:** `Plan` for an Anthill: `Defend` soldiers sortie. Shield ants are excluded from the sortie list (`Fights` returns false) and they stay on the wall. If the hill drops to `AllHands` (queen out, no soldiers left) the wall is dissolved and they bite as ordinary soldiers (weak).
- **Retreat/Refuge:** other groups that retreat to this hill join its ants; shield ants never leave.
- **Colonies "shields" word:** the front-line "shield towns" (`AntColony.shields`) are a different thing (towns covering towns). The ant is "Shield ant"; code names use `ShieldWall`/`shieldAnt` to avoid clashes with `CountShields`.
- **Elite affix Shielded:** unrelated (shell HP), not rolled on shield ants.
- **Manual fire aim:** the manual crosshair snaps to an anthill dome inside its radius; shots at the dome hit the wall first. The auto turrets aim at ants and the dome too and will shoot discs: acceptable.
- **Minimap/GroupIntentsView:** tactic label "СТЕНА" when a hill holds a wall.
- **Cripple/Hurt clips:** the shield ant needs the same clip set as other adults so `AntAnimator` overrides work without special cases.

## 7. Presentation

- Disc colour: horn/bone with concentric ridges and a dark rim; when walls form, a short "clack" sound per ant and a scrape on Climb. Hit: dull metallic "tonk" + chip FX at the crossing point.
- Wall in Hold has a faint dust puff when it forms.
- Minimap: tactic label only, no new icon (no alert UI, per the earlier decision).
- Placeholder until the Blender model arrives: the Soldier model, scaled x1.0, with a flat grey `Cylinder` primitive (3.2 m x 0.4 m) parented to the head as the disc; rows are placed by the same slot code, so the wall can be tested with soldiers.

## 8. Settings (`AnthillSettings` header "Shield ants", not yet added)

`shieldQuota[4]`, `shieldFrontMult`, `senseTime` (1-2 s), `senseError` (8 deg), `reformAngle` 25, `reformHysteresis` 4 s, `wallStandoff` 2.5 m, `wallLinger` 12 s, `discRadius` 1.6, `discHp` 160, `poolSynergy` 0.1, `wallRegen` 0.05, `flankAngle` 70, `bashRange` 9, `bashDamage`, `stunTime` 2.5 s.

## 9. Implementation order (suggested)

1. `ShieldWall` class + slot math + threat bearing, placeholder visuals (soldier + cylinder). F1 debug button "+ shield wall at nearest hill" and `DebugOptions.ShieldReport()`.
2. Cover test in `ProjectileSystem` (segment vs disc) + pool + break/stun.
3. Reform/dissolve/bash, hill quotas, persistence, front-line multiplier.
4. Swap placeholders for the Blender model (`A09_Shield`), wire clips, scene rebuild.

## Decisions and deviations

| Decision | Why |
|---|---|
| Fixed the hunt leash before designing the ant | The shield wall only helps if the hill reacts to snipers at all; without it ants never engage past 182 m. |
| `huntLeash` 300 m, Anthill only | Matches `materializeRadius` 280 m; columns/raids keep their short leashes by design. |
| Cover is geometric, not physics colliders | Ants have no colliders; the sim already tests projectile segments against its own data. |
| Wall is a vertical triangle facing the shooter, not a 3D pyramid | A line of fire has one direction; a 3D pyramid would waste ants on the sides. |
| Quota per hill level 0/3/6/10 | Equals the pyramid sizes the user asked for (6 -> 3-2-1). |
| Shield ants never sortie and are not elite | Keeps their job readable and their numbers bounded. |
| Placeholder = soldier + cylinder | Feature is not blocked by art (see `Docs/Blender/REQUESTS.md` #4). |

## Known gaps

- Nothing of the shield ant is implemented or tested. Wall width/height numbers are paper estimates from the soldier size (4.4 x 2.1 x 5.5 m); the Blender agent is asked to report the real numbers back and the doc will be corrected.
- Open: whether the stunned survivors after a Break should be 2.5 s or whether the wall should leave rubble (dead discs).
- Open: how the wall behaves versus the base's tower weapons if they ever shoot hills (they do not today).
- The hunt-leash fix: untested; the 20 s memory and 300 m are guesses. If the hill's soldiers outrun `materializeRadius` while the player stays put, they are re-materialized/dematerialized at that edge and may blink. Check in play.
- The performance cost of segment-vs-disc tests is unmeasured (up to ~60 discs per hill, each projectile tests only walls near it).

## Process notes

- `AnthillSettings.huntLeash` / `huntMemory` are new fields on an existing asset; defaults apply to old assets automatically.
- Adding the role later needs `AntRole.Count` bumped, a `Build*Role` call in `AntAssetBuilder` and a scene rebuild (Tools > Truck Prototype > Build Scene), see the Elites doc section 7.3.
- Hand the Blender brief (`Docs/Blender/SHIELD_ANT_BRIEF.md`) to the Blender agent; the wall dimensions in it are the contract with the slot math here.

## Build log (2026-10-09, after the Blender delivery)

**Where the code is:** `AntRole.cs` (`AntRoleType.Shield` = 11, `AntVariant.Shield`, `AntRole.Count` 12), `AntAssetBuilder.cs` (`BuildShieldRole`, controller states `Shield_Raise/Hold_Low/Hold_High/Lower`, `Climb_Up/Down`, `Shield_Break`; override, prefabs and `_Rig` copy), `AntModelPostprocessor.cs` (Hold clips loop), `AntManager.Shield.cs` (pose, intent, phases, disc swap), `AnthillSystem.Shield.cs` (`ShieldWall`, `ShieldSlot`, quota, wall state machine, `SweepWalls` / `WallHit`, debug, report), `AnthillSettings` header "Shield ants", `ProjectileSystem.cs` (disc cover), `AnthillSystem.cs` (`UpdateWalls`, `RollVariant`, `SpareSoldiers`, raid shields), `DebugOverlay` / `DebugOptions` (3 F1 buttons "Щитоносцы: ...", `ShieldReport()`). Assets: `Assets/Models/Ants/A09_Shield*.fbx`, `Assets/Prototype/Ants/Role_Shield.asset`, `Ant_Shield(_Rig).prefab`.

**How it ended up working**
- Quota per hill level 0/6/15/28 (triangular numbers; x1.5 for towns covered by other towns, rounded down to a triangular number; never above half the hill's soldiers). Rolled when a soldier materializes (`RollVariant`); a killed shield ant is replaced after `shieldReplaceSeconds` (75 s). Hunters and columns never roll them; raids only by the rule below.
- Trigger: the hill's dome or one of its ants hurt by a truck within 0.8 s. `Sense` 1-2 s with a bearing error that fades, then `Form`: one pyramid, base = smallest triangle that holds all the shield ants on the map, centre-out filling, bottom row nearest ants first. The bottom row walks to its slots and plays Raise; upper rows wait behind the wall until the ants below hold, then climb (smoothstep over `row x climbTime`, along a path that passes through the row below). After 4 s of waiting they climb from wherever they stand (the dome and the bottom row crowd the staging spot).
- Hold: the wall **follows the shooter round the hill** at `wallMoveSpeed` (1.3 m/s): its bearing is pushed towards the last known shooter position, slots are re-placed every frame, the bottom row plays Walk, the others ride along. It comes down only after `wallLinger` (12 s) without a hit, when a member is lost or leaves the map (`Lowering`, then `Form` again), or breaks when the pool is empty (stun 2.5 s).
- Cover: a shot crossing a disc (centre = pivot + 2.3 m forward + 1.6 m up, radius 1.75, flank limit 70 deg) is stopped and costs the pool. Splash weapons explode in front of the wall as usual (the discs do not shield the blast).
- Damage: shield ants and their pool take `shieldDamageTaken` of the damage: **0.5%** at first (user request), changed to **5%** the same day because the pool could not be broken in practice (15 ants = pool 5760 = 1.15 million raw damage at 0.5%; 115 thousand at 5%). Tunable; still untested against the real weapons.
- Shield ants stay home: `SpareSoldiers` (what raids, column escorts and expedition escorts may take) no longer counts the quota. Without that the hill's other soldiers left in raids until only shield ants remained and the wall dissolved by its own "nobody else left" rule.
- **Raid shield ants (user request):** a raid leaving a hill that has a quota takes 1-2 shield ants with chance `raidShieldChance` (30%); they fight as ordinary soldiers (no wall; slow: walk 1.5, run 3.4 m/s). `Raid.shields` is not saved (a loaded raid has none).

**Deviations from the design above**
| Planned | Built | Why |
|---|---|---|
| Disc 3.2 m | 3.5 m (Blender); cover radius 1.75 | 3.2 m leaves a 0.24 m hole between three discs; the discs overlap |
| Several pyramids of 6 for 12+ ants | one pyramid of any height | user: stack as high as there are ants in the hill |
| Wall comes down and re-forms (4-5 s window) when the shooter moves 25 deg | the wall walks round the hill and keeps covering | user: able to move around to protect the hill; the flank window now exists only for a truck faster than 1.3 m/s |
| Pool 160 per disc, full damage | same pool, 5% of the damage (0.5% at first) | user request |
| Quota 0/3/6/10 | 0/6/15/28 | the wall height follows the numbers |
| Shield_Hit clip as a reaction | not used | flash only; the clip is additive-friendly and needs a second animator layer |
| Cracked discs at half pool | built (`Shield_Disc_Cracked_*` swap) | as designed; not looked at |
| Placeholder (soldier + cylinder) | not needed | the Blender model arrived first |

**Known gaps (new)**
- Not tested: real manual or turret fire at a wall, the Break path (empty pool), cracked discs, quota by hill level and the front-line multiplier in a real game, several hills or trucks, L2-L4 hills (only L1 with 6 and 15 debug ants), saving with a wall up (the wall is rebuilt from the next hit; `shieldLost` and raid shields are not saved).
- Climbers pass through the ants below (no collision between posed ants); a wall of 28 is 7 rows = about 17 m tall. Nothing checks terrain slope or houses/trees on the wall's footprint.
- Minimap / intent label "СТЕНА" not added.
- Hills with a quota have fewer soldiers available for raids and escorts, so raiding and expansion from high-level hills slow down; not measured.
- Debug traps: `ShieldWallNearest` despawns the hill's ants and raises its soldier count; test with `invulnerable` on, not "ants ignore player" (the wall then never triggers: `IgnoredByAnts`).
- `Docs/Blender/REQUESTS.md` #4: delivered and integrated (real sizes in `shield_manifest.json`).

## Implementation log
- 2026-10-09 (later): shield ant built and tested as above; quota raised, one big moving pyramid, 0.5% damage, raid shield ants, `SpareSoldiers`.

- 2026-10-09: design written; hunt-leash fix coded (`AnthillSystem.Tactics.cs` `InLeash`, `AnthillSettings.huntLeash/huntMemory`); Blender brief and request #4 added.

- 2026-10-28: pool break now destroys the discs for good (`Ant.discBroken`, `SetDiscBroken`; no cover from `SweepWalls`). Cracked at 50% already existed. Same day (not compiled/tested yet): queen HP = her hill's HP; aggressive queen lays 2-4 soldiers from her rear every 6-14 s (`QueenLayDefenders`, `queenSpit*`); hoppers only hop (`TryStartHop`, `jumpTravel`); burrowers faster (speed 40, telegraph 0.5, dive 0.3, rise 0.25).
- 2026-11-01: fix for shield ants taking 1 damage forever: each disc hit counts per ant (`Ant.discHits`, `AntManager.ShieldDiscHit`); cracks at half, shatters after `shieldHitsToShatter` (12) hits or one hit >= `shieldShatterHpMult` (2) x max HP. The shattering hit deals full damage, also on wall hits (`AnthillSystem.Shield.WallHit`). Compiles, not play-tested.
- 2026-11-02: user: shield ants died almost at once; asked for ~300 hits per shield or 1 hit of >= 5x the ant's HP. `shieldHitsToShatter` 12 -> 300, `shieldShatterHpMult` 2 -> 5; new `shieldBodyDamageTaken` (0): the body takes nothing while the disc is whole (it was 5%, which killed the ant long before 300 hits). Pool break now only stuns the wall; it no longer shatters every disc (overrules 2026-10-28). `shieldDamageTaken` (5%) now drains only the wall pool. Compiles, not play-tested.

- 2026-11-04: rocket hits count as 15 bullets on a disc and on the wall pool (blasts 5; `AntManager.RocketDiscHits/BlastDiscHits`, set per explosion via `ExplosiveDiscHits`); piercing rounds hurt the disc ant at full strength and fly through the wall (`AntManager.BypassDisc`); fire/poison/bleed damage over time ignores the disc (full DoT), and fire/poison rounds that hit a disc apply their status to the carrier. Not play-tested against a real wall.

- 2026-11-05: disc covers only the front 120 deg; hits from the sides/back (truck-sourced) bypass it at full damage (`ShieldFlanked`).
