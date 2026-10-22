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
    TruckPart[] weaponParts = new TruckPart[0];      // the truck's own mounts only
    readonly TruckPart[] trailerParts = new TruckPart[TruckTrailers.Max];   // gun of each trailer (TRAILERS.md)
    TruckTrailers trailersCache;
    TruckTrailers Trailers => trailersCache != null ? trailersCache : trailersCache = GetComponent<TruckTrailers>();
    int TruckMounts => weapons != null ? weapons.TruckMountCount : weaponParts.Length;
    public int TrailerCount => Trailers != null ? Trailers.Count : 0;

    public event Action Changed;

    void Start()
    {
        if (installed[0] == null) ResetToDefaults();
    }

    public TruckPart Get(PartSlot slot) => installed[(int)slot];

    // What the part gives in total: its own modifiers plus those of every lower tier of its slot when the slot stacks.
    public StatModifier[] StackedModifiers(TruckPart part)
    {
        if (part == null) return new StatModifier[0];
        if (!TruckPart.Stacks(part.slot) || catalog == null) return part.modifiers;
        var all = new System.Collections.Generic.List<StatModifier>();
        foreach (var p in catalog.ForSlot(part.slot))
        {
            all.AddRange(p.modifiers);
            if (p == part) break;
        }
        return all.ToArray();
    }

    // A mount index past the truck own mounts is a trailer gun.
    public TruckPart GetWeapon(int mount)
    {
        if (mount < 0) return null;
        if (mount < TruckMounts) return mount < weaponParts.Length ? weaponParts[mount] : null;
        int t = mount - TruckMounts;
        return t < TrailerCount ? trailerParts[t] : null;
    }

    public static string SourceKey(PartSlot slot) => "part:" + slot;

    public void Install(TruckPart part)
    {
        if (part.slot == PartSlot.Weapon)
        {
            InstallWeapon(0, part);
            return;
        }
        installed[(int)part.slot] = part;
        stats.SetModifiers(SourceKey(part.slot), StackedModifiers(part));
        if (part.slot == PartSlot.Wheels) stats.SetTire(part.tire);
        if (part.slot == PartSlot.Magnet) stats.OrbRadiusGarageMultiplier = 1f + part.orbRadiusBonus;
        if (visuals != null) visuals.Apply(part);
        SyncState();
        Changed?.Invoke();
    }

    // Weapon part on a mount (null clears it). Mount 0 is the garage's Weapon slot.
    public void InstallWeapon(int mount, TruckPart part)
    {
        if (weapons == null || mount < 0 || mount >= weapons.MountCount) return;
        if (weapons.IsTrailerMount(mount))
        {
            trailerParts[weapons.TrailerOfMount(mount)] = part;
            weapons.Install(mount, part != null ? part.weapon : null);
            if (Trailers != null) Trailers.RefreshMass();
            SyncState();
            Changed?.Invoke();
            return;
        }
        if (weaponParts.Length != weapons.TruckMountCount) Array.Resize(ref weaponParts, weapons.TruckMountCount);
        weaponParts[mount] = part;
        if (mount == 0) installed[(int)PartSlot.Weapon] = part;
        weapons.Install(mount, part != null ? part.weapon : null);
        SyncState();
        Changed?.Invoke();
    }

    // ---------- Weapon inventory ----------
    // How many of each weapon part the player owns (bought), installed or in storage. Taking a
    // weapon off a mount or replacing it keeps it owned; installing one that is owned and not
    // on a mount is free. Saved in the truck state (weaponStockIds / weaponStockCounts).
    readonly System.Collections.Generic.Dictionary<string, int> stock = new System.Collections.Generic.Dictionary<string, int>();

    public int WeaponOwned(TruckPart part) => part != null && stock.TryGetValue(part.id, out int n) ? n : 0;

    public int WeaponInstalled(TruckPart part)
    {
        int n = 0;
        if (part != null)
            for (int m = 0; m < weaponParts.Length; m++)
                if (weaponParts[m] == part) n++;
        return n;
    }

    // Owned but not on a mount (counts the committed loadout, not a preview).
    public int WeaponSpare(TruckPart part)
    {
        int onMounts = 0;
        int count = Previewing ? committed.weapons.Length : weaponParts.Length;
        for (int m = 0; m < count; m++)
            if (CommittedWeapon(m) == part) onMounts++;
        int trailers = Previewing ? committed.trailerCount : TrailerCount;
        for (int t = 0; t < trailers; t++)
            if ((Previewing ? committed.trailerParts[t] : trailerParts[t]) == part) onMounts++;
        return WeaponOwned(part) - onMounts;
    }

    public void AddWeaponStock(TruckPart part, int delta = 1)
    {
        if (part == null) return;
        stock[part.id] = Mathf.Max(0, WeaponOwned(part) + delta);
        SyncState();
    }

    // Every installed weapon is owned: raise the count where an old save or a refit left it short.
    // Truck death: the weapons on the mounts go down with the truck, those in storage stay.
    // 'lost' / 'kept' get display names. Call before ResetToDefaults (which puts a free default
    // weapon on mount 0, owned again by the EnsureStock that follows).
    public void LoseInstalledWeapons(System.Collections.Generic.List<string> lost, System.Collections.Generic.List<string> kept)
    {
        EnsureStock();
        foreach (var w in AllInstalledWeapons())
        {
            if (lost != null && !w.isDefault) lost.Add(w.displayName);
            stock[w.id] = Mathf.Max(0, WeaponOwned(w) - 1);
        }
        if (kept != null)
            foreach (var kv in stock)
            {
                var p = catalog.Find(kv.Key);
                if (p == null) continue;
                for (int i = 0; i < kv.Value; i++) kept.Add(p.displayName);
            }
    }

    public void EnsureStock()
    {
        var seen = new System.Collections.Generic.Dictionary<string, int>();
        foreach (var w in AllInstalledWeapons())
            seen[w.id] = (seen.TryGetValue(w.id, out int n) ? n : 0) + 1;
        foreach (var kv in seen)
            if (WeaponOwned(catalog.Find(kv.Key)) < kv.Value) stock[kv.Key] = kv.Value;
    }

    // Weapons on the truck mounts and on the trailers (committed state, not a preview).
    System.Collections.Generic.IEnumerable<TruckPart> AllInstalledWeapons()
    {
        foreach (var w in weaponParts) if (w != null) yield return w;
        for (int t = 0; t < TrailerCount; t++) if (trailerParts[t] != null) yield return trailerParts[t];
    }

    // ---------- Trailers ----------
    // Gun trailers (TRAILERS.md): bought one by one in the garage, they stay until the truck dies. Each carries one gun,
    // which is an extra mount after the truck mounts. A trailer count change rebuilds the trailer guns.
    public void SetTrailerCount(int n)
    {
        if (Trailers == null) return;
        n = Mathf.Clamp(n, 0, TruckTrailers.Max);
        Trailers.SetCount(n);
        for (int t = n; t < trailerParts.Length; t++) trailerParts[t] = null;
        ReinstallTrailerWeapons();
        SyncState();
        Changed?.Invoke();
    }

    // The truck mount set changed (or a trailer appeared): the trailer guns are put on again.
    void ReinstallTrailerWeapons()
    {
        if (weapons == null) return;
        for (int t = 0; t < TrailerCount; t++)
            weapons.Install(weapons.TruckMountCount + t, trailerParts[t] != null ? trailerParts[t].weapon : null);
        if (Trailers != null) Trailers.RefreshMass();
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
        weaponParts = new TruckPart[weapons.TruckMountCount];
        for (int m = 0; m < weaponParts.Length; m++)
            if (m < keep.Length && keep[m] != null) InstallWeapon(m, keep[m]);
        if (weaponParts.Length > 0 && weaponParts[0] == null) installed[(int)PartSlot.Weapon] = null;
        ReinstallTrailerWeapons();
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
        weaponParts = new TruckPart[weapons.TruckMountCount];
        for (int m = 0; m < weaponParts.Length; m++)
            if (m < keep.Length && keep[m] != null) InstallWeapon(m, keep[m]);
        if (weaponParts.Length > 0 && weaponParts[0] == null) installed[(int)PartSlot.Weapon] = null;
        ReinstallTrailerWeapons();
        SyncState();
        Changed?.Invoke();
    }

    public void ResetToDefaults()
    {
        OwnedMountSets = 1;
        // The trailers go with the truck (TRAILERS.md); their guns were counted by LoseInstalledWeapons.
        if (Trailers != null && Trailers.Count > 0)
        {
            Array.Clear(trailerParts, 0, trailerParts.Length);
            Trailers.SetCount(0);
        }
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
            for (int m = 1; m < weapons.TruckMountCount; m++) InstallWeapon(m, null);
        if (!Previewing) EnsureStock();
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
        public int trailerCount;
        public TruckPart[] trailerParts;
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
            trailerCount = TrailerCount,
            trailerParts = (TruckPart[])trailerParts.Clone(),
        };
        previewDamage = 0f;
        if (entity.Health != null) entity.Health.Damaged += OnPreviewDamage;
    }

    // Value of a stat / of the weapon on a mount before the preview (the current one when not previewing).
    public TruckPart CommittedWeapon(int mount)
    {
        if (!Previewing) return GetWeapon(mount);
        if (mount < 0) return null;
        if (mount < committed.weapons.Length) return committed.weapons[mount];
        int t = mount - committed.weapons.Length;
        return t < committed.trailerCount ? committed.trailerParts[t] : null;
    }
    public int CommittedTrailerCount => Previewing ? committed.trailerCount : TrailerCount;

    public TruckPart CommittedPart(PartSlot slot) => Previewing ? committed.parts[(int)slot] : Get(slot);
    // Survive-death charges the bought Revive tier gives per hangar visit (never a previewed one).
    public int CommittedReviveCharges => CommittedPart(PartSlot.Revive) != null ? CommittedPart(PartSlot.Revive).reviveCharges : 0;
    // Night-vision level of the bought part (0 = none, never a previewed one).
    public int CommittedNvgLevel => CommittedPart(PartSlot.NightVision) != null ? CommittedPart(PartSlot.NightVision).nvgLevel : 0;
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
            Restore(Ids(snap.parts), Ids(snap.weapons), Mathf.Max(0, snap.mountSet), snap.ownedSets, null, null, snap.trailerCount, Ids(snap.trailerParts));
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
            if (TrailerCount != snap.trailerCount) SetTrailerCount(snap.trailerCount);
            for (int t = 0; t < snap.trailerCount; t++)
                if (trailerParts[t] != snap.trailerParts[t]) InstallWeapon(weapons.TruckMountCount + t, snap.trailerParts[t]);
        }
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
        var ids = new System.Collections.Generic.List<string>();
        var counts = new System.Collections.Generic.List<int>();
        foreach (var kv in stock)
            if (kv.Value > 0) { ids.Add(kv.Key); counts.Add(kv.Value); }
        entity.State.trailers = TrailerCount;
        entity.State.trailerWeapons = TrailerWeaponIds();
        entity.State.weaponStockIds = ids.ToArray();
        entity.State.weaponStockCounts = counts.ToArray();
    }

    public string[] PartIds()
    {
        var ids = new string[SlotCount];
        for (int i = 0; i < SlotCount; i++) ids[i] = installed[i] != null ? installed[i].id : null;
        return ids;
    }

    public string[] TrailerWeaponIds()
    {
        var ids = new string[TrailerCount];
        for (int i = 0; i < ids.Length; i++) ids[i] = trailerParts[i] != null ? trailerParts[i].id : null;
        return ids;
    }

    public string[] WeaponIds()
    {
        var ids = new string[weaponParts.Length];
        for (int i = 0; i < ids.Length; i++) ids[i] = weaponParts[i] != null ? weaponParts[i].id : null;
        return ids;
    }

    public void Restore(string[] ids, string[] weaponIds = null, int mountSet = 0, int ownedSets = 1,
                        string[] stockIds = null, int[] stockCounts = null, int trailerCount = 0, string[] trailerIds = null)
    {
        // Keeping the stock when none is passed (a refit during preview); old saves have none and
        // get it from what is installed.
        if (stockIds != null)
        {
            stock.Clear();
            for (int i = 0; i < stockIds.Length && stockCounts != null && i < stockCounts.Length; i++)
                if (stockIds[i] != null && stockCounts[i] > 0) stock[stockIds[i]] = stockCounts[i];
        }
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
        if (trailerCount > 0)
        {
            SetTrailerCount(trailerCount);
            for (int t = 0; t < trailerCount; t++)
            {
                var part = trailerIds != null && t < trailerIds.Length ? catalog.Find(trailerIds[t]) : null;
                if (part != null && part.slot == PartSlot.Weapon) InstallWeapon(weapons.TruckMountCount + t, part);
            }
        }
        EnsureStock();
        SyncState();
    }
}
