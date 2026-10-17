using System;
using UnityEngine;

// Ammo of one truck. Standard rounds are infinite; the special kinds sit in up to four ammo packs
// (AmmoInfo.Slots x AmmoInfo.PackRounds rounds, each pack holds one kind, kinds can be mixed). The
// packs are bought in the garage and saved in TruckState; at the base they refill for free. All
// mounts draw from the same pool per kind, and every mount picks the kind it fires (Selected).
// Garage previews only change what is shown (DisplayType), never the rounds. Docs/Design/AMMO_PACKS.md.
public class TruckAmmo : MonoBehaviour
{
    const int MaxMounts = 8;

    TruckEntity entity;
    readonly int[] preview = { -1, -1, -1, -1 };
    readonly int[] selected = new int[MaxMounts];
    bool selectedLoaded;

    public event Action Changed;
    // HUD: when the packs were last topped up at the base / when a mount fell back to standard rounds.
    public float LastRefill { get; private set; } = -100f;
    public float LastFallback { get; private set; } = -100f;
    public int FallbackMount { get; private set; }
    // The mount the ammo key changes.
    public int SelectedMount { get; set; }

    TruckEntity Entity => entity != null ? entity : entity = GetComponent<TruckEntity>();
    TruckState State => Entity.State;

    void Ensure()
    {
        var s = State;
        if (s.ammoPackType == null || s.ammoPackType.Length != AmmoInfo.Slots) Array.Resize(ref s.ammoPackType, AmmoInfo.Slots);
        if (s.ammoPackRounds == null || s.ammoPackRounds.Length != AmmoInfo.Slots) Array.Resize(ref s.ammoPackRounds, AmmoInfo.Slots);
    }

    // ---------- Packs ----------

    public AmmoType PackType(int slot)
    {
        if (slot < 0 || slot >= AmmoInfo.Slots) return AmmoType.Standard;
        Ensure();
        return (AmmoType)State.ammoPackType[slot];
    }

    public int PackRounds(int slot)
    {
        if (slot < 0 || slot >= AmmoInfo.Slots) return 0;
        Ensure();
        return State.ammoPackRounds[slot];
    }

    // What the truck shows in a slot: the previewed pack while the garage previews one.
    public AmmoType DisplayType(int slot)
    {
        if (slot >= 0 && slot < AmmoInfo.Slots && preview[slot] >= 0) return (AmmoType)preview[slot];
        return PackType(slot);
    }

    public bool IsPreviewing(int slot) => slot >= 0 && slot < AmmoInfo.Slots && preview[slot] >= 0;

    public int Count(AmmoType t)
    {
        if (t == AmmoType.Standard) return int.MaxValue;
        Ensure();
        int sum = 0;
        for (int i = 0; i < AmmoInfo.Slots; i++)
            if (State.ammoPackType[i] == (int)t) sum += State.ammoPackRounds[i];
        return sum;
    }

    public int Capacity(AmmoType t)
    {
        Ensure();
        int sum = 0;
        for (int i = 0; i < AmmoInfo.Slots; i++)
            if (State.ammoPackType[i] == (int)t) sum += AmmoInfo.PackRounds;
        return sum;
    }

    public int PacksInstalled()
    {
        Ensure();
        int n = 0;
        for (int i = 0; i < AmmoInfo.Slots; i++) if (State.ammoPackType[i] != 0) n++;
        return n;
    }

    // Puts a full pack of 'type' in the slot (Standard empties it). No payment: WorldActions does that.
    public void Install(int slot, AmmoType type)
    {
        if (slot < 0 || slot >= AmmoInfo.Slots) return;
        Ensure();
        State.ammoPackType[slot] = (int)type;
        State.ammoPackRounds[slot] = type == AmmoType.Standard ? 0 : AmmoInfo.PackRounds;
        Changed?.Invoke();
    }

    public void Remove(int slot) => Install(slot, AmmoType.Standard);

    // Everything is gone with the truck (death).
    public void Clear()
    {
        State.ammoPackType = new int[AmmoInfo.Slots];
        State.ammoPackRounds = new int[AmmoInfo.Slots];
        ClearPreview();
        Changed?.Invoke();
    }

