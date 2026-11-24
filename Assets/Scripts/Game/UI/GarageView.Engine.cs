using UnityEngine;

public partial class GarageView
{
    // ---------- Truck passport (ENGINE_SPECS.md) ----------

    // Factory data of the truck on the stand (the previewed chassis while previewing) with the installed engine upgrades.
    void TruckPassport(TruckSpec spec)
    {
        sb.Append("<size=20><b>").Append(spec.name).Append("</b></size><size=17>");
        if (spec.year > 0) sb.Append("  выпуск с ").Append(spec.year).Append(" г.");
        sb.Append(", ").Append(spec.DriveFormula).Append(", ").Append(spec.gears).Append(spec.gears % 10 >= 2 && spec.gears % 10 <= 4 && (spec.gears % 100 < 12 || spec.gears % 100 > 14) ? " передачи" : " передач").Append("</size>\n");
        EngineLines(spec);
        sb.Append("<size=18>Масса ").Append((spec.massKg / 1000f).ToString("0.0#")).Append(" т, груз до ").Append(spec.PayloadKg.ToString("0")).Append(" кг</size>\n");
        string bonus = ChassisBonuses(spec);
        if (bonus.Length > 0) sb.Append("<size=18>Шасси: ").Append(bonus).Append("</size>\n");
    }

    // Engine name / layout / size, power and torque at their rpm, fuel use (full throttle and idle, real litres per hour) and
    // how long the tank lasts at full throttle in game minutes.
    void EngineLines(TruckSpec spec, bool withPower = true)
    {
        var eng = Truck.Engine;
        var boost = eng != null ? eng.Boost : EngineBoost.None;
        bool swapped = eng != null && eng.Swapped;
        int cyl = eng != null ? eng.Cylinders(spec) : spec.cylinders;
        bool vee = eng != null ? eng.Vee(spec) : spec.vee, diesel = eng != null ? eng.Diesel(spec) : spec.diesel;
        float disp = eng != null ? eng.Displacement(spec) : spec.displacementL;
        sb.Append("<size=18>Двигатель ").Append(swapped ? eng.Def.name : spec.engineName).Append(": ").Append(vee ? "V" + cyl : cyl + " цил. в ряд")
          .Append(", ").Append(diesel ? "дизель" : "бензин");
        if (disp > 0f) sb.Append(", ").Append(disp.ToString("0.0")).Append(" л");
        sb.Append("</size>\n");
        float hp = spec.powerHp * boost.torque;
        if (withPower)
        {
            sb.Append("<size=18>Мощность ").Append(hp.ToString("0")).Append(" л.с.");
            if (spec.ratedRpm > 0f && !swapped) sb.Append(" при ").Append(spec.ratedRpm.ToString("0")).Append(" об/мин");
            sb.Append("</size>\n");
        }
        if (spec.torqueNm > 0f)
        {
            sb.Append("<size=18>Крутящий момент ").Append((spec.torqueNm * boost.torque).ToString("0")).Append(" Н·м");
            if (!swapped) sb.Append(" при ").Append(spec.torqueRpm.ToString("0")).Append(" об/мин");
            sb.Append("</size>\n");
        }
        sb.Append("<size=17><color=#").Append(SovietUI.Hex(SovietUI.Muted)).Append('>').Append(EngineCharacter(spec, swapped, diesel)).Append("</color></size>\n");
        var fuel = Truck.Fuel;
        if (fuel != null)
        {
            float mult = Truck.Stats.FuelBurnMultiplier;
            float full = fuel.FullBurnOf(spec) * mult, idle = Mathf.Min(fuel.IdleBurnOf(spec, eng), fuel.FullBurnOf(spec) * 0.5f) * mult;
            float minutes = fuel.Capacity / Mathf.Max(0.001f, fuel.FullBurn * mult) / 60f;
            sb.Append("<size=18>Расход ").Append(full.ToString("0")).Append(" л/ч в полный газ, ").Append(idle.ToString("0.0")).Append(" л/ч на холостых</size>\n");
            sb.Append("<size=18>Бака ").Append(fuel.Capacity.ToString("0")).Append(" л хватит на ~").Append(minutes.ToString("0")).Append(" мин полного газа</size>\n");
        }
    }

    // One line of what the engine is like to drive, from where its torque sits (Drivetrain.CurveOf) and what it is.
    static string EngineCharacter(TruckSpec spec, bool swapped, bool diesel)
    {
        if (swapped) return "Огромный дизель: тянет с самого низа, на холостых ест больше всех.";
        float peak = spec.redlineRpm > 0f && spec.torqueRpm > 0f ? spec.torqueRpm / spec.redlineRpm : 0.5f;
        if (!spec.vee && !diesel) return "Старый нижнеклапанный мотор: тянет на малых оборотах, крутить его бесполезно, расход большой.";
        if (diesel) return spec.cylinders == 6 ? "Дизель: ровная тяга от холостых, экономичный; V6 с характерным неровным рокотом."
                                              : "Дизель: ровная тяга от холостых, экономичный, но большой объём ест топливо и на холостых.";
        return peak > 0.6f ? "Бензиновый V8: внизу слабоват, любит обороты, прожорлив." : "Бензиновый V8: тянет со средних оборотов, прожорлив.";
    }

