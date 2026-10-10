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
        if (part.slot == PartSlot.Wheels) stats.SetTire(part.tire);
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

    // ---------- Garage preview ----------
    // While previewing, parts, weapons, platforms and the chassis can be put on the truck to look
    // at them (model + stats) without buying: the truck state (what is saved) keeps the committed
    // loadout, and EndPreview puts the committed loadout and health back. Purchases always go
    // through WorldActions after EndPreview, so nothing previewed can stay on the truck for free.
    class Snapshot
    {
        public string chassis;
        public TruckPart[] parts;
        public TruckPart[] weapons;
        public int mountSet, ownedSets;
        public float health;
    }

    Snapshot committed;
    float previewDamage;
    void OnPreviewDamage(float amount, int source) => previewDamage += amount;
    public bool Previewing => committed != null;

    public void BeginPreview()
    {
        if (Previewing) return;
        var entity = GetComponent<TruckEntity>();
        committed = new Snapshot
        {
            chassis = entity.Chassis != null ? entity.Chassis.Current : null,
            parts = (TruckPart[])installed.Clone(),
            weapons = (TruckPart[])weaponParts.Clone(),
            mountSet = weapons != null ? weapons.ActiveSet : 0,
            ownedSets = OwnedMountSets,
            health = entity.State.health,
        };
        previewDamage = 0f;
        if (entity.Health != null) entity.Health.Damaged += OnPreviewDamage;
    }

    // Value of a stat / of the weapon on a mount before the preview (the current one when not previewing).
    public TruckPart CommittedWeapon(int mount)
    {
        if (!Previewing) return GetWeapon(mount);
        return mount >= 0 && mount < committed.weapons.Length ? committed.weapons[mount] : null;
    }

    public TruckPart CommittedPart(PartSlot slot) => Previewing ? committed.parts[(int)slot] : Get(slot);
    public string CommittedChassis => Previewing ? committed.chassis : GetComponent<TruckEntity>().Chassis?.Current;
    public int CommittedMountSet => Previewing ? committed.mountSet : (weapons != null ? weapons.ActiveSet : 0);

    // Puts the committed loadout back; only what differs is rebuilt.
    public void EndPreview()
    {
        if (!Previewing) return;
        var snap = committed;
        committed = null;
        var entity = GetComponent<TruckEntity>();
        if (entity.Chassis != null && entity.Chassis.Current != snap.chassis)
        {
            // A chassis change refits every mount: rebuild the whole committed loadout on the old chassis.
            entity.Chassis.Select(snap.chassis);
            Restore(Ids(snap.parts), Ids(snap.weapons), Mathf.Max(0, snap.mountSet), snap.ownedSets);
        }
        else
        {
            if (weapons != null && snap.mountSet >= 0 && weapons.ActiveSet != snap.mountSet) SetMountSet(snap.mountSet, false);
            OwnedMountSets = snap.ownedSets;
            for (int i = 0; i < SlotCount; i++)
                if (i != (int)PartSlot.Weapon && installed[i] != snap.parts[i] && snap.parts[i] != null) Install(snap.parts[i]);
            for (int m = 0; m < weaponParts.Length; m++)
            {
                var want = m < snap.weapons.Length ? snap.weapons[m] : null;
                if (weaponParts[m] != want) InstallWeapon(m, want);
            }
        }
        if (entity.Ammo != null) entity.Ammo.ClearPreview();
        // Previewed armor neither heals nor hurts the truck; damage taken meanwhile stays.
        if (entity.Health != null)
        {
            entity.Health.Damaged -= OnPreviewDamage;
            if (!entity.Health.IsDead) entity.State.health = Mathf.Clamp(snap.health - previewDamage, 1f, entity.Health.Max);
        }
        SyncState();
        Changed?.Invoke();
    }

    static string[] Ids(TruckPart[] parts)
    {
        var ids = new string[parts.Length];
        for (int i = 0; i < ids.Length; i++) ids[i] = parts[i] != null ? parts[i].id : null;
        return ids;
    }

    // Installed part ids go into the truck state (saved per player). Not during a preview.
    void SyncState()
    {
        if (Previewing) return;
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
