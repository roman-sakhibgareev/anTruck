# Hill mega evolution

Status: implemented by code reading only, not tested in the editor (2026-10-28); compiles (checked 2026-11-01 release audit). Balance untested.

Idea: rare midgame threats. Hills the player leaves alone in the rear can evolve into mega hives (Tier I / II / III = Brute / Titan / Horror hive, big -> bigger -> enormous) that lay giants.

Code: `AnthillSystem.Mega.cs` (UpdateMega, TryMegaEvolve, EvolveHill, MegaRoom, debug). Tuning: `AnthillSettings` "Hill mega evolution" header. Debug: F1 line "Мега-холмы по тирам" and button "Эволюция ближайшего холма (+1 тир)".

## Rules
| Topic | Decision |
|---|---|
| Normal growth | Supplies level the hill to L9 as before, disturbed or not. |
| Disturbed | `Anthill.quiet` (seconds, saved) resets on: a player truck within megaDisturbRadius (300 m), damage to the hill, a killed ant of the hill itself, or `aggro`. Evolution needs quiet >= megaQuietSeconds (240 s). |
| Tier gate | Tier I needs yellow (stage 3), II red (4), III black (5), plus hill level 3 / 6 / 9 for ordinary hills. Quiet time resets before yellow, so untouched hills must wait a fresh 240 s after the unlock. |
| Chain | Always ordinary -> I -> II -> III, one tier per mutation. A mega hive needs only the stage + a new quiet spell (it no longer levels up). |
| Roll | Checked every 10 s, chance megaChance 0.3. Needs a living queen. A global 180 s minimum interval (`megaMutationInterval`) applies to new hives and upgrades; only one mutation can start in that interval. New/restored worlds also start with this grace period; cooldown is not serialized. |
| Caps | No total world limit. Per-tier caps still apply and pending mutations reserve their tier and space. |
| Room | Only other MEGA hives block (none within max(own radius, hive diameter x megaRoomFactor 0.2)). Ordinary hills are eaten, see below. |
| Mutation | `StartMorph`: for megaMorphSeconds (8 s) the view shakes (growing amplitude) and spits dust (`AnthillView.BeginMorph`). Then `FinishMorph`: neighbours consumed, model swapped, pop-in (scale 0.55 -> 1 with overshoot, 2.5 s), dust + debris burst, toast with the distance to the base. A mutating hill is not disturbed-checked and cannot start another. Not saved: a save during the 8 s keeps the plain hill (it re-rolls later). |
| Consume | Ordinary (non-mega) hills whose dome reaches within megaConsumeShare (0.5) of the new hive's radius fall to ruins (3 s, no kill count, no reward). Their food goes to the hive, workers (counted and on the map) join it, soldiers and the queen are lost. |
| Giant ants | Size ladder by role scale: Brute 1.0 (HP 26k), Titan 1.6 (55k, struct dmg 200), Horror 2.2 (100k, unit dmg 80, struct dmg 160) -> about 35 / 36 / 73 m long. Also set in `AntAssetBuilder` RoleSpecs. Speeds (walk/run) are absolute and unchanged; animation speed follows scale. |
| Result | `abomination = true`, `giants = true`, `giantKind = tier-1`, model swap through `SetAnthillLevel` (hive stats of that kind), health keeps its share via the existing level-up delta, mounds cleared. |
| Size ladder | Hive model scale by tier `megaTierScale` 0.7 / 1.0 / 1.5 on top of the three hive models (190 / 165 / 204 m, heights 94 / 106 / 130) -> about 133 / 165 / 306 m wide. |
| Old hives | Edge-spawn hives are OFF (`legacyEdgeHives = false`; `CanBuildHive` returns false). Hives in old saves stay; their kind is the old hash (`giantKind` saved as -1 -> HiveVariantAt). |
| Colonies | A mega hive counts as a hill of its town too (`c.hills++`), and sets `c.hive`. |
| Giant raids | Unchanged: hive raids bypass the band wake gate, walk with giantBaseBias, capped by maxGiantRaids. |

## Known gaps
- Not play-tested (compiles). Animation is procedural (shake + dust + scale pop), no dedicated mutation model or sound.
- Giant scales are an unseen first pass (collision radius of a Horror is 22 m now; check pathing, hit capsules, model look at x2.2, limb/gib sizes). Real "big/bigger/enormous" models from Blender are still an option (Docs/Blender/REQUESTS.md row not added).
- A consumed hill's soldiers just vanish into ruins-feral state; raids that targeted it keep their stale destination until they notice (same as a destroyed hill).
- The view is re-sunk with the 22 m footprint of the old hive code; slopes may show gaps under a big model.
- Quiet time ticks only while the hill exists in the sim (all hills do, even far away).
- `hiveFirstSeconds`, `hiveRampSeconds`, cap and kind fields of GIANT_HIVE_PROGRESSION are now unused by hive building (still used by overlay-free leftovers: `HiveCap`, `HiveProgress`).

## Implementation log
- 2026-10-28: mega evolution (settings, Anthill.quiet + save fields, UpdateMega, tier scale, edge hives off, overlay line, debug button).
- 2026-10-28: mutation animation + toast, neighbours consumed, giant role scales / HP ladder (Titan 1.6, Horror 2.2).
- 2026-10-28: F1 toggle 'Требования эволюции' shows global evolution progress and nearest-hill mega requirements (AnthillSystem.MegaRequirements). Uncompiled.

- Verification 2026-11-16: Editor compilation and preview-scene checks passed for evolution gates 0-6, sequential upgrades, shared cooldown, pending space reservation and restore grace. Long-run balance remains unverified.
