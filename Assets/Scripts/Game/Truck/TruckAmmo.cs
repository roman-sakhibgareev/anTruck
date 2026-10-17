using System;
using System.Collections.Generic;
using UnityEngine;

// Ammo of one truck: an ammo BELT per weapon mount (Docs/Design/AMMO_BELT.md).
//  - A belt has AmmoInfo.BeltSlots (4) slots; each holds Standard or one special kind. The weapon fires the
//    slots in order, one slot per trigger pull (a shotgun's pellets, a twin's two barrels and a double-shot
//    volley share that one slot), then starts over.
//  - A special kind must be bought for the weapon TYPE (Key: a twin shares its single's key). What is bought
//    is a number of belt slots of that kind (0..4) at a fixed price per slot (AmmoInfo.Price); a belt may hold
//    up to that many slots of the kind. Rearranging the belt is free; the rounds are not counted (no packs).
//  - Belts are saved per mount in TruckState.ammoBelt, the bought slots per weapon type in ammoOwnKeys/Packed.
//  - What really fires is Effective(): a stored slot the weapon refuses (WeaponDefinition.Accepts) or has not
//    bought (weapon swapped) fires as Standard, but the stored kind is kept for when the gun comes back.
// The bed ammo-pack models (AmmoPackVisuals) now only show which special kinds are in use (DisplayType).
public class TruckAmmo : MonoBehaviour
{
    public const int MaxMounts = 8;
    const int BitsPerKind = 3;

    TruckEntity entity;
    readonly int[] cursor = new int[MaxMounts];        // next belt slot to fire, per mount (not saved)
    readonly int[] lastFired = new int[MaxMounts];     // slot fired last (HUD), -1 none
    bool migrated;

    public event Action Changed;

    TruckEntity Entity => entity != null ? entity : entity = GetComponent<TruckEntity>();
    TruckState State => Entity.State;

    void Awake()
    {
        for (int i = 0; i < MaxMounts; i++) lastFired[i] = -1;
    }

    // ---------- Weapon type key and ownership ----------

    // Ammo belongs to the weapon type: a twin shares the key of the single it upgrades.
    public static string Key(TruckPart part)
    {
        if (part == null || part.slot != PartSlot.Weapon) return null;
        return part.upgradeOf != null ? part.upgradeOf.id : part.id;
    }

    int FindOwn(string key)
    {
        var keys = State.ammoOwnKeys;
        if (keys == null || key == null) return -1;
        for (int i = 0; i < keys.Length; i++) if (keys[i] == key) return i;
        return -1;
    }

    // Belt slots of kind 't' bought for the weapon type of 'part' (0..BeltSlots).
    public int OwnedSlots(TruckPart part, AmmoType t)
    {
        if (t == AmmoType.Standard) return AmmoInfo.BeltSlots;
        int at = FindOwn(Key(part));
        if (at < 0 || State.ammoOwnPacked == null || at >= State.ammoOwnPacked.Length) return 0;
        return (State.ammoOwnPacked[at] >> ((int)t * BitsPerKind)) & 7;
    }

    // Has any slot of this kind been bought for any weapon type (level-up card conditions).
    public bool OwnsAny(AmmoType t)
    {
        var packed = State.ammoOwnPacked;
        if (packed == null) return false;
        foreach (int v in packed) if (((v >> ((int)t * BitsPerKind)) & 7) > 0) return true;
        return false;
    }

    // Has any slot of this kind been bought for the weapon (card hook: "weapon owns ammo kind X").
    public bool Owns(TruckPart part, AmmoType t) => OwnedSlots(part, t) > 0;
    // Same for the weapon currently on a mount.
    public bool OwnsOnMount(int mount, AmmoType t) => Owns(PartOf(mount), t);
    // Does any weapon on the truck have this kind bought and on its belt (card hook: effects that need the kind in play).
    public bool InUse(AmmoType t)
    {
        for (int m = 0; m < MaxMounts; m++)
            for (int s = 0; s < AmmoInfo.BeltSlots; s++)
                if (Effective(m, s) == t) return true;
        return false;
    }

