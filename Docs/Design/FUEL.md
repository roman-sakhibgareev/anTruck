# Fuel, fuel tanks and the base fuel station

**Status (2026-10-22):** the fuel station is gone, trucks refuel inside the hangar (GARAGE_EQUIPMENT.md). Older status: empty tank = slow crawl (~4 km/h) with a carrot-on-a-rod joke (2026-10-17, tested in Play Mode on the GAZ-AA, other chassis not eyeballed). Built and checked in Play Mode (burn, empty tank, refuel, tank purchase/preview, save/load). The 24 Blender tank models and the station model are imported and wired (2026-10-09); the primitive placeholders stay as a fallback. Balance (burn rate, tier sizes, prices) is a first guess, not played through.

## What it does
- Every truck has a fuel tank (litres). The engine burns fuel only while the truck is alive and driving (input enabled); an empty tank limits the truck to a crawl in `CarController` (see below; steering, brakes and handbrake work, no fuel burn). HUD: fuel gauge (E, 1/2, F, red reserve zone, blinking lamp below the reserve), "НЕТ ТОПЛИВА" in the speedometer, toasts at the reserve and at empty.
- Refuelling: the **fuel station** in the base (east side of the yard). A truck standing in its lane (< 5 m/s) is filled in 8 s whatever the tank size. Free by default (see decisions).
- **Fuel tanks as a garage part** (slot `Fuel`, left-panel tab "Топливный бак" + a "Бак" hotspot on the truck): stock tank + 3 tiers, for **each of the 8 trucks**. A tank part is a multiplier on the chassis' own tank, so a tier is bigger on every truck.

## Numbers
| | |
|---|---|
| Stock tank per chassis (L) | GAZ-AA 40, GAZ-53 90, GAZ-66 210, ZIL-130 170, ZIL-131 340, Ural-4320 300, KamAZ-5320 210, KrAZ-255 250 (`TruckSpec.fuelLiters`) |
| Tiers (x stock tank) | T1 "Бак увеличенный" x1.4 (50 био) / T2 "Два боковых бака" x1.9 (130) / T3 "Баки дальнего рейса" x2.5 (280) |
| Burn at full throttle | powerHp x 0.27 L/hp-h / 3600 x `timeScale` 20, so a stock tank lasts about 9-12 min at full throttle for every truck (GAZ-AA 0.06 L/s) |
| Idle / coast | 8 % / 2 % of full burn; throttle scales it, rpm adds +-30 % |
| Reserve warning | below 15 % of the tank |
| Fuel weight | 0.75 kg/L as a payload (`SetPayload("fuel")`, quantized to 5 kg) |

## Where the code is
- `Game/Truck/TruckFuel.cs`: amount, capacity, burn, payload; tuning fields on the component.
- `Game/Base/FuelStation.cs`: zone, refuel rate, optional price, placeholder geometry + Blender model hook; built by `PrototypeSceneBuilder.BuildBase` (`FuelStationCenter`).
- `Game/Truck/FuelTankVisuals.cs`: tank models on the truck per chassis and tier (Blender `FT_<TruckId>_T<n>` or placeholders from the TruckSpec).
- `StatType.FuelCapacity`, `TruckDefinition.fuelCapacity`, `TruckSpec.fuelLiters` (+ chassis % bonus in `Modifiers()`), `PartSlot.Fuel`, `PartVisual.FuelTank1..3`, `TruckState.fuel`, `WorldActions.Refuel`.
- `Game/Truck/CarrotRod.cs`: empty-tank joke visual (added by the scene builder next to `FuelTankVisuals`). Crawl: `CarController.crawlSpeedKmh/crawlThrottle`, `OutOfFuel`; HUD in `UI/DriveGauges.cs` (third dial, `DialFace(... redBelow)`), `GameUI.WatchFuel`; garage in `UI/GarageView.cs` (`Place.Fuel`).
- Debug (F1): infinite fuel toggle, fuel 10 % / empty / full (`DebugOptions.SetFuel`).
- Parts are created by the scene builder (`fuel_stock`, `fuel_t1..3`).

## Decisions and deviations
| Decision | Why |
|---|---|
| Tank part = `Multiply` modifier on `FuelCapacity`; chassis tank = `Percent` bonus relative to the GAZ-AA's 40 L | The stats formula `(base+flat)*(1+sum%)*prod x` makes tiers scale with the truck without a table per chassis x tier. |
| Real factory tank volumes, burn from real horsepower, sped up x20 | Keeps trucks comparable (a bigger truck burns more but carries more); one knob (`timeScale`) tunes everything. |
| Refuelling is **free** (`FuelStation.pricePerLitre = 0`) | A player with an empty storage and an empty tank would be stuck at the base. The price hook exists (draws from base storage) if fuel should become a biomass sink. |
| ~~No limp mode at empty~~ **Superseded 2026-10-17:** crawl mode | A dry tank used to strand the player for good. Now the truck creeps at `CarController.crawlSpeedKmh` (4 km/h) so it can limp to the station: pedal capped to `crawlThrottle` 0.35 and motor torque cut above the crawl speed (forward and reverse). Slow enough that fuel still matters, fast enough that it is not a softlock. |
| Carrot-on-a-rod placeholder built from primitives at runtime (`CarrotRod`), sized by `TruckSpec`, hidden unless fuel is empty, alive and not previewing | Joke requested by the user; same pattern as `FuelTankVisuals`, so no model is needed. Rod mount: front of the hood, 45% of the half-width to the right, leaning 38 deg forward. Carrot sways with a sine. Model wanted later: Blender request row 16. |
| HUD text: speedometer "НЕТ ТОПЛИВА — ползём", toast "Бак пуст! Двигатель встал, едем на морковке" | The old texts implied the truck cannot move. |
| Fuel kept in absolute litres across chassis / tank swaps, clamped to the new capacity (not while previewing) | Simple and exploit-free; a bigger tank is bought nearly empty and filled at the station. |
| Burn stops while input is disabled (garage open, dead) and during a garage preview | A previewed tank must not eat real fuel. |
| Canopy covers only the pump island, not the lane | The camera is top-down; a roof over the lane hid the truck. |
| Tier multipliers lowered from the first draft x1.5/2.25/3.2 to x1.4/1.9/2.5 | ZIL-131 with T3 held 1,088 L (~80 min), far too much. |
| Fixed an old bug found while testing: `GameManager.RestoreTruck` read the saved loadout *after* `Chassis.Select` had overwritten it with an empty one, so loading a save at scene start (`ReloadFromSave`) wiped parts/weapons and the next autosave kept the loss | Arrays are now read before `Chassis.Select`. Not fuel-specific, but fuel state rides on the same path. |

