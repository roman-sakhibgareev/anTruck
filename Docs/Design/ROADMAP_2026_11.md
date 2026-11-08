# Roadmap 2026-11 (26 requested changes)

Status: plan only, nothing implemented. Order = suggested execution order. Update the status column as items land.

## Batch A: quick bugs and small fixes (do first, low risk)
| # | Item | Notes / approach | Status |
|---|------|------------------|--------|
| 5 | Tower weapon preview stays installed after quitting preview | Find the garage base-manager preview path; preview must be a visual-only ghost, or revert state on tab close / garage exit / Esc. Check all exit paths. | blocked: code reads correct (BasePreview.Restore, all exit paths end the preview); needs a play-mode repro |
| 9 | Beds start with 2 ammo boxes | Find the bed ammo-box visuals; spawn boxes only for owned special ammo types, none by default. | blocked: AmmoPackVisuals skips Standard slots; the 2 boxes are probably platform PL_AmmoBox (TruckPlatforms.cs:208) or baked in bed meshes; need to know which truck/bed |
| 12 | Sticky tower row in base Towers tab | Move the number-selector + info row out of the scroll view (UiAudit F7 afterwards). | coded 2026-11-08, untested in editor (sticky strip in BaseWindow; check with UiAudit) |
| 23 | Manual mode: number key fires immediately | Change input in manual-fire (T aim); update Help page (`MenuUI.HelpCombat`). Decide: does LMB still fire the "selected" weapon? (assume yes, selection stays for LMB). | coded 2026-11-08, untested (ManualKeyMask; Help + HUD text updated) |
| 20 | Survivor flare: fire once, fade 1.5x slower | Towns/survivor quest code; one-shot flag + fade duration x1.5. | coded 2026-11-08, untested (fired once, fade 3.75 s) |
| 6 | Orbs live ~1.5 game days | Find orb lifetime; convert to game-day time (DayNight), not real seconds. Watch orb count/FPS (see 7). | coded 2026-11-08, untested (pickupLifetime 180 -> 1800 s = 1.5 days; merging keeps count down) |

## Batch B: truck visuals
| # | Item | Notes | Status |
|---|------|-------|--------|
| 8 | Platform "over the cabin" slot really above the roof | Per-cab roof height from FBX/bounds; update PL_Kit layouts and weapon-mount cab-lift rule. | coded 2026-11-08, untested: ring mount on a cab-roof pedestal (TruckPlatforms.PointsOf/Build) |
| 13 | Parts falling off: no floating grille/lamps; hanging stage | Add a "dangling" state (hinge/swing on mount, then falls on next hit); hood falling must take dependants (grille/lamps) or those detach first. See TRUCK_PARTS.md. | coded 2026-11-08, untested: hood/door/fender/bumper hang and swing, 2nd hit drops; dropped hood takes grille/lamps (TruckParts) |
| 10 | Moving parts: mudflaps, swinging ammo belts | Mudflaps: cheap procedural pendulum driven by speed/accel. Belts: swinging belt mesh on belt-fed guns (Maxim, DShK, ZU-23), pendulum on fire/recoil. Blender request row if a belt model is needed (placeholder first). | mudflaps coded 2026-11-08, untested (TruckMudflaps.cs, procedural pendulum); gun ammo belts NOT done (needs belt model, Blender request) |

## Batch C: PoI / map work (shared code, do together)
| # | Item | Notes | Status |
|---|------|-------|--------|
| 1 | More building detail + more 60-80s Soviet buildings | Blender requests (khrushchyovka panel blocks, shops, kindergarten, bus stop, water tower, garages, kiosks). Placeholders = existing 5-stage buildings. Row in `Docs/Blender/REQUESTS.md` + brief. | todo |
| 2 | Varied city sizes (never smaller) | Size multiplier >= 1.0 per town seed; check POI footprint overlaps. | coded, scene rebuilt, not play-tested |
| 3 | Two new big maze-like cities | Positions per Decisions; remove/move nearby villages; generate street grid with dead-ends/walls (ruined blocks). Check drivability for the truck and ant pathing. | coded, scene rebuilt, not play-tested |
| 25 | Hidden weapons in Soviet wooden crates (4 demolition stages) | New crate prop on destructible-props pipeline, scattered in POIs; replace in-building weapon caches. Migration for saves with old caches. Blender request for the crate (placeholder = box). | coded 2026-11-08, untested (TownCrate placeholder wood crate; Blender model optional later) |
| 26 | Larvae in empty POIs (1-3 ants each, mixed, not only elites, random spots) | Reuse secret-site egg/larva logic with a normal-ant roll table and a count cap per POI. Balance vs Director (see balance-vs-director). | coded 2026-11-08, untested (TownSystem.Larvae) |
| 4 | Ants occupy a POI from its centre | Currently spawn from the edge (corners-first rings). Add centre-out occupation for POIs; check AnthillSystem.Corners.cs interaction. | coded, compiles, not play-tested |
| 21 | Survivors only on roofs they can stand on | Flat-roof test (normal angle) at spawn; skip tilted roofs; fallback ground spot. | coded 2026-11-08, untested (flat-roof buildings only) |

