using System;
using System.Collections.Generic;
using UnityEngine;

// Weapon mount points of a truck. Every mount has a slot: a weapon cradle on a fixed pedestal.
// Any number of slots can be filled at once (the garage currently offers only the first,
// unlockedMounts = 1). Installing a weapon picks the pedestal height (see ChooseStandHeight),
// builds pedestal + weapon model on the mount and drives it with a WeaponController.
public class TruckWeapons : MonoBehaviour
{
    public TruckStats stats;
    public TruckDefinition definition;
    public SpacerCatalog spacerCatalog;
    [Tooltip("Mount points of the ACTIVE mount set in slot order (set by SetMountSet).")]
    public Transform[] mounts = new Transform[0];
    [Tooltip("Alternative platforms of the truck model (single platform, racks with 2..4 mounts); one is active at a time.")]
    public MountSet[] mountSets = new MountSet[0];
    [Tooltip("Box colliders of the truck body (the weapon must clear them).")]
    public Transform collidersRoot;
    [Tooltip("Cab roof height of the current chassis (0 = TruckDefinition.cabRoofHeight).")]
    public float cabRoofHeight;

    [Serializable]
    public class MountSet
    {
        public string name;
        [Tooltip("Garage price of the platform (free when owned already).")]
        public int price;
        [Tooltip("Model object holding the platform visuals and its mount points; enabled only while the set is active.")]
        public Transform root;
        public Transform[] mounts = new Transform[0];
    }

    public class Slot
    {
        public int mountIndex;
        public WeaponDefinition weapon;
        public float standHeight;           // fixed pedestal (WeaponStand) under the cradle
        public WeaponClearance.Result clearance;
        public WeaponController controller;
        public GameObject root;             // pedestal + weapon model
    }

    // Stat values of one mounted weapon with this truck's cards and parts.
    class SlotStats : IWeaponStats
    {
        readonly TruckStats stats;
        readonly WeaponDefinition weapon;
        public SlotStats(TruckStats stats, WeaponDefinition weapon) { this.stats = stats; this.weapon = weapon; }
        public float Damage => stats.GetWeapon(weapon, StatType.Damage);
        public float FireRate => stats.GetWeapon(weapon, StatType.FireRate);
        public float Range => stats.GetWeapon(weapon, StatType.Range);
        public float Spread => stats.GetWeapon(weapon, StatType.Spread);
        public float TurnSpeed => stats.GetWeapon(weapon, StatType.TurnSpeed);
        public float ReloadSpeed => stats.ReloadSpeed;
        public float MagazineFactor => stats.MagazineFactor;
    }

    // True when some mounted weapon has a magazine (the ammo capacity card is offered then).
    public bool HasMagazineWeapon
    {
        get
        {
            foreach (var s in Slots)
                if (s.weapon != null && s.weapon.magazine > 0) return true;
            return false;
        }
    }

    // Manual mode (T): truck weapons aim at the crosshair and fire while the left mouse button is held.
    // Saved between runs; the dummy truck's weapons are silent anyway.
    const string ManualKey = "weapons.manualAim";
    static int manualAim = -1;
    public static bool ManualAim
    {
        get
        {
            if (manualAim < 0) manualAim = PlayerPrefs.GetInt(ManualKey, 0);
            return manualAim == 1;
        }
        set
        {
            manualAim = value ? 1 : 0;
            PlayerPrefs.SetInt(ManualKey, manualAim);
        }
    }

    // Which mounts are manual (default: none = auto). A manual mount holds fire unless manual aim (T) is on. Saved per mount index.
    // Trailer guns are keyed by trailer, not by mount index: the index shifts when the mount set changes.
    string ManualMountKey(int mount) => IsTrailerMount(mount) ? "weapons.manualTrailer" + TrailerOfMount(mount) : "weapons.manualMount" + mount;
    public bool IsManualMountOf(int mount) => PlayerPrefs.GetInt(ManualMountKey(mount), 0) != 0;
    public void SetManualMountOf(int mount, bool on)
    {
        PlayerPrefs.SetInt(ManualMountKey(mount), on ? 1 : 0);
        PlayerPrefs.Save();
    }

    Slot[] slots;
    TruckEntity entity;
    bool firing = true;

    public event Action Changed;

    public int MountCount => mounts.Length;
    public int ActiveSet { get; private set; } = -1;

