using UnityEngine;

// Fuel of one truck (TruckState.fuel, litres). Capacity is the FuelCapacity stat: the chassis' own
// tank (TruckSpec.fuelLiters) times the installed tank part. The engine burns fuel from the real
// power of the model (powerHp x 0.27 L per hp-hour, sped up by timeScale so a tank lasts minutes,
// not hours); an empty tank cuts the throttle in CarController. Refilling goes through
// WorldActions.Refuel (inside the hangar, BaseController.ServiceInHangar). The fuel weighs the truck down like cargo does.
public class TruckFuel : MonoBehaviour
{
    [Tooltip("Game seconds of burning per real hour of the real engine. 20 = a stock tank lasts about 9-12 minutes at full throttle.")]
    public float timeScale = 20f;
    [Tooltip("Litres per horsepower-hour at full throttle.")]
    public float litresPerHpHour = 0.27f;
    [Tooltip("Fraction of the full-throttle burn at idle / with the pedal released and the truck standing.")]
    public float idleFraction = 0.08f;
    [Tooltip("Fraction while coasting with a closed throttle (fuel cut-off).")]
    public float coastFraction = 0.02f;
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

    // Full-throttle burn of the model on the chassis, L/s of game time.
    public float FullBurn
    {
        get
        {
            var spec = TruckSpecs.Get(Entity.Chassis != null ? Entity.Chassis.Current : null);
            return spec.powerHp * litresPerHpHour / 3600f * timeScale;
        }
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
        float demand;
        if (throttle > 0.02f)
        {
            float rpm = Mathf.Clamp01(e.Car.Rpm / Mathf.Max(1f, e.Car.RedlineRpm));
            demand = Mathf.Lerp(idleFraction, 1f, throttle) * Mathf.Lerp(0.7f, 1f, rpm);
        }
        else demand = e.Car.SpeedKmh > 5f ? coastFraction : idleFraction;
        if (State.fuel < 0f) State.fuel = cap;
        State.fuel = Mathf.Max(0f, State.fuel - FullBurn * demand * Stats.FuelBurnMultiplier * dt);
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
