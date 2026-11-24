# Engine upgrades (garage category "Двигатель")

**Status:** 2026-10-17 built, compiles, purchases / stats / save fields / garage tab checked in Play Mode (GAZ-AA). Driving feel and balance not judged by hand; numbers are first guesses.

## What it does
New garage place **Двигатель** (left panel tab + hotspot "Двигатель" over the cab). Parts are bought with base bio, in order, and add up:

| Part | Price | Power (torque) | Max speed | Fuel burn | Weight | Extra |
|---|---|---|---|---|---|---|
| Ступень 1 — доводка (bore, injectors, filter) | 50 | +10% | — | +3% | — | |
| Ступень 2 — впуск и выхлоп | 120 | +15% | +10% | +5% | +10 kg | exhaust stack placeholder |
| Ступень 3 — турбонаддув | 250 | +25% | +20% | +8% | +40 kg | turbo drum placeholder, turbo hum in the sound |
| **Замена двигателя: Дизель ТД-8 «Мамонт»** | 700 | base x1.40 | base x1.08 | base x1.18 | +180 kg | +2 cylinders in the sound; stages start again at 0 |

- Stage bonuses are **additive** and cumulative: stock + stages 1-3 = power x1.50, top speed x1.30, fuel x1.16, +50 kg. Mamont + stages 1-3 = power x(1.40 x 1.50) = x2.1, top speed x(1.08 x 1.30) = x1.40, fuel x1.34, +230 kg.
- **Per-engine stage tracking:** `TruckState.engineStages[engine]`. Swapping starts the new engine at stage 0 and the old engine's stages are gone (no refund, no going back). The swap button warns about it.
- Garage readout (Details panel): engine name and stage, power in hp (chassis `powerHp` x torque), max speed km/h, fuel burn %, engine weight; picking a row shows "now → after" in green/red. Row summaries show the bonus per stage. The speed/power figures include level-up cards (they use `TruckStats.TopSpeed`).
- Engine and its stages are lost with the truck, like parts and skills (`GameManager.ResetTruck` -> `TruckEngine.Clear`).