    // The truck's own mounts (active platform) and the gun sockets of the trailers behind it;
    // 'mounts' is both, truck first. A mount index >= TruckMountCount is a trailer gun.
    Transform[] truckMounts;
    Transform[] trailerMounts = new Transform[0];
    public int TruckMountCount => (truckMounts ?? mounts).Length;
    public bool IsTrailerMount(int mount) => mount >= TruckMountCount;
    public int TrailerOfMount(int mount) => mount - TruckMountCount;

    void Recombine(Transform[] truck)
    {
        truckMounts = truck ?? new Transform[0];
        mounts = new Transform[truckMounts.Length + trailerMounts.Length];
        truckMounts.CopyTo(mounts, 0);
        trailerMounts.CopyTo(mounts, truckMounts.Length);
    }

    // Trailer sockets changed (a trailer bought or previewed): the trailer guns are rebuilt by the
    // loadout, the truck's own slots stay as they are.
    public void SetTrailerMounts(Transform[] sockets)
    {
        var truck = truckMounts ?? mounts;
        var old = slots;
        if (old != null)
            for (int i = truck.Length; i < old.Length; i++)
                if (old[i].root != null) Destroy(old[i].root);
        trailerMounts = sockets ?? new Transform[0];
        Recombine(truck);
        if (old != null)
        {
            slots = new Slot[mounts.Length];
            for (int i = 0; i < slots.Length; i++)
                slots[i] = i < truck.Length && i < old.Length ? old[i] : new Slot { mountIndex = i };
        }
        Changed?.Invoke();
    }

    // Switches to another platform: its visuals are enabled, the others hidden, and every slot is
    // emptied (TruckLoadout puts the weapons back). Does nothing when the set is already active.
    public void SetMountSet(int index)
    {
        if (mountSets == null || index < 0 || index >= mountSets.Length || index == ActiveSet) return;
        if (slots != null)
            foreach (var s in slots)
                if (s.root != null) Destroy(s.root);
        ActiveSet = index;
        for (int i = 0; i < mountSets.Length; i++)
            if (mountSets[i].root != null) mountSets[i].root.gameObject.SetActive(i == index);
        Recombine(mountSets[index].mounts);
        slots = null;
        stats.PrimaryWeapon = null;
        Changed?.Invoke();
    }
    // Another chassis: its platforms and body colliders. Every slot is emptied and no platform is
    // active until SetMountSet (TruckLoadout.RefitMounts puts the weapons back).
    public void SetChassis(MountSet[] sets, Transform colliders, float cabRoof)
    {
        if (slots != null)
            foreach (var s in slots)
                if (s.root != null) Destroy(s.root);
        slots = null;
        mountSets = sets;
        collidersRoot = colliders;
        cabRoofHeight = cabRoof;
        ActiveSet = -1;
        Recombine(new Transform[0]);
        stats.PrimaryWeapon = null;
    }

    // R: reload every magazine weapon that is not full.
    public void ReloadAll()
    {
        foreach (var s in Slots)
            if (s.controller != null) s.controller.ReloadNow();
    }

    public Slot GetSlot(int mount) => Slots[mount];
    public WeaponController Primary => Slots.Length > 0 && Slots[0].controller != null ? Slots[0].controller : null;
    public WeaponDefinition PrimaryWeapon => Slots.Length > 0 ? Slots[0].weapon : null;

    Slot[] Slots
    {
        get
        {
            if (slots == null)
            {
                slots = new Slot[mounts.Length];
                for (int i = 0; i < slots.Length; i++) slots[i] = new Slot { mountIndex = i };
            }
            return slots;
        }
    }

    void Awake()
    {
        entity = GetComponent<TruckEntity>();
    }

    public void Install(int mountIndex, WeaponDefinition weapon)
    {
        if (mountIndex < 0 || mountIndex >= mounts.Length) return;
        Slot slot = Slots[mountIndex];
        if (slot.root != null) Destroy(slot.root);
        slot.root = null;
        slot.controller = null;
        slot.weapon = weapon;
        slot.clearance = null;
        slot.standHeight = 0f;

        if (weapon != null)
        {
            slot.standHeight = IsTrailerMount(mountIndex)
                ? ChooseTrailerStand(mountIndex, weapon, out slot.clearance)
                : ChooseStandHeight(mountIndex, weapon, out slot.clearance, null);
            Build(slot);
        }
        if (mountIndex == 0) stats.PrimaryWeapon = weapon;
        Changed?.Invoke();
    }

    // Off while the truck is dead: also applies to weapons installed later (fresh loadout).
    public void SetFiring(bool on)
    {
        firing = on;
        foreach (var s in Slots)
            if (s.controller != null) s.controller.enabled = on;
    }