## Known gaps
- Crawl: 4 km/h / 0.35 pedal is a first guess; not tried on steep hills or with heavy trucks (a ZIL-131 with T3 tanks may not climb), and only the GAZ-AA was observed. Carrot rod mount position is not checked on the other 7 chassis (scaled from `TruckSpec`), and it may poke through hangar/gate geometry. Not saved/serialised (rebuilt each time).
- The Blender tank models were only looked at in a few distant garage shots (ZIL-131 T3) and confirmed to load by name (KrAZ-255 T3); not inspected on every chassis/tier. The Blender report itself says ZIL-130/131 tanks overlap stock-tank and frame geometry, and the saddle tanks are mostly hidden under the deck from the top-down camera.
- Burn rate, tier sizes and prices are untuned; T3 on big trucks may make fuel irrelevant.
- Dummy trucks have no `TruckFuel` (`TruckEntity.Fuel` is null-checked).
- Old saves have `fuel = -1`, read as a full tank; old saves without a fuel part get the stock tank.
- The tank hardware itself adds no weight, only the fuel does.
- The minimap does not show the station.

## Process notes
- Scene rebuild required (new parts, `TruckFuel`, `FuelTankVisuals`, `FuelStation`): `Tools/Truck Prototype/Build Scene`. Changing part prices/multipliers in the builder only affects new assets; delete the `fuel_t*.asset` files first (assets keep inspector-tuned values).
- Models live in `Assets/Models/Trucks/FuelTanks/` (`FT_*`, import settings via `PropModelPostprocessor`) and `Assets/Models/Base/FuelStation/`; a scene rebuild assigns them. "Left" in the tank models = driver side = Unity -X (Blender agent note, opposite of the old "L" naming).
- `Assets/Prototype/Ants/AntAnimator.controller` was touched by the scene rebuild and is deliberately not in this commit.
- Scene rebuild needed for `CarrotRod` to be on the truck (`GetOrAdd<CarrotRod>` in `PrototypeSceneBuilder`); in the test it was added at runtime. Not rebuilt in this piece of work.
- Testing overwrote save slot 1 (New Game in Play Mode).

## Implementation log
- 2026-10-09: fuel component, stat/part slot/state, HUD gauge, garage tab, station, tank visuals, debug tools; verified in Play Mode (burn 0.06 L/s on GAZ-AA, empty tank cuts throttle, refuel to full in 8 s, T2 purchase 40 to 76 L and persists, preview not saved, reload restores fuel and loadout).
- 2026-10-09: removed the metal dashboard plate behind the gauges (user request); the three dials now float over the view.
- 2026-10-09: imported the 24 `FT_*` tank models and `FuelStation.fbx`; station zone moved to the model layout (lane x -5.2..-1.2, pumps at x 0, tank at x 4.6): `zoneCenter (-3.2,0,0)`, half size 3.2 x 8. Verified: refuel at the modelled station, KrAZ T3 model loads. The Blender extras `FuelStation_TruckSpot` / `PumpPoint_*` are unused.
- 2026-10-17: refuelling no longer stops while ants are in the base: removed the `baseController.Invaded` check in `FuelStation.Update` (the only block; `WorldActions.Refuel` had none). Unloading and repair are still disabled while invaded. Untested in play. Gate lock added separately, see BASE_GATE.md.
- 2026-10-22: **fuel station removed**; refuelling happens inside the hangar (`BaseController.ServiceInHangar`, same 8 s full-tank rate, free). `FuelStation.cs` deleted, builder no longer places it. Sections above that mention the station are history. See GARAGE_EQUIPMENT.md.
- 2026-10-17: empty tank no longer strands the truck: crawl mode (~4 km/h), carrot-on-a-rod joke visual, HUD/toast texts updated, Blender row 16. Compiles; Play Mode (GAZ-AA): speed held at ~4.1 km/h at fuel 0, rod visible and swaying. Help page unchanged (no new bindings).
- 2026-11-06: fuel gauge shows rolling average consumption (L/100 km, 60 s fade window; `TruckFuel.TryGetAverageConsumption`, label under the dial in `DriveGauges`). "— л/100 км" until ~40 m driven or with infinite fuel. Not compiled or play-tested.
- 2026-11-07: fuel toasts at 50% (plain), 25% and 10% (flashing red, `GameUI.ShowAlert`) and empty, once per fill-up; the L/100 km readout moved inside the fuel dial face (DriveGauges). Not compiled or seen in play.
- 2026-11-07: displayed L/100 km divided by timeScale (it was ~20x too high because the burn is sped up); now reads like a real car. Not seen in play.
