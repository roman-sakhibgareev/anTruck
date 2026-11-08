using UnityEngine;

// Fuel of one truck (TruckState.fuel, litres). Capacity is the FuelCapacity stat: the chassis' own
// tank (TruckSpec.fuelLiters) times the installed tank part. The engine burns fuel from the real
// engine of the model (ENGINE_SPECS.md): at full throttle power x its efficiency (petrol side-valve > petrol OHV > diesel,
// spread compressed by EfficiencySpread), at idle by displacement (a 15 L diesel idles on more than a 3 L petrol); all
// sped up by timeScale so a tank lasts minutes, not hours; an empty tank cuts the throttle in CarController. Refilling goes through
// WorldActions.Refuel (inside the hangar, BaseController.ServiceInHangar). The fuel weighs the truck down like cargo does.
public class TruckFuel : MonoBehaviour
{
    [Tooltip("Game seconds of burning per real hour of the real engine. 20 = a stock tank lasts about 9-12 minutes at full throttle.")]
    public float timeScale = 20f;
    [Tooltip("Litres per horsepower-hour at full throttle for an engine of ReferenceSfc (0.30 L/hp-h); each engine scales it by its own real figure.")]
    public float litresPerHpHour = 0.27f;
    [Tooltip("Idle burn, real litres per hour per litre of displacement (petrol; diesel x DieselIdle).")]
    public float idleLitresPerLitre = 0.5f;
    [Tooltip("Share of the idle burn while coasting with a closed throttle (fuel cut-off).")]
    public float coastIdleShare = 0.3f;
    [Tooltip("Below this fraction of the tank the low-fuel warning shows.")]
    public float lowFraction = 0.15f;
    [Tooltip("Petrol weighs this much per litre, kg.")]
    public float kgPerLitre = 0.75f;

    TruckEntity entity;
    TruckStats stats;
    float lastRefuel = -10f;
    float appliedKg = -999f;
    string appliedChassis;

    TruckEntity Entity => entity != null ? entity : entity = GetComponent<TruckEntity>();
    TruckStats Stats => stats != null ? stats : stats = GetComponent<TruckStats>();
    TruckState State => Entity.State;

    public float Capacity => Mathf.Max(1f, Stats.Get(StatType.FuelCapacity));

    public float Amount
    {
        get
        {
            if (State.fuel < 0f) State.fuel = Capacity;
            return State.fuel;
        }
    }

    public float Fraction => Mathf.Clamp01(Amount / Capacity);
    public bool IsEmpty => Amount <= 0.01f && !DebugOptions.InfiniteFuel;
    public bool IsLow => Fraction <= lowFraction;
    // True for a moment after the station put fuel in (HUD hint).
    public bool Refueling => Time.time - lastRefuel < 0.3f;

    public void Fill() => State.fuel = Capacity;

    // Returns how many litres fitted.
    public float Add(float litres)
    {
        float accepted = Mathf.Clamp(Capacity - Amount, 0f, litres);
        if (accepted <= 0f) return 0f;
        State.fuel = Amount + accepted;
        lastRefuel = Time.time;
        return accepted;
    }

    // The real efficiency spread (0.20..0.40 L/hp-h, x2) is compressed to about x1.5 so the diesels go further without
    // making the starting GAZ-AA run dry twice as fast (ENGINE_SPECS.md).
    const float ReferenceSfc = 0.30f, EfficiencySpread = 0.6f, DieselIdle = 0.7f;

    TruckSpec Spec => TruckSpecs.Get(Entity.Chassis != null ? Entity.Chassis.Current : null);

    // Full-throttle burn of the model on the chassis, L/s of game time (before the engine / card multipliers).
    public float FullBurn => FullBurnOf(Spec) / 3600f * timeScale;
    // Idle burn, L/s of game time: displacement of the engine as it stands (a swap engine has its own).
    public float IdleBurn => IdleBurnOf(Spec, Entity.Engine) / 3600f * timeScale;

    // Real-hour figures for the garage passport, litres per hour.
    public float FullBurnOf(TruckSpec spec)
    {
        float sfc = spec.sfcLitresPerHpHour > 0f ? spec.sfcLitresPerHpHour : ReferenceSfc;
        return spec.powerHp * litresPerHpHour * Mathf.Pow(sfc / ReferenceSfc, EfficiencySpread);
    }

    public float IdleBurnOf(TruckSpec spec, TruckEngine engine)
    {
        float disp = engine != null ? engine.Displacement(spec) : spec.displacementL;
        bool diesel = engine != null ? engine.Diesel(spec) : spec.diesel;
        if (disp <= 0f) return FullBurnOf(spec) * 0.08f;
        return disp * idleLitresPerLitre * (diesel ? DieselIdle : 1f);
    }

    void Update()
    {
        var e = Entity;
        if (e == null || e.Car == null || Stats == null) return;
        // A previewed tank must not eat the fuel the real one holds.
        bool previewing = e.Loadout != null && e.Loadout.Previewing;
        float cap = Capacity;
        if (!previewing && State.fuel > cap) State.fuel = cap;
        if (!e.IsAlive || !e.Car.inputEnabled || previewing) return;
        float dt = Time.deltaTime;
        if (dt <= 0f || DebugOptions.InfiniteFuel) return;

        float throttle = e.Car.Throttle;
        float full = FullBurn, idle = Mathf.Min(IdleBurn, full * 0.5f);
        float burn;
        if (throttle > 0.02f)
        {
            float rpm = Mathf.Clamp01(e.Car.Rpm / Mathf.Max(1f, e.Car.RedlineRpm));
            burn = Mathf.Lerp(idle, full, throttle) * Mathf.Lerp(0.7f, 1f, rpm);
        }
        else burn = e.Car.SpeedKmh > 5f ? idle * coastIdleShare : idle;
        if (State.fuel < 0f) State.fuel = cap;
        float used = burn * Stats.FuelBurnMultiplier * dt;
        State.fuel = Mathf.Max(0f, State.fuel - used);
        // Rolling average: both sums fade with a time constant, so it follows the last minute or so.
        float fade = Mathf.Exp(-dt / AvgWindow);
        avgLitres = avgLitres * fade + used;
        avgMetres = avgMetres * fade + Mathf.Abs(e.Car.SpeedKmh) / 3.6f * dt;
    }

    const float AvgWindow = 60f;   // seconds
    float avgLitres, avgMetres;

    // Average consumption over the recent drive, L per 100 km; false until the truck has covered ~40 m.
    public bool TryGetAverageConsumption(out float litresPer100Km)
    {
        litresPer100Km = 0f;
        if (avgMetres < 40f) return false;
        // The burn is sped up by timeScale so a tank lasts minutes; divide it out so the figure reads like a real car's L/100 km.
        litresPer100Km = avgLitres / avgMetres * 100000f / Mathf.Max(1f, timeScale);
        return true;
    }

    // The fuel in the tank is a payload (quantized so the suspension is not redone every frame).
    void LateUpdate()
    {
        var e = Entity;
        if (e == null || e.Car == null) return;
        string chassis = e.Chassis != null ? e.Chassis.Current : null;
        float kg = Mathf.Round(Amount * kgPerLitre / 5f) * 5f;
        if (Mathf.Approximately(kg, appliedKg) && chassis == appliedChassis) return;
        appliedKg = kg;
        appliedChassis = chassis;
        var spec = TruckSpecs.Get(chassis);
        e.Car.SetPayload("fuel", kg, new Vector3(0f, 0.7f, (spec.cabRear + spec.rearAxleZ) * 0.5f));
    }
}
