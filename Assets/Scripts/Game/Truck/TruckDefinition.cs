using UnityEngine;

// Base characteristics of a fresh truck (before parts and upgrade cards). Weapon stats
// (damage, fire rate, range, spread, turn speed) come from the installed WeaponDefinition.
[CreateAssetMenu(menuName = "Truck Prototype/Truck Definition", fileName = "TruckDefinition")]
public class TruckDefinition : ScriptableObject
{
    public float maxHealth = 100f;
    [Tooltip("Top speed, m/s. Speed modifiers scale both top speed and motor torque.")]
    public float speed = 22f;
    [Tooltip("Tyre friction multiplier.")]
    public float grip = 1f;
    public float capacity = 50f;

    [Tooltip("Bonus of one upgrade card level, as a Percent modifier (0.5 = +50%).")]
    public float cardBonus = 0.5f;
    [Tooltip("Spread multiplier of one Accuracy card (stacks multiplicatively, never reaches 0).")]
    public float accuracyCardFactor = 0.7f;

    [Header("Weapon mounting (fromBlender/weapons_mounts_spec.json)")]
    [Tooltip("spec: cab_roof_height")]
    public float cabRoofHeight = 1.953f;
    [Tooltip("Spacer choice: the barrel must be able to dip at least this many degrees over the cab.")]
    public float requiredDepressionOverCab = 0f;

    public float Get(StatType stat)
    {
        switch (stat)
        {
            case StatType.MaxHealth: return maxHealth;
            case StatType.Speed: return speed;
            case StatType.Grip: return grip;
            case StatType.Capacity: return capacity;
            default: return 0f;
        }
    }
}