    public void ResetAim()
    {
        foreach (var s in Slots)
            if (s.controller != null) s.controller.ResetAim();
    }

    // ---------- Pedestal height ----------

    const float StandStep = 0.05f;
    const float StandMax = 3f;
    // How far the barrel may have to lift when it swings over the cab (degrees above level; negative = it must still be
    // able to aim that far DOWN over the cab). Above 0 the short launchers rested aimed into the cab (user report: RK-5,
    // RPG-7, S-5/S-8/S-13, Ataka, Vikhr, Fagot, Kornet); at 0 the barrel only skimmed the roof level, leaving a blind zone
    // of several metres in front of the cab (user report 2026-10-30). Capped by the weapon's own minElevation.
    const float MaxLiftOverCab = -10f;

    // Pedestal height: the lowest one at which the rotating cradle never touches the truck and the barrel never has to
    // lift more than MaxLiftOverCab to clear it (real truck mounts carry the barrel just over the cab roof). The limit only shrinks as the pedestal grows, so it is a bisection
    // (a few clearance checks instead of one per step). 'report' gets every candidate checked.
    public float ChooseStandHeight(int mountIndex, WeaponDefinition weapon, out WeaponClearance.Result result,
        List<KeyValuePair<float, WeaponClearance.Result>> report)
    {
        bool Ok(float h, out WeaponClearance.Result r)
        {
            r = Analyze(mountIndex, weapon, h);
            report?.Add(new KeyValuePair<float, WeaponClearance.Result>(h, r));
            return r.baseClear && r.lowestLimitOverCab <= Mathf.Max(MaxLiftOverCab, weapon.minElevation);
        }

        float lo = WeaponStand.MinHeight, hi = StandMax;
        if (Ok(lo, out result)) return lo;
        if (!Ok(hi, out var top))
        {
            result = top;
            Debug.LogWarning($"{weapon.displayName}: no pedestal height clears the truck on mount {mountIndex}. {result.Summary()}");
            return hi;
        }
        result = top;
        while (hi - lo > StandStep)
        {
            float mid = (lo + hi) * 0.5f;
            if (Ok(mid, out var r)) { hi = mid; result = r; }
            else lo = mid;
        }
        return Mathf.Ceil(hi / 0.01f) * 0.01f;
    }

    // A trailer gun stands on the trailer's deck: the lowest pedestal whose barrel clears the deck and the truck body at
    // level aim (as they are with the trailer straight behind the truck). No cab-roof rule: the gun is behind the cab.
    float ChooseTrailerStand(int mountIndex, WeaponDefinition weapon, out WeaponClearance.Result result)
    {
        for (float h = WeaponStand.MinHeight; h <= WeaponStand.MinHeight + 1.5f; h += StandStep)
        {
            result = AnalyzeTrailer(mountIndex, weapon, h);
            if (result.barrelClearAtLevel && result.baseClear) return h;
        }
        result = AnalyzeTrailer(mountIndex, weapon, WeaponStand.MinHeight);
        return WeaponStand.MinHeight;
    }

    WeaponClearance.Result AnalyzeTrailer(int mountIndex, WeaponDefinition weapon, float spacerHeight)
    {
        var e = entity != null ? entity : GetComponent<TruckEntity>();
        var frame = e.Trailers.RootOf(TrailerOfMount(mountIndex));
        var socket = mounts[mountIndex];
        var setup = new WeaponClearance.Setup
        {
            mountPosition = frame.InverseTransformPoint(socket.position),
            mountRotation = Quaternion.Inverse(frame.rotation) * socket.rotation,
            spacerHeight = spacerHeight,
            barrelAxisHeight = weapon.barrelAxisHeight,
            minElevation = weapon.minElevation,
            cabRoofHeight = 0f,
        };
        // Deck of the trailer (trailer-local) and the truck's boxes moved into the same frame.
        var deck = new WeaponClearance.Obb(new Vector3(0f, 0.56f, 0.05f), new Vector3(0.85f, 0.08f, 1.3f), Quaternion.identity);
        setup.truckBoxes.Add(deck);
        setup.hull = deck;
        var spec = TruckSpecs.Get(e.Chassis != null ? e.Chassis.Current : null);
        Vector3 trailerInTruck = new Vector3(0f, 0f, e.Trailers.NominalAxleZ(TrailerOfMount(mountIndex), spec.pintle.z));
        if (collidersRoot != null)
            foreach (var box in collidersRoot.GetComponentsInChildren<BoxCollider>(true))
            {
                if (box.isTrigger) continue;
                var o = WeaponClearance.BoxOf(box, transform);
                o.center -= trailerInTruck;
                setup.truckBoxes.Add(o);
            }

        string prefix = weapon.ModelPrefix;
        Transform model = weapon.model.transform;
        setup.barrel = WeaponClearance.MeshBox(FindDeep(model, prefix + "_Pitch"));
        setup.weaponBase = WeaponClearance.MeshBox(FindDeep(model, prefix + "_Yaw"));
        setup.baseProfile = weapon.baseProfile;
        return WeaponClearance.Analyze(setup);
    }

