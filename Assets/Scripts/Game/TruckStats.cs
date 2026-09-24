using System;
using System.Collections.Generic;
using UnityEngine;

public enum UpgradeType { Range, Damage, FireRate, Health, Speed, TurnSpeed, Accuracy }

// Final truck characteristics. Each stat is
//     (base + Σ Flat) × (1 + Σ Percent) × Π Multiply
// over all modifier sources: one source per installed part slot plus one for upgrade cards
// (a card level is a Percent modifier of TruckDefinition.cardBonus; Accuracy multiplies the
// spread by accuracyCardFactor per level). Truck stats take their base from TruckDefinition,
// weapon stats from a WeaponDefinition: Get() uses the primary weapon (mount 0), GetWeapon()
// any weapon — every mounted weapon gets the same cards. Changed fires after a recalculation.
public class TruckStats : MonoBehaviour
{
    public TruckDefinition definition;

    const string CardsSource = "cards";
    static readonly int UpgradeCount = Enum.GetValues(typeof(UpgradeType)).Length;

    readonly Dictionary<string, StatModifier[]> sources = new Dictionary<string, StatModifier[]>();
    readonly float[] values = new float[StatInfo.Count];
    readonly int[] cardLevels = new int[UpgradeCount];
    bool initialized;
    CarController car;

    public event Action Changed;
    public event Action<UpgradeType> Upgraded;

    public float Range => Get(StatType.Range);
    public float Damage => Get(StatType.Damage);
    public float FireRate => Get(StatType.FireRate);
    public float MaxHealth => Get(StatType.MaxHealth);
    public float Capacity => Get(StatType.Capacity);
    public float Grip => Get(StatType.Grip);
    public float Speed => Get(StatType.Speed);
    public float SpeedMultiplier => Speed / definition.speed;
    public float TurnSpeed => Get(StatType.TurnSpeed);
    public float Spread => Get(StatType.Spread);

    // Weapon on mount 0: base of Get(Damage / FireRate / Range / Spread / TurnSpeed).
    public WeaponDefinition PrimaryWeapon
    {
        get => primaryWeapon;
        set
        {
            primaryWeapon = value;
            if (initialized) Recalculate();
        }
    }
    WeaponDefinition primaryWeapon;

    void Awake() => EnsureInitialized();

    void EnsureInitialized()
    {
        if (initialized) return;
        initialized = true;
        car = GetComponent<CarController>();
        Recalculate();
    }

    public float Get(StatType stat)
    {
        EnsureInitialized();
        return values[(int)stat];
    }

    public void SetModifiers(string source, StatModifier[] modifiers)
    {
        EnsureInitialized();
        if (modifiers == null || modifiers.Length == 0) sources.Remove(source);
        else sources[source] = modifiers;
        Recalculate();
    }

    // Value the stat would have if 'source' used 'replacement' instead of its current modifiers.
    public float Preview(StatType stat, string source, StatModifier[] replacement)
    {
        EnsureInitialized();
        return Evaluate(stat, source, replacement, primaryWeapon);
    }

    // Weapon stat of any weapon with this truck's modifiers (cards, parts).
    public float GetWeapon(WeaponDefinition weapon, StatType stat)
    {
        EnsureInitialized();
        return Evaluate(stat, null, null, weapon);
    }

    // ---------- Upgrade cards ----------

    public int GetLevel(UpgradeType type) => cardLevels[(int)type];

    public int[] CardLevels => (int[])cardLevels.Clone();

    public void ApplyUpgrade(UpgradeType type)
    {
        cardLevels[(int)type]++;
        RebuildCards();
        Upgraded?.Invoke(type);
    }

    public void SetCardLevels(int[] levels)
    {
        Array.Clear(cardLevels, 0, cardLevels.Length);
        if (levels != null) Array.Copy(levels, cardLevels, Mathf.Min(levels.Length, cardLevels.Length));
        RebuildCards();
    }

    public static StatType CardStat(UpgradeType type)
    {
        switch (type)
        {
            case UpgradeType.Range: return StatType.Range;
            case UpgradeType.Damage: return StatType.Damage;
            case UpgradeType.FireRate: return StatType.FireRate;
            case UpgradeType.Health: return StatType.MaxHealth;
            case UpgradeType.TurnSpeed: return StatType.TurnSpeed;
            case UpgradeType.Accuracy: return StatType.Spread;
            default: return StatType.Speed;
        }
    }

    void RebuildCards()
    {
        var mods = new List<StatModifier>();
        for (int i = 0; i < cardLevels.Length; i++)
        {
            if (cardLevels[i] <= 0) continue;
            if ((UpgradeType)i == UpgradeType.Accuracy)
                mods.Add(new StatModifier(StatType.Spread, ModifierKind.Multiply, Mathf.Pow(definition.accuracyCardFactor, cardLevels[i])));
            else
                mods.Add(new StatModifier(CardStat((UpgradeType)i), ModifierKind.Percent, definition.cardBonus * cardLevels[i]));
        }
        SetModifiers(CardsSource, mods.ToArray());
    }

    // ---------- Evaluation ----------

    void Recalculate()
    {
        for (int i = 0; i < values.Length; i++) values[i] = Evaluate((StatType)i, null, null, primaryWeapon);
        if (car != null)
        {
            car.powerMultiplier = SpeedMultiplier;
            car.SetGrip(Grip);
        }
        Changed?.Invoke();
    }

    float Evaluate(StatType stat, string overrideSource, StatModifier[] overrideModifiers, WeaponDefinition weapon)
    {
        float flat = 0f, percent = 0f, multiply = 1f;
        bool overridden = false;
        foreach (var pair in sources)
        {
            var mods = pair.Value;
            if (pair.Key == overrideSource)
            {
                mods = overrideModifiers;
                overridden = true;
            }
            Accumulate(mods, stat, ref flat, ref percent, ref multiply);
        }
        if (!overridden && overrideSource != null) Accumulate(overrideModifiers, stat, ref flat, ref percent, ref multiply);
        float baseValue = StatInfo.IsWeaponStat(stat) ? (weapon != null ? weapon.BaseStat(stat) : 0f) : definition.Get(stat);
        return (baseValue + flat) * Mathf.Max(0f, 1f + percent) * multiply;
    }

    static void Accumulate(StatModifier[] mods, StatType stat, ref float flat, ref float percent, ref float multiply)
    {
        if (mods == null) return;
        foreach (var m in mods)
        {
            if (m.stat != stat) continue;
            switch (m.kind)
            {
                case ModifierKind.Flat: flat += m.value; break;
                case ModifierKind.Percent: percent += m.value; break;
                case ModifierKind.Multiply: multiply *= m.value; break;
            }
        }
    }
}
