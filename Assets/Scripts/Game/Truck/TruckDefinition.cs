using UnityEngine;

// Base characteristics of a fresh truck (before parts and upgrade cards).
[CreateAssetMenu(menuName = "Truck Prototype/Truck Definition", fileName = "TruckDefinition")]
public class TruckDefinition : ScriptableObject
{
    public float maxHealth = 100f;
    [Tooltip("Top speed, m/s. Speed modifiers scale both top speed and motor torque.")]
    public float speed = 22f;
    [Tooltip("Tyre friction multiplier.")]
    public float grip = 1f;
    public float damage = 10f;
    public float fireRate = 3f;
    public float range = 25f;
    public float capacity = 50f;

    [Tooltip("Bonus of one upgrade card level, as a Percent modifier (0.5 = +50%).")]
    public float cardBonus = 0.5f;

    public float Get(StatType stat)
    {
        switch (stat)
        {
            case StatType.MaxHealth: return maxHealth;
            case StatType.Speed: return speed;
            case StatType.Grip: return grip;
            case StatType.Damage: return damage;
            case StatType.FireRate: return fireRate;
            case StatType.Range: return range;
            case StatType.Capacity: return capacity;
            default: return 0f;
        }
    }
}
