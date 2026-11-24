# Truck skills (caltrops, frost nova, truck thunder, nitro, fire nova)

**Status:** built, compiles, checked in Play Mode through the debug hooks (buy, use, effects on ants, save/reload, level-up pool, HUD, garage page, Help page). Not play-tested for feel or balance; numbers and prices are first guesses.

## What it does
- Five skills (fire nova added 2026-10-17), bought **once each** in the garage (new left-panel place **«Умения»**, same preview → buy flow as the other places) with base biomass, used with a hotkey in play:

| Skill | Key | Price | Cooldown | Effect |
|---|---|---|---|---|
| Шипы-«ежи» (caltrops) | **Z** | 300 | 120 s | 5 s the truck drops spike patches from the rear (one every 1.8 m of travel). Each patch lies 10 s, radius 1.6 m. An ant on a patch takes 2 dmg/s (tick 0.5 s) and gets **bleeding** (2 dmg/s for 5 s, refreshed while it stands there) |
| Ледяная волна (frost nova) | **V** | 400 | 120 s | Ants within 5.2 m (≈ one truck length, diameter ≈ 2 lengths): stunned 2 s, then slowed (×0.45, the Frozen-ammo factor) for 5 s more. Placeholder: blue disc + ice slabs on each ant |
| Грузовой гром (thunder) | **G** | 800 | 240 s | Ants within 15.6 m (≈ 3 lengths): 100 damage at once, stun 1 s, **daze** (speed ×0.5) until 2 s after the stun. Placeholder: slanted white bolt per ant (nearest 14), flash discs, lavender ground disc |
| Огненная волна (fire nova) | **N** | 500 (1.25x frost) | 150 s (1.25x frost) | Same circle as the frost nova (5.2 m): every ant gets one burning stack, the fire-ammo DoT (6 dmg/s, ticks 0.5 s) for 5 s. Placeholder: orange + red expanding discs, no per-ant flames |
| Нитро (nitro) | **B** | 350 | 120 s | 5 s: engine power ×1.3 (gearing top speed and torque curve, so about +30 % at the wheels), rev limiter and speed cap off. Eased in/out over 0.4 s. Orange trail + light at the rear |

- **HUD:** one small plate per **bought** skill at the bottom centre: key letter, short name, dark radial sweep and seconds while recharging (amber with the effect time while caltrops/nitro run), green tint when ready. No tip text.
- **Cards:** once a skill is bought, its cards join the level-up pool (also the slot machine pool):

| Skill | Cards (rolled value 1-25 % like all cards) |
|---|---|
| Caltrops | cooldown (−%), damage (+% to patch and bleed damage), duration (+% drop time) |
| Frost nova | cooldown, radius (+%), duration (+% to stun and slow time) |
| Thunder | cooldown, damage (+%), radius (+%) |
| Fire nova | cooldown, damage (+% burn damage), radius (+%), duration (+% burn time); red tag (Firepower) |
| Nitro | cooldown, duration (+%) |

  Cooldown cards multiply (Π(1−v)), at most 60 % shorter. Damage/radius/duration cards add up. Nitro has no damage/radius card (nothing to scale); caltrops/thunder/nitro have no "power" card; frost has no damage card (it deals none).
- **Persistence:** `TruckState.skillsOwned` (bit mask) and `skillCooldowns` (seconds left per skill). Lost with the truck on death (like parts and cards).

- **Magnet FX:** activation and repeating pulses use the full `TruckSkills.MagnetRadius`. A ring fades smoothly over 2.5 s without the generic nova fill or particle burst; activation resets the pulse timer.

