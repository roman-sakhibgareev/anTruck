using UnityEngine;

// Append only (saved as the index of TruckState.parts). Magnet / Revive: garage "Оснащение" page (GARAGE_EQUIPMENT.md).
public enum PartSlot { Wheels, Weapon, Armor, Cargo, Fuel, Magnet, Revive, NightVision }

public enum PartVisual { None, Cannon, MachineGun, LightArmor, HeavyArmor, FuelTank1, FuelTank2, FuelTank3 }

// Behaviour of a tire part (Wheels slot). Every tire is an off-road tire; the ladder removes more of the
// soft-ground penalty ('mastery') and adds a perk per tier, the top one (chains) with real costs.
[System.Serializable]
public class TireProfile
{
    [Tooltip("1..5 in the ladder; 0 = not a tire ladder part. Picks the wheel visual and the track mark.")]
    public int tier;
    [Tooltip("How much of the soft-ground penalty is removed (grip and rolling resistance move toward the road's).")]
    [Range(0f, 1f)] public float mastery;
    [Tooltip("Share of an acid-pool / ant-blocking slow that is ignored.")]
    [Range(0f, 1f)] public float slowResist;
    [Tooltip("Share of the wet-weather grip loss that is cancelled.")]
    [Range(0f, 1f)] public float wetKeep;
    [Tooltip("How fast the wheel grip follows a surface change (1 = base).")]
    public float easeMul = 1f;
    [Tooltip("Fuel burn multiplier.")]
    public float fuelMul = 1f;
    [Tooltip("Top speed multiplier while the driven wheels are on the road (chains hammer the asphalt).")]
    public float roadSpeedMul = 1f;
    [Tooltip("Extra mass per wheel, kg.")]
    public float massAdd;

    public static readonly TireProfile None = new TireProfile();

    // One short line for the garage list.
    public string Summary()
    {
        if (tier <= 1 && mastery <= 0f) return "стандарт";
        return $"мягкий грунт {Mathf.RoundToInt(mastery * 100f)}%" + (slowResist > 0f ? $", устойчивость к замедлению {Mathf.RoundToInt(slowResist * 100f)}%" : "");
    }

    // Garage details block: what this tire does and what it costs.
    public string Details()
    {
        var sb = new System.Text.StringBuilder();
        sb.Append("<size=19>Мягкий грунт: ").Append(Mathf.RoundToInt(mastery * 100f)).Append("% от дороги</size>\n");
        if (slowResist > 0f) sb.Append("<size=18>Замедление (кислота, муравьи): −").Append(Mathf.RoundToInt(slowResist * 100f)).Append("%</size>\n");
        if (wetKeep > 0f) sb.Append("<size=18>Дождь: теряешь на ").Append(Mathf.RoundToInt(wetKeep * 100f)).Append("% меньше сцепления</size>\n");
        if (easeMul > 1f) sb.Append("<size=18>Выход из заноса быстрее ×").Append(easeMul.ToString("0.#")).Append("</size>\n");
        if (fuelMul > 1f) sb.Append("<size=18>Расход топлива +").Append(Mathf.RoundToInt((fuelMul - 1f) * 100f)).Append("%</size>\n");
        if (roadSpeedMul < 1f) sb.Append("<size=18>Скорость на асфальте −").Append(Mathf.RoundToInt((1f - roadSpeedMul) * 100f)).Append("%</size>\n");
        if (massAdd > 0f) sb.Append("<size=18>Тяжелее на ").Append(Mathf.RoundToInt(massAdd)).Append(" кг на колесо</size>\n");
        return sb.ToString();
    }
}

// A garage part. Exactly one part per slot is installed on the truck; the slot's default
// part (isDefault) is what a new truck starts with.
[CreateAssetMenu(menuName = "Truck Prototype/Truck Part", fileName = "Part")]
public class TruckPart : ScriptableObject
{
    [Tooltip("Stable id used in save files.")]
    public string id;
    public PartSlot slot;
    public string displayName;
    public int price;
    public bool isDefault;
    public PartVisual visual;
    [Tooltip("Weapon parts: the weapon put on the mount.")]
    public WeaponDefinition weapon;
    [Tooltip("Weapon upgrades: the single version this part replaces. Only buyable while that one is installed on the mount.")]
    public TruckPart upgradeOf;
    public StatModifier[] modifiers = new StatModifier[0];
    [Tooltip("Wheels slot only: the tire's behaviour.")]
    public TireProfile tire = new TireProfile();
    [Tooltip("Magnet slot only: orb pickup radius bonus (0.15 = +15%), multiplied with the orb-radius cards.")]
    public float orbRadiusBonus;
    [Tooltip("Revive slot only: lethal hits survived per hangar visit (GARAGE_EQUIPMENT.md).")]
    public int reviveCharges;
    [Tooltip("NightVision slot only: 1 = green single tube, 2 = green-blue four tubes (NVG.md).")]
    public int nvgLevel;

    // Armor and Cargo tiers stack: each tier's modifiers ADD to those of the lower tiers of the slot (catalog order),
    // so the part's own modifiers are the increment it brings. See ENGINE_UPGRADES.md / CARGO_CAPACITY.md.
    public static bool Stacks(PartSlot slot) => slot == PartSlot.Armor || slot == PartSlot.Cargo;

    public static string SlotName(PartSlot slot)
    {
        switch (slot)
        {
            case PartSlot.Wheels: return "Колёса";
            case PartSlot.Weapon: return "Оружие";
            case PartSlot.Armor: return "Броня";
            case PartSlot.Cargo: return "Кузов";
            case PartSlot.Fuel: return "Топливный бак";
            case PartSlot.Magnet: return "Магнит сфер";
            case PartSlot.Revive: return "Второе дыхание";
            case PartSlot.NightVision: return "Ночное видение";
            default: return slot.ToString();
        }
    }
}