    // Raises the bought slot count of a kind by one (payment is WorldActions' job). False at the maximum.
    public bool GrantSlot(TruckPart part, AmmoType t)
    {
        string key = Key(part);
        if (key == null || t == AmmoType.Standard || OwnedSlots(part, t) >= AmmoInfo.BeltSlots) return false;
        if (part.weapon != null && !part.weapon.Accepts(t)) return false;
        SetOwned(key, t, OwnedSlots(part, t) + 1);
        Changed?.Invoke();
        return true;
    }

    void SetOwned(string key, AmmoType t, int count)
    {
        var s = State;
        int at = FindOwn(key);
        if (at < 0)
        {
            var keys = new List<string>(s.ammoOwnKeys ?? new string[0]);
            var packed = new List<int>(s.ammoOwnPacked ?? new int[0]);
            while (packed.Count < keys.Count) packed.Add(0);
            keys.Add(key);
            packed.Add(0);
            s.ammoOwnKeys = keys.ToArray();
            s.ammoOwnPacked = packed.ToArray();
            at = keys.Count - 1;
        }
        int shift = (int)t * BitsPerKind;
        s.ammoOwnPacked[at] = (s.ammoOwnPacked[at] & ~(7 << shift)) | (Mathf.Clamp(count, 0, AmmoInfo.BeltSlots) << shift);
    }

    TruckPart PartOf(int mount) => Entity != null && Entity.Loadout != null ? Entity.Loadout.GetWeapon(mount) : null;

    // ---------- Belt ----------

    void EnsureBelt()
    {
        var s = State;
        int need = MaxMounts * AmmoInfo.BeltSlots;
        if (s.ammoBelt == null || s.ammoBelt.Length != need)
        {
            var grown = new int[need];
            if (s.ammoBelt != null) Array.Copy(s.ammoBelt, grown, Mathf.Min(need, s.ammoBelt.Length));
            s.ammoBelt = grown;
        }
    }

    // What the player set in a slot (may be invalid for the weapon now on the mount).
    public AmmoType Stored(int mount, int slot)
    {
        if (mount < 0 || mount >= MaxMounts || slot < 0 || slot >= AmmoInfo.BeltSlots) return AmmoType.Standard;
        EnsureBelt();
        int v = State.ammoBelt[mount * AmmoInfo.BeltSlots + slot];
        return v >= 0 && v <= (int)AmmoType.Frozen ? (AmmoType)v : AmmoType.Standard;
    }

    // What really fires from this slot: the stored kind if the weapon accepts it and enough slots of it are bought
    // (counting the same kind in the slots before this one), else Standard.
    public AmmoType Effective(int mount, int slot)
    {
        var t = Stored(mount, slot);
        if (t == AmmoType.Standard) return t;
        var part = PartOf(mount);
        if (part == null || part.weapon == null || !part.weapon.Accepts(t)) return AmmoType.Standard;
        int before = 0;
        for (int i = 0; i < slot; i++) if (Stored(mount, i) == t) before++;
        return before < OwnedSlots(part, t) ? t : AmmoType.Standard;
    }

    // Slots of a kind on the belt of a mount (as stored, except slot 'ignore').
    int UsedElsewhere(int mount, AmmoType t, int ignore)
    {
        int n = 0;
        for (int i = 0; i < AmmoInfo.BeltSlots; i++) if (i != ignore && Stored(mount, i) == t) n++;
        return n;
    }

    // Can this slot take the kind: weapon accepts it and a bought slot of it is free on this belt.
    public bool CanSet(int mount, int slot, AmmoType t)
    {
        if (mount < 0 || mount >= MaxMounts || slot < 0 || slot >= AmmoInfo.BeltSlots) return false;
        if (t == AmmoType.Standard) return true;
        var part = PartOf(mount);
        if (part == null || part.weapon == null || !part.weapon.Accepts(t)) return false;
        return UsedElsewhere(mount, t, slot) < OwnedSlots(part, t);
    }

    public bool SetSlot(int mount, int slot, AmmoType t)
    {
        if (!CanSet(mount, slot, t)) return false;
        EnsureBelt();
        State.ammoBelt[mount * AmmoInfo.BeltSlots + slot] = (int)t;
        Changed?.Invoke();
        return true;
    }

