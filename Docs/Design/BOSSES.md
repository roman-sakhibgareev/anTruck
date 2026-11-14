# Ant bosses

Status: implemented, compiles, partly play-tested (arena, escorts, attacks, module HP on boss 1). Models and rewards need more testing. Updated 2026-11-12. Supersedes BOSSES_PLAN.md.

## Where the code is
`Assets/Scripts/Game/Ants/Boss/` (BossDefs, BossRig, BossFx, BossActor(+Attacks), BossModels, BossPlaceholder, BossSystem, BossRewards, BossHud), `Game/AntManager.Boss.cs`. Debug: `DebugOptions.SpawnBoss/KillBoss/ClearBosses/SetBossHp`.

## Decisions
| Topic | Decision |
|---|---|
| Tiers | 6 bosses, one per evolution tier (green..white); which boss comes at which tier is random per session, no repeats (`usedMask`); hardcore ignored |
| Adaptive stats | `BossDefs.Scaled(def, tier)`: HP x HpMult ratio, damage x DamageMult ratio (cap 0.45), windup/cooldown/recover x SpeedMult ratio (windup clamped 0.65-1.3), speed 0.85-1.25, rewards x RewardMult ratio; def numbers are for the boss's native tier |
| Targeting | boss is a puppet Ant (core HP) so all weapons hit it; modules routed by shooter angle |
| Immunity | immune unless arena active / phase transition |
| Arena | wall around boss+truck midpoint; ends if no truck inside 6 s (boss heals 25%) |
| World | other ants frozen during the fight (AntManager.FreezeWorld, Evolution.Held, AnthillSystem) |
| Rewards | choose 1 of 3: trophy weapon, free base upgrade/optics, cards, bio |

## Deviations / known gaps
- Gestation is simplified: a cocoon swells on a far hill (60-120 s, map icon pulsing); destroying that hill hatches the boss early at half HP. The cocoon itself has no HP.
- Active boss and gestation are not saved; an undefeated reached tier restarts gestation on load.
- Escorts are never frozen; only ordinary ants/hills are.
- Music relies on the existing fight mood.
- Bosses 2-6 and the reward flow are only lightly play-tested.

## Guards
Each boss brings its own brood: `BossDefs.Guards(kind)` lists `BossGuardDef`s (Russian name, existing ant role as the body, tint, accent, scale, `GuardPart` flags); `BossActor.SpawnEscorts` cycles the list for hatch escorts, phase roars and Summon attacks. `AntManager.SpawnGuard` = `SpawnLoose` + name (shown on the elite marker), scale (multiplies `eliteScale`) and body colour; same AI as normal ants.
- Body colour: the ant skin is `_BaseColor` x green chitin texture, so a tint alone cannot make blue/bone guards. `BossGuardLook.BodyBlock` puts a greyscale, brightened copy of the chitin texture (read back through a RenderTexture) plus the tint into per-material blocks on chitin slots only (eyes keep theirs). `ApplyTint` routes guards to `BossGuardLook.ApplyBody`.
- Parts: primitives in the model's own units (`AntRole.modelSize`), one inactive template per guard kind, instanced under the visual. Shield bodies get no parts (their modelSize includes the disc, parts floated).
- Pool safety: `ReleaseVisual` and the limb-rig swap call `BossGuardLook.Detach` (clears per-material blocks, unparents parts at once); rig swap re-attaches.

| Boss | Guards |
|---|---|
| Бронежук | Бронежучок (soldier, back plates + horn), Щитоносец Бронежука (shield) |
| Плеватель | Пузырник (spitter, acid sac) |
| Королева-мать | Яйценос (soldier, egg pod + crown), Личинка (pale worker) |
| Ткач | Паучок (hopper, extra legs + eyes) |
| Жнец | Серпень (black leafcutter, red mantis scythes) |
| Левиафан | Костяной (bone soldier, spikes), Костяной щитоносец, Костяной взрывник |

