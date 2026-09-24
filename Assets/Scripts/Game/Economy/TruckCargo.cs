using UnityEngine;

// Biomass carried in the truck bed (TruckState.cargo). Capacity is the Capacity stat; lost
// with the truck.
public class TruckCargo : MonoBehaviour
{
    public TruckStats stats;

    TruckEntity entity;
    TruckState State => (entity != null ? entity : entity = GetComponent<TruckEntity>()).State;

    public int Amount => State.cargo;
    public int Capacity => Mathf.RoundToInt(stats.Capacity);
    public bool IsFull => Amount >= Capacity;

    // Returns how much actually fit.
    public int Add(int amount)
    {
        int accepted = Mathf.Clamp(Capacity - Amount, 0, amount);
        State.cargo += accepted;
        return accepted;
    }

    public int Unload()
    {
        int amount = State.cargo;
        State.cargo = 0;
        return amount;
    }

    public void Set(int amount) => State.cargo = Mathf.Max(0, amount);
}
