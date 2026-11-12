using System.Collections.Generic;
using UnityEngine;

// Weapon platforms built at runtime from the TruckSpec numbers (Docs/Design/WEAPON_PLATFORMS.md).
// They replace the lattice racks baked into the truck FBX (those are hidden). Mount order is the
// same on every truck and every set adds one mount to the previous one:
//   0 Main   - turntable on a steel subframe over the rear axle; any gun the payload allows
//   1 Ring   - ring mount on a roll bar just behind the cab; light guns only
//   2 Tail L - pintle at the left rear bed corner; light guns only (heavier on big trucks)
//   3 Tail R - pintle at the right rear bed corner
// A truck has TruckSpec.MaxMounts sets. The pieces come from the Blender kit
// Resources/Platforms/PL_Kit (children PL_<piece>, each modelled in a 1 m unit box centred on its
// origin and scaled to size here); without the kit they are plain boxes / cylinders.
public class TruckPlatforms : MonoBehaviour
{
    public const string KitPath = "Platforms/PL_Kit";
    public const float HeavyGunKg = 2500f;          // the main gun shows outrigger jacks from here
    const float SteelKgPerM3 = 450f;                 // frame pieces are hollow sections and empty boxes: a light density (~300-450 kg a frame)

    public enum MountKind { Main, Ring, Tail, Trailer }

    // Per variant: the generated sets and their holder (only the current chassis' holder is active).
    class Layout
    {
        public Transform holder;
        public TruckWeapons.MountSet[] sets;
        public List<WeaponClearance.Obb>[] obstacles;   // truck-local frame pieces per set (guns must clear them)
        public GameObject[] outriggers;                 // per set
        public float[] frameMass;
        public Vector3[] frameCenter;
    }

    readonly Dictionary<string, Layout> layouts = new Dictionary<string, Layout>();
    Layout current;
    TruckWeapons weapons;
    TruckEntity entity;
    static GameObject kit;
    static bool kitLooked;
    static Material steel;

    public static MountKind KindOfIndex(int mountIndex) =>
        mountIndex <= 0 ? MountKind.Main : mountIndex == 1 ? MountKind.Ring : MountKind.Tail;

    // Heaviest gun a mount takes, kg (the truck payload is checked separately).
    public static float MountLimitKg(MountKind kind, TruckSpec spec)
    {
        switch (kind)
        {
            case MountKind.Ring: return WeaponDefinition.LightMountKg;
            case MountKind.Tail: return spec != null && spec.PayloadKg >= 6000f ? 2f * WeaponDefinition.LightMountKg : WeaponDefinition.LightMountKg;
            case MountKind.Trailer: return TruckTrailers.PayloadKg;
            default: return float.MaxValue;
        }
    }

    // Biggest size group a mount takes (WEAPON_SIZES.md): the ring and the tail pintles take small guns (medium on a
    // truck with 6 t payload tail pintles), the small trailer small + medium, everything else any.
    public static WeaponSize MountMaxSize(MountKind kind, TruckSpec spec)
    {
        switch (kind)
        {
            case MountKind.Ring: return WeaponSize.Small;
            case MountKind.Tail: return spec != null && spec.PayloadKg >= 6000f ? WeaponSize.Medium : WeaponSize.Small;
            default: return WeaponSize.Big;
        }
    }

    void Awake()
    {
        weapons = GetComponent<TruckWeapons>();
        entity = GetComponent<TruckEntity>();
        if (weapons != null) weapons.Changed += OnWeaponsChanged;
    }

    void OnDestroy()
    {
        if (weapons != null) weapons.Changed -= OnWeaponsChanged;
    }

    // Generated sets for this chassis (built once, the FBX racks hidden); the holder of every other chassis is hidden.
    public TruckWeapons.MountSet[] SetsFor(TruckChassis.Variant variant)
    {
        var spec = TruckSpecs.Get(variant.id);
        if (!layouts.TryGetValue(variant.id, out var layout))
        {
            // The FBX racks go; the truck's own cargo bed (_Platform_Single) stays and the extensions stand on it.
            foreach (var old in variant.mountSets)
                if (old != null && old.root != null) old.root.gameObject.SetActive(old.root.name.EndsWith("_Platform_Single"));
            HideSponsons(variant);
            layout = Build(variant, spec);
            layouts[variant.id] = layout;
        }
        foreach (var l in layouts.Values) l.holder.gameObject.SetActive(l == layout);
        current = layout;
        return layout.sets;
    }

