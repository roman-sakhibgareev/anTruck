using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(menuName = "Truck Prototype/Part Catalog", fileName = "PartCatalog")]
public class PartCatalog : ScriptableObject
{
    public TruckPart[] parts = new TruckPart[0];

    public TruckPart GetDefault(PartSlot slot)
    {
        foreach (var p in parts)
            if (p != null && p.slot == slot && p.isDefault) return p;
        return null;
    }

    public TruckPart Find(string id)
    {
        foreach (var p in parts)
            if (p != null && p.id == id) return p;
        // Guns removed by the gun-family rework (GUN_FAMILIES.md): old saves get the nearest new one.
        string legacy = LegacyWeapon(id);
        if (legacy != null)
            foreach (var p in parts)
                if (p != null && p.id == legacy) return p;
        return null;
    }

    static string LegacyWeapon(string id)
    {
        switch (id)
        {
            case "weapon_hmg127": return "weapon_maxim";
            case "weapon_hmg127_twin": return "weapon_maxim_quad";
            case "weapon_gun50": return "weapon_gun61k";
            case "weapon_gun50_twin": return "weapon_gun61k_twin";
            case "weapon_canister": return "weapon_shipcannon";
            case "weapon_cannon20": return "weapon_zu23";
            case "weapon_cannon20_twin": return "weapon_zu23_twin";
            case "weapon_cannon30": return "weapon_gun2a11";
            case "weapon_cannon30_twin": return "weapon_gun2a11_twin";
            default: return null;
        }
    }

    public List<TruckPart> ForSlot(PartSlot slot)
    {
        var list = new List<TruckPart>();
        foreach (var p in parts)
            if (p != null && p.slot == slot) list.Add(p);
        return list;
    }
}
