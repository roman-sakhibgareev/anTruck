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
        [UnityEngine.Serialization.FormerlySerializedAs("price")] public int basePrice;
        public int price { get => Balance.Price(basePrice); set => basePrice = value; }
        [Tooltip("Model object holding the platform visuals and its mount points; enabled only while the set is active.")]
        public Transform root;
        public Transform[] mounts = new Transform[0];
        [Tooltip("Kind of each mount (generated platforms); empty = every mount is a main mount (old FBX racks).")]
        public TruckPlatforms.MountKind[] kinds = new TruckPlatforms.MountKind[0];
    }

    // Main / cab ring / tail pintle / trailer: decides the heaviest gun and the pedestal rule.
    public TruckPlatforms.MountKind KindOf(int mount)
    {
        if (IsTrailerMount(mount)) return TruckPlatforms.MountKind.Trailer;
        if (mountSets != null && ActiveSet >= 0 && ActiveSet < mountSets.Length)
        {
            var k = mountSets[ActiveSet].kinds;
            if (k != null && mount >= 0 && mount < k.Length) return k[mount];
        }
        return TruckPlatforms.MountKind.Main;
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
        readonly System.Func<float> optics;   // per-weapon Optics Mk bonus (WeaponOptics), read live so a purchase applies at once
        public SlotStats(TruckStats stats, WeaponDefinition weapon, System.Func<float> optics = null) { this.stats = stats; this.weapon = weapon; this.optics = optics; }
        public float Damage => stats.GetWeapon(weapon, StatType.Damage);
        public float FireRate => stats.GetWeapon(weapon, StatType.FireRate);
        public float Range => stats.GetWeapon(weapon, StatType.Range) * (1f + (optics != null ? optics() : 0f));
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

    // Manual mode: LMB fires every mount; holding digit N fires only mount N (index N-1), set each frame by LocalTruckInput.
    public static int ManualKeyMask;
    public static bool MountKeyHeld(int mount) => mount >= 0 && mount < 31 && (ManualKeyMask & (1 << mount)) != 0;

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
    // The set that was active before the last chassis change (TruckLoadout.RefitMounts keeps the mount count).
    public int PreviousSet { get; private set; }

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
        if (ActiveSet >= 0) PreviousSet = ActiveSet;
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
            slot.standHeight = StandFor(mountIndex, weapon, out slot.clearance);
            Build(slot);
        }
        if (mountIndex == 0) stats.PrimaryWeapon = weapon;
        neighboursDirty = true;
        Changed?.Invoke();
    }

    // ---------- Fit rules (WEAPON_PLATFORMS.md) ----------

    // Pedestal height by mount kind (cached per chassis + set + mount + weapon: the truck body does not change).
    readonly Dictionary<string, KeyValuePair<float, WeaponClearance.Result>> standCache = new Dictionary<string, KeyValuePair<float, WeaponClearance.Result>>();

    float StandFor(int mountIndex, WeaponDefinition weapon, out WeaponClearance.Result result)
    {
        if (IsTrailerMount(mountIndex)) return ChooseTrailerStand(mountIndex, weapon, out result);
        string key = $"{(collidersRoot != null ? collidersRoot.name : "")}/{ActiveSet}/{mountIndex}/{weapon.id}";
        if (standCache.TryGetValue(key, out var hit)) { result = hit.Value; return hit.Key; }
        float h = KindOf(mountIndex) == TruckPlatforms.MountKind.Tail
            ? ChooseTailStand(mountIndex, weapon, out result)
            : ChooseStandHeight(mountIndex, weapon, out result, null);
        standCache[key] = new KeyValuePair<float, WeaponClearance.Result>(h, result);
        return h;
    }

    // True when the weapon's size group is bigger than this mount takes (WEAPON_SIZES.md).
    public bool TooBigFor(int mount, WeaponDefinition weapon)
    {
        if (weapon == null || mount < 0 || mount >= mounts.Length) return false;
        var kind = KindOf(mount);
        if (kind == TruckPlatforms.MountKind.Trailer) return false;
        var spec = TruckSpecs.Get(entity != null && entity.Chassis != null ? entity.Chassis.Current : null);
        return weapon.Size > TruckPlatforms.MountMaxSize(kind, spec);
    }

    // Why 'weapon' cannot go on 'mount' next to what is on the other mounts now, or null when it fits:
    // mount class (cab ring / tail pintle take light guns), truck / trailer payload, cradles touching a neighbour.
    // 'geometry' = false skips the cradle check (needs the pedestal height: a few clearance runs the first time).
    public string FitProblem(int mount, WeaponDefinition weapon, bool geometry = true)
    {
        if (weapon == null || mount < 0 || mount >= mounts.Length) return null;
        var kind = KindOf(mount);
        var spec = TruckSpecs.Get(entity != null && entity.Chassis != null ? entity.Chassis.Current : null);
        float kg = weapon.WeightKg;
        if (kind == TruckPlatforms.MountKind.Trailer)
        {
            // Small trailer: light / medium guns and the rotary gun; heavy trailer: the rocket artillery (TRAILERS.md).
            var trailers = entity != null ? entity.Trailers : GetComponent<TruckTrailers>();
            int t = TrailerOfMount(mount);
            var tk = trailers != null && t < trailers.Count ? trailers.KindOf(t) : TruckTrailers.Kind.Small;
            return TruckTrailers.FitProblem(tk, weapon);
        }
        var maxSize = TruckPlatforms.MountMaxSize(kind, spec);
        if (weapon.Size > maxSize)
            return $"Это крепление берёт орудия не крупнее: {WeaponDefinition.SizeAdjective(maxSize)} (это — {WeaponDefinition.SizeAdjective(weapon.Size)})";
        float cap = TruckPlatforms.MountLimitKg(kind, spec);
        if (kg > cap)
            return kind == TruckPlatforms.MountKind.Trailer
                ? $"Тяжело для прицепа: {kg:0} из {cap:0} кг"
                : $"Тяжело для этого крепления: {kg:0} из {cap:0} кг";
        if (kind == TruckPlatforms.MountKind.Trailer) return null;

        float sum = kg;
        for (int m = 0; m < TruckMountCount; m++)
            if (m != mount && Slots[m].weapon != null) sum += Slots[m].weapon.WeightKg;
        if (sum > spec.PayloadKg) return $"Перегруз: {sum:0} из {spec.PayloadKg:0} кг";
        if (!geometry) return null;

        float h = StandFor(mount, weapon, out _);
        for (int m = 0; m < TruckMountCount; m++)
        {
            if (m == mount || Slots[m].weapon == null) continue;
            if (Touches(mount, weapon, h, m, Slots[m].weapon, Slots[m].standHeight))
                return $"Не встаёт рядом с орудием на креплении {m + 1}";
        }
        return null;
    }

    // Cradle of a against cradle + column of b and the other way round (vertical cylinders, 0.1 m gap).
    bool Touches(int a, WeaponDefinition wa, float ha, int b, WeaponDefinition wb, float hb)
    {
        Vector3 pa = transform.InverseTransformPoint(mounts[a].position), pb = transform.InverseTransformPoint(mounts[b].position);
        float d = new Vector2(pa.x - pb.x, pa.z - pb.z).magnitude;
        Cyl(wa, pa.y, ha, out var ca, out var cola);
        Cyl(wb, pb.y, hb, out var cb, out var colb);
        bool Hit(Vector3 x, Vector3 y) => d < x.z + y.z + 0.1f && x.x < y.y && y.x < x.y;
        return Hit(ca, cb) || Hit(ca, colb) || Hit(cola, cb);
    }

    // (bottom, top, radius) of the rotating cradle and of the fixed column, truck-local heights.
    static void Cyl(WeaponDefinition w, float mountY, float stand, out Vector3 cradle, out Vector3 column)
    {
        float top = w.barrelAxisHeight + 0.2f, r = WeaponStand.RadiusOf(w);
        if (w.baseProfile != null && w.baseProfile.Length > 0)
        {
            r = 0f;
            top = 0f;
            foreach (var band in w.baseProfile) { r = Mathf.Max(r, band.z); top = Mathf.Max(top, band.y); }
        }
        cradle = new Vector3(mountY + stand, mountY + stand + top, r);
        column = new Vector3(mountY, mountY + stand, Mathf.Min(WeaponStand.RadiusOf(w), 0.5f));
    }

    // Neighbours changed: clearance is refreshed per gun. Neighbour guns are no longer obstacles (the old fire
    // interlock blocked whole firing sectors when two guns were installed).
    bool neighboursDirty;

    void LateUpdate()
    {
        if (!neighboursDirty) return;
        neighboursDirty = false;
        RefreshNeighbourClearance();
    }

    public void RefreshNeighbourClearance()
    {
        int n = TruckMountCount;
        for (int m = 0; m < n && m < Slots.Length; m++)
        {
            var slot = Slots[m];
            if (slot.weapon == null) continue;
            StandFor(m, slot.weapon, out slot.clearance);
        }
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

    // A tail pintle gun stands low behind the main gun (which fires over it): the lowest pedestal whose cradle clears the
    // truck and whose barrel is clear at level over the rear half (|yaw| >= 90). Forward it lifts over the bed and the cab.
    float ChooseTailStand(int mountIndex, WeaponDefinition weapon, out WeaponClearance.Result result)
    {
        for (float h = WeaponStand.MinHeight; h <= WeaponStand.MinHeight + 1.5f; h += StandStep)
        {
            result = Analyze(mountIndex, weapon, h);
            if (result.baseClear && RearClear(result)) return h;
        }
        return ChooseStandHeight(mountIndex, weapon, out result, null);
    }

    static bool RearClear(WeaponClearance.Result r)
    {
        for (int i = 0; i < r.minElevation.Length; i++)
        {
            float yaw = i * r.yawStep;
            if (yaw >= 90f && yaw <= 270f && r.minElevation[i] > 0f) return false;
        }
        return true;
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
        e.Trailers.DeckOf(TrailerOfMount(mountIndex), out var deckCenter, out var deckHalf);
        var deck = new WeaponClearance.Obb(deckCenter, deckHalf, Quaternion.identity);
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

    public WeaponClearance.Result Analyze(int mountIndex, WeaponDefinition weapon, float spacerHeight) =>
        Analyze(mountIndex, weapon, spacerHeight, null);

    // 'extra': more truck-local obstacles (the other guns' cradles). The platform's own frame (roll bar) always counts.
    public WeaponClearance.Result Analyze(int mountIndex, WeaponDefinition weapon, float spacerHeight, List<WeaponClearance.Obb> extra)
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
        var platforms = GetComponent<TruckPlatforms>();
        var frame = platforms != null ? platforms.ObstaclesOf(ActiveSet) : null;
        if (frame != null) setup.truckBoxes.AddRange(frame);
        if (extra != null) setup.truckBoxes.AddRange(extra);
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
        WeaponStand.MakeMoving(model);
        string prefix = slot.weapon.ModelPrefix;
        Transform yaw = FindDeep(model.transform, prefix + "_Yaw");
        Transform pitch = FindDeep(model.transform, prefix + "_Pitch");
        var muzzles = new List<Transform>();
        var stubs = new List<Transform>();
        for (int i = 1; i <= 160; i++)    // rocket pods: up to 32 tubes per pod, x4 = 128
        {
            var m = FindDeep(model.transform, $"{prefix}_Muzzle_{i}");
            if (m != null) muzzles.Add(m);
            var stub = FindDeep(model.transform, $"{prefix}_Rocket_{i}");
            if (stub != null) stubs.Add(stub);
        }
        var coax = new List<Transform>();
        if (slot.weapon.coaxCount > 0)
            for (int i = 1; i <= 4; i++) { var c = FindDeep(model.transform, $"{prefix}_Coax_{i}"); if (c != null) coax.Add(c); }
        foreach (var r in model.GetComponentsInChildren<Renderer>())
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;

        var controller = model.AddComponent<WeaponController>();
        controller.coaxMuzzles = coax.ToArray();
        controller.truckWeapon = true;
        controller.ownerWeapons = this;
        controller.mountIndex = slot.mountIndex;
        int optMount = slot.mountIndex;
        controller.Stats = new SlotStats(stats, slot.weapon, () =>
        {
            var e = entity != null ? entity : GetComponent<TruckEntity>();
            var part = e != null && e.Loadout != null ? e.Loadout.GetWeapon(optMount) : null;
            return part != null && e.State != null ? WeaponOptics.InstalledBonus(e.State, part) : 0f;
        });
        // No geometric aim limit: truck guns turn and fire freely in every direction (projectiles do not hit
        // the own truck or other guns). The clearance result only picks the pedestal height and feeds the reports.
        controller.MinElevationAt = null;
        int owner = entity != null ? entity.Id : 0;
        controller.Initialize(slot.weapon, yaw, pitch, muzzles.ToArray(), owner, owner * 31 + slot.mountIndex + 1);
        controller.rocketStubs = stubs.ToArray();
        controller.ResetAim();   // rest pose inside the clearance limits
        controller.spinNode = FindDeep(model.transform, prefix + "_Spin");
        controller.enabled = firing;
        slot.controller = controller;
        GunBelt.Attach(prefix,pitch != null ? pitch : model.transform, entity != null ? entity.Ammo : null, slot.mountIndex, slot.weapon != null ? slot.weapon.projectileModel : null);   // swinging ammo belt on the belt-fed machine guns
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