    // Garage click: the next kind this slot may hold (Standard, then every bought kind with a free slot, then Standard again).
    public AmmoType NextKind(int mount, int slot, int direction = 1)
    {
        var order = new List<AmmoType> { AmmoType.Standard };
        order.AddRange(AmmoInfo.Special);
        var current = Effective(mount, slot);
        int at = order.IndexOf(current);
        for (int step = 1; step <= order.Count; step++)
        {
            var t = order[((at + step * direction) % order.Count + order.Count) % order.Count];
            if (CanSet(mount, slot, t)) return t;
        }
        return current;
    }

    public void CycleSlot(int mount, int slot, int direction = 1) => SetSlot(mount, slot, NextKind(mount, slot, direction));

    // Writes the effective kinds back (garage: after a weapon changed, so stale stored kinds do not linger).
    public void Normalize(int mount)
    {
        EnsureBelt();
        for (int i = 0; i < AmmoInfo.BeltSlots; i++) State.ammoBelt[mount * AmmoInfo.BeltSlots + i] = (int)Effective(mount, i);
    }

    // Special slots on the effective belt of a mount.
    public int SpecialCount(int mount)
    {
        int n = 0;
        for (int i = 0; i < AmmoInfo.BeltSlots; i++) if (Effective(mount, i) != AmmoType.Standard) n++;
        return n;
    }

    public bool AnySpecial()
    {
        for (int m = 0; m < MaxMounts; m++) if (SpecialCount(m) > 0) return true;
        return false;
    }

    // ---------- Firing ----------

    // The slot the next shot of the mount uses (HUD highlight).
    public int NextSlot(int mount) => mount >= 0 && mount < MaxMounts ? cursor[mount] % AmmoInfo.BeltSlots : 0;
    public int LastSlot(int mount) => mount >= 0 && mount < MaxMounts ? lastFired[mount] : -1;

    // A mount fires one trigger pull: the kind of the next belt slot, then the belt moves on. Towers and
    // previews never come here. 'weapon' is kept for the call site (the belt already respects its refusals).
    public AmmoType Resolve(int mount, WeaponDefinition weapon = null)
    {
        if (mount < 0 || mount >= MaxMounts) return AmmoType.Standard;
        int slot = cursor[mount] % AmmoInfo.BeltSlots;
        cursor[mount] = (slot + 1) % AmmoInfo.BeltSlots;
        lastFired[mount] = slot;
        var kind = Effective(mount, slot);
        if (weapon != null && kind != AmmoType.Standard && !weapon.Accepts(kind)) kind = AmmoType.Standard;
        return kind;
    }

    // ---------- Hooks for level-up cards (not used by any card yet) ----------

    // Multiplies how long poison / fire last (AntManager.ApplyStatus reads it); cards "Яд и огонь: длительность".
    public float DotDurationMultiplier => 1f + Entity.Stats.CardSum(UpgradeType.DotDuration);
    // Multiplies the burst radius of explosive rounds (ProjectileSystem.Fire); cards "Радиус взрыва".
    public float ExplosionRadiusMultiplier => 1f + Entity.Stats.CardSum(UpgradeType.BlastRadius);

    // ---------- Bed pack models ----------

    // The bed shows one pack model per special kind in use (up to four, in enum order): a look only.
    public AmmoType DisplayType(int slot)
    {
        if (slot < 0 || slot >= AmmoInfo.Slots) return AmmoType.Standard;
        int n = 0;
        foreach (var t in AmmoInfo.Special)
        {
            if (!InUse(t)) continue;
            if (n == slot) return t;
            n++;
        }
        return AmmoType.Standard;
    }

    public AmmoType PackType(int slot) => DisplayType(slot);

    // ---------- Death, ownership upkeep ----------

