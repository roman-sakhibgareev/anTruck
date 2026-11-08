# Roadmap 2026-11 (26 requested changes)

Status: plan only, nothing implemented. Order = suggested execution order. Update the status column as items land.

## Batch A: quick bugs and small fixes (do first, low risk)
| # | Item | Notes / approach | Status |
|---|------|------------------|--------|
| 5 | Tower weapon preview stays installed after quitting preview | Find the garage base-manager preview path; preview must be a visual-only ghost, or revert state on tab close / garage exit / Esc. Check all exit paths. | todo |
| 9 | Beds start with 2 ammo boxes | Find the bed ammo-box visuals; spawn boxes only for owned special ammo types, none by default. | todo |
| 12 | Sticky tower row in base Towers tab | Move the number-selector + info row out of the scroll view (UiAudit F7 afterwards). | todo |
| 23 | Manual mode: number key fires immediately | Change input in manual-fire (T aim); update Help page (`MenuUI.HelpCombat`). Decide: does LMB still fire the "selected" weapon? (assume yes, selection stays for LMB). | todo |
| 20 | Survivor flare: fire once, fade 1.5x slower | Towns/survivor quest code; one-shot flag + fade duration x1.5. | todo |
| 6 | Orbs live ~1.5 game days | Find orb lifetime; convert to game-day time (DayNight), not real seconds. Watch orb count/FPS (see 7). | todo |

## Batch B: truck visuals
| # | Item | Notes | Status |
|---|------|-------|--------|
| 8 | Platform "over the cabin" slot really above the roof | Per-cab roof height from FBX/bounds; update PL_Kit layouts and weapon-mount cab-lift rule. | todo |
| 13 | Parts falling off: no floating grille/lamps; hanging stage | Add a "dangling" state (hinge/swing on mount, then falls on next hit); hood falling must take dependants (grille/lamps) or those detach first. See TRUCK_PARTS.md. | todo |
| 10 | Moving parts: mudflaps, swinging ammo belts | Mudflaps: cheap procedural pendulum driven by speed/accel. Belts: swinging belt mesh on belt-fed guns (Maxim, DShK, ZU-23), pendulum on fire/recoil. Blender request row if a belt model is needed (placeholder first). | todo |

## Batch C: PoI / map work (shared code, do together)
| # | Item | Notes | Status |
|---|------|-------|--------|
| 1 | More building detail + more 60-80s Soviet buildings | Blender requests (khrushchyovka panel blocks, shops, kindergarten, bus stop, water tower, garages, kiosks). Placeholders = existing 5-stage buildings. Row in `Docs/Blender/REQUESTS.md` + brief. | todo |
| 2 | Varied city sizes (never smaller) | Size multiplier >= 1.0 per town seed; check POI footprint overlaps. | todo |
| 3 | Two new big maze-like cities | Positions per Decisions; remove/move nearby villages; generate street grid with dead-ends/walls (ruined blocks). Check drivability for the truck and ant pathing. | todo |
| 25 | Hidden weapons in Soviet wooden crates (4 demolition stages) | New crate prop on destructible-props pipeline, scattered in POIs; replace in-building weapon caches. Migration for saves with old caches. Blender request for the crate (placeholder = box). | todo |
| 26 | Larvae in empty POIs (1-3 ants each, mixed, not only elites, random spots) | Reuse secret-site egg/larva logic with a normal-ant roll table and a count cap per POI. Balance vs Director (see balance-vs-director). | todo |
| 4 | Ants occupy a POI from its centre | Currently spawn from the edge (corners-first rings). Add centre-out occupation for POIs; check AnthillSystem.Corners.cs interaction. | todo |
| 21 | Survivors only on roofs they can stand on | Flat-roof test (normal angle) at spawn; skip tilted roofs; fallback ground spot. | todo |

## Batch D: survivors
| # | Item | Notes | Status |
|---|------|-------|--------|
| 19 | Better survivor models | Blender request; placeholder = current. | todo |
| 22 | Rope descent animation after truck stops | Rope drop + slow descent anim; depends on 19 (rig) and 21 (roof anchor). | todo |

## Batch E: quest chain (one pass, one doc update)
Existing #2 is the first "make them angry" (2 raids, 2 scavenger groups, anthill). New chain:
| Quest | Content | Rewards |
|-------|---------|---------|
| 2.1 "Learn how to defend" (was #2) | Kill 6 raider groups near the base; no anthill goal | existing reward |
| 2.2 "Make them angry" | Destroy 3 anthills; sub-goal kill 3 queens | new, tune |
| 3 "Be prepared" | Goals: buy Radar Mk1; buy wall layer | per-goal reward + completion reward |
| 4 "Make base great again" | Build Штаб | new |
| 5 | Sub-goal: buy/find any rocket warhead; sub-goal: launch any warhead | new |
Notes: check how the quest chain stores progress in saves (old saves mid-quest-2 must migrate); new quest text is Russian UI strings; reward balance via Balance.Price. Status: todo.

## Batch F: new systems
| # | Item | Notes | Status |
|---|------|-------|--------|
| 7 | Base upgrade: Giga magnet | Activated ability, price + cooldown balanced vs economy (Balance sliders). Performance: do NOT move all orbs in one frame or physics; spread over frames (budgeted N orbs/frame), pull via simple lerp/curve with no colliders, merge orbs into value packets on arrival, cap simultaneous flying orbs, and despawn on reach. Depends on 6 (more orbs alive). | todo |
| 11 | Draw distance: "Giga" and "SuperShmupa" levels | Extend GraphicsApplier enum (append-only, saves). Ants far: LOD with static pose/low-rate animation, billboard or simple mesh, GPU instancing. Needs a perf test with a stress polygon (FPS stress polygon). | todo |

## Batch G: render bug investigation
| # | Item | Notes | Status |
|---|------|-------|--------|
| 24 | Day/night/fog/rain breaks textures | Debug-set time hid it. Repro with time x20 timelapse, drive across biomes/POIs, capture screenshots at intervals, compare. Suspects: fog/ambient transitions, PS1 shader stages, weather particle materials. Write a repro script/overlay command in DebugOptions. | todo |

## Suggested order
A -> B(8, 13, 10) -> C -> D -> E -> F(7, then 11) -> G (G may run in parallel with anything as a timelapse test, as it needs only play-mode time).
Blender briefs to write early (long lead): buildings (1), crates (25), survivors (19), ammo belts (10).

## Decisions (answered 2026-11-08)
- 23: LMB fires all weapons as before; a number key fires that specific weapon immediately.
- 3: two NEW big maze cities, not existing ones scaled: one between Грушевка and Вербовка; one replacing the Чистые пруды / Слобода / etc. cluster (remove or move nearby villages so the layout looks clean). Needs a look at the town list in MAP_POI.md / TownSystem before placing.
- 7: Giga magnet is a purchasable base building (like the radar). Cooldown in real seconds, but scaled by game time speed (F2 / 0 speed-up affects it, i.e. use scaled deltaTime).
- 11: Giga = 1.2x the previous top draw distance; SuperShmupa = 1.2x Giga (assumed, adjust after a perf test).

## Implementation log
- 2026-11-08: plan written.
