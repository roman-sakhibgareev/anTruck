using UnityEngine;

// Biomass carried in the truck bed. Capacity is the Capacity stat; lost with the truck.
public class TruckCargo : MonoBehaviour
{
    public TruckStats stats;

    public int Amount { get; private set; }
    public int Capacity => Mathf.RoundToInt(stats.Capacity);
    public bool IsFull => Amount >= Capacity;

    // Returns how much actually fit.
    public int Add(int amount)
    {
        int accepted = Mathf.Clamp(Capacity - Amount, 0, amount);
        Amount += accepted;
        return accepted;
    }

    public int Unload()
    {
        int amount = Amount;
        Amount = 0;
        return amount;
    }

    public void Set(int amount) => Amount = Mathf.Max(0, amount);
}