    // Frame pieces of a set that a gun on it must clear (truck-local).
    public List<WeaponClearance.Obb> ObstaclesOf(int set)
    {
        if (current == null || set < 0 || set >= current.obstacles.Length) return null;
        return current.obstacles[set];
    }

    static void HideSponsons(TruckChassis.Variant variant)
    {
        if (variant.model == null) return;
        foreach (var t in variant.model.GetComponentsInChildren<Transform>(true))
            if (t.name.Contains("_Sponson") || t.name.Contains("_Rack_"))
                t.gameObject.SetActive(false);
    }

    // ---------- Layout numbers (truck-local metres) ----------

    public struct Points
    {
        public float deck, bedFront, bedRear, bedX, ringZ, ringTop, mainZ, tailZ, tailX;
        public Vector3 Main => new Vector3(0f, deck + 0.02f, mainZ);   // on the deck itself: it was +0.30 when two turntable rings stood under the gun (removed in 255c2a9, left it floating)
        public Vector3 Ring => new Vector3(0f, ringTop + 0.16f, ringZ);
        public Vector3 TailC => new Vector3(0f, deck + 0.08f, tailZ);
        public Vector3 TailL => new Vector3(-tailX, deck + 0.08f, tailZ);
        public Vector3 TailR => new Vector3(tailX, deck + 0.08f, tailZ);
    }

    // The truck's own cargo bed (FBX node <id>_Platform_Single), truck-local m, measured in Blender 2026-10-31:
    // floor height, front (headboard) and rear edge z, half width. Every bed floor clears the wheel tops.
    static bool Bed(string id, out float floor, out float front, out float rear, out float halfX)
    {
        switch (id)
        {
            case "GAZ_AA": floor = 0.92f; front = -0.41f; rear = -2.95f; halfX = 1.00f; return true;
            case "GAZ_53": floor = 1.06f; front = 0.20f; rear = -3.60f; halfX = 1.15f; return true;
            case "GAZ_66": floor = 1.18f; front = 0.45f; rear = -2.95f; halfX = 1.15f; return true;
            case "ZIL_130": floor = 1.08f; front = 0.41f; rear = -3.52f; halfX = 1.20f; return true;
            case "ZIL_131": floor = 1.16f; front = 0.22f; rear = -3.26f; halfX = 1.20f; return true;
            case "Ural_4320": floor = 1.39f; front = 0.47f; rear = -3.50f; halfX = 1.20f; return true;
            case "KamAZ_5320": floor = 1.26f; front = 1.37f; rear = -3.95f; halfX = 1.22f; return true;
            case "KrAZ_255": floor = 1.52f; front = 0.10f; rear = -4.42f; halfX = 1.30f; return true;
            // Secret crawlers (SECRET_VEHICLES.md): no cargo bed, the deck is a flat bit of roof.
            case "Killdozer": floor = 4.45f; front = 1.4f; rear = -0.4f; halfX = 1.5f; return true;   // the cab's low central roof
            case "BMP2": floor = 1.95f; front = 1.0f; rear = -2.3f; halfX = 1.4f; return true;        // hull roof; the ring mount sits on the turret
            default: floor = front = rear = halfX = 0f; return false;
        }
    }

    // Public view of the measured bed for other visuals (ammo packs): false when the chassis has no cargo bed entry.
    public static bool BedBox(string id, out float floor, out float front, out float rear, out float halfX) => Bed(id, out floor, out front, out rear, out halfX);

