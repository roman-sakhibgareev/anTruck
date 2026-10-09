# Shield ant ("Щитоносец") and the sniper response

**Status (2026-10-09):** DESIGN only for the shield ant (nothing coded, Blender brief written: `Docs/Blender/SHIELD_ANT_BRIEF.md`). The "hill hunts a distant shooter" fix (section 1) IS coded but not play-tested.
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

## Implementation log

- 2026-10-09: design written; hunt-leash fix coded (`AnthillSystem.Tactics.cs` `InLeash`, `AnthillSettings.huntLeash/huntMemory`); Blender brief and request #4 added.