    public void SetFraction(float fraction)
    {
        Ensure();
        for (int i = 0; i < AmmoInfo.Slots; i++)
            if (State.ammoPackType[i] != 0) State.ammoPackRounds[i] = Mathf.RoundToInt(AmmoInfo.PackRounds * Mathf.Clamp01(fraction));
    }

    // Tops up every pack. Returns true when something was added.
    public bool RefillAll()
    {
        Ensure();
        bool added = false;
        for (int i = 0; i < AmmoInfo.Slots; i++)
        {
            if (State.ammoPackType[i] == 0 || State.ammoPackRounds[i] >= AmmoInfo.PackRounds) continue;
            State.ammoPackRounds[i] = AmmoInfo.PackRounds;
            added = true;
        }
        if (added) LastRefill = Time.time;
        return added;
    }

    // Takes one round of 'type' from the packs (first slot first).
    public bool TryConsume(AmmoType type)
    {
        if (type == AmmoType.Standard || DebugOptions.InfiniteAmmo) return true;
        Ensure();
        for (int i = 0; i < AmmoInfo.Slots; i++)
        {
            if (State.ammoPackType[i] != (int)type || State.ammoPackRounds[i] <= 0) continue;
            State.ammoPackRounds[i]--;
            return true;
        }
        return false;
    }

    // ---------- Garage preview ----------

    public void PreviewSlot(int slot, AmmoType type)
    {
        if (slot < 0 || slot >= AmmoInfo.Slots) return;
        preview[slot] = (int)type;
        Changed?.Invoke();
    }

    public void ClearPreview()
    {
        bool any = false;
        for (int i = 0; i < preview.Length; i++)
        {
            if (preview[i] >= 0) any = true;
            preview[i] = -1;
        }
        if (any) Changed?.Invoke();
    }

    // ---------- Selector (per mount) ----------

    void LoadSelected()
    {
        if (selectedLoaded) return;
        selectedLoaded = true;
        for (int m = 0; m < MaxMounts; m++) selected[m] = PlayerPrefs.GetInt("ammo.mount" + m, 0);
    }

    // The kind a mount wants to fire (may be out of rounds: Resolve falls back).
    public AmmoType Selected(int mount)
    {
        LoadSelected();
        if (mount < 0 || mount >= MaxMounts) return AmmoType.Standard;
        return (AmmoType)selected[mount];
    }

    public void Select(int mount, AmmoType type)
    {
        LoadSelected();
        if (mount < 0 || mount >= MaxMounts) return;
        selected[mount] = (int)type;
        PlayerPrefs.SetInt("ammo.mount" + mount, (int)type);
    }

    // Next kind that is available (standard, then the installed kinds that still have rounds).
    public void Cycle(int mount, int direction = 1)
    {
        var order = new[] { AmmoType.Standard, AmmoType.Explosive, AmmoType.Piercing, AmmoType.Poison, AmmoType.Fire, AmmoType.Electric, AmmoType.Frozen };
        int at = Array.IndexOf(order, Selected(mount));
        for (int step = 1; step <= order.Length; step++)
        {
            var t = order[((at + step * direction) % order.Length + order.Length) % order.Length];
            if (t == AmmoType.Standard || Count(t) > 0 || DebugOptions.InfiniteAmmo && Capacity(t) > 0)
            {
                Select(mount, t);
                return;
            }
        }
    }

    // A mount is about to fire: which kind goes out, and uses up one round. An empty kind falls back to standard.
    // 'weapon' refuses some kinds (WeaponDefinition.ammoBlockMask): those go out as standard and no round is used.
    public AmmoType Resolve(int mount, WeaponDefinition weapon = null)
    {
        var want = Selected(mount);
        if (want == AmmoType.Standard) return want;
        if (weapon != null && !weapon.Accepts(want)) return AmmoType.Standard;
        if (TryConsume(want)) return want;
        Select(mount, AmmoType.Standard);
        LastFallback = Time.time;
        FallbackMount = mount;
        return AmmoType.Standard;
    }
}