## Where the code is
- `Scripts/Game/Skills/SkillInfo.cs`: enum `SkillType`, all numbers, names, keys, prices, descriptions, card lists.
- Fire nova: `TruckSkills.CastFireNova`, `AntManager.ApplyBurn` (+ ant field `fireScale`, used in `UpdateStatus`).
- `Skills/TruckSkills.cs`: per-truck component (added in `TruckEntity.Awake`, `truck.Skills`): ownership, cooldowns, input (Z/V/G/B), the four effects, caltrop patch list. `Report()` for tests.
- `Skills/SkillFx.cs`: all placeholder visuals (procedural spike mesh, discs, ice slabs, bolt line renderers, nitro trail). `DebugLifeScale` makes them last longer for screenshots.
- `Skills/SkillHud.cs`: HUD plates (self-installing, own canvas sort 4).
- `AntManager.StatusEffects.cs`: `ApplyBleed/ApplyBurn/ApplyStun/ApplyDaze/ApplySlow` and bleeding tick in `UpdateStatus`. `AntManager.cs` retains ant fields `bleedUntil/dazeUntil/bleedTick/bleedSource` and movement use of daze/frozen slow. Reuses existing `stunUntil`/`slowUntil`; see [status contract](AMMO_PACKS.md#ant-status-development-contract).
- `CarController.cs` (`nitro`, `nitroBlend`, power factor, no speed cap), `Truck/Drivetrain.cs` (`NoLimiter`).
- Cards: `TruckStats.cs` (`UpgradeType` + 11 appended kinds, `SkillCooldownFactor`), `Cards/CardDefs.cs` (titles, text, categories, `SkillsOf`), `UpgradeSystem.cs` (`Pool(truck)`), `Base/SlotMachine.cs`, `UI/CardsPanel.cs` (viewer lists skill cards).
- Shop: `Core/WorldActions.cs` (`TryBuySkill`), `UI/GarageView.cs` (`Place.Skills`).
- Save: `Core/GameState.cs` (`TruckState`), reset in `GameManager.ResetTruck`.
- Debug: F1 buttons "Умения: все + сброс перезарядки" and one per skill (`DebugOptions.GiveSkills/UseSkill`).
- Help page: `MenuUI.HelpCombat` line; the page is now three columns (the two-column layout overlapped).

## Development contract

- **Entry points:** public `SkillInfo` accessors are unchanged. `SkillInfo.Definitions.cs` has one keyed definition per skill for name/HUD label/key/price/cooldown/color/always-owned policy. `SkillInfo.cs` keeps effect tuning, descriptions, cards and repair level arrays; repair metadata derives from those arrays at access time.
- **Owned state:** `TruckSkills` owns active effects; `TruckState` owns skillsOwned, skillCooldowns and repairLevel. Metadata owns no player state.
- **Dependencies:** WorldActions buys/upgrades; TruckSkills applies effects and input; SkillHud/GarageView consume metadata; cards use `SkillInfo.Cards`. Key labels do not bind input automatically.
- **Adding a skill:** append an explicit saved `SkillType` value, update Count to the new highest id + 1, add its keyed definition, then activation/input, description and card/effect mapping as needed. Preserve Russian labels and existing numeric ids. Follow [registration recipe](../Development/UPGRADES.md).
- **Focused check:** metadata refactors compare all public outputs, card mappings and enum ids against the pre-edit source, including invalid-id fallbacks, then compile. Effect/input changes require the feature-specific isolated live procedure; follow current [agent test rules](AGENT_WORKFLOW.md#workflow-rules), which supersede historical test-save examples below.

## Decisions and deviations
| Decision | Why |
|---|---|
| Keys Z / V / G / B | Free keys (W A S D, Space, F, R, Enter, E, T, Tab, Q, X, C, H, I, M, F1-F3, Ctrl+1/2/3 and the 1/2/3 card keys are taken). Z/V/G/B sit under the left hand next to WASD |
| Purchase lives in `TruckState`, so death resets it | Same as parts and cards; the skill cards go with it. A lost 300-800 bio skill is harsh: if wanted, move `skillsOwned` to `BaseState` |
| Prices 300 / 400 / 800 / 350 | Guess between the slot machine (50) and the gun prices (hundreds to 11 600). Thunder dearest: longest cooldown but the biggest burst. All in `SkillInfo.Price` |
| Cooldown starts at activation and ticks in game time (pauses with the game, runs at 0.2x in the garage like all world time) | Simple; caltrops/nitro effects are not saved, only the cooldown |
| Skills do not work while the garage is open; they do work on the garage pad / inside the base | The garage UI is the only place where input is blocked; ants can be in the base |
| Frost slow = the existing frozen-ammo slow (×0.45); it starts together with the stun and lasts stun+5 s, so the slow outlasts the stun by 5 s | Reuses `slowUntil`; stun wins while both run |
| Daze = speed ×0.5 for stun+2 s (own field `dazeUntil`, stacks multiplicatively with frozen slow) | The brief does not define "daze"; speed only, no accuracy/bite change |
| Shield ants are not stunned by frost/thunder (still slowed/dazed/damaged) | Same rule as the ram stun: a stunned wall piece would break the pyramid logic |
| Bleeding is its own status (not a poison stack) and uses the Fire damage-number colour | Poison/fire stacks cap at 3 and are shared; a separate flat 2 dps was requested |
| Caltrop damage tick 0.5 s, one hit per ant per tick however many patches overlap | Avoids double damage where patches overlap |
| Caltrops hit only ants whose position is within 1.5 m above the patch | Roughly "walking on it"; jumping hoppers in the air are skipped |
| Nitro scales the gearing's `power` (top speed + torque²) by 1.3 instead of just torque | Torque ×1.3 alone gave only +12 % top speed (66→74 km/h on the GAZ-AA); the power route gave 66→83 km/h (+26 %) |
| Thunder/frost radii are fixed constants from the truck hull length (5.2 m), not read from the chassis | All chassis share `hullSize.z` 5.2 in `TruckEntity`; adjust if hulls differ |
| Skill cards use the existing three categories for colour/tag (caltrops+thunder red, nitro green, frost blue); they are not in `Cards.Firepower/Mobility/Defence` | Those lists feed the base pool; skill cards are added per bought skill. A 4th "skills" category would touch the card UI |
| Slot machine pool includes skill cards of bought skills | It uses the same pool function; spins stay "any card" |

| Fire nova uses `AntManager.fireStacks/fireUntil` (1 stack) with a per-ant `fireScale` for the damage card; price and cooldown are computed from the frost nova's (`FireNovaPriceFactor`, `FireNovaCooldownFactor`) | Request: 1.25x of frost nova; reuses the fire-ammo burn. The truck's own damage bonus (ammo-belt work) is not applied yet (marked TODO in `TruckSkills.FireNovaDamageFactor`); only the fire-nova damage card scales it |
| Key N | Free (checked all `Key` uses) |

## Known gaps
- Fire nova: tested on giants only (stack, 5 s burn and falling HP seen); no flames on ants (AmmoVfx burning-attach API did not exist yet: switch `CastFireNova` to it when it lands). A fire-ammo hit on a burning ant shortens the burn to 3 s and keeps the nova's damage scale until the burn ends. Fire damage numbers use the existing Fire colour.
- **Balance is untested**: prices, cooldowns, damage 2 dps / 100, radii, nitro +30 % are the numbers from the request or guesses; nothing was played for a real session.
- Tested only via debug calls and a scripted drive on the flat test polygon; the Z/V/G/B key presses themselves were not sent (input code is trivial, `wasPressedThisFrame` like the other keys).
- Visuals are placeholders and not tuned: nova discs are plain translucent circles, ice slabs are boxes (capped at 40), bolts are single lines (cap 14), no sound except the explosion sample for thunder, no frost tint on ants, no bleeding visual (only red damage numbers). Nitro has no engine sound change and no screen effect.
- Stun/slow/daze only touch the main walking path (`targetSpeed`), like frozen/electric ammo: jumps, burrowing and special movers are not covered.
- Frost nova needs ants in `QueryRadius` (body capsule within the radius): ants spawned the same frame are not in the grid yet.
- Garage Skills page: the buy button for an unaffordable skill is only greyed by `interactable`; the details panel text is small (16-17 pt). The 9th left-panel button might not fit at very small resolutions.
- Card viewer (C): the skill cards are appended to their category column and can overflow it with many picks; not checked.
- The nitro eased gearing was checked on the GAZ-AA only; the heavy 5-gear trucks (KrAZ etc.) were not driven with it.
- Skills do not save an active effect: reloading mid-effect ends it; the cooldown remains.

## Process notes
- No scene rebuild needed: `TruckSkills` is added in `TruckEntity.Awake`, `SkillHud` and `SkillFx` install themselves at runtime.
- Test recipe: F1 → "Умения: все + сброс…", then the per-skill buttons; or `DebugOptions.GiveSkills()` via eval. Level-up pauses the game after kills (`noLevelUps` in F1 stops that). New game in slot 2 was used so other slots were not touched.
- Blender: request #22 in `Docs/Blender/REQUESTS.md` (optional models for the placeholders), mirrored in `blenderAgentDirectory/REQUESTS_FROM_UNITY.md`.

## Implementation log
- 2026-10-17: fire nova (5th skill, key N, 4 cards) added; `SkillType` appended so saves stay valid (`skillsOwned` bit 4, cooldown array resized on load).
- 2026-10-17: everything above built in one pass (skills, ant statuses, nitro, shop page, HUD, 11 cards, save fields, Help page, debug hooks, placeholder FX). Fixed during testing: nitro too weak (torque only → power factor), skills blocked on the garage pad (`InGarage` check removed), lightning invisible from the top-down camera (slanted bolt + impact flash), Help page columns overlapping (three columns).
- 2026-10-28: two always-available skills appended to `SkillType` (`Repair` key Y, `Unstuck` key U; `SkillInfo.AlwaysOwned`, not in the card pool, not bought). Repair: clears `TruckDamage` zones/dents (not HP), only while the truck stands (< 0.6 m/s, moving cancels it with no cooldown); level 1..4 (use 20/15/10/5 s, cooldown 60/45/30/15 s) bought in the garage Skills page for 600/1500/3500 bio, level in `TruckState.repairLevel` (0 = 1), cooldown starts when the repair finishes. Unstuck: 5 s channel, no cooldown, then moves the truck 3.2 m right (left if blocked) onto the ground + 1.2 m, upright, at rest. Compiled/tested: NO (editor was shared and busy).
- 2026-10-28: skill icons: `SkillIcons.cs` draws 7 procedural white glyphs (64 px, supersampled, tinted by `SkillInfo.Color`) shown on the HUD plates under the cooldown sweep. Not compiled/looked at yet; garage list has no icons.
- 2026-11-08: level bonus (+0.7% damage / skill damage / max HP per level) and caltrops buff (dps 2->8, bleed 2->5): see LEVEL_BONUS.md.

- 2026-11-12: AoE of every skill x1.5. New skill Magnet (key Ё, 450 bio, 90 s cd): BiomassSystem pulls all orbs within 80 m for 10 s.
- 2026-11-12: skill FX reworked with two tiers (GameSettings.FxQuality, graphics menu "Эффекты умений и кислоты", pref gfx.fx, default high). Novas are terrain-conforming ring/fill decals (Game/Ants/GroundDecals.cs) + ImpactFx particle bursts by flavour (guessed from colour); bolts pooled with glow line; nitro = flame particles, high adds trail + light. Low: no fill, no light/trail, few particles. Not play-tested (offline compile only).

- 2026-11-15: Damage-skill rebalance: Thunder 220/90 s, Fire Nova 36 DPS/60 s, caltrops 20 DPS + scaling bleed 8 DPS/60 s; extra skill damage +1% per level above 1. Current values and verification: ENDGAME_BALANCE.md. Historical tables above are superseded for these values.

- 2026-11-15: Magnet range is now 80 m plus the truck pickup radius, including garage and card multipliers (`TruckSkills.MagnetRadius`); collector selection and activation/pulse FX share this value. Implemented and compiled on 2026-11-15 with no new console errors; not play-tested.

- 2026-11-16: Centralized shared skill metadata in SkillInfo.Definitions.cs, made existing enum numbers explicit, and retained the public API and repair-level derivation. Verification recorded in ARCHITECTURE_MAINTENANCE.md.

## Helicopter rescue (2026-11-16)

- `HelicopterRescue = 8` is append-only; Count is 9. «Эвакуация» is purchased once for exactly 10,000 base biomass, bound to J, and has a fixed 600-second cooldown with no cards. Ownership follows the truck like other purchased skills.
- The Mi-26 selects nearby flat pickup ground. Enemies within 30 m force high holding; pickup requires clearance and a stopped upright truck. Arrival starts a 300-second total pickup deadline. The helicopter departs on expiry without refunding cooldown.
- Four ropes attach the truck for protected transport to physically clear ground inside the base; destination selection ignores enemies. Driving, weapons, and other skills are blocked while attached. No repair, fuel, or cargo bonus is granted.
- Rescue phase, locations, helicopter pose, deadline, attachment, and recovery pose are saved to resume after reload. The skill HUD displays the mission status and pickup time; Help lists J.
- Runtime and Blender verification are recorded with the implementation handoff; metadata registration itself received a focused source/diff check.

- Final rescue refinement: four ropes visibly lower over the two-second stationary preparation and retract immediately if preparation is interrupted. This refinement and persisted corridor cruise height compiled successfully; these final visual/clearance changes were not separately live-tested. Save restoration evidence is a JSON roundtrip plus Restore, not a full save-file reload.

- 2026-11-16 rescue corrections: rebuilt Mi-26 silhouette/rotor pivots; runtime preserves FBX import orientation under a heading wrapper. Flight turns nose-first and eases toward 70 m/s (formerly 35). Four physical sling joints permit gravity/inertia swing; separate grey cable material replaces the shared green marker material. Amber guidance rings/chevrons replace the cylinder, and a spatial synthesized rotor/turbine loop follows SFX volume. Base destination checks exclude hangar bounds and registered structure footprints before ground/corridor validation and again before lowering.
- Correction verification: compilation passed; isolated muted Unity inspection confirmed imported model/rotor orientation, four underside sling cables, dynamic joint-driven load movement, playing spatial audio, and a delivery candidate outside the garage. Sound was not auditioned during muted testing. Full save-file reload and enemy-interruption evidence remain unchanged from the original limits above.
- Full isolated correction run completed pickup, physical lift, nose-first cruise, descent and release outside the garage at approximately (24, 0.09, -0.03); driving, weapons and collisions restored, with zero remaining sling joints. Final rope-length/pose persistence compiled but was not separately reload-tested.