    // ---------- Engine place ----------

    static string Pct(float v) => (v >= 0f ? "+" : "") + Mathf.RoundToInt(v * 100f) + "%";

    // The boost the option would give (stage i: the installed engine with i + 1 stages; swap: the next engine, stage 0).
    EngineBoost EngineAfter(Option o)
    {
        var eng = Truck.Engine;
        return o.engineStage < 0 ? EngineConfig.Boost(eng.EngineIndex + 1, 0) : EngineConfig.Boost(eng.EngineIndex, o.engineStage + 1);
    }

    string EngineSummary(Option o)
    {
        if (o.engineStage < 0)
        {
            var d = EngineConfig.Engines[Truck.Engine.EngineIndex + 1];
            return $"мощность {Pct(d.torque - 1f)}, скорость {Pct(d.speed - 1f)}, ступени заново";
        }
        var s = EngineConfig.Stages[o.engineStage];
        return s.speed > 0f ? $"мощность +{Mathf.RoundToInt(s.torque * 100f)}%, скорость +{Mathf.RoundToInt(s.speed * 100f)}%"
                            : $"мощность +{Mathf.RoundToInt(s.torque * 100f)}%";
    }

    // Top speed and 0-60 km/h of the truck as it stands (with the previewed option), from the drivetrain.
    void PerformanceLines(bool compare)
    {
        if (Truck.Car == null) return;
        var after = Truck.Car.EstimatePerformance();
        var now = compare ? beforePerf : after;
        string Accel(float s) => s < 0f ? "не набирает" : $"{s:0.0} с";
        int AccelBetter(float a, float b) => Mathf.Abs(a - b) < 0.05f ? 0 : (b < 0f ? -1 : a < 0f ? 1 : b < a ? 1 : -1);
        EngineLine("Макс. скорость", $"{now.topKmh:0} км/ч", $"{after.topKmh:0} км/ч", compare,
            Mathf.Abs(after.topKmh - now.topKmh) < 0.5f ? 0 : after.topKmh > now.topKmh ? 1 : -1);
        EngineLine("Разгон 0–60 км/ч", Accel(now.accel60), Accel(after.accel60), compare, AccelBetter(now.accel60, after.accel60));
    }

    void EngineLine(string name, string now, string after, bool compare, int better)
    {
        sb.Append("<size=19>").Append(name).Append(": ").Append(now);
        if (compare && after != now)
            sb.Append(" → <color=").Append(better > 0 ? "#90ff90" : better < 0 ? "#ff9090" : "#ffffff").Append('>').Append(after).Append("</color>");
        sb.Append("</size>\n");
    }

    // Engine place: the installed engine and, for the picked option, now → after (power, top speed, fuel burn, weight).
    string EngineDetails()
    {
        var eng = Truck.Engine;
        var now = eng.Boost;
        bool compare = previewing != null && previewing.isEngine && !IsCommitted(previewing);
        var after = compare ? EngineAfter(previewing) : now;
        float topNow = Truck.Car != null ? Truck.Car.EstimatePerformance().topKmh : Truck.Stats.TopSpeed * 3.6f;
        float topAfter = topNow / Mathf.Max(0.01f, now.speed) * after.speed;
        sb.Append("<size=21><b>").Append(eng.Def.name).Append("</b></size>  <size=17>ступень ").Append(eng.Stage).Append(" из ").Append(EngineConfig.StageCount).Append("</size>\n");
        EngineLines(TruckSpecs.Get(Truck.Chassis != null ? Truck.Chassis.Current : null), false);
        EngineLine("Мощность", $"{eng.Horsepower(now):0} л.с.", $"{eng.Horsepower(after):0} л.с.", compare, after.torque > now.torque ? 1 : after.torque < now.torque ? -1 : 0);
        EngineLine("Макс. скорость", $"{topNow:0} км/ч", $"{topAfter:0} км/ч", compare, after.speed > now.speed ? 1 : after.speed < now.speed ? -1 : 0);
        EngineLine("Расход топлива", $"{Mathf.RoundToInt(now.fuel * 100f)}%", $"{Mathf.RoundToInt(after.fuel * 100f)}%", compare, after.fuel > now.fuel ? -1 : after.fuel < now.fuel ? 1 : 0);
        EngineLine("Вес двигателя", $"+{now.mass:0} кг", $"+{after.mass:0} кг", compare, after.mass > now.mass ? -1 : after.mass < now.mass ? 1 : 0);
        if (previewing != null && previewing.isEngine && previewing.engineStage >= 0)
            sb.Append("<size=17>").Append(EngineConfig.Stages[previewing.engineStage].what).Append("</size>\n");
        if (previewing != null && previewing.isEngine && previewing.engineStage < 0)
            sb.Append("<size=17><color=#").Append(SovietUI.Hex(SovietUI.Danger)).Append(">Замена необратима: ступени старого двигателя пропадают, у нового они покупаются заново. Звук мотора станет гуще.</color></size>\n");
        else if (previewing == null)
            sb.Append("\n<size=17><color=#").Append(SovietUI.Hex(SovietUI.Muted)).Append(">Ступени покупаются по порядку и складываются. Двигатель пропадает вместе с грузовиком. Мощность и скорость показаны с картами уровня.</color></size>");
        return sb.ToString();
    }

}