    public static Points PointsOf(TruckSpec s)
    {
        var p = new Points();
        if (!Bed(s.id, out p.deck, out p.bedFront, out p.bedRear, out p.bedX))
        {
            p.deck = s.platformHeight - 0.12f; p.bedFront = s.cabRear - 0.3f; p.bedRear = s.zRear; p.bedX = s.halfWidth - 0.1f;
        }
        // The "over the cab" mount stands on a pedestal on the cab roof (Docs/Design/WEAPON_PLATFORMS.md, 2026-11-08):
        // over the middle of the roof, the gun pivot above the roof line.
        p.ringZ = s.cabRear + (s.windshield - s.cabRear) * 0.45f;
        p.ringTop = s.cabRoof + 0.22f;
        p.tailZ = p.bedRear + 0.50f;
        p.tailX = Mathf.Min(s.halfWidth - 0.45f, p.bedX - 0.40f);
        float main = Mathf.Min(s.rearAxleZ, p.bedFront - 0.30f - 1.2f);
        if (s.MaxMounts >= 3) main = Mathf.Max(main, p.tailZ + 1.1f);
        p.mainZ = main;
        if (s.secret)
        {
            // Roof decks: the main gun sits mid-deck, the ring mount on a roll bar over the turret / cab.
            // Killdozer: the main gun on the low central roof, the ring mount on the tall rear tower.
            p.mainZ = s.id == "BMP2" ? -1.7f : 0.5f;
            p.ringZ = s.id == "BMP2" ? 0.2f : -2.0f;
            p.ringTop = s.id == "BMP2" ? 3.5f : 7.0f;
        }
        return p;
    }

    // ---------- Building ----------

