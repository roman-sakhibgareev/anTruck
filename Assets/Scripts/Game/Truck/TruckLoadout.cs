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
    // 0..TruckTrailers.Max small trailers or TruckTrailers.HeavyLayout (saved in TruckState.trailers).
    public int TrailerLayout => Trailers != null ? Trailers.Layout : 0;

    public event Action Changed;
    // A trailer was destroyed: display name of the gun lost with it (null if none), world position.
    public event Action<string, Vector3> TrailerLost;

    void Start()
    {
        if (installed[0] == null) ResetToDefaults();
        if (Trailers != null) Trailers.Destroyed += OnTrailerDestroyed;
    }

    void OnDestroy()
    {
        if (trailersCache != null) trailersCache.Destroyed -= OnTrailerDestroyed;
    }

    // A trailer was shot to pieces (TRAILERS.md): it is gone with its gun (like a truck death loses installed guns); the
    // trailer behind it, if any, closes up onto the hook in front.
    void OnTrailerDestroyed(int index, Vector3 at)
    {
        if (Previewing || Trailers == null || index < 0 || index >= TrailerCount) return;
        var gun = trailerParts[index];
        if (gun != null) stock[gun.id] = Mathf.Max(0, WeaponOwned(gun) - 1);
        for (int t = index; t < trailerParts.Length - 1; t++) trailerParts[t] = trailerParts[t + 1];
        trailerParts[trailerParts.Length - 1] = null;
        Trailers.RemoveAt(index);
        ReinstallTrailerWeapons();
        SyncState();
        Changed?.Invoke();
        TrailerLost?.Invoke(gun != null && !gun.isDefault ? gun.displayName : null, at);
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
        int trailers = Previewing ? TruckTrailers.CountOf(committed.trailerLayout) : TrailerCount;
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
    // Gun trailers (TRAILERS.md): bought in the garage, they stay until destroyed or the truck dies. Up to two small
    // ones or one heavy one. Each carries one gun, which is an extra mount after the truck mounts. A layout change
    // rebuilds the trailer guns.
    public void SetTrailerCount(int n) => SetTrailerLayout(Mathf.Clamp(n, 0, TruckTrailers.Max));

    public void SetTrailerLayout(int layout)
    {
        if (Trailers == null) return;
        Trailers.SetLayout(layout);
        for (int t = TrailerCount; t < trailerParts.Length; t++) trailerParts[t] = null;
        ReinstallTrailerWeapons();
        SyncState();
        Changed?.Invoke();
    }

    // The truck mount set changed (or a trailer appeared): the trailer guns are put on again. A gun the trailer cannot
    // carry (heavy -> small) goes to storage.
    void ReinstallTrailerWeapons()
    {
        if (weapons == null) return;
        for (int t = 0; t < TrailerCount; t++)
        {
            int mount = weapons.TruckMountCount + t;
            if (trailerParts[t] != null && trailerParts[t].weapon != null && weapons.FitProblem(mount, trailerParts[t].weapon, false) != null)
                trailerParts[t] = null;
            weapons.Install(mount, trailerParts[t] != null ? trailerParts[t].weapon : null);
        }
        if (Trailers != null) Trailers.RefreshMass();
    }

    public int OwnedMountSets { get; private set; } = 1;
    // A bigger set includes the smaller ones (set N = N + 1 mounts, WEAPON_PLATFORMS.md).
    public bool OwnsMountSet(int set) => set <= 0 || (OwnedMountSets >> set) != 0;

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

    // ---------- Truck-bound upgrades ----------
    // Wheels, armor, body, tank, platform, trailers and engine are bought for one truck (WEAPON_PLATFORMS.md): a
    // chassis change parks them in TruckState.parkedTrucks and puts on what the new truck had (defaults when new).
    // Equipment, skills, ammo and the guns stay with the player. All of it is lost with the truck (GameManager.ResetTruck).
    public static readonly PartSlot[] TruckBoundSlots = { PartSlot.Wheels, PartSlot.Armor, PartSlot.Cargo, PartSlot.Fuel, PartSlot.Dozer };
    bool noPark;   // EndPreview goes back to the committed chassis: the previewed one keeps nothing

    ParkedTruck FindParked(string chassis)
    {
        var list = GetComponent<TruckEntity>().State.parkedTrucks;
        if (list != null) foreach (var p in list) if (p != null && p.chassis == chassis) return p;
        return null;
    }

    void Park(string chassis)
    {
        var state = GetComponent<TruckEntity>().State;
        var p = new ParkedTruck
        {
            chassis = chassis,
            parts = new string[TruckBoundSlots.Length],
            mountSet = weapons != null ? Mathf.Max(0, weapons.PreviousSet) : 0,
            ownedMountSets = OwnedMountSets,
            trailers = TrailerLayout,
            trailerHealth = Trailers != null ? Trailers.HealthArray() : null,
            trailerArmor = Trailers != null ? Trailers.ArmorArray() : null,
            trailerArmorHits = Trailers != null ? Trailers.ArmorHitsArray() : null,
            armorHits = state.armorHits,
            engineIndex = state.engineIndex,
            engineStages = state.engineStages != null ? (int[])state.engineStages.Clone() : null,
        };
        for (int i = 0; i < TruckBoundSlots.Length; i++)
        {
            var part = installed[(int)TruckBoundSlots[i]];
            p.parts[i] = part != null && !part.isDefault ? part.id : null;
        }
        var list = new System.Collections.Generic.List<ParkedTruck>();
        if (state.parkedTrucks != null) foreach (var q in state.parkedTrucks) if (q != null && q.chassis != chassis) list.Add(q);
        list.Add(p);
        state.parkedTrucks = list.ToArray();
    }

    // Puts on the truck-bound parts of 'chassis' (parked or defaults); returns the mount set it had.
    int Unpark(string chassis)
    {
        var state = GetComponent<TruckEntity>().State;
        ParkedTruck p = Previewing && chassis == committed.chassis ? null : FindParked(chassis);
        for (int i = 0; i < TruckBoundSlots.Length; i++)
        {
            var slot = TruckBoundSlots[i];
            TruckPart part = null;
            if (Previewing && chassis == committed.chassis) part = committed.parts[(int)slot];
            else if (p != null && p.parts != null && i < p.parts.Length) part = catalog.Find(p.parts[i]);
            if (part == null || part.slot != slot) part = catalog.GetDefault(slot);
            if (part != null) Install(part);
        }
        int set;
        if (Previewing && chassis == committed.chassis) { OwnedMountSets = committed.ownedSets; set = committed.mountSet; }
        else { OwnedMountSets = p != null ? Mathf.Max(1, p.ownedMountSets) : 1; set = p != null ? p.mountSet : 0; }
        bool back = Previewing && chassis == committed.chassis;
        int trailers = back ? committed.trailerLayout : p != null ? p.trailers : 0;
        if (Trailers != null)
        {
            Array.Clear(trailerParts, 0, trailerParts.Length);   // trailer guns go to storage
            Trailers.SetLayout(TruckTrailers.ClampLayout(trailers));
            if (back) Trailers.SetCondition(committed.trailerHealth, committed.trailerArmor, committed.trailerArmorHits);
            else Trailers.SetCondition(p != null ? p.trailerHealth : null, p != null ? p.trailerArmor : null, p != null ? p.trailerArmorHits : null);
        }
        // The engine lives in the truck state, which a preview must not change (the preview shows the current engine).
        if (!Previewing)
        {
            state.armorHits = p != null ? p.armorHits : -1f;
            state.engineIndex = p != null ? p.engineIndex : 0;
            state.engineStages = p != null && p.engineStages != null ? (int[])p.engineStages.Clone() : null;
        }
        return set;
    }

    // After a chassis change ('from' = the previous chassis): the old truck's upgrades are parked and the new
    // truck's put on; the weapons of the old mounts that still exist (by index) go back on when they fit the new
    // truck (payload, mount class), the rest go to storage.
    public void RefitMounts(string from = null, string to = null)
    {
        var keep = weaponParts;
        weaponParts = new TruckPart[0];
        int wanted = weapons.PreviousSet;
        if (Application.isPlaying && from != null && to != null && from != to)
        {
            if (!Previewing && !noPark) Park(from);
            wanted = Unpark(to);
        }
        int set = Mathf.Clamp(wanted, 0, Mathf.Max(0, weapons.mountSets.Length - 1));
        while (set > 0 && !OwnsMountSet(set)) set--;
        weapons.SetMountSet(set);
        weaponParts = new TruckPart[weapons.TruckMountCount];
        for (int m = 0; m < weaponParts.Length; m++)
            if (m < keep.Length && keep[m] != null && (keep[m].weapon == null || weapons.FitProblem(m, keep[m].weapon) == null))
                InstallWeapon(m, keep[m]);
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
        public int trailerLayout;
        public TruckPart[] trailerParts;
        public float[] trailerHealth;
        public int[] trailerArmor;
        public float[] trailerArmorHits;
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
            trailerLayout = TrailerLayout,
            trailerParts = (TruckPart[])trailerParts.Clone(),
            trailerHealth = Trailers != null ? Trailers.HealthArray() : null,
            trailerArmor = Trailers != null ? Trailers.ArmorArray() : null,
            trailerArmorHits = Trailers != null ? Trailers.ArmorHitsArray() : null,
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
        return t < TruckTrailers.CountOf(committed.trailerLayout) ? committed.trailerParts[t] : null;
    }
    public int CommittedTrailerCount => Previewing ? TruckTrailers.CountOf(committed.trailerLayout) : TrailerCount;
    public int CommittedTrailerLayout => Previewing ? committed.trailerLayout : TrailerLayout;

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
            noPark = true;
            try { entity.Chassis.Select(snap.chassis); }
            finally { noPark = false; }
            Restore(Ids(snap.parts), Ids(snap.weapons), Mathf.Max(0, snap.mountSet), snap.ownedSets, null, null, snap.trailerLayout, Ids(snap.trailerParts),
                    snap.trailerHealth, snap.trailerArmor, snap.trailerArmorHits);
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
            if (TrailerLayout != snap.trailerLayout) SetTrailerLayout(snap.trailerLayout);
            for (int t = 0; t < TruckTrailers.CountOf(snap.trailerLayout); t++)
                if (trailerParts[t] != snap.trailerParts[t]) InstallWeapon(weapons.TruckMountCount + t, snap.trailerParts[t]);
            if (Trailers != null) Trailers.SetCondition(snap.trailerHealth, snap.trailerArmor, snap.trailerArmorHits);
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
        entity.State.trailers = TrailerLayout;
        entity.State.trailerWeapons = TrailerWeaponIds();
        if (Trailers != null) Trailers.WriteCondition(entity.State);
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
                        string[] stockIds = null, int[] stockCounts = null, int trailerLayout = 0, string[] trailerIds = null,
                        float[] trailerHealth = null, int[] trailerArmor = null, float[] trailerArmorHits = null)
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
        // A small truck has fewer sets (TruckSpec.MaxMounts): the biggest one it has.
        if (weapons != null) mountSet = Mathf.Min(mountSet, weapons.mountSets.Length - 1);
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
        trailerLayout = TruckTrailers.ClampLayout(trailerLayout);
        if (trailerLayout > 0)
        {
            SetTrailerLayout(trailerLayout);
            if (Trailers != null) Trailers.SetCondition(trailerHealth, trailerArmor, trailerArmorHits);
            for (int t = 0; t < TrailerCount; t++)
            {
                var part = trailerIds != null && t < trailerIds.Length ? catalog.Find(trailerIds[t]) : null;
                if (part != null && part.slot == PartSlot.Weapon) InstallWeapon(weapons.TruckMountCount + t, part);
            }
        }
        EnsureStock();
        SyncState();
    }
}
