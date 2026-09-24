using System;
using UnityEngine;

// Parts installed on the current truck, one per slot. Each slot is a modifier source in
// TruckStats; installing a part replaces that slot's modifiers and visuals.
public class TruckLoadout : MonoBehaviour
{
    public PartCatalog catalog;
    public TruckStats stats;
    public TruckVisuals visuals;

    static readonly int SlotCount = Enum.GetValues(typeof(PartSlot)).Length;
    readonly TruckPart[] installed = new TruckPart[SlotCount];

    public event Action Changed;

    void Start()
    {
        if (installed[0] == null) ResetToDefaults();
    }

    public TruckPart Get(PartSlot slot) => installed[(int)slot];

    public static string SourceKey(PartSlot slot) => "part:" + slot;

    public void Install(TruckPart part)
    {
        installed[(int)part.slot] = part;
        stats.SetModifiers(SourceKey(part.slot), part.modifiers);
        if (visuals != null) visuals.Apply(part);
        Changed?.Invoke();
    }

    public void ResetToDefaults()
    {
        foreach (PartSlot slot in Enum.GetValues(typeof(PartSlot)))
        {
            var part = catalog.GetDefault(slot);
            if (part != null) Install(part);
        }
    }

    public string[] PartIds()
    {
        var ids = new string[SlotCount];
        for (int i = 0; i < SlotCount; i++) ids[i] = installed[i] != null ? installed[i].id : null;
        return ids;
    }

    public void Restore(string[] ids)
    {
        ResetToDefaults();
        if (ids == null) return;
        foreach (var id in ids)
        {
            var part = catalog.Find(id);
            if (part != null) Install(part);
        }
    }
}