    Layout Build(TruckChassis.Variant variant, TruckSpec s)
    {
        var p = PointsOf(s);
        int count = s.MaxMounts;
        var layout = new Layout
        {
            holder = new GameObject("Platforms_" + s.id).transform,
            sets = new TruckWeapons.MountSet[count],
            obstacles = new List<WeaponClearance.Obb>[count],
            outriggers = new GameObject[count],
            frameMass = new float[count],
            frameCenter = new Vector3[count],
        };
        layout.holder.SetParent(transform, false);
        int layer = variant.model != null ? variant.model.layer : gameObject.layer;
        bool bmp = s.id == "BMP2";    // built-in armament on the model's own turret (SecretVehicles.cs): no deck pieces
        string[] names = { "Турель в кузове", "+ турель над кабиной", "+ кормовой штырь", "+ два кормовых штыря" };
        // Every set is symmetric (no one-sided weight): 3 mounts = a centre tail post, 4 = two corner posts.
        MountKind[] KindsOf(int set) => set < 2 ? new[] { MountKind.Main, MountKind.Ring }
                                                : new[] { MountKind.Main, MountKind.Ring, MountKind.Tail, MountKind.Tail };
        // BMP-2: invisible fire-control mounts inside the original turret (BmpTurret hides the weapon models): 2A42, PKT beside it, Fagot at the roof rail.
        Vector3[] bmpPoints = { new Vector3(-0.3f, 1.9f, 1.3f), new Vector3(0.07f, 1.9f, 1.3f), new Vector3(-0.9f, 1.9f, 0f), Vector3.zero };
        Vector3[] PointsFor(int set) => bmp ? bmpPoints : set == 2 ? new[] { p.Main, p.Ring, p.TailC } : new[] { p.Main, p.Ring, p.TailL, p.TailR };

        for (int set = 0; set < count; set++)
        {
            var root = new GameObject($"Set_{set + 1}").transform;
            root.SetParent(layout.holder, false);
            var pieces = new Builder(root, layer);

            // Everything stands on the truck's own bed floor (kept visible): turntable, roll bar, tail posts, ammo boxes.
            // (no bed turntable rings: the gun brings its own cradle and pedestal, the old rings stood unused beside it)
            // (the two ready-ammo boxes beside the main gun are gone: no standard ammo supply for now, ROADMAP_2026_11 item 9)

            if (set >= 1 && !bmp && !s.secret)
            {
                CabMount(pieces, p, s);   // a different stand per truck
            }
            else if (set >= 1 && !bmp)
            {
                // Roll bar behind the cab: two posts, a box-beam crossbar, struts raked back to the bed against recoil.
                float postX = p.bedX - 0.12f;
                float postH = p.ringTop - p.deck;
                foreach (float sx in new[] { -1f, 1f })
                {
                    var post = new Vector3(sx * postX, p.deck + postH * 0.5f, p.ringZ);
                    pieces.Box("PL_Post", post, new Vector3(0.14f, postH, 0.14f), obstacle: true);
                    Vector3 top = new Vector3(sx * postX, p.ringTop - 0.15f, p.ringZ - 0.05f);
                    Vector3 foot = new Vector3(sx * postX, p.deck + 0.05f, p.ringZ - Mathf.Min(1.0f, postH * 0.8f));
                    pieces.Strut("PL_Post", top, foot, 0.1f);
                }
                pieces.Box("PL_Cross", new Vector3(0f, p.ringTop, p.ringZ), new Vector3(2f * postX + 0.14f, 0.2f, 0.2f), obstacle: true);
                pieces.Cylinder("PL_RingPlate", new Vector3(0f, p.ringTop + 0.13f, p.ringZ), new Vector3(0.75f, 0.06f, 0.75f));
            }
            if (set == 2 && !bmp) TailPost(pieces, p, p.TailC, 0f, s);
            if (set >= 3 && !bmp) { TailPost(pieces, p, p.TailL, -1f, s); TailPost(pieces, p, p.TailR, 1f, s); }

            // Outrigger jacks at the rear corners, stowed upright: shown with a heavy main gun. A beam under the bed floor
            // carries them out past the bed side; the pad hangs a hand above the ground (wheel bottoms are at y ~0).
            var jacks = new GameObject("Outriggers").transform;
            jacks.SetParent(root, false);
            var jackPieces = new Builder(jacks, layer);
            float jackTop = p.deck - 0.10f, padY = Mathf.Max(0.25f, p.deck - 1.0f);
            float jz = p.bedRear + 0.3f;
            jackPieces.Box("PL_Cross", new Vector3(0f, p.deck - 0.16f, jz), new Vector3(2f * p.bedX + 0.3f, 0.12f, 0.14f));
            foreach (float sx in new[] { -1f, 1f })
            {
                float x = sx * (p.bedX + 0.08f);
                jackPieces.Box("PL_Jack", new Vector3(x, (jackTop + padY) * 0.5f, jz), new Vector3(0.14f, jackTop - padY, 0.14f));
                jackPieces.Box("PL_JackPad", new Vector3(x, padY - 0.025f, jz), new Vector3(0.34f, 0.05f, 0.34f));
            }
            jacks.gameObject.SetActive(false);
            layout.outriggers[set] = jacks.gameObject;

            var kinds = KindsOf(set);
            var points = PointsFor(set);
            var mounts = new Transform[set + 1];
            for (int m = 0; m <= set; m++)
            {
                var t = new GameObject($"{s.id}_Mount_{m}_{kinds[m]}").transform;
                t.SetParent(root, false);
                t.localPosition = points[m];
                mounts[m] = t;
            }
            var mk = new MountKind[set + 1];
            System.Array.Copy(kinds, mk, set + 1);
            layout.sets[set] = new TruckWeapons.MountSet { name = names[set], price = SetPrices[set], root = root, mounts = mounts, kinds = mk };
            layout.obstacles[set] = pieces.obstacles;
            layout.frameMass[set] = pieces.mass;
            layout.frameCenter[set] = pieces.mass > 0f ? pieces.moment / pieces.mass : Vector3.zero;
            root.gameObject.SetActive(false);
        }
        return layout;
    }

    // Prices of the sets (WEAPON_PLATFORMS.md, same on every truck that has room for them).
    public static readonly int[] SetPrices = { 0, 300, 1125, 3000 };

    static void TailPost(Builder pieces, Points p, Vector3 at, float side, TruckSpec s)
    {
        pieces.Box("PL_TailBase", new Vector3(at.x, p.deck + 0.04f, at.z), new Vector3(0.5f, 0.08f, 0.5f));
        // Gussets toward the bed side (both sides for the centre post) and the tailgate.
        if (side == 0f)
            foreach (float g in new[] { -1f, 1f })
                pieces.Box("PL_Gusset", new Vector3(at.x + g * 0.22f, p.deck + 0.2f, at.z), new Vector3(0.04f, 0.3f, 0.4f));
        else
            pieces.Box("PL_Gusset", new Vector3(at.x - side * 0.22f, p.deck + 0.2f, at.z), new Vector3(0.04f, 0.3f, 0.4f));
        pieces.Box("PL_Gusset", new Vector3(at.x, p.deck + 0.2f, at.z - 0.22f), new Vector3(0.4f, 0.3f, 0.04f));
        // (no basic-ammo boxes on the tail posts: ammo is not a loose supply, ROADMAP_2026_11 item 9)
    }