    // Truck death (after TruckLoadout.LoseInstalledWeapons): bought belt slots stay only for weapon types that are
    // still owned (in storage); the belts start over as Standard.
    public void OnDeath()
    {
        var s = State;
        var loadout = Entity.Loadout;
        if (s.ammoOwnKeys != null && loadout != null && loadout.catalog != null)
        {
            var keys = new List<string>();
            var packed = new List<int>();
            for (int i = 0; i < s.ammoOwnKeys.Length; i++)
            {
                var single = loadout.catalog.Find(s.ammoOwnKeys[i]);
                bool kept = single != null && loadout.WeaponOwned(single) > 0;
                if (!kept && single != null)
                    foreach (var p in loadout.catalog.parts)
                        if (p != null && p.upgradeOf == single && loadout.WeaponOwned(p) > 0) { kept = true; break; }
                if (!kept || i >= s.ammoOwnPacked.Length) continue;
                keys.Add(s.ammoOwnKeys[i]);
                packed.Add(s.ammoOwnPacked[i]);
            }
            s.ammoOwnKeys = keys.ToArray();
            s.ammoOwnPacked = packed.ToArray();
        }
        Clear();
    }

    // Belts start over as Standard (death, new truck). Bought slots are kept (see OnDeath).
    public void Clear()
    {
        State.ammoBelt = new int[MaxMounts * AmmoInfo.BeltSlots];
        State.ammoBeltVersion = 1;
        State.ammoPackType = new int[0];
        State.ammoPackRounds = new int[0];
        for (int i = 0; i < MaxMounts; i++) { cursor[i] = 0; lastFired[i] = -1; }
        Changed?.Invoke();
    }

    // ---------- Save migration ----------

    // Old saves (ammoBeltVersion 0) carried ammo packs: every kind that was in a pack is bought for the weapons now on the
    // mounts (as many slots as it had packs, at most 4) and the belts are filled with those kinds in pack order. Nothing is
    // refunded or charged. Call after the loadout was restored. Safe to call again.
    public void MigrateIfNeeded()
    {
        var s = State;
        if (s.ammoBeltVersion >= 1) return;
        migrated = true;
        var kinds = new List<AmmoType>();
        if (s.ammoPackType != null)
            foreach (int v in s.ammoPackType)
                if (v > 0 && v <= (int)AmmoType.Frozen && kinds.Count < AmmoInfo.BeltSlots) kinds.Add((AmmoType)v);
        s.ammoBelt = new int[MaxMounts * AmmoInfo.BeltSlots];
        s.ammoBeltVersion = 1;
        if (kinds.Count > 0)
        {
            int mounts = Entity.Weapons != null ? Entity.Weapons.MountCount : 0;
            for (int m = 0; m < Mathf.Min(mounts, MaxMounts); m++)
            {
                var part = PartOf(m);
                if (part == null || part.weapon == null) continue;
                int slot = 0;
                foreach (var k in kinds)
                {
                    if (!part.weapon.Accepts(k) || slot >= AmmoInfo.BeltSlots) continue;
                    SetOwned(Key(part), k, Mathf.Max(OwnedSlots(part, k), CountOf(kinds, k)));
                    s.ammoBelt[m * AmmoInfo.BeltSlots + slot++] = (int)k;
                }
            }
        }
        s.ammoPackType = new int[0];
        s.ammoPackRounds = new int[0];
        Changed?.Invoke();
    }

    static int CountOf(List<AmmoType> list, AmmoType t)
    {
        int n = 0;
        foreach (var x in list) if (x == t) n++;
        return n;
    }

    public bool WasMigrated => migrated;

    // ---------- Debug ----------

    // F1: every special kind the weapon on each mount accepts, all slots bought, the belt filled in turn.
    public void DebugGiveAll()
    {
        int mounts = Entity.Weapons != null ? Entity.Weapons.MountCount : 0;
        for (int m = 0; m < Mathf.Min(mounts, MaxMounts); m++)
        {
            var part = PartOf(m);
            if (part == null) continue;
            int slot = 0;
            foreach (var t in AmmoInfo.Special)
            {
                if (!part.weapon.Accepts(t)) continue;
                SetOwned(Key(part), t, AmmoInfo.BeltSlots);
                if (slot < AmmoInfo.BeltSlots) State.ammoBelt[m * AmmoInfo.BeltSlots + slot++] = (int)t;
            }
        }
        EnsureBelt();
        Changed?.Invoke();
    }
}
