# Command center and mini-nuke

Status: implemented and play-tested 2026-11-03 (launch, siren, missile camera, blast, cooldown rush).

## Where the code is
- `Base/CommandCenter.cs`: state, placeholder building (bunker, radar dish, antenna, silo hatch), launch, flight, blast, debug helpers.
- `Base/NukeFx.cs`: flash, shockwave, mushroom cloud, fire/smoke, scorch mesh, siren, trail.
- `Base/NukeCam.cs`: missile follow camera (K in flight); `CameraFollow.LateUpdate` hands the camera to it while active.
- Siren clip: `Resources/Sfx/nuke_siren.ogg` (public domain, see SFX_AND_LICENSES.md); the old synthesized siren stays as fallback.
- `Ants/AnthillSystem.Nuke.cs`: hill and ant group damage in radius.
- `Base/BaseUpgrades.cs`: constants (prices, cooldown, radius). `Core/WorldActions.cs`: `TryBuildCommandCenter`, `TryBuyWarhead`, `TryLaunchNuke`.
- `UI/BaseWindow.cs`: tab "Штаб". `Ants/MinimapUI.cs`: targeting on the big map. `Ants/DebugOverlay.cs`: 3 debug buttons.
- Save: `BaseState.commandCenter`, `nukeWarheads`, `nukeCooldown` (no version bump).

## Decisions
| Topic | Decision |
|---|---|
| Price | Building 5000, warhead 1800 (max 2 held), cooldown 600 s |
| Radius | 160 m; target >= 300 m from base and every truck |
| Flight | dist/220 clamped 12-45 s, 3 s pre-launch with siren; arc apex 250-1200 m |
| Ants | non-giants die; giants lose 90% (centre) to 40% (edge) of max HP via normal ApplyDamage (XP/bio/stats flow) |
| Hills | core (65%) loses all population, outer keeps 40%; hill HP damaged; mounds splashed |
| Props | `MapDestructibles.Blast` |
| Truck | takes 1.5x..0.6x max HP in radius |
| Key | K at base (truck within 12 m), or BaseWindow button; map click then ПУСК |
| Siren | recorded civil-defence waver siren (60 s), 0.8 volume, 35% 3D, fades out over 1.6 s at blast |
| Missile camera | K while the missile flies (toggle). Mouse orbits, wheel = distance 20-300 m. When the descending missile is < 650 m above the target the camera stops and parks 760 m from the target, 170 m up, looking at it; mouse still orbits. Returns to the truck 14 s after the blast or on K |
| Cooldown rush | Штаб tab card "Ускорить": 90 bio per remaining minute (full 10 min = 900 bio, x Balance price multiplier, min 5) -> cooldown 0. `BaseUpgrades.NukeRushPrice`, `WorldActions.TryRushNukeCooldown` |

## Known gaps
- Unmaterialized (abstract) ants give no XP/bio.
- Craters/fire not saved; in-flight missile not saved.
- Placeholder primitives, no Blender model.
- Prop-blast performance spike untested; damage-number spam possible.
- Missile camera ignores terrain/buildings in its path (it parks high, so in practice nothing blocks it).
- Truck can drive into the radius during flight and will be hit.
- Base is never in radius, so no base damage.

## Implementation log
- 2026-10-28: first implementation (uncompiled).
- 2026-11-03: play-tested. Siren replaced with a recorded public-domain siren; missile camera (K in flight, NukeCam.cs); cooldown rush for bio (Штаб tab). Tested: siren plays and fades, camera follows, parks ~740 m away at ~350 m height and frames the mushroom, returns to the truck; rush at 450 s left cost 675 bio and zeroed the cooldown. UiAudit: the rush card has only the findings every BaseWindow card has (card helper sizes 26/23/<size=21>, pre-UI-rules).