    // The "over the cab" mount: a different steel stand per truck, all ending in a ring plate at p.ringTop + 0.13 and
    // sunk 15 cm into the roof (it is domed), built from closed primitives only (Builder.Solid).
    static void CabMount(Builder pieces, Points p, TruckSpec s)
    {
        float roofY = s.cabRoof, plateY = p.ringTop + 0.13f, z0 = p.ringZ, top = p.ringTop + 0.1f;   // legs end inside the plate
        pieces.Solid = true;   // closed primitives only: the Blender kit pieces are open tubes (see-through from inside)
        float roofL = Mathf.Max(0.6f, s.windshield - s.cabRear);
        float dx = Mathf.Min(0.55f, s.halfWidth - 0.4f), dz = Mathf.Min(0.45f, roofL * 0.4f);
        float foot = roofY - 0.15f;   // sunk into the roof: it is domed and sloped at the edges
        void Plate(float w) => pieces.Cylinder("PL_RingPlate", new Vector3(0f, plateY, z0), new Vector3(w, 0.06f, w));
        void Base(float w, float d) => pieces.Box("PL_TailBase", new Vector3(0f, roofY - 0.01f, z0), new Vector3(w, 0.06f, d));
        void Leg(float x, float z, float topX, float topZ, float th) =>
            pieces.Strut("PL_Post", new Vector3(x, foot, z0 + z), new Vector3(topX, top, z0 + topZ), th);
        void Upright(float x, float z, float th) =>
            pieces.Box("PL_Post", new Vector3(x, (foot + top) * 0.5f, z0 + z), new Vector3(th, top - foot, th), obstacle: true);
        switch (s.id)
        {
            case "GAZ_AA":      // light tripod: three raked legs to the plate
                Leg(-dx, -dz * 0.7f, 0f, -0.1f, 0.08f); Leg(dx, -dz * 0.7f, 0f, -0.1f, 0.08f); Leg(0f, dz, 0f, 0.1f, 0.08f);
                pieces.Box("PL_Cross", new Vector3(0f, top, z0), new Vector3(0.4f, 0.1f, 0.4f), obstacle: true);
                Plate(0.65f);
                break;
            case "GAZ_53":      // short fat column on a plate with four small gussets
                Base(0.9f, 0.9f);
                pieces.Box("PL_Post", new Vector3(0f, (roofY + top) * 0.5f, z0), new Vector3(0.26f, top - roofY, 0.26f), obstacle: true);
                foreach (float g in new[] { -1f, 1f })
                {
                    pieces.Box("PL_Gusset", new Vector3(g * 0.2f, roofY + 0.2f, z0), new Vector3(0.05f, 0.4f, 0.4f));
                    pieces.Box("PL_Gusset", new Vector3(0f, roofY + 0.2f, z0 + g * 0.2f), new Vector3(0.4f, 0.4f, 0.05f));
                }
                Plate(0.75f);
                break;
            case "GAZ_66":      // low roof-rail frame: two fore-aft rails, four uprights, a cross beam under the plate
                foreach (float sx in new[] { -1f, 1f })
                {
                    pieces.Box("PL_Cross", new Vector3(sx * dx, roofY + 0.05f, z0), new Vector3(0.1f, 0.1f, dz * 2f + 0.2f));
                    Upright(sx * dx, -dz, 0.08f); Upright(sx * dx, dz, 0.08f);
                }
                pieces.Box("PL_Cross", new Vector3(0f, top, z0), new Vector3(2f * dx + 0.1f, 0.1f, 0.14f), obstacle: true);
                Plate(0.7f);
                break;
            case "ZIL_130":     // arch: two side posts and an overhead beam carrying the plate
                foreach (float sx in new[] { -1f, 1f })
                {
                    pieces.Box("PL_TailBase", new Vector3(sx * dx, roofY - 0.01f, z0), new Vector3(0.22f, 0.06f, 0.5f));
                    Upright(sx * dx, 0f, 0.1f);
                    pieces.Strut("PL_Post", new Vector3(sx * dx, top - 0.1f, z0), new Vector3(sx * dx * 0.3f, top - 0.02f, z0), 0.07f);
                }
                pieces.Box("PL_Cross", new Vector3(0f, top - 0.03f, z0), new Vector3(0.7f, 0.1f, 0.14f), obstacle: true);
                Plate(0.7f);
                break;
            case "ZIL_131":     // Y-fork: a short column splitting into forward and rearward arms
                Base(0.8f, 1.0f);
                pieces.Box("PL_Post", new Vector3(0f, (roofY + top) * 0.5f, z0), new Vector3(0.2f, top - roofY, 0.2f), obstacle: true);
                Leg(0f, 0f, 0f, -0.3f, 0.1f); Leg(0f, 0f, 0f, 0.3f, 0.1f);
                pieces.Box("PL_Cross", new Vector3(0f, top, z0), new Vector3(0.3f, 0.1f, 0.7f), obstacle: true);
                Plate(0.75f);
                break;
            case "Ural_4320":   // four-legged square tower with X braces front and back
                foreach (float sx in new[] { -1f, 1f })
                    foreach (float sz in new[] { -1f, 1f })
                        Upright(sx * 0.36f, sz * 0.36f, 0.09f);
                foreach (float sz in new[] { -1f, 1f })
                {
                    pieces.Strut("PL_Post", new Vector3(-0.36f, foot, z0 + sz * 0.36f), new Vector3(0.36f, top, z0 + sz * 0.36f), 0.05f);
                    pieces.Strut("PL_Post", new Vector3(0.36f, foot, z0 + sz * 0.36f), new Vector3(-0.36f, top, z0 + sz * 0.36f), 0.05f);
                }
                pieces.Box("PL_Cross", new Vector3(0f, top, z0), new Vector3(0.85f, 0.08f, 0.85f));
                Plate(0.8f);
                break;
            case "KamAZ_5320":  // heavy drum: wide base ring, thick column, rear buttresses
                pieces.Cylinder("PL_TailBase", new Vector3(0f, roofY, z0), new Vector3(1.3f, 0.08f, 1.3f));
                pieces.Cylinder("PL_Post", new Vector3(0f, (roofY + top) * 0.5f, z0), new Vector3(0.5f, top - roofY, 0.5f));
                pieces.Box("PL_Post", new Vector3(0f, roofY + 0.1f, z0), new Vector3(0.7f, 0.1f, 0.7f), obstacle: true);
                foreach (float sx in new[] { -1f, 1f })
                    pieces.Strut("PL_Post", new Vector3(sx * 0.5f, roofY + 0.05f, z0 - 0.1f), new Vector3(sx * 0.2f, top - 0.1f, z0 - 0.1f), 0.1f);
                Plate(0.85f);
                break;
            default:            // KrAZ: two A-frames (front and rear) tied by cross bars
                foreach (float sz in new[] { -1f, 1f })
                {
                    Leg(-dx, sz * dz, 0f, sz * 0.18f, 0.1f);
                    Leg(dx, sz * dz, 0f, sz * 0.18f, 0.1f);
                    pieces.Box("PL_Cross", new Vector3(0f, roofY + 0.12f, z0 + sz * dz * 0.75f), new Vector3(dx * 1.2f, 0.07f, 0.07f));
                }
                pieces.Box("PL_Cross", new Vector3(0f, top, z0), new Vector3(0.3f, 0.12f, 0.5f), obstacle: true);
                Plate(0.8f);
                break;
        }
        pieces.Solid = false;
    }