## Batch D: survivors
| # | Item | Notes | Status |
|---|------|-------|--------|
| 19 | Better survivor models | Blender request; placeholder = current. | placeholder + Blender row 55 |
| 22 | Rope descent animation after truck stops | Rope drop + slow descent anim; depends on 19 (rig) and 21 (roof anchor). | coded, compiles, not play-tested |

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
| 7 | Base upgrade: Giga magnet | Activated ability, price + cooldown balanced vs economy (Balance sliders). Performance: do NOT move all orbs in one frame or physics; spread over frames (budgeted N orbs/frame), pull via simple lerp/curve with no colliders, merge orbs into value packets on arrival, cap simultaneous flying orbs, and despawn on reach. Depends on 6 (more orbs alive). | coded, compiles, not play-tested |
| 11 | Draw distance: "Giga" and "SuperShmupa" levels | Extend GraphicsApplier enum (append-only, saves). Ants far: LOD with static pose/low-rate animation, billboard or simple mesh, GPU instancing. Needs a perf test with a stress polygon (FPS stress polygon). | coded, compiles, not play-tested |

## Batch G: render bug investigation
| # | Item | Notes | Status |
|---|------|-------|--------|
| 24 | Day/night/fog/rain breaks textures | Debug-set time hid it. Repro with time x20 timelapse, drive across biomes/POIs, capture screenshots at intervals, compare. Suspects: fog/ambient transitions, PS1 shader stages, weather particle materials. Write a repro script/overlay command in DebugOptions. | todo |

## Batch H: level-up and kill-streak additions (added 2026-11-08)
| # | Item | Notes | Status |
|---|------|-------|--------|
| 27 | "НОВЫЙ УРОВЕНЬ" screen shows the level's free bonus | Text next to the title: this level gives +damage and +truck HP (show the exact numbers from the level formula). | coded, compiles, not play-tested |
| 28 | Kill streak at S tier: downgrade instead of vanishing | When the timer runs out at S (and higher: SS/SSS), drop one tier and restart the timer; below S keep current behaviour unless told otherwise. See kill-streaks.md. Decide: does each tier have its own timer length? | coded, compiles, not play-tested |
| 29 | Level-up cards: "НА ГРУЗОВИКЕ:" lists exact numbers | Show the total value gained per card type (same data as the "C" stats screen), not only the pick count. Reuse the stat computation from the C screen. UiAudit afterwards. | coded, compiles, not play-tested |
| 30 | Level 25 SUPER CARD choice (pick 1 of 3) | (a) +1 second breath = one death avoidance; (b) +1 card choice at every level-up until end of game; (c) ALL bullets (not rockets) pierce 1 extra target: fire/poison/electric/freeze procs on both 1st and 2nd target, EXPLOSIVE ammo explodes only on the last target; stacks with PIERCING ammo (adds +1 to its count). Needs a super-card slot in the save, a level-25 trigger, and an entry in special-cards.md (the planned pierce card overlaps with (c)). | coded, compiles, not play-tested |

Decisions for H: (28) each tier has its own timer, and the fade speeds up with each consecutive downgrade (S->A faster than S sustain, A->B faster still; resets when kills continue; exact curve tuned in test). (30a) death avoidance is once per run, kept when the truck is changed, and stacks with the buyable SECONDS BREATH perk (separate extra charge). (30c) extra pierce applies to physical bullets; game has only bullets and rockets (no raycast weapons), so bullets only.

