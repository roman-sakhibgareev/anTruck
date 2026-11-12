# Ant bosses

Status: implemented, compiles, partly play-tested (arena, escorts, attacks, module HP on boss 1). Models and rewards need more testing. Updated 2026-11-12. Supersedes BOSSES_PLAN.md.

## Where the code is
`Assets/Scripts/Game/Ants/Boss/` (BossDefs, BossRig, BossFx, BossActor(+Attacks), BossModels, BossPlaceholder, BossSystem, BossRewards, BossHud), `Game/AntManager.Boss.cs`. Debug: `DebugOptions.SpawnBoss/KillBoss/ClearBosses/SetBossHp`.

## Decisions
| Topic | Decision |
|---|---|
| Tiers | 6 bosses, one per evolution tier (green..white); hardcore ignored |
| Targeting | boss is a puppet Ant (core HP) so all weapons hit it; modules routed by shooter angle |
| Immunity | immune unless arena active / phase transition |
| Arena | wall around boss+truck midpoint; ends if no truck inside 6 s (boss heals 25%) |
| World | other ants frozen during the fight (AntManager.FreezeWorld, Evolution.Held, AnthillSystem) |
| Rewards | choose 1 of 3: trophy weapon, free base upgrade/optics, cards, bio |

## Deviations / known gaps
- No far-hill gestation: the boss spawns 520-760 m from base and marches to it.
- Active boss is not saved; an undefeated reached tier respawns (only `defeatedMask` is saved).
- No map icon; music relies on the existing fight mood.
- "НЕУЯЗВИМ" float text not throttled; `ApplyPose` stub.
- Model look under the PS1 style, module centerAngles, bosses 2-6 and the reward flow are not play-tested.

## Implementation log
- 2026-11-12: first full implementation, 6 FBX models, first Play test on the test polygon.
