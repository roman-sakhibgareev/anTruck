# Real truck engines (passport, torque curve, sound, fuel)

**Status:** 2026-11-03 built, compiles, numbers checked in Play Mode by script (performance, fuel, garage text for all 8 trucks + Мамонт). Not driven by hand, sound not heard (no audio on the CLI).

## What it does
Every truck carries its real factory engine (`TruckSpec`: `engineName`, `year`, `vee`, `displacementL`, `torqueNm` @ `torqueRpm`, `powerHp` @ `ratedRpm`, `sfcLitresPerHpHour`; cylinders / diesel / redline were already there).

| Truck | Engine | Layout | L | hp @ rpm | N·m @ rpm | Full / idle L/h | Tank lasts (full throttle) |
|---|---|---|---|---|---|---|---|
| ГАЗ-АА (1932) | ГАЗ-А (side-valve) | I4 petrol | 3.29 | 40 @ 2200 | 152 @ 1200 | 13 / 1.6 | 9 min (was 11) |
| ГАЗ-53 (1961) | ЗМЗ-53 | V8 petrol | 4.25 | 115 @ 3200 | 284 @ 2250 | 33 / 2.1 | 8 min |
| ГАЗ-66 (1964) | ЗМЗ-66 | V8 petrol | 4.25 | 115 @ 3200 | 284 @ 2250 | 33 / 2.1 | 19 min |
| ЗИЛ-130 (1962) | ЗИЛ-130 | V8 petrol | 6.0 | 150 @ 3200 | 402 @ 1900 | 43 / 3.0 | 12 min |
| ЗИЛ-131 (1966) | ЗИЛ-131 | V8 petrol | 6.0 | 150 @ 3200 | 402 @ 1900 | 43 / 3.0 | 24 min |
| Урал-4320 (1977) | ЯМЗ-236М2 | V6 diesel | 11.15 | 180 @ 2100 | 667 @ 1350 | 39 / 3.9 | 23 min (was 18) |
| КамАЗ-5320 (1976) | КамАЗ-740.10 | V8 diesel | 10.85 | 210 @ 2600 | 637 @ 1650 | 45 / 3.8 | 14 min (was 11) |
| КрАЗ-255 (1967) | ЯМЗ-238 | V8 diesel | 14.86 | 240 @ 2100 | 883 @ 1500 | 52 / 5.2 | 14 min (was 12) |
| swap: Дизель ТД-10 «Мамонт» | fictional | V10 diesel | 18.5 | chassis x1.4 | chassis x1.4 | — | — |

(L/h = real litres per hour; the game runs fuel `TruckFuel.timeScale` = 20x faster.)

- **Torque curve** (`Drivetrain.CurveOf`, cached in `TruckSpec.torqueCurve`, 21 samples over rpm / redline): rises to the peak at `torqueRpm` (diesel almost flat below it, petrol steep), falls to 1 / backup at `ratedRpm` (backup = peak torque / torque at rated power, 1.10..1.22 here), then to the governor. Then scaled so its mean over 30..100% rpm equals the old generic petrol / diesel curve: **the real data moves where an engine pulls, not how fast the truck is.** Measured 0-60 km/h old -> new: GAZ-AA 13.3 -> 13.7 s, ZIL-130 6.1 -> 6.2, Ural 10.8 -> 10.5, KamAZ 7.4 -> 7.3, KrAZ 11.7 -> 11.4, others same; top speeds unchanged.
- **Fuel** (`TruckFuel`): full throttle = hp x `litresPerHpHour` (0.27) x (sfc / 0.30)^0.6 (real efficiency spread x2 compressed to ~x1.5). Idle / standing = displacement x 0.5 L/h per litre (diesel x0.7), capped at half the full burn; coasting = 30% of idle. A swap engine uses its own displacement. Engine stages / cards still multiply (`FuelBurnMultiplier`).
- **Sound** (`Sfx` -> `EngineSynth.Set(..., perCylinderL, vee)`): litres per cylinder sets thump pitch / length and body rumble (0.5 L GAZ V8 = higher and shorter, 1.9 L YaMZ = deep and long); a V6 fires with alternating short / long gaps (the YaMZ-236 gallop); V8 cross-plane burble on the diesels too (milder than petrol); inline fires evenly. The Мамонт swap is now a V10 (was "V8").
- **Garage passport** (`GarageView.TruckPassport` / `EngineLines`, page "Грузовик"): name, year, drive formula (4×2 / 4×4 / 6×4 / 6×6), gears, engine name + layout + litres, hp @ rpm and N·m @ rpm (x engine stage torque), one-line character, fuel L/h full / idle and tank minutes at full throttle, curb weight, payload, factory tank. The engine page shows the same block (torque instead of the duplicate hp line). Chassis rows now start with e.g. "V8 бенз. 150 л.с., 4.3 т".

## Decisions and deviations
| Decision | Why |
|---|---|
| No real truck had a V10; the V10 is the fictional Мамонт swap | The real line-up is I4 / V8 petrol / V6 + V8 diesel; inventing a V10 for a real truck would be wrong. |
| Ural = ЯМЗ-236М2 V6 (180 hp), not the КамАЗ-740 V8 (210 hp) | Both were fitted; the V6 was already in the data and gives the line-up its only V6. |
| Curve normalised to the old mean | Driving balance was tuned with the generic curves; this keeps the overall pace and only changes the character. |
| Efficiency spread compressed (^0.6) | The real x2 between the side-valve GAZ and the diesels would cut the starting truck's range by a third. |
| Idle burn by displacement | The user asked for "different engine volumes drain fuel differently"; standing still in a fight now costs a 15 L diesel ~3x a 3 L petrol. |

## Known gaps
- Not driven by hand; the shifted torque peak (diesels at 59-65% of redline instead of 40%) may change where the auto-box feels best; shift points are unchanged.
- Sound changes (V6 gallop, cylinder size) not heard.
- Swap engine shows no rpm figures (it is a multiplier on the chassis engine).
- Removed `TruckFuel.idleFraction / coastFraction` (serialized values in the scene are ignored now).

## Implementation log
- 2026-11-03: factory engine data, per-truck torque curve, sfc + displacement fuel burn, V6/V8/size voicing, Мамонт V10, garage passport. Play Mode script checks as above; offline + editor compile clean.
- 2026-11-03 (layout fix): the garage details box now starts under the last shown list row (`GarageView.LayoutDetails`, min `DetailsTop`), and `SetDetails` shrinks all text sizes in steps (to 60%) when it is still taller than the box. Chassis rows show only engine / weight / drive formula; the chassis bonuses moved into the passport ("Шасси: ..."); passport lines split so they do not wrap (power, torque, fuel, tank minutes, mass). Checked by screenshot (2177x1225) on ГАЗ-АА and КрАЗ-255 and the engine page.

- 2026-11-16: Garage passport/engine presentation now lives in Assets/Scripts/Game/UI/GarageView.Engine.cs; tuning, fuel and drivetrain ownership are unchanged.