## Warhead kinds (2026-11-04)
| Kind | Price | Stock | Reload | Zone | What it does |
|---|---|---|---|---|---|
| Мини-ядерная (Nuke) | 1350 | 2 | 10 min | 160 m | as before (siren, mushroom) + dirt ejecta, rolling cap |
| Искандер | 600 | 3 | 4 min | 75 m | one heavy conventional blast: 8-30 s flight, dark smoke column, kills non-giants, giants -80%..-30% HP, hills hit at power 0.8 |
| Кассетная | 850 | 3 | 6 min | 190 m scatter | carrier opens at 90% of the flight, 28 bomblets fall over the disc (1.6-3.2 s), each a 24 m blast (kills non-giants, small damage to giants/hills, own fire patch) |
- Code: `BaseUpgrades.cs` (`WarheadKind`, `WarheadInfo`), `CommandCenter` (stock per kind, `Selected`, `Explode(spec)`, bomblets, procedural lathe missile models), `NukeFx` (styles Nuke/Heavy/Bomblet), `Штаб` tab (card per kind: buy + select), map targeting shows the selected kind and its radius. Save: `BaseState.iskanderWarheads/clusterWarheads` (old saves 0).
- Ballistics: a cubic Bezier (leaves the silo vertically, comes down nearly vertically) flown with an accelerating time curve (`t = 2s^2 - s^3`): slow off the pad, fast in the dive. Per-kind speed and apex (Iskander flat and fast, nuke high). `MissileDescending` is now derived from the height trend.
- Exhaust: puffs are laid along the path between frames (no gaps at 200+ m/s): hot flame, fat smoke column that lingers ~20 s, sparks; missile has a flickering flame cone and a point light.
- Burning ground: every blast adds a fire zone (`NukeFx.AddFire`: nuke r115 150 s, Iskander r48 70 s, bomblet r14 28 s). Flames and smoke on the whole disc, every 0.5 s ants inside catch fire (`ApplyBurn`) and trucks take 0.6% max HP; weaker in the last 30%. Scorch decals stay (cap 40). Not saved.
- Known gaps: models are procedural (Blender row 46); cluster bomblets use sphere placeholders; not play-tested (compiled offline only); fire zones and bomblets are not saved.
- Implementation log: 2026-11-04 warhead kinds, ballistics, FX, burning ground.
- 2026-11-04 (2): per-rocket reload (`CommandCenter.CooldownOf(kind)`, saved as `nukeCooldown/iskanderCooldown/clusterCooldown`; rush per kind via `WorldActions.TryRushCooldown`, price `BaseUpgrades.RushPrice` x `WarheadInfo.RushFactor`); per-rocket minimum target range (`WarheadInfo.MinRange`: nuke 300, Iskander 150, cluster 260 m from base and every truck; amber ring on the map while targeting); K map panel has three rocket buttons (stock + reload each), details, ПУСК/ОТМЕНА and УСКОРИТЬ; K opens the map even if the selected rocket is reloading (switches to a ready one); Esc closes the big map first (`MinimapUI.CloseRequested`). Missile models: `Lathe` winding was inside-out (outer faces culled, the cause of the "broken" look) - fixed; added swept fins/canards (`PlateMesh`), seams, raceway, antenna, per-kind details (hazard bands, verniers, seeker, gas vanes, six dispenser tubes). Not play-tested.
- 2026-11-04 (3): field uplink upgrade ("Узел полевой связи", 2250 bio, one-time, needs the building): with it K / the map launch works anywhere, without it only within 12 m of the base. `CommandCenter.FieldUplink`, `WorldActions.TryBuyFieldUplink`, `BaseState.fieldUplink` (old saves false), Штаб tab card, Help text updated. Target rules (min range from base and every truck) unchanged. Compiled? not yet; not play-tested.
- 2026-11-04 (4): K map overlap fix: the launch panel replaces the legend (legend hidden while targeting, panel at the top of the column) instead of drawing over it; top-right HUD (stats/target mode/ammo) hidden while the big map is open (`GameUI.HideRightColumnUnderMap`). Play-tested + UiAudit at 0.6/0.8/1.2: no findings on the map.
- 2026-11-04 (5): rocket-kill orbs (ants and hill blasts) are manual pickups: `BiomassSystem.ManualDrops` during `Explode`, no magnet pull, 4 m touch radius, never merged with normal orbs. Not play-tested.
- 2026-11-04 (6): command center is now one Blender multi-building (`Assets/Resources/Base/CC_Complex.fbx`, source `blenderStuff/Base/scripts/cc_complex.py`): 48x32 m pad at base (-38,44) turned 180 deg, silo 13 m from its centre (`SiloLocal` moved to (-51,0,44)), hatches slide along their own side, dish spins, beacon blinks, box colliders on bunker/generator/radar/comms. Radar T2/T3, depot and two build plots (`HiddenPieces`) are in the model but switched off until their upgrades exist. Procedural bunker/silo placeholders removed. Play-tested (look, hatch, dish).
- 2026-11-08: burning ground (all three warheads) now burns a share of max HP per second: ants and hills lose nuke 3 %, Iskander 2 %, bomblet 1 % per second (x fade; `Spec.firePct`, `NukeFx` tick, `AnthillSystem.BurnHillsPercent`), replacing the flat 6 dps burn. Iskander and cluster (`Spec.scaled`) now multiply giant damage, hill damage and burn share by the launching truck's damage modifier (`TruckStats.DamageMultiplier`: cards, level bonus, parts) and giants also by the very-easy bonus. The nuke is unchanged by modifiers. Hill/giant population loss in `NukeBlast` clamps at 0 when power > 1. Not play-tested.
- 2026-11-08: the strike target is a materialization viewpoint (`AntManager.RevealActive/RevealPoint`, read by `DistanceToPlayers`): from launch until 10 s after the last blast (and while cluster bomblets fall) the ants around the target are loaded, so the missile camera sees them and the blast kills them as real bodies (kills, XP, orbs). Costs part of the materialized-ant budget (800, closest first). Not play-tested.
- 2026-11-09: tactical nuke (not Iskander / bomblets) leaves radioactive ground for 5 min (`RadiationZones`, stepped by `NukeFx.Update`): ants and surviving hills inside burn (1.2 % max HP per 0.5 s, thins out in the last 30 s), `IsFreeSite` / `IsValidAnthillSpot` refuse the area and an expedition that arrives there turns back (`exp_fail how=radiation`). Not saved. Green haze puffs only; no truck damage yet.
- 2026-11-09: missile camera (K) fog fix: `Ps1Atmosphere` pushes fog end to 6000 m / start 2500 m while `NukeCam.Active`, so the view from hundreds of metres is no longer fogged out (was the normal 110-700 m fog). Not play-tested.
- 2026-11-09: nuke/Iskander more epic (`NukeFx`): travelling shock front (nuke to 2.3x radius over 4.5 s, Iskander 2x) calls `MapDestructibles.Wave` every 0.05 s so trees/props/houses beyond the kill radius break (falloff by distance; no sway, they either break or stay); flickering point light that fades with the fire; 90 embers; fire-lit cap underside; wider/denser cap and rim; condensation halo ring around the cap; shake/thump arrive after distance/340 m/s. `MaxPuffs` 3400. Compiles; not play-tested.
- 2026-11-09: nuke slow motion + detailed mushroom (`NukeFx`, `Slow` = 1.6): column time 7 to 11 s, puff lives, fireball, light fade, shock ring (7.5 s), halo (10 s), screen flash and linger (140 s) all slower. Mushroom is layered: rolling torus cap (hot underside), pale condensation top, fiery core, ribbed stem, dust foot, per-puff shade variation. `MaxPuffs` 5200. Compiles; not play-tested (watch FPS).
- 2026-11-09: missile trail: the flame is a jet ~24 m long behind the nozzle (narrowing), smoke starts only after it (`NukeFx.TrailSegment`, `gap`). Not play-tested.
- 2026-11-09: silo opening: the pad is solid, so the open hatch showed bare concrete. A black opening quad is laid over the hatch footprint (`CommandCenter.BuildPit`, from the hatch renderer bounds, shown only while the hatch is open) and during the pre-launch countdown the missile now rises out of it, nose first, before flight starts (`StepFlight`, clock < 0). No real shaft geometry (the FBX has none); a proper cut-out needs a Blender change to `CC_Complex`. Not play-tested: check the pit height on the pad (`pitY` = hatch bottom + 4 cm) and the footprint size.
- 2026-11-10: real silo pit replaces the fake quad. `CC_Complex.fbx` re-exported from live Blender: opening (9.4 x 9.2 m) cut in `CC_Pad`, new `CC_SiloPit` liner (15 m walls, floor, three ribs, dark trench; P_* materials). `CommandCenter.BuildPit` cuts terrain holes under the liner bounds (`TerrainData.SetHoles`, original cells saved and restored in `DestroyModel`/`OnDestroy`/`OnApplicationQuit`) and adds an invisible `SiloPitCap` collider at pad height over the opening + hole cells so the truck drives over it. Missile rise start is now `tailDepth + 5` m below the launch point. Compile-checked only, NOT play-tested: check hole cell size/spill beside the pad, the cap collider height, and that the FBX orientation still matches (hatches line up with the opening). The Blender source script is still missing from the repo (`blenderStuff/` absent); the edit was done live.
- 2026-11-10 (fix): the silo pit was invisible because the `CC_SiloPit` mesh in the FBX lies on its side (depth 15.5 m along the horizontal axis; seen as a raised box on the pad in the user's screenshot). `BuildPit` now stands it up about the shaft axis when its bounds are wider than tall, picking the sign that puts it below the pad. The FBX itself is still wrong: when re-exporting from Blender, rotate the liner so its depth runs along -Z (then this fix is a no-op). Compile-checked only; check the pit visually and the terrain hole footprint (should now be about 9.9 x 9.7 m).
- 2026-11-10 (fix 2): (1) the liner faces point outwards, so backface culling hid the shaft seen from above: `_Cull` is set to 0 on the liner's material instances (`BuildPit`). (2) Hatch slide side is now taken from the hatch renderer's position relative to the shaft axis in the parent's frame (`HatchSide`), not from mesh-local bounds, which the re-exported FBX (nodes rotated 180 deg) made unreliable. (3) Orbs of nuke / Iskander / cluster kills never pull in: ants hit by a blast get `Ant.manualLoot`, burning-ground ticks (`NukeFx`) set it and drop hill-burn loot as manual, and `GameManager.OnAntKilled` drops those orbs as manual (touch only, 4 m). The GigaMagnet still pulls manual orbs (deliberate player action). Compile-checked, not play-tested.
- 2026-11-10 (pit, radar): the pit stayed invisible because `CC_Silo`'s collar carries a solid flat disc across the opening (the pad itself is cut). `CommandCenter.OpenSiloLid` drops flat triangles inside 5.2 m of the shaft axis (all corners) from a private copy of the mesh (`CC_Complex.fbx` now `isReadable: 1`). Radar replaced by a new Blender lattice tower + tilted dish (`Resources/Base/CC_RadarDish.fbx`: `RadarTower`, `RadarDish`; `ReplaceRadar` hides the old T1/dish renderers, keeps the T1 box collider, spins the dish about world up). Compile-checked, not play-tested (check tower height vs collider, pit visible between open hatches).
- 2026-11-10: pit finally visible (play-tested render): the CC_Silo lid fan reached past the corner test, so flat triangles with centroid < 4.6 m are also dropped; Base/Pad slab renderer is replaced by four strips around the opening (CutBaseFloor/RestoreFloor). Earlier note that the lid disc was the only cause was wrong.

- 2026-11-12: Warheads Mk2 (kinds 3-5, WarheadInfo.Base maps to the Mk1 behaviour): nuke radius x1.5 (240 m, price 2400); Iskander Mk2 thermobaric (NukeFx.Style.Thermo, 105 m); cluster Mk2 splits into two carriers at 78% of the flight, each opens like Mk1 (30 m bomblets, more damage). Saved in BaseState.mk2Warheads/mk2Cooldowns. Untested in play.