    public WeaponClearance.Result Analyze(int mountIndex, WeaponDefinition weapon, float spacerHeight)
    {
        var setup = new WeaponClearance.Setup
        {
            mountPosition = transform.InverseTransformPoint(mounts[mountIndex].position),
            mountRotation = Quaternion.Inverse(transform.rotation) * mounts[mountIndex].rotation,
            spacerHeight = spacerHeight,
            barrelAxisHeight = weapon.barrelAxisHeight,
            minElevation = weapon.minElevation,
            cabRoofHeight = cabRoofHeight > 0f ? cabRoofHeight : definition.cabRoofHeight,
        };
        foreach (var box in collidersRoot.GetComponentsInChildren<BoxCollider>(true))
            if (!box.isTrigger) setup.truckBoxes.Add(WeaponClearance.BoxOf(box, transform));
        var e = entity != null ? entity : GetComponent<TruckEntity>();
        setup.hull = new WeaponClearance.Obb(e.hullCenter, e.hullSize * 0.5f, Quaternion.identity);

        string prefix = weapon.ModelPrefix;
        Transform model = weapon.model.transform;
        setup.barrel = WeaponClearance.MeshBox(FindDeep(model, prefix + "_Pitch"));
        setup.weaponBase = WeaponClearance.MeshBox(FindDeep(model, prefix + "_Yaw"));
        setup.baseProfile = weapon.baseProfile;
        return WeaponClearance.Analyze(setup);
    }

    // ---------- Building the model ----------

    void Build(Slot slot)
    {
        Transform mount = mounts[slot.mountIndex];
        var root = new GameObject($"Weapon{slot.mountIndex}_{slot.weapon.id}").transform;
        root.SetParent(mount, false);
        slot.root = root.gameObject;

        Transform top = WeaponStand.Build(root, slot.weapon, slot.standHeight);

        var model = Instantiate(slot.weapon.model, top, false);
        model.name = slot.weapon.id;
        string prefix = slot.weapon.ModelPrefix;
        Transform yaw = FindDeep(model.transform, prefix + "_Yaw");
        Transform pitch = FindDeep(model.transform, prefix + "_Pitch");
        var muzzles = new List<Transform>();
        var stubs = new List<Transform>();
        for (int i = 1; i <= 24; i++)    // rocket pods have up to 20 tubes
        {
            var m = FindDeep(model.transform, $"{prefix}_Muzzle_{i}");
            if (m != null) muzzles.Add(m);
            var stub = FindDeep(model.transform, $"{prefix}_Rocket_{i}");
            if (stub != null) stubs.Add(stub);
        }
        foreach (var r in model.GetComponentsInChildren<Renderer>())
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;

        var controller = model.AddComponent<WeaponController>();
        controller.truckWeapon = true;
        controller.ownerWeapons = this;
        controller.mountIndex = slot.mountIndex;
        controller.Stats = new SlotStats(stats, slot.weapon);
        var clearance = slot.clearance;
        controller.MinElevationAt = yawAngle => clearance.MinElevationAt(yawAngle);
        int owner = entity != null ? entity.Id : 0;
        controller.Initialize(slot.weapon, yaw, pitch, muzzles.ToArray(), owner, owner * 31 + slot.mountIndex + 1);
        controller.rocketStubs = stubs.ToArray();
        controller.ResetAim();   // rest pose inside the clearance limits
        controller.spinNode = FindDeep(model.transform, prefix + "_Spin");
        controller.enabled = firing;
        slot.controller = controller;
        if (slot.mountIndex == 0) TurretHeadlight.Attach(controller);   // one lamp per turret (night)
    }

    public static Transform FindDeep(Transform t, string name)
    {
        if (t.name == name) return t;
        foreach (Transform child in t)
        {
            var found = FindDeep(child, name);
            if (found != null) return found;
        }
        return null;
    }
}