## Batch I: ant vs building collision audit (added 2026-11-08)
| # | Item | Notes | Status |
|---|------|-------|--------|
| 31 | Verify no ant type walks through buildings (villages, cities, all POI building kinds, all 5 demolition stages) | Plan: test polygon / POI test with each ant type (worker, soldier, light soldier, shield, giants/abominations, elites, flying if any) sent through each building prefab. Check colliders exist on every building kind and stage (ruins stage included), that ants steer/path around them (not just physics), and that destroyed stages remove or shrink colliders correctly. Fix: add missing colliders / obstacle avoidance. Do this after batch C (new buildings and crates add colliders). Record a table of building kind x ant type results. | coded, scene rebuilt, not play-tested |
| 32 | Queen sometimes walks through buildings/trees | Reported: seems to start after a change of direction. Repro with a queen near obstacles (test polygon), log position vs collider overlap. Suspects: queen flee/found state switching movement mode (steering or CharacterController/rigidbody toggled off), a teleport-style move, or large body radius vs obstacle avoidance. Fix together with item 31. | coded, scene rebuilt, not play-tested |
| 33 | Queen blood spill x2 less frequent | Find the queen blood decal/FX spawn interval and double it. | todo |

## Suggested order
A -> B(8, 13, 10) -> C -> D -> E -> F(7, then 11) -> G (G may run in parallel with anything as a timelapse test, as it needs only play-mode time).
Blender briefs to write early (long lead): buildings (1), crates (25), survivors (19), ammo belts (10).

## Decisions (answered 2026-11-08)
- 23: LMB fires all weapons as before; a number key fires that specific weapon immediately.
- 3: two NEW big maze cities, not existing ones scaled: one between Грушевка and Вербовка; one replacing the Чистые пруды / Слобода / etc. cluster (remove or move nearby villages so the layout looks clean). Needs a look at the town list in MAP_POI.md / TownSystem before placing.
- 7: Giga magnet is a purchasable base building (like the radar). Cooldown in real seconds, but scaled by game time speed (F2 / 0 speed-up affects it, i.e. use scaled deltaTime).
- 11: Giga = 1.2x the previous top draw distance; SuperShmupa = 1.2x Giga (assumed, adjust after a perf test).