    // ---------- Payload and outriggers ----------

    void OnWeaponsChanged()
    {
        if (weapons == null) return;
        int set = weapons.ActiveSet;
        float mass = 0f;
        Vector3 moment = Vector3.zero;
        if (current != null && set >= 0 && set < current.sets.Length)
        {
            mass += current.frameMass[set];
            moment += current.frameCenter[set] * current.frameMass[set];
        }
        float mainKg = 0f;
        int truckMounts = weapons.TruckMountCount;
        for (int m = 0; m < truckMounts; m++)
        {
            var slot = weapons.GetSlot(m);
            if (slot.weapon == null) continue;
            float kg = slot.weapon.WeightKg;
            if (m == 0) mainKg = kg;
            var at = transform.InverseTransformPoint(weapons.mounts[m].position) + Vector3.up * (slot.standHeight + 0.5f);
            mass += kg;
            moment += at * kg;
        }
        if (current != null)
            for (int i = 0; i < current.outriggers.Length; i++)
                if (current.outriggers[i] != null) current.outriggers[i].SetActive(i == set && mainKg >= HeavyGunKg);
        var e = entity != null ? entity : GetComponent<TruckEntity>();
        if (e != null && e.Car != null)
            e.Car.SetPayload("weapons", mass * DriveTuning.Instance.massScale, mass > 0f ? moment / mass : Vector3.zero);
    }

