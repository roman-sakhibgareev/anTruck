using UnityEngine;

// Biomass carried in the truck bed (TruckState.cargo). Capacity is the Capacity stat; lost
// with the truck. The overload above Capacity weighs the truck down (CarController payload "cargo", in the
// middle of the bed): an overloaded bed squats the rear and makes the drive home sluggish.
public class TruckCargo : MonoBehaviour
{
    public TruckStats stats;
    [Tooltip("Weight of one unit of biomass, kg.")]
    public float kgPerUnit = 10f;

    TruckEntity entity;
    TruckState State => (entity != null ? entity : entity = GetComponent<TruckEntity>()).State;

    int appliedAmount = -1;
    string appliedChassis;

    [Tooltip("Most overload units that weigh the truck (caps the slowdown of a huge haul).")]
    public int maxOverloadUnits = 150;

    // Biomass up to the Capacity stat rides free; only the overload above it weighs the truck down
    // (capped), so bed upgrades mean "carry more before the truck slows down". No carry limit.
    int WeighedAmount => Mathf.Clamp(Amount - Capacity, 0, maxOverloadUnits);
    public bool Overloaded => Amount > Capacity;
    [Tooltip("Engine torque factor while over capacity: a fixed penalty (the overload no longer adds mass).")]
    public float overloadTorque = 0.85f;
    public float Mass => 0f;

    // Polled: the amount also changes when a save is loaded or the state is replaced.
    void LateUpdate()
    {
        var e = entity != null ? entity : entity = GetComponent<TruckEntity>();
        if (e == null || e.Car == null) return;
        e.Car.overloadTorque = Overloaded ? overloadTorque : 1f;
        string chassis = e.Chassis != null ? e.Chassis.Current : null;
        if (WeighedAmount == appliedAmount && chassis == appliedChassis) return;
        appliedAmount = WeighedAmount;
        appliedChassis = chassis;
        var spec = TruckSpecs.Get(chassis);
        var bedCenter = new Vector3(0f, spec.platformHeight + 0.3f, (spec.cabRear + spec.zRear) * 0.5f);
        e.Car.SetPayload("cargo", Mass, bedCenter);
    }

    public int Amount => State.cargo;
    public int Capacity => Mathf.RoundToInt(stats.Capacity);
    // No carry limit: the bed is never full (Capacity stays as the upgradable stat, no longer a cap).
    public bool IsFull => false;

    // Returns how much actually fit (everything).
    public int Add(int amount)
    {
        int accepted = Mathf.Max(0, amount);
        State.cargo += accepted;
        return accepted;
    }

    // Thieves: takes up to 'amount' out of the bed, returns how much it got.
    public int Take(int amount)
    {
        int taken = Mathf.Clamp(amount, 0, State.cargo);
        State.cargo -= taken;
        return taken;
    }

    public int Unload()
    {
        int amount = State.cargo;
        State.cargo = 0;
        return amount;
    }

    public void Set(int amount) => State.cargo = Mathf.Max(0, amount);
}
