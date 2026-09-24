using System;

public enum StatType { MaxHealth, Speed, Grip, Damage, FireRate, Range, Capacity }

public enum ModifierKind
{
    Flat,       // added to the base value
    Percent,    // summed with other percents: +0.5 and +0.25 give x1.75
    Multiply,   // multiplied on top: x0.3 damage of the machine gun
}

[Serializable]
public struct StatModifier
{
    public StatType stat;
    public ModifierKind kind;
    public float value;

    public StatModifier(StatType stat, ModifierKind kind, float value)
    {
        this.stat = stat;
        this.kind = kind;
        this.value = value;
    }
}

public static class StatInfo
{
    public const int Count = 7;

    public static string Name(StatType stat)
    {
        switch (stat)
        {
            case StatType.MaxHealth: return "Прочность";
            case StatType.Speed: return "Скорость";
            case StatType.Grip: return "Сцепление";
            case StatType.Damage: return "Урон";
            case StatType.FireRate: return "Выстрелов/с";
            case StatType.Range: return "Радиус";
            case StatType.Capacity: return "Кузов";
            default: return stat.ToString();
        }
    }

    public static string Format(StatType stat, float value)
    {
        switch (stat)
        {
            case StatType.Speed: return $"{value * 3.6f:0} км/ч";
            case StatType.Grip: return $"x{value:0.##}";
            case StatType.Range: return $"{value:0.#} м";
            case StatType.FireRate: return $"{value:0.#}";
            default: return $"{value:0.#}";
        }
    }
}
