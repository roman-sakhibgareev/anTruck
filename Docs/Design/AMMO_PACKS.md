# Ammo packs and ammo types

> **Superseded 2026-10-17 by the ammo belt: see [AMMO_BELT.md](AMMO_BELT.md).** Packs, rounds, refill, the Q/Shift+Q/X selector and the old HUD strip are gone. Still valid here: the kinds and their numbers, prices per kind (now per belt slot), the free piercing shot, Blender pack models.

**Status:** six special kinds now (electric + frozen added 2026-10-17, compiled only, not seen in play; numbers unbalanced). Built and checked in Play Mode; Blender models AP_Explosive/Piercing/Poison/Fire (request #9) are now in use, textured, in the right slots on the GAZ-AA bed. Explosive and piercing rounds not seen hitting ants; balance untested.

## What it does
- **Standard** ammo is infinite and unchanged. Four special kinds: **Explosive** (burst, splash 2 m), **Piercing** (flies through one ant), **Poison** (stacking damage over time, max 3 stacks), **Fire** (the same, hotter and shorter).
- Special rounds are carried in **up to 4 ammo packs**. A pack is bought in the garage (place "Боеприпасы", or the "Пак 1-4" hotspots on the truck bed), holds **100 rounds of one kind**, and kinds mix freely: 4 packs of one kind = 400 rounds, 2+2 = 200 of each, or 100 each of four.
- All mounts draw from one pool per kind. **Each turret picks its own kind**: Tab chooses the turret, Q cycles its kind. One round is used per trigger pull (a shotgun's 8 pellets cost one round).
- When the selected kind runs out the turret falls back to standard automatically (toast + red HUD line).
- Packs **refill for free** while the truck is at the base. Dying loses them (like parts).
- HUD: an ammo strip under the weapon plate (top right): turret, kind (in its colour) and rounds left. Shown once a pack is installed.

## Numbers (`AmmoInfo`, `Weapons/AmmoType.cs`)
| Kind | Price per pack | Effect |
|---|---|---|
| Explosive | 40 | splash 2 m (the weapon's own if bigger), full damage; shotgun pellets deal 35% each |
| Piercing | 25 | passes through 1 ant, stops on the second, walls, hills, scenery |
| Poison | 35 | +1 stack per hit (max 3), 3 dmg/s per stack, 5 s, refreshed by each hit |
| Fire | 35 | +1 stack per hit (max 3), 6 dmg/s per stack, 3 s, refreshed by each hit |
| Electric | 40 | hit ant stunned 0.4 s; arc to the 3 nearest ants within 5 m for 50% of the round's damage, each stunned 0.4 s |
| Frozen | 20 (cheapest) | speed x0.45 for 3 s, refreshed by each hit (no stacking) |

Damage over time ticks every 0.5 s through `AntManager.Damage` (so shields, armoured elites and kill credit apply).

## Where the code is
- `Weapons/AmmoType.cs`: `AmmoType` enum, `AmmoInfo` (all numbers, names, colours, prices).
- `Truck/TruckAmmo.cs`: pack slots, counts, consume/refill, per-mount selection (PlayerPrefs `ammo.mount<N>`), garage preview, `Resolve(mount)` used by the fire path. Added to the truck at runtime by `TruckEntity.Awake` (no scene rebuild).
- `Truck/AmmoPackVisuals.cs`: bed slots and placeholder/Blender models, pack weight via `SetPayload("ammo")`.
- `Weapons/WeaponController.cs` (`Fire`), `Weapons/ProjectileSystem.cs` (per-projectile ammo, splash, pierce, tint), `AntManager.StatusEffects.cs` (`ApplyStatus`, `Shock`, `UpdateStatus`); `AntManager.cs` keeps the fields on `Ant`, shock scratch fields, and `stunUntil`/`slowUntil` application to movement.
- `Core/GameState.cs` (`TruckState.ammoPackType/ammoPackRounds`), `Core/WorldActions.cs` (`TryBuyAmmoPack`, `TryRemoveAmmoPack`), `UI/GarageView.cs` (`Place.Ammo`), `GameUI.cs` (strip), `LocalTruckInput.cs` (Q/Tab), `Base/BaseController.cs` (refill), `DebugOptions.cs` + `Ants/DebugOverlay.cs` (F1: infinite ammo, 4 packs, 10%, empty; ammo per mount in the report).

## Ant status development contract

- **Entry points:** `AntManager.StatusEffects.cs` contains ammo status application, skill bleeding/burn/stun/daze/slow, chain lightning and `UpdateStatus`. `AntManager.UpdateAnt` still schedules status updates; weapons and skills keep calling the same public methods.
- **Owned state:** effect timers/stacks/source attribution belong to each `Ant`. Scratch lists and the chain-lightning reentrancy flag remain in `AntManager.cs` at their original initialization location; serialized fields and the main script/meta are unchanged.
- **Dependencies:** AmmoInfo/SkillInfo tuning, Unity Time, TruckEntity source lookup, AmmoVfx, QueryRadius, manager settings and Damage. DamageNumbersFx context, shield bypass and SessionLog attribution preserve their existing ordering. This partial intentionally shares manager state; it does not provide an independent service boundary.
- **Focused check:** for an exact extraction, reconstruct the pre-edit source and compare the moved methods verbatim, then compile and query the incremental console. Changes to duration, stacks, damage or chain behavior need targeted isolated live checks under [current test rules](AGENT_WORKFLOW.md#workflow-rules); never follow historical player-save examples in older logs.

## Decisions and deviations
| Decision | Why |
|---|---|
| Pack = 100 rounds of one chosen kind, kinds mixable, one shared pool per kind | The user's spec; simpler than binding a pack to a turret |
| Selector state lives in `TruckAmmo`, not `TruckWeapons` (plan said `TruckWeapons`) | Keeps the weapon code untouched; it also needs the counts |
| Poison/fire numbers live in `AmmoInfo`, not in `AnthillSettings` (plan said settings) | `AnthillSettings` is a ScriptableObject asset: new fields need a migration. Move them there if tuning in the inspector is wanted |
| `TruckAmmo` and `AmmoPackVisuals` are added in `TruckEntity.Awake` instead of by `PrototypeSceneBuilder` | No scene rebuild needed. When Blender models arrive, add `AmmoPackVisuals` with `models` in the builder (like `tankVisuals`); the builder's one wins because Awake only adds a missing one |
| `SaveSystem.Version` stays 3 | Only new array fields on `TruckState`; old saves load with no packs |
| Packs are lost when the truck dies | They are part of the truck's state like parts (`ResetTruck`) |
| Explosive pellets cut to 35% | 8 bursting pellets per shotgun round would be absurd |
| Refill is free and instant while `AtBase` | The user said "for now"; a price can hook into `BaseController` next to the refill call |
| Standard remains the empty-pack value in the garage ("Пусто (снять пакет)") | One list row removes a pack; no refund |
| Electric = Explosive's price, Frozen cheapest | The user asked: electric as dear as explosive, frozen the cheapest |
| 2026-10-17: all pack prices cut ~3x: explosive 120->40, electric 120->40, poison 100->35, fire 100->35, piercing 80->25, frozen 60->20 | Start-of-game affordability. Ordering kept (frozen < piercing < poison=fire < electric=explosive). Single source `AmmoInfo.Price`; garage list and buy action read it (only 3 call sites), no card or difficulty multiplier applies |
| Electric arc is one jump from the hit ant (not a chain of chains), damage 50% | Keeps cost bounded; shotgun pellets each arc, so a shotgun round can arc 8 times (not capped, may be strong) |
| Stun = target speed 0 for 0.4 s, not an animation state | Simple; ants still turn/attack while stunned only if their attack doesn't need movement. Not checked |
| Arc damage uses a new damage-number kind `Electric` (blue); damage-number key multiplier 8 -> 16 | `Electric` index 4 would collide with the crit bit of the old key |
| New kinds have placeholder bed models (case with brass terminals / pale blue box); no Blender request yet | `AP_Electric` / `AP_Frozen` would use the existing `AP_<Type>` lookup if made |
| Q / Tab for the selector | Free keys; 1-3 are taken by the level-up cards |

## Known gaps
- Electric and frozen: compiled and constants checked via eval only; never fired at ants. No arc visual (lightning line), no frost tint/particles on ants, only the blue arc damage numbers. Frozen has no visible feedback besides slower walking. Stun/slow only affect the main walking path (`targetSpeed`), not jumps, burrowing or special movers. Selector cycle now has 6 entries; HUD tag width with "ЭЛЕКТР" unchecked. Garage option list is one row longer.
- **Balance is untested**: prices, DoT numbers, 100 rounds per pack, 35% explosive pellets are first guesses.
- Piercing and explosive hits were not watched in play; consumption, selection, fallback, poison/fire stacking (capped at 3, ticking and killing) and the HUD/garage were.
- Poison and fire have no visual on the ant (only the white damage flash every tick); no fire/poison particles or hit colours (`ImpactFx`/`Blood` unchanged).
- Tracers are tinted per kind through a property block; with Blender projectile models the tint multiplies their texture, so colours may look off.
- Base towers always fire standard rounds.
- Garage hotspots "Пак 3/4" overlap the "Кузов" / "Платформа" labels from some camera angles.
- The left garage panel got one more button; it may not fit at small resolutions.
- The garage still uses the plain (non-Soviet) widgets.
- Packs hold rounds only per slot, not per mount; removing a pack drops its rounds. Chassis switching keeps the packs.
- Manual fire (T) uses the same selector, not tested separately.

## Process notes
- No scene rebuild is needed for this feature. The new `.cs` files come with their `.meta`.
- Blender: request #9, brief `Docs/Blender/AMMO_PACKS_BRIEF.md` (copy for the agent in `blenderAgentDirectory/Trucks/BRIEF_FROM_UNITY_AMMO.md`). When models arrive: move them to `Assets/Models/Trucks/AmmoPacks/`, add `AmmoPackVisuals` with `models` to the truck in `PrototypeSceneBuilder` (see `FuelTankVisuals` / `LoadModels`), rebuild the scene.
- A MonoBehaviour field initializer must not create Unity objects (`new MaterialPropertyBlock()` there aborted the whole constructor and left every field of `ProjectileSystem` null). Create them lazily.
- Testing after a code edit: stop Play Mode first, recompile, play (a recompile in Play Mode leaves HUD objects half-built).

## Implementation log
- 2026-11-16: Moved 171 unchanged status-effect lines to AntManager.StatusEffects.cs; state and static initialization order remain in AntManager.cs. Source reconstruction passed; compilation evidence is recorded in ARCHITECTURE_MAINTENANCE.md.
- 2026-10-09: ammo kinds, packs, garage place, selector, HUD strip, refill, DoT, visuals, debug hooks, doc and Blender request. Play-tested as described in Status.
- 2026-10-10: Blender ammo packs integrated: FBX + `AP_*_Tex.png` copied to `Assets/Models/Trucks/AmmoPacks/`; `PropModelPostprocessor` (readable, no anim, Point filter, no mips on `*_Tex.png`); `PrototypeSceneBuilder` wires `AmmoPackVisuals.models` (`LoadModels(..., "AP_")`, scene rebuild needed). Shared kit scaled by `halfWidth/0.97`, no per-truck variants (agent made none). Checked: pivot y=0, sizes match manifest, 4 packs on GAZ-AA bed. NOT checked: other chassis (KrAZ etc.), garage preview, stencil facing from the front; placeholders remain as fallback when a model is missing.
- 2026-10-10: fixed the "Боезапас пополнен" toast firing on every new game / respawn. `GameUI` compared `ammo.LastRefill` (-100 on a fresh `TruckAmmo`) with its stored `shownRefill` (0 or an old time), so any new truck looked like a refill. It now syncs the shown timestamps silently when the `TruckAmmo` instance changes. Not run in-game.
- 2026-10-17: electric and frozen packs added (enum values 5, 6 appended so saves stay valid; `SaveSystem.Version` unchanged). Prices 120 / 60.
- 2026-10-17: prices cut ~3x (40/25/35/35/40/20), see decisions table.

## Free piercing shot (2026-10-17)
**Update:** chance raised 20% -> 45% for the 20 mm cannons (see WEAPON_FIRE_RATES.md).
**Status:** built, compiles; not play-tested (tracer look, pierce through a real ant).
**Code:** `WeaponDefinition.piercingChance`; roll in `WeaponController.Fire`; `ProjectileSystem.Fire(..., freePierce)` / `Projectile.freePierce`, `FreePierceScale`; tip `GarageView.PierceTip`.
**Decisions:**
| Choice | Why |
|---|---|
| Reuses `pierceLeft` / `AmmoInfo.PierceTargets` (1 ant), consumes no pack rounds | Same mechanic as the pack, per request |
| Stacking: on a Standard round it is a plain piercing round; on poison/fire/electric/frozen it keeps the pack effect and also passes through one ant (status/arc applies to the ant it passes) | Free bonus on top of any pack |
| Piercing pack selected: no extra effect (still 1 ant, not 2) | Chance would otherwise be meaningless / double-dip |
| Explosive pack: free pierce ignored | Explosive rounds burst on the first ant (splash branch never pierces) |
| Cue: tracer/model 1.6x bigger; on Standard rounds also glowing piercing white-blue, on other packs the pack colour stays (size only) | Readable without hiding the pack kind |
**Known gaps:** untested in play; stacking on shotgun not applicable (feature only on 20 mm); the sibling session's uncommitted `Difficulty.PlayerDamage` edit in ProjectileSystem.cs was left out of this commit.
- 2026-10-17: prices x4 (per belt slot now): explosive 160, piercing 100, poison 140, fire 140, electric 160, frozen 80; see AMMO_BELT.md. The pack price table above is historic.
- 2026-11-09: poison 4 flat + 28% weapon share per stack, 6 s (was 3 / 18% / 5 s); poison DoT ignores the Armored reduction (fire does not); poisoned ants cannot heal (Regenerating, hill healing). Not play-tested.
