# Gun trailers (EXPERIMENTAL)

**Status:** v2 (2026-10-31): two small trailers OR one heavy tandem trailer (MLRS), new Blender models, sprung deck, own health + 3 armor tiers, lost when destroyed. Compiles; buy/fit/armor/bites/destruction checked in Play Mode via scripts. Feel, balance and the garage page not judged by a human.

Why: a single truck with a pyramid of big guns on the bed looked unrealistic. Gun trailers carry additional guns instead. User sketch: small flat single-axle trailer, drawbar on the left, tail light at the rear, the turret on top of the bed.

## Where the code is
| What | File |
|---|---|
| Trailers, hitch kinematics, force on the truck, placeholder boxes | `Assets/Scripts/Game/Truck/TruckTrailers.cs` (component added to the truck in `TruckEntity.Awake`, `entity.Trailers`) |
| Trailer gun sockets as extra mounts after the truck's own | `TruckWeapons`: `TruckMountCount`, `IsTrailerMount`, `TrailerOfMount`, `SetTrailerMounts`, `ChooseTrailerSpacers` / `AnalyzeTrailer` |
| Trailer count, trailer guns, preview, save/restore, death | `TruckLoadout` (`TrailerCount`, `SetTrailerCount`, `trailerParts`, `Restore(..., trailerCount, trailerIds)`) |
| Purchase | `WorldActions.TryBuyTrailer`, `TrailerPrice` |
| Garage page "Прицепы", mount buttons "Прицеп N", hotspots | `GarageView` (`Place.Trailers`) |
| Save fields | `TruckState.trailers`, `TruckState.trailerWeapons` (old saves: 0 / null) |
| Tunables (F3 panel, third column "Прицепы (опыт)") | `DriveTuning`: `trailerMassScale`, `trailerDragScale`, `trailerSteerPenalty`, `trailerMaxAngle`; steering penalty applied in `CarController` |
| Gate stays open while a trailer is in it | `BaseController.GateTrailerOverlap` |
| Models | `Assets/Resources/Trailer/TR_Gun_Trailer.fbx` (small), `TR_Heavy_Trailer.fbx` (heavy); built by `Docs/Blender/scripts/build_trailers.py` (Blender scene "TrailerV2"); Blender request row 23 |
| Health, armor, destruction | `TruckTrailers` (`Damage`, `Blast`, `SetArmor`, `Repair`, `Destroyed` event), `TruckLoadout.OnTrailerDestroyed` / `TrailerLost` event, `WorldActions.TryBuyHeavyTrailer` / `TryBuyTrailerArmor`, base repair in `WorldActions.Repair` |
| Ant bites / blasts | `AntManager.HandleTruckContact` -> `TrailerContact`; `Detonate` / `Surface` call `Trailers.Blast` |
| HUD bars, "trailer destroyed" toast | `GameUI.UpdateTrailerBars` / `OnTrailerLost` |