    // ---------- Pieces ----------

    class Builder
    {
        readonly Transform root;
        readonly int layer;
        public readonly List<WeaponClearance.Obb> obstacles = new List<WeaponClearance.Obb>();
        public float mass;
        public Vector3 moment;
        public bool Solid;   // ignore the Blender kit: closed Unity primitives only

        public Builder(Transform root, int layer) { this.root = root; this.layer = layer; }

        public void Box(string piece, Vector3 center, Vector3 size, bool obstacle = false) =>
            Place(piece, PrimitiveType.Cube, center, size, Quaternion.identity, obstacle);

        public void Cylinder(string piece, Vector3 center, Vector3 size) =>
            Place(piece, PrimitiveType.Cylinder, center, size, Quaternion.identity, false);

        // A square tube from a to b.
        public void Strut(string piece, Vector3 a, Vector3 b, float thickness)
        {
            Vector3 d = b - a;
            Place(piece, PrimitiveType.Cube, (a + b) * 0.5f, new Vector3(thickness, d.magnitude, thickness),
                Quaternion.FromToRotation(Vector3.up, d.normalized), false);
        }

        void Place(string piece, PrimitiveType fallback, Vector3 center, Vector3 size, Quaternion rotation, bool obstacle)
        {
            GameObject go = null;
            var source = Kit != null && !Solid ? Kit.transform.Find(piece) : null;
            if (source != null)
            {
                go = Instantiate(source.gameObject);
                go.SetActive(true);
                foreach (var r in go.GetComponentsInChildren<Renderer>(true)) r.sharedMaterial = Steel;
            }
            else
            {
                go = Ps1Style.Primitive(fallback);
                var col = go.GetComponent<Collider>();
                if (col != null) Destroy(col);
                var r = go.GetComponent<Renderer>();
                if (r != null) r.sharedMaterial = Steel;
            }
            go.name = piece;
            go.transform.SetParent(root, false);
            go.transform.localPosition = center;
            go.transform.localRotation = rotation;
            // A Unity cylinder primitive is 2 m tall: halve its Y.
            go.transform.localScale = source == null && fallback == PrimitiveType.Cylinder ? new Vector3(size.x, size.y * 0.5f, size.z) : size;
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            if (obstacle) obstacles.Add(new WeaponClearance.Obb(center, size * 0.5f, rotation));
            float kg = size.x * size.y * size.z * SteelKgPerM3;
            mass += kg;
            moment += center * kg;
        }
    }

    static GameObject Kit
    {
        get
        {
            if (!kitLooked)
            {
                kitLooked = true;
                kit = Resources.Load<GameObject>(KitPath);
            }
            return kit;
        }
    }

    // Dark olive steel for the placeholder pieces (same lit shader as the truck when one is found).
    static Material Steel
    {
        get
        {
            if (steel != null) return steel;
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            steel = new Material(shader) { name = "PL_Steel" };
            var c = new Color(0.22f, 0.25f, 0.18f);
            if (steel.HasProperty("_BaseColor")) steel.SetColor("_BaseColor", c);
            if (steel.HasProperty("_Color")) steel.SetColor("_Color", c);
            if (steel.HasProperty("_Smoothness")) steel.SetFloat("_Smoothness", 0.2f);
            Ps1Style.Born(steel, true);
            return steel;
        }
    }
}
