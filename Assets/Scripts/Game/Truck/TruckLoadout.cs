using System;
using UnityEngine;

// Parts installed on the current truck, one per slot. Each slot is a modifier source in
// TruckStats; installing a part replaces that slot's modifiers and visuals. Weapons are per
// mount point: the Weapon slot is mount 0, further mounts are set with InstallWeapon.
public class TruckLoadout : MonoBehaviour
{
    public PartCatalog catalog;
    public TruckStats stats;
    public TruckVisuals visuals;
    public TruckWeapons weapons;

    static readonly int SlotCount = Enum.GetValues(typeof(PartSlot)).Length;
    readonly TruckPart[] installed = new TruckPart[SlotCount];
    TruckPart[] weaponParts = new TruckPart[0];

    public event Action Changed;

    void Start()
    {
        if (installed[0] == null) ResetToDefaults();
    }

    public TruckPart Get(PartSlot slot) => installed[(int)slot];

    public TruckPart GetWeapon(int mount) => mount >= 0 && mount < weaponParts.Length ? weaponParts[mount] : null;

    public static string SourceKey(PartSlot slot) => "part:" + slot;

    public void Install(TruckPart part)
    {
        if (part.slot == PartSlot.Weapon)
        {
            InstallWeapon(0, part);
            return;
        }
        installed[(int)part.slot] = part;
        stats.SetModifiers(SourceKey(part.slot), part.modifiers);
        if (visuals != null) visuals.Apply(part);
        SyncState();
        Changed?.Invoke();
    }

    // Weapon part on a mount (null clears it). Mount 0 is the garage's Weapon slot.
    public void InstallWeapon(int mount, TruckPart part)
    {
        if (weapons == null || mount < 0 || mount >= weapons.MountCount) return;
        if (weaponParts.Length != weapons.MountCount) Array.Resize(ref weaponParts, weapons.MountCount);
        weaponParts[mount] = part;
        if (mount == 0) installed[(int)PartSlot.Weapon] = part;
        weapons.Install(mount, part != null ? part.weapon : null);
        SyncState();
        Changed?.Invoke();
    }

    public int OwnedMountSets { get; private set; } = 1;
    public bool OwnsMountSet(int set) => (OwnedMountSets & (1 << set)) != 0;

    // Moves to another platform of the truck, keeping the weapons of the mounts that still exist
    // (by index). 'owned' marks it as bought.
    public void SetMountSet(int set, bool markOwned = true)
    {
        if (weapons == null || set < 0 || set >= weapons.mountSets.Length) return;
        if (markOwned) OwnedMountSets |= 1 << set;
        var keep = weaponParts;
        weaponParts = new TruckPart[0];
        weapons.SetMountSet(set);
        weaponParts = new TruckPart[weapons.MountCount];
        for (int m = 0; m < weaponParts.Length; m++)
            if (m < keep.Length && keep[m] != null) InstallWeapon(m, keep[m]);
        if (weaponParts.Length > 0 && weaponParts[0] == null) installed[(int)PartSlot.Weapon] = null;
        SyncState();
        Changed?.Invoke();
    }

    // After a chassis change: platform bought-state starts over, the first platform is active and
    // the weapons of the old mounts that still exist (by index) go back on.
    public void RefitMounts()
    {
        OwnedMountSets = 1;
        var keep = weaponParts;
        weaponParts = new TruckPart[0];
        weapons.SetMountSet(0);
        weaponParts = new TruckPart[weapons.MountCount];
        for (int m = 0; m < weaponParts.Length; m++)
            if (m < keep.Length && keep[m] != null) InstallWeapon(m, keep[m]);
        if (weaponParts.Length > 0 && weaponParts[0] == null) installed[(int)PartSlot.Weapon] = null;
        SyncState();
        Changed?.Invoke();
    }

    public void ResetToDefaults()
    {
        OwnedMountSets = 1;
        if (weapons != null && weapons.mountSets.Length > 0 && weapons.ActiveSet != 0)
        {
            weaponParts = new TruckPart[0];
            weapons.SetMountSet(0);
        }
        foreach (PartSlot slot in Enum.GetValues(typeof(PartSlot)))
        {
            var part = catalog.GetDefault(slot);
            if (part != null) Install(part);
        }
        if (weapons != null)
            for (int m = 1; m < weapons.MountCount; m++) InstallWeapon(m, null);
    }

    // Installed part ids go into the truck state (saved per player).
    void SyncState()
    {
        var entity = GetComponent<TruckEntity>();
        if (entity == null) return;
        entity.State.parts = PartIds();
        entity.State.weapons = WeaponIds();
        entity.State.mountSet = weapons != null ? Mathf.Max(0, weapons.ActiveSet) : 0;
        entity.State.ownedMountSets = OwnedMountSets;
    }

    public string[] PartIds()
    {
        var ids = new string[SlotCount];
        for (int i = 0; i < SlotCount; i++) ids[i] = installed[i] != null ? installed[i].id : null;
        return ids;
    }

    public string[] WeaponIds()
    {
        var ids = new string[weaponParts.Length];
        for (int i = 0; i < ids.Length; i++) ids[i] = weaponParts[i] != null ? weaponParts[i].id : null;
        return ids;
    }

    public void Restore(string[] ids, string[] weaponIds = null, int mountSet = 0, int ownedSets = 1)
    {
        ResetToDefaults();
        OwnedMountSets = Mathf.Max(1, ownedSets) | (1 << mountSet);
        if (mountSet > 0) SetMountSet(mountSet, false);
        if (ids != null)
        {
            foreach (var id in ids)
            {
                var part = catalog.Find(id);
                if (part != null) Install(part);
            }
        }
        if (weaponIds != null)
        {
            for (int m = 0; m < weaponIds.Length; m++)
            {
                var part = catalog.Find(weaponIds[m]);
                if (part != null && part.slot == PartSlot.Weapon) InstallWeapon(m, part);
                else if (weaponIds[m] == null) InstallWeapon(m, null);
            }
        }
    }
}
