using UnityEngine;

public enum PartSlot { Wheels, Weapon, Armor, Cargo, Fuel }

public enum PartVisual { None, Cannon, MachineGun, LightArmor, HeavyArmor, FuelTank1, FuelTank2, FuelTank3 }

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

    public static string SlotName(PartSlot slot)
    {
        switch (slot)
        {
            case PartSlot.Wheels: return "Колёса";
            case PartSlot.Weapon: return "Оружие";
            case PartSlot.Armor: return "Броня";
            case PartSlot.Cargo: return "Кузов";
            case PartSlot.Fuel: return "Топливный бак";
            default: return slot.ToString();
        }
    }
}
