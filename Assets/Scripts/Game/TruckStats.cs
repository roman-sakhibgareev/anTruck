using System;
using System.Collections.Generic;
using UnityEngine;

public enum UpgradeType { Range, Damage, FireRate, Health, Speed }

// Final truck characteristics. Each stat is
//     (base + Σ Flat) × (1 + Σ Percent) × Π Multiply
// over all modifier sources: one source per installed part slot plus one for upgrade cards
// (each card level is a Percent modifier of TruckDefinition.cardBonus). Values are
// recalculated whenever any source changes; Changed fires afterwards.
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
        return Evaluate(stat, source, replacement);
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
            default: return StatType.Speed;
        }
    }

    void RebuildCards()
    {
        var mods = new List<StatModifier>();
        for (int i = 0; i < cardLevels.Length; i++)
            if (cardLevels[i] > 0)
                mods.Add(new StatModifier(CardStat((UpgradeType)i), ModifierKind.Percent, definition.cardBonus * cardLevels[i]));
        SetModifiers(CardsSource, mods.ToArray());
    }

    // ---------- Evaluation ----------

    void Recalculate()
    {
        for (int i = 0; i < values.Length; i++) values[i] = Evaluate((StatType)i, null, null);
        if (car != null)
        {
            car.powerMultiplier = SpeedMultiplier;
            car.SetGrip(Grip);
        }
        Changed?.Invoke();
    }

    float Evaluate(StatType stat, string overrideSource, StatModifier[] overrideModifiers)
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
        return (definition.Get(stat) + flat) * Mathf.Max(0f, 1f + percent) * multiply;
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