## Implementation log
- 2026-11-12: first full implementation, 6 FBX models, first Play test on the test polygon.
- 2026-11-12 (2): FBX export used bake_space_transform=True, which left rotated/mis-positioned child nodes (parts floated apart in Unity). Scripts now export with bake False and `BossModelFix.Normalize` bakes node rotation into meshes at spawn (identity hierarchy). Meshes are readable via `BossModelPostprocessor`. Added gestation + cocoon, map icon `MapIcon.Boss`, immune-text throttle, B3 wing redo. Models are original low-poly (5-8k tris), shaded by the global PS1 shader like every other model.
- 2026-11-13: F1 overlay tab "Боссы" (pick boss 1-6, spawn 60/120 m ahead, kill, set HP, clear, polygon teleport).
- 2026-11-13 (2): random boss per reached tier from the unused pool, saved (`usedMask`, `handledTier`, `pendingKind`; old saves migrate), stats adapt to the spawn tier. Not compiled in editor / not play-tested.
- 2026-11-14: fixes. BossHud now DontDestroyOnLoad (scene reload killed the bar). Boss puppet is skipped by the ant update loop, so fire/poison/bleed never ticked: loop now runs UpdateStatus for it. Ironback Топот: OnBoss circle (r8, maxRange 22) instead of a leading circle on the truck up to 45 m; Дрожь земли: length 55->26, speed 13, telegraph shows full range. Not compiled / not play-tested.
- 2026-11-14 (2): modules are now parts of the HP pool: a hit on an intact module damages the module and the core by amount*armor (was: module soaks, 8% leaks). Fire/poison/bleed (AntManager.BypassDisc) hit the core at full strength. Effective total HP dropped from ~core*1.45 to core*1.0 (fights shorter, coreHp not retuned). GameTime (time of day, HUD timer, director timers) stops while AntManager.BossFreeze. BossHud clears on sceneLoaded and hides when the boss is destroyed. Escorts per boss from BossDefs.EscortPool (Summon too; summonRole unused). Offline compile OK, not play-tested.
- 2026-11-14 (4): models v2 + ranged attack FX. All 6 models rebuilt by `Docs/Blender/scripts/boss_models_v2.py` (one script, not the planned two; reuses v1 plumbing from `boss_models_a.py`): flat low-poly, 1.3-2.5k tris (were 5-8k), one silhouette + 2-3 mutations, same node names/pivots/markers, so no rig code changes. `BossFx.Lob`: Circles attacks with Acid/Web/Poison launch a visible blob (acid / egg for Matron / web / spore) from `Mark_Mouth` (Matron: `Mod_Brood`, Leviathan spores: `Mod_Hill`), timed to land exactly at the strike; muzzle puff + splash on landing. Line attacks: acid jet of 12 drops, web strand (`BossFx.Strand`). The acid jet now also leaves 3 pools along the line (new gameplay). Zones are `GroundDecals` blobs (rim, satellite splats, splash-in, acid bubbles/steam, poison haze, web net) instead of a flat disc. Play-tested on the polygon: all 6 models load with rig/modules; Spitter spit/jet/rain lobs fly from the mouth and leave pools. Matron eggs / Weaver web / Leviathan spores were triggered, but the bosses closed in on the truck, so those frames were inconclusive (same lob code, different style). Fixed: a boss destroyed mid-attack (debug respawn) left its telegraphs behind (`OnDestroy` now removes them). Glow emission lowered (eye 1.5, core 1.8): at 5.0 it read as flat white in game; the Spitter back sac is now a blue membrane with a glow spot.
- 2026-11-14 (3): boss-themed guards (see Guards). Play-tested on the polygon: colours, parts, pool reuse (no leftover parts/colour/scale), limb-rig swap. Fixed: Attach cleared the body colour; guard scale overwrote the leafcutter 1.15 (now multiplies). Not tested in a full boss fight.
- 2026-11-14 (5): animation/guard polish. `BossRig` rewritten: swing/stance gait with per-leg footfalls (`OnFootfall` -> dust, camera shake and thud for colossi), legs step in place when turning, body bob/lean/roll, forearm `_Low`, head glance, jaws, sac pulse, flinch springs (`Flinch` on heavy hits / module break), `Release` for detached modules, `TickDeath` (legs buckle and curl). `BossActor`: emerge from the ground (1.4 s), footfall FX, longer staged Collapse (stagger, fall, side roll, dust + shockwave). Guards: parts are flat low-poly meshes (`BossGuardMesh`, replaces primitives); head/gaster groups ride the ant bones (`AntLimbRig.TryAnchor`), `BossGuardParts` animates pulse/leg/scythe nodes and cleans up on pool release. Fixed `BossFx.Puff` auto-play error (duration set while playing). Compiled; play-tested: boss emerges, guards of all 13 kinds spawn without errors; walk/death visuals only checked in stills.
- 2026-11-14 (6): per-boss `coreHp` removed (any boss can be picked for any tier, so they must be equal). `BossDefs.CoreHp(tier)` = (BaseHp 16000 * Evolution.HpMult(tier) + TruckDps * 25 s) * lerp(0.85,1.25,Director pressure) * sqrt(Balance.Anger), computed in `Scaled` when the boss is born (resumed pending boss recomputes on load). Module HP follows (factor of coreHp). Reward/damage still scale from the native tier.
- 2026-11-14 (7): BaseHp 16000 -> 10000. Module hit selection tie-break: parts on the same bearing (Ironback horn + front plate) used to give the plate every hit (first in list wins an equal angle), so the horn never took damage; now the narrower part wins. BossHud chip labels enable rich text (`<s>` was printed literally).
- 2026-11-14 (8): boss colours: `BossLook.Apply` (called from BossActor.Init after BossModelFix) swaps Chitin_A/B, Flesh and Accent materials for Ps1/Lit copies (cached per material+tier) with the dark-brown ant base colour and evolution stripe paint (`Evolution.StripeColor(tier)`, 20% coverage, frequency 0.3/unit; tier 5 uses dark grey since black vanishes on brown). Glow, Bone and Dark keep the model colours. Per-boss `tint` still drives FX/HUD. Checked in a render (Ironback: brown with green patches, reads closer to camo than thin stripes; raise `StripeFrequency` if tiger bands are wanted). Other bosses not rendered.
- 2026-11-14 (9): adaptive rewards. Orb payout = `BossDefs.Payout(tier, truck)`: bio 150 * HpMult(tier), xp = current level need * (0.35 + 0.15*tier); per-boss xp/bio numbers are now unused. `BossRewards` strength uses the spawn tier (was boss kind), picks the weapon from the next few above the best gun (reach grows with tier) avoiding recently offered names, and rotates base/optics and cards/supply by least-recently-shown. Compiled, not play-tested.
- 2026-11-14 (10): part HP chips hidden in BossHud (`ShowPartChips = false`). Breaking a part still: floating text + gib, exposes the core in that sector (damage multiplier `exposed`), disables attacks that need it (`needModule`), and burst parts (acid sacs) explode.

- 2026-11-14 (11): REDESIGN phase 1 (plan: duels, one signature trick per boss, no escorts, new names; models v3 still to do). `BossActor.Gimmicks.cs`: `AtkShape.Burrow` (windup = sink, effectTime = underground, eruption spot locked 1.3 s before on the predicted truck position, boss immune + hidden underground, stunned 3.6 s after) and arena pillars (`BossDef.pillars`; a `stunsSelf` charge that reaches one shatters it and stuns the boss 4.2 s). Any stunned boss takes x1.8 core damage (`ExposedMult`). `escortBase = 0` skips hatch and phase escorts. Ironback -> "Тореадор" (3 pillars, charge-heavy), Leviathan -> "Землерой" (burrow, cone, one rare spore volley; no stomps/summons). Compiles offline, NOT play-tested yet.