## Implementation log
- 2026-11-08: plan written; decisions for 23/3/7/11 recorded; batch H (27-30) added and decided; batch I (31) added; 32-33 added to batch I.
- 2026-11-08: batch A started: 6, 12, 20, 23 coded (offline compile OK, not play-tested, not committed because the files already had unrelated uncommitted edits); 5 and 9 need more info.
- 2026-11-08: batch B coded (8, 13, mudflaps of 10); compiles offline, not play-tested.
- 2026-11-08: batch C partly coded: 21, 25, 26. Open: 1, 2, 3 (need scene rebuild + Blender), 4 (needs a look at where hills settle in POIs).
- 2026-11-08: batch H coded: 27/29 (level-up hint + two-line stamps), 28 (KillStreak downgrade), 30 (UpgradeSystem super offer at level 25, TruckState.superCard/superBreath, pierce+1 in ProjectileSystem.Fire, extra pick per level-up; "+1 card choice" read as one more pick per level-up). 4, 5 done. Not play-tested.
- 2026-11-08: 33 coded (queen hit-spill interval 0.25->0.5 s, trail gaps x2). 32/31: ants are blocked only by PoiBuilding boxes (PushOut), not trees/village props; fast steps could tunnel through a wall (shallowest-axis push) -> AntManager.PushOutOfBuildings sub-steps. Trees: ants have no tree collision at all (open question). Not play-tested.
- 2026-11-08: quest chain 14-18 coded in StartQuest (defend 6 -> angry 3 hills + 3 queens -> prepared radar mk1 + wall layer -> Штаб -> warhead have + launch; sequential, polled by StartQuest.Tick 1 Hz, HUD board shows the current one). Old saves: defend goal 10->6, queens start at 0. Rewards = share of the opening quest full reward (StartQuest.RewardShare).
- 2026-11-08: 7 coded (GIGA_MAGNET.md). 11 coded as two extra steps of the day view-distance slider (halves 7, 8 = x3.6, x4.32; camera far clip follows fog end); far-ant LOD change NOT done (ant view slider already goes to x10).
- 2026-11-08: 9 done (removed PL_AmmoBox pair in TruckPlatforms standard kit). 22 coded: SurvivorRopeDrop (TownProps.cs) lowers the roof survivors on ropes at 0.9 m/s, then they run to the truck. 19: only the Blender request (row 55); placeholder unchanged.
- 2026-11-08: 2/3 coded + scene rebuilt: PoiKind.City=5 (maze city, 5x5 cells of L/U slabs, avenues, ~58 buildings) at (871,1159) and (314,2475) (village centres moved onto the targets, villages under the footprint removed); Town size tiers 0..2 (+35 m half extent per tier, extra block rings; PoiSite.tier). 31/32: ants are now pushed out of trees, houses and rocks too (MapDestructibles.PushOut + DestructibleChunk grid, radius capped 1.5 m); 30b is a fourth card at every level-up. Item 1 (more building types) only partly: 9-storey towers in cities, no new geometry.
- 2026-11-08: 10 coded (piercing crate belt hangs from a pivot with AmmoBeltSway, a world-acceleration pendulum; gun-belt models still need Blender). 19 placeholder survivor got hands, boots, belt, backpack, hat/hood (Blender row 55 still open). 11: existing LODGroup (3 levels, cull at 0.4% screen height) + frozen far animation already cover the longer view; no further change. 24 not reproduced in x20/x40 timelapses; needs the user's screenshot/description.
- 2026-11-08: 24 diagnosed from FromUser/44.png: in the build, terrain/grass did not fade into fog while PS1 objects did (white silhouettes). Cause: GraphicsSettings fog stripping was Automatic, and the scene is saved with fog off (fog is switched on in code), so the fog shader variants were stripped from the build. Set `m_FogStripping: 1` (custom, keep all). Editor never showed it. Needs a new build to confirm. 1: POI buildings are procedural (damage stages), so extra detail went into `PoiGeometry.Details` (rear balconies, door canopies, stair head, vents, TV antenna, shop/club sign board); bus stop, kiosk, phone booth, swings already existed as props. 19: Blender `Survivor_A-D_Sit.fbx` wired.
- 2026-11-08: 10: `GunBelt.Attach` (Weapons/GunBelt.cs) hangs a swinging brass-round belt (9 rounds on a link strip, AmmoBeltSway pendulum, world-hanging) on the pitch node of maxim/dshk/kpvt/zu23 guns; procedural, spawned fine in play, not eyeballed up close. 19: rope-pose survivors delivered and wired. Missiles (row 46) skipped: the procedural lathe missiles are already detailed; the other open Blender rows are optional kits with working procedural fallbacks and no loader in code.
- 2026-11-08: Blender kit batch (Assets/Resources/Kit, loader Towns/KitModel.cs, procedural fallback everywhere): TWN pump/wreck/crate/flare/mounds/tunnel/resin/sandbags/lamp/flag, BS radar 1-2, ENG exhaust/turbo/block, CARROT_ROD, SKILL caltrop/ice, SU_Diff. Not done (the procedural builders ARE the system): armor plates (34), dozer (35), tires (11), track unit (30), wall tier 2 (20), hangar 2 exits (25), hills on POI (47), secret base (50), ruins/debris (29), giants parts (12/28), flora (45), UI sprites (3), night eyes (7), missiles (46), outpost tower.
- 2026-11-08: dozer models DZ_Bars/Blade/Tank wired (ArmorKit.Builder.Model, per-chassis width stretch). FIX: Blender kit FBX roots carry a -90 deg X axis rotation; KitModel.Spawn/SpawnWith now keep it (it was overwritten with identity, so earlier kit models may have been lying on their side) and BakedMesh/DebrisSystem bake it. SU_Diff and Debris FBX set readable. Per-axis Spawn scale is given in Unity axes (x, up, forward).
- 2026-11-09: 10: gun belts rebuilt: one belt per barrel (x2 = 2, x4 = 4), each hangs from the outer face of its ammo box (anchors computed from the gun_families_g.py box numbers by model prefix, single-gun side read from the mesh bounds since FBX x is mirrored). Checked in Play on the Maxim x2 (close-up render); x1/x4 not eyeballed.
