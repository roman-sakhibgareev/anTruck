using System;
using UnityEngine;

public enum UpgradeType { Range, Damage, FireRate, Health, Speed }

// All upgradeable truck numbers live here. Each upgrade level adds upgradeStep (50%)
// of the base value, i.e. bonuses stack additively: 1 level = x1.5, 2 levels = x2.0, ...
public class TruckStats : MonoBehaviour
{
    public float baseRange = 25f;
    public float baseDamage = 10f;
    public float baseFireRate = 3f;
    public float baseMaxHealth = 100f;
    public float upgradeStep = 0.5f;

    readonly int[] levels = new int[Enum.GetValues(typeof(UpgradeType)).Length];
    CarController car;

    public event Action<UpgradeType> Upgraded;

    public float Range => baseRange * Multiplier(UpgradeType.Range);
    public float Damage => baseDamage * Multiplier(UpgradeType.Damage);
    public float FireRate => baseFireRate * Multiplier(UpgradeType.FireRate);
    public float MaxHealth => baseMaxHealth * Multiplier(UpgradeType.Health);
    public float SpeedMultiplier => Multiplier(UpgradeType.Speed);

    void Awake()
    {
        car = GetComponent<CarController>();
    }

    public int GetLevel(UpgradeType type) => levels[(int)type];

    public float Multiplier(UpgradeType type) => 1f + upgradeStep * levels[(int)type];

    public void ApplyUpgrade(UpgradeType type)
    {
        levels[(int)type]++;
        if (type == UpgradeType.Speed && car != null) car.powerMultiplier = SpeedMultiplier;
        Upgraded?.Invoke(type);
    }
}
