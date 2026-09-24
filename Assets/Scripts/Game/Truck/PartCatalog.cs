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
        return null;
    }

    public List<TruckPart> ForSlot(PartSlot slot)
    {
        var list = new List<TruckPart>();
        foreach (var p in parts)
            if (p != null && p.slot == slot) list.Add(p);
        return list;
    }
}
