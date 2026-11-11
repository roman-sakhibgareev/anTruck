# Ant bosses plan

Status: PLAN ONLY, nothing implemented. Written 2026-11-12.

## Concept
Each ant **evolution** (stage N) spawns boss N. The boss gestates in a far random hill for 60-120 s, hatches, then marches on the base with an escort. Bosses are linked 1:1 to evolution stages (boss 1 = first evolution ... boss 6 = sixth).

## Where the code will live
- TBD: new `Assets/Scripts/Game/Ants/Boss*.cs`; hook = the evolution event in `AnthillSystem` (grep "evolution"). Verify how many evolution stages exist before fixing the count of 6.
- Ids append-only enum `BossKind`. Update `Docs/PROJECT_MAP.md` (new ant kind) and the Bestiary when implemented.

## Lifecycle
1. Evolution fires -> pick a random far hill (>= 800 m from base, not under player fight).
2. Gestation 60-120 s: hill swells, cocoon on top, ground shake, map icon with progress ring, warning line.
3. Counterplay: destroy the cocoon (high HP) -> boss aborted, or born at half HP.
4. Birth: roar, camera shake, escort spawns around it.
5. March straight to base. Ignores lures (the giant "leave siege for lure" rule does not apply). Map marker + HP bar.
6. Reward: big bio/XP + one unique drop (card or part) + Bestiary entry.

## Bosses (by evolution stage)
| # | Boss | Look | Mechanic | Escort | Counter |
|---|---|---|---|---|---|
| 1 | Бронежук (Ironback) | Beetle-like, overlapping plates, wide flat | Frontal armor ~immune; charges, rams walls | Shield ants + soldiers in wedge | Flank rear/belly, AP ammo |
| 2 | Плеватель (Spitter) | Bloated acid sacs, long neck | Artillery acid on towers/walls from 60 m; acid pools hurt truck | Repair workers + runners | Close in, kill healers first |
| 3 | Королева-мать (Matron) | Huge pale queen body, egg sacs | Spawns small ants while moving; hatch wave every 20 s | Dense swarm | Burst damage; her death panics spawned ants |
| 4 | Ткач (Weaver) | Spider-ant, thin legs, silk glands | Webs slow truck/gates; cocoon-trap shots | Hunters + elites | Fire/incendiary burns webs; keep moving |
| 5 | Жнец (Reaper) | Tall mantis-ant, blade forelimbs | Dashes between targets, cuts walls, kills a tower in 2 hits; rage phase at 50% HP | Few, elite | Mines, rockets, Dozer block |
| 6 | Левиафан (Leviathan) | Mound-sized armored colossus with a live hill on its back | Slow, unstoppable; seismic stomp; ants inside keep respawning | Full raid wave incl. giants | Break leg-joint weak points, then Штаб nuke |

## Decisions / open points
| Topic | Decision |
|---|---|
| Boss-to-stage link | 1:1 with evolution stage (user decision 2026-11-12) |
| Models | Placeholder = scaled giant model, tinted per boss; row in `Docs/Blender/REQUESTS.md` |
| Ant Director | Bosses count against raid budget (no stacking with giant raids); check `balance-vs-director` |
| Hardcore | Open: shorter gestation / no abort window |
| Stage count | Open: verify number of evolution stages matches 6 |

## Known gaps
Everything: no code, no models, no balance numbers (HP, speed, rewards).

## Implementation log
- 2026-11-12: plan written.