## Where the code is
- `Assets/Scripts/Game/Truck/TruckEngine.cs`: `EngineConfig` (**all prices and numbers**: `Engines[]`, `Stages[]`), `EngineBoost`, `TruckEngine` component (state, `GrantStage`, `SwapToNext`, `Clear`, lazy re-apply in `Update`).
- `Assets/Scripts/Game/Truck/EngineVisuals.cs`: primitive placeholders (exhaust stack, turbo drum, hood block).
- `TruckStats.cs`: `Engine` (EngineBoost), `SetEngine`; the multipliers are folded into `TorqueCardMult`, `TopSpeedCardMult` and `FuelBurnMultiplier`, which already feed `CarController.cardTorque / cardTopSpeed` (gear ratios scale with top speed, so the gearbox keeps its shape) and `TruckFuel`.
- Weight: `CarController.SetPayload("engine", kg, front)`.
- `Core/WorldActions.cs`: TryBuyEngineStage/TryBuyEngineSwap transactions and retained pricing facade. `Core/GaragePricing.cs` owns EngineStagePrice/EngineStagesPrice quote rules; see [pricing boundary](GARAGE_WEAPONS.md#pricing-boundary).
- `Core/GameState.cs` `TruckState.engineIndex`, `engineStages` (old saves: 0 / null = stock engine, no migration needed).
- `UI/GarageView.cs`: `Place.Engine`, `Option.isEngine/engineStage`, `EngineDetails/EngineSummary`, hotspot, left-panel buttons now 52 px apart (11 places).
- `Truck/TruckEntity.cs`: creates `TruckEngine` and `EngineVisuals` in Awake (no scene rebuild).
- `Sfx.cs`: engine sound reads `TruckEngine.ExtraCylinders` / `HasTurbo` (see `ENGINE_AUDIO.md`).
- Blender: row 24 in `Docs/Blender/REQUESTS.md` (+ mirror in `blenderAgentDirectory/REQUESTS_FROM_UNITY.md`), optional.

## Decisions and deviations
| Decision | Why |
|---|---|
| Not a `TruckPart` / `PartSlot` | Parts are one-per-slot assets seeded by the scene builder; this needs a staged, per-engine counter and no asset rebuild. A component with state in `TruckState` (like skills) is simpler and old saves load as stock. |
| "+X% performance" = engine torque (shown as hp) | The drivetrain's wheel torque scales with it; top speed is a separate stat in the brief, so it is separate here. |
| Bonuses add (not multiply) across stages | Easier to read in the garage, easy to retune in `EngineConfig`. |
| Top-speed bonus goes through `cardTopSpeed` (gearing) | That is the existing, tested path of the max-speed cards and keeps the gear spread proportional; torque x top speed together raise force at the wheels (wheel torque goes with torque x speed), so +30% speed with +50% power is a real step up. |
| No 3D preview of a stage | Visuals are placeholders; the preview is the now → after stat comparison. The buy flow is still select → compare → buy button. |
| Stages are lost on swap, engine lost on truck death | The user's spec ("stages reset on swap"); death follows how parts/skills already behave. |
| Gearbox rpm / redline unchanged for the Mamont | Redline is a global tuning value (F3); a per-engine redline would touch the whole drivetrain. Gap, not a bug. |
| Sound: Mamont +2 cylinders (capped at 8); stage 3 turns the existing turbo hum on | Cheap, uses existing `EngineSynth` parameters, no synth change. |
| Fuel: + a few % per stage, +18% for the Mamont | "More power can raise fuel burn a bit." Multiplies the same `FuelBurnMultiplier` as tires/cards. |
| Weight as a payload at the front | Reuses `SetPayload`; the Mamont's 180 kg eats part of the gain on light trucks (GAZ-AA is 1.2 t). |

## Known gaps
- Balance untested: +100% / +110% power on the light trucks may overpower the tire/spin-out layer (wheelspin) or make the GAZ-AA uncontrollable; the Mamont price (700) vs income not checked.
- Torque is not clamped by the traction/stability layer; if it flips too easily lower `EngineConfig` numbers, not code.
- The truck's top speed is also bounded by `profile.topSpeed * power * 1.03` cap in `CarController`; the engine multiplier raises that cap too (intended).
- Placeholders never looked at on all 8 chassis (positions use `TruckSpec` numbers); hotspot position over the cab not eyeballed.
- Sound change not heard (no audio on the CLI).
- Only one swap target exists (2 engines); `EngineConfig.Engines` takes more entries, the garage lists "next engine" only.
- The mirror row in `blenderAgentDirectory/REQUESTS_FROM_UNITY.md` is in an untracked folder, so it is not part of the commit. The row 24 edit of `Docs/Blender/REQUESTS.md` was swept into another session's commit (8010cce).
- Save/load of the new fields was only checked as JSON (`engineIndex`, `engineStages` present in `TruckState`); a real reload with a bought engine was not run. Old saves: fields absent -> stock engine by construction.

## Process notes
- No scene rebuild. New scripts need Unity to generate their `.meta` (commit them with the scripts).
- Test with a save backup; purchases call `game.Save()`.

## Implementation log
- 2026-10-17: system, garage place, save fields, sound hook, placeholders, Blender row 24, this doc.
- 2026-10-17 tests (GAZ-AA, Play Mode, saves backed up and restored, Engine cleared afterwards): buying stages 1-3 gave torque x1.10/1.25/1.50, top speed (HUD stat) 79 -> 79/87/103 km/h, fuel x1.03/1.08/1.16, payload 0/10/50 kg; a 4th stage and a second swap are refused; swap -> x1.40 / 85.5 km/h / fuel x1.18 / 180 kg, stages from 0; Mamont + 3 stages x2.10 / 111 km/h / fuel x1.34 / 230 kg. Storage deducted correctly (50/120/250/700). Garage screenshot: Engine tab, rows, now -> after readout (40 -> 44 hp, fuel 100% -> 103%), buy button. Polygon run, flat out, no handling input: stock plateau ~74 km/h, full Mamont ~91.5 km/h (real speed gain ~+24%, below the +40% stat because of drag/weight/gear cap); no spin-out or flip observed on the straight; cornering and braking not tried.
- 2026-10-18: confirmed stages stack (already additive: stage 2 includes stage 1, stage 3 both; totals power x1.10 / 1.25 / 1.50, speed x1 / 1.10 / 1.30); swap resets stages. The same stacking rule was applied to cargo and armor tiers, see `CARGO_CAPACITY.md`.
- 2026-10-31: a higher stage can be bought without the lower ones: price = sum of the skipped stages (`WorldActions.EngineStagesPrice`); the garage shows the total.
- 2026-11-03: Мамонт renamed ТД-10 and made a V10 diesel 18.5 L (sound + garage passport); the engine page shows the real engine block (ENGINE_SPECS.md).
- 2026-11-07: engine buffs retuned (user: torque x2, top speed /2): stage torque +0.20 / +0.30 / +0.50 (stock + all stages = x2.0, was x1.5), stage speed 0 / +0.05 / +0.10 (x1.15, was x1.3); Mamont base torque 1.40 -> 1.80, speed 1.08 -> 1.04 (Mamont + stages = x3.6 torque, x1.20 speed). Fuel, mass and prices unchanged. The 1.5 / 1.3 / 2.1 figures above are the old numbers. Director rating reads torque, not re-tuned. Not play-tested.