## Rules
- Price: first trailer **600** bio, second **1100** (racks cost 200/450/800; a trailer is a platform that also costs speed and steering). Max **2**; the second hangs behind the first. No selling / unhitching.
- A trailer carries **one gun** on `Sock_TrailerGun`. Mount indices: truck mounts first, then trailer 1, trailer 2 (e.g. single platform + 2 trailers = mounts 0, 1, 2). Everything that works per mount (weapon list, ammo selector Q/X, manual fire switches, range ring, target switching) sees them as normal mounts.
- Weapon rules on trailer mounts: same purchase / inventory / storage rules as the truck (GARAGE_WEAPONS.md). The **chassis weight gate (NEW_GUNS.md) does not apply** to a trailer gun (the weight is on the trailer's axle).
- Truck death: trailers are lost with the truck (like platforms, cards and chassis). Guns installed on trailers are lost like installed truck guns; stored ones stay. Base lost: everything wiped as before.
- Save/load: trailer count and trailer gun ids are saved; after load the train is straight behind the truck.
- Preview: choosing "Прицеп" in the garage puts it on the truck for a look (the buy button pays); cancel removes it. Previewing trailer 2 with none owned shows both, but buying needs the first.
- Gate and hangar: the train drives through; trailers have no colliders, so walls and the closing gate do not stop them, and the gate stays open while a trailer is in the opening. They are not folded or unhitched in the hangar (garage view shows them straight behind the truck, camera orbit is unchanged).
- ~~Ants: trailers cannot be hit~~ (v1). v2 rules below.

## v2 rules (2026-10-31)
- **Layout:** `TruckState.trailers` / `ParkedTruck.trailers` is a layout code: 0..2 small trailers, **3 = one heavy trailer** (`TruckTrailers.HeavyLayout`). Old saves (0..2) load unchanged. Heavy: **6000** bio, only bought with no small trailers (and the other way round; the garage says "Сначала сними ..."). Removing it: the same "Снять прицеп" button, no refund.
- **What fits:** small trailer = payload 1.5 t **plus the rotary "Буря-6"** (user: "vulkan, why not?"; 2.5 t but no real recoil) — any `rotary_*` id. Heavy trailer = up to **9 t**: BM-13, BM-21, TOS-1A, Uragan (9K57), Smerch (9K58 = `rocket_block_12`), howitzers. `TruckTrailers.FitProblem`, used by `TruckWeapons.FitProblem` for trailer mounts. Going heavy -> small puts an unfit gun to storage (`ReinstallTrailerWeapons`).
- **Mass / steering:** heavy frame 1600 kg (+ gun weight); steering penalty counts the heavy trailer as two. A GAZ-AA still pulls a TOS-1A trailer (7.6 t) at ~24 km/h on the polygon (force caps), so no truck gate.
- **Health:** small 120, heavy 260 (stock truck 100). Armor tiers 1-3 per trailer: ~~health x1.25/1.5/1.8~~ (dropped 2026-11-01: armor is now breakable plates with a durability in hits, see ARMOR_PLATES.md), damage taken x0.8/0.65/0.5; prices small 400/800/1400, heavy 800/1600/2800 (garage rows "Броня прицепа N"). Model shows `Armor_1..N` (skirts, glacis + rear plate, deck bulwarks).
- **Damage:** an ant whose nearest hull point is a trailer (deck box + wheels + narrow drawbar) is held off it and bites it (same bite damage as on the truck, armor applies). Exploder / burrow-pop blasts hit trailers in radius. No roadkill by trailers, projectiles do not hit them.
- **Destroyed:** explosion puff + sound, the trailer and its gun are gone (stock -1, like a truck death), the one behind closes up onto the hook, toast "Прицеп уничтожен ...". Below 35% it smokes and its HUD bar blinks. Never destroyed during a garage preview (clamped to 1).
- **Repair:** in the base heal zone at the truck's pace (same share of max per second). Not by the Repair skill (Y).
- **HUD:** one bar per trailer right of the truck's health bar ("Прицеп N" / "Тяжёлый"), hidden without trailers.
- **Save:** `TruckState.trailerHealth` (float[]), `trailerArmor` (int[]), same in `ParkedTruck`; null = full / no armor. Written on every change (`TruckTrailers.Persist`, not during a preview).

## Suspension (v2)
The FBX keeps the sprung parts (`TR_Body`, `Armor_*`, `Sock_TrailerGun`) flat under the root; at runtime they move under a "Body" pivot at the hitch. Each frame a spring-damper (small: 2.2 Hz, ζ 0.3; heavy: 1.6 Hz, ζ 0.45; 8 cm bump stops) gives heave from the axle's vertical acceleration (bumps) and roll that leans out of turns (~1° at 24 km/h in a turn); heave shows as a nod about the hitch. Wheels follow the ground faster than before (rate 18). The gun sits on the sprung body, so it bobs with the deck.

## How the trailer moves
Not a rigid body. Each frame (in `LateUpdate`, from the interpolated truck pose, so it never jitters against the truck) the pose is solved from the hitch point: rigid drawbar of length L (hitch to axle) and an axle that only rolls along the trailer's heading (`roll distance s = d_along - sqrt(L² - d_perp²)`), so it cuts corners and swings out behind like a real one and also jack-knifes in reverse. The angle to what pulls it is clamped to `trailerMaxAngle` (75°). Height / pitch / roll come from raycasts under the axle and both wheels (smoothed). Wheels roll with the axle's distance. Teleports (>6 m in a frame, respawn, count change) put the train straight behind the truck.
Force on the truck (`UpdateHitchForce`, applied at the hook every physics step): trailers' mass × their smoothed acceleration along the drawbar (pulls back when the truck accelerates, pushes forward when it brakes), rolling resistance (`DriveTuning.RollOf(surface)` × `trailerDragScale`), 30% of the lateral inertia; capped at 0.3 g of trailer mass and low-passed. Mass: 450 kg frame + 220 kg when a gun is on it, × `trailerMassScale`. Turning penalty: steering lock −8% per trailer (`trailerSteerPenalty`).

## Decisions and deviations
| Decision | Why |
|---|---|
| Kinematic follow instead of rigid bodies + joints | Stable by construction (cannot flip or jitter); WheelCollider trailers on this truck setup would be a tuning project of its own. Cost: no collisions, no wheel physics of its own. |
| Pose in `LateUpdate`, forces in `FixedUpdate` | Trailer moves with the truck's interpolated pose; forces use smoothed values from the last frame. |
| Trailer guns use the lowest spacer stack, clearance against the deck and the truck body (straight pose) | The cab-roof rule (axis ≥ cab roof + 0.35 m) of `ChooseSpacers` would put the gun on a 3 m tower on a low trailer. |
| Trailer sockets appended to `TruckWeapons.mounts`, trailer guns kept apart in `TruckLoadout.trailerParts` | Truck mount count changes with platform / chassis; keeping the trailer guns separate stops them shifting index when the platform changes; they are reinstalled after every refit. |
| Truck death loses trailers | Same as platforms and chassis (all reset); no separate rule to remember. |
| Force caps, accel clamp (8 m/s²), lateral 30% | First version pulled the truck down from 30 to 4 km/h in a full-lock turn (jack-knife clamp jumps counted as acceleration). |
| Model in `Resources/Trailer/` | Loaded at runtime like the turret lamp; no scene rebuild needed. |
| Model built through the Blender MCP | v1: scene collection `Trailer_Build`. v2: script `Docs/Blender/scripts/build_trailers.py`, own Blender scene "TrailerV2" (does not touch other work in the open file), same FBX settings as `ps1_lowpoly.export_fbx`. |
| v2 colours: army olive like the truck bodies (`Trailer_*` materials) | The old mint `P_CarGreen` looked like a garden trailer. Material names contain "Trailer" so Ps1Style gives them the paint tile. |
| No nested empties in the FBX, Body pivot built at runtime | With `bake_space_transform` children of a non-origin empty came out with swapped axes on re-import. |
| Heavy trailer replaces the pair, not a third kind of train | User's request: "two trailers or 1 big trailer". |
| Trailer gun lost with a destroyed trailer | User: "if its destroyed - it lost and you need to buy new one"; consistent with truck death. |

## Known gaps
- No collisions: trailers pass through scenery, walls and the gate leaves (the truck is still stopped by them), so a train can swing through a wall in a tight turn.
- Not tested: reverse driving with trailers, very steep slopes / water, driving with the second trailer in a village, ants on top of the trailer, multiplayer, big trucks (only the GAZ-AA was driven; trailers are 1340 kg with guns, nearly the GAZ-AA's own weight, so it is slow: ~45 km/h on grass with 2 trailers). Balance of the prices untested.
- Clearance of trailer guns is computed with the trailer straight; in a turn the barrel can clip the truck.
- Turret headlight is only on mount 0. The F3 mass slider reaches the trailer every 30 frames.
- Garage camera framing is unchanged; with two trailers the far one is at the edge of the orbit view. Hotspot labels overlap (already true with many mounts).
- v2 models are ~1.8k / 2.6k tris; the Blender agent may restyle them (keep names: Hitch, Hitch_Rear, Sock_TrailerGun, TR_Body, Armor_1..3, Axle, Wheel_* with origin at the wheel centre; all directly under the root).
- Tail lights glow with the headlights and brake (TruckLights, 2026-11-01); no light source of their own.
- v2 gaps: ammo belts are per mount index, so when trailer 1 is destroyed trailer 2's gun inherits mount 1's belt slots; heavy-trailer deck clearance box is a guess (6.5 x 2.4 m); suspension heave is only driven by ground changes (flat polygon shows 0); ants mostly still go for the truck (trailer bites happen when the trailer is the nearest hull); no wreck left behind; the garage page with armor rows and the HUD bars after the label shortening were not looked at by a human.
- `DriveTuningDefaults.json` was not regenerated: "reset to defaults" leaves the four new trailer values as they are.

## Process notes
- No scene rebuild needed (trailers and their component are created at runtime).
- Test: `NewGame(slot)`, `baseController.State.storage = 9000`, `WorldActions.TryBuyTrailer(playerId)` twice, `WorldActions.TryPurchasePart(pid, "weapon_spas12", truck.Weapons.TruckMountCount)` for trailer 1, `+1` for trailer 2; `truck.Trailers.Report()` prints angles / forces. Drive with `DebugOptions.manualOverride` as in DRIVING.md.
- Files deliberately left out of the commit: `SampleScene.unity` and the many other uncommitted changes of parallel sessions.

## Implementation log
- 2026-10-17: Blender model `TR_Gun_Trailer` via the MCP; `TruckTrailers`, extra mounts, loadout / save / preview / death handling, garage "Прицепы" page, F3 sliders, gate hold-open. Play-tested: drive (straight, circle at 30 km/h, trailer angles 14-20°, clamp at 75° when stuck against a wall), guns on all three mounts fired at ants, platform / chassis preview refits keep trailer guns, save round trip, death, gate with a 2-trailer train.
- 2026-10-28: trailers can be removed in the garage (last one only, no refund; WorldActions.TryRemoveTrailer). A hidden truck is towed from the last trailer's rear coupling (TruckTrailers.RearHook), not from the truck's hitch. Untested in Play Mode.
- 2026-10-31 (v2): new small + heavy models (Blender MCP, `build_trailers.py`), olive colours, sprung deck, heavy tandem trailer (6000 bio, MLRS), rotary gun allowed on the small one, trailer health / armor tiers / destruction / base repair / HUD bars / ant bites and blasts, save fields `trailerHealth` / `trailerArmor`. Play Mode via eval scripts on the test polygon: buy rules and fit messages, TOS-1A on the heavy, armor 0->2 (260->390 hp, plates shown), driving with body roll, soldier bites took trailer hp, base heal refilled it, destroying trailer 1 of 2 dropped its minigun and moved trailer 2 up. Test slot deleted.
- 2026-11-01: armor plates break off by hits and are lost at 0, procedural plate pieces replace the FBX `Armor_*` (hidden), no health bonus; small-trailer fender box poking through the tyre removed from the model (ARMOR_PLATES.md).
- 2026-11-01 (v2.1): colours darkened to the truck bodies' olive (v2 came out pale mint with an orange deck) and at runtime `Trailer_Olive` / `Trailer_OliveDark` take the towing truck's body colour (`TruckTrailers.Paint`, property block); jockey wheels swung up along the drawbar, stabiliser / outrigger legs wound up (v2 hung near the ground), bolted gun ring, deck straps, safety chains, toolbox, side reflectors. Both FBX re-exported via the Blender MCP.
- 2026-10-31: trailer payload 1.5 t by `WeaponDefinition.WeightKg` (was the curb-weight gate), real gun weight in trailer mass, prices 1500 / 4000. See WEAPON_PLATFORMS.md.
- 2026-11-08: trailer max health = own base (120 small / 260 heavy) + 50% of the towing truck's max health (`TruckTrailers.MaxOf`, `TruckHealthShare`); upgrading truck health toughens trailers (current health is kept, repair fills the new max). Saved trailer health is no longer clamped on load. Garage shop text mentions the bonus. Director rating already reads `MaxHealthOf`. Not play-tested.
- 2026-11-09: garage preview showed every trailer inside the truck: the garage runs at timeScale 0 (`GameManager.GarageTimeFactor = 0`) and `TruckTrailers.LateUpdate` returned on `dt <= 0` before the snap, so a new trailer stayed at the world origin. A pending snap now runs with frozen time too. Not seen in Play Mode.

- 2026-11-12: Bug fix: trailers now follow the player across chassis changes (Park no longer stores them; Unpark carries current trailers, guns, condition). Old saves with parked trailers still restore.
