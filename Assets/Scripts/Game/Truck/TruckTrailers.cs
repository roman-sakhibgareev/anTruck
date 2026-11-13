using System;
using System.Collections.Generic;
using UnityEngine;

// Gun trailers behind the truck (Docs/Design/TRAILERS.md). Layout: up to Max small trailers in a road-train (the first
// on the truck's rear hook, the second on the first one's rear coupling), OR one heavy tandem trailer that carries the
// big rocket artillery. A trailer is NOT a rigid body: its pose is solved every frame from the hitch point (a rigid
// drawbar and an axle that only rolls along the trailer's heading, so it cuts corners like a real one and swings behind
// the truck). Its mass and rolling resistance act on the truck as a force at the hitch (see FixedUpdate). The deck is
// sprung (a simple spring-damper on heave and roll, pivoting at the hitch). Trailers have no colliders; ants that reach
// one bite it (AntManager.HandleTruckContact): each has its own health and armor tier and is lost when destroyed, with
// the gun on it. Each carries one gun socket ("Sock_TrailerGun") that TruckWeapons exposes as an extra mount after the
// truck's own mounts.
public class TruckTrailers : MonoBehaviour
{
    public const int Max = 2;
    public enum Kind { Small, Heavy }

    // TruckState.trailers / ParkedTruck.trailers: 0..Max small trailers, HeavyLayout = one heavy trailer (old saves: 0..2).
    public const int HeavyLayout = 3;
    public static int CountOf(int layout) => layout == HeavyLayout ? 1 : Mathf.Clamp(layout, 0, Max);
    public static int ClampLayout(int layout) => layout == HeavyLayout ? HeavyLayout : Mathf.Clamp(layout, 0, Max);

    static readonly string[] ResourcePaths = { "Trailer/TR_Gun_Trailer", "Trailer/TR_Heavy_Trailer" };
    public static readonly PriceList Prices = new PriceList(1125, 3000);   // small trailers 1 and 2 (WEAPON_PLATFORMS.md)
    public static int HeavyPrice => Balance.Price(4500);

    public const float BaseMassKg = 450f;      // empty small trailer
    public const float PayloadKg = 1500f;      // small one-axle trailer: light / medium guns (+ the rotary gun, see FitProblem)
    public const float HeavyMassKg = 1600f;    // empty heavy tandem trailer
    public const float HeavyPayloadKg = 9000f; // heavy trailer: anything up to the 9K58 "Smerch"
    public static float MassOf(Kind k) => k == Kind.Heavy ? HeavyMassKg : BaseMassKg;
    public static float PayloadOf(Kind k) => k == Kind.Heavy ? HeavyPayloadKg : PayloadKg;

    // Health and armor (truck max health is 100 on the stock truck). The KindHealth values are the trailer's own base;
    // the real maximum adds half of the towing truck's (MaxOf).
    public const int MaxArmor = 3;
    static readonly float[] KindHealth = { 120f, 260f };
    public static readonly float[] ArmorDamageMult = { 1f, 0.8f, 0.65f, 0.5f };
    static readonly int[][] ArmorPrices = { new[] { 300, 600, 1050 }, new[] { 600, 1200, 2100 } };
    // Plate durability per tier, in hits (ARMOR_PLATES.md): the plates wear off like the truck's and are lost at 0.
    static readonly int[][] ArmorHits = { new[] { 0, 30, 60, 100 }, new[] { 0, 45, 90, 150 } };
    public static int MaxArmorHits(Kind k, int tier) => ArmorHits[(int)k][Mathf.Clamp(tier, 0, MaxArmor)];
    // Armor no longer adds health (it reduces damage while the plates last); 'armor' kept for the callers.
    public static float MaxHealthOf(Kind k, int armor) => KindHealth[(int)k];
    // Price of armor tier 'tier' (1..MaxArmor) on a trailer of kind k; 0 past the top.
    public static int ArmorPrice(Kind k, int tier) => tier >= 1 && tier <= MaxArmor ? Balance.Price(ArmorPrices[(int)k][tier - 1]) : 0;

    // Why this gun cannot go on a trailer of kind k, or null. The rotary "Burya-6" is a Vulcan-type gun: heavy but no
    // recoil worth speaking of, so the small trailer takes it. Rocket artillery (BM-13, BM-21, TOS-1A, Uragan, Smerch)
    // needs the heavy trailer.
    public static string FitProblem(Kind k, WeaponDefinition w)
    {
        if (w == null) return null;
        float kg = w.WeightKg, cap = PayloadOf(k);
        if (k == Kind.Small && IsRotary(w)) return null;
        if (k == Kind.Small && w.Size == WeaponSize.Big) return "Крупное орудие: нужен тяжёлый прицеп";
        if (kg > cap)
            return k == Kind.Small ? $"Тяжело для прицепа: {kg:0} из {cap:0} кг (нужен тяжёлый прицеп)" : $"Тяжело для прицепа: {kg:0} из {cap:0} кг";
        return null;
    }
    static bool IsRotary(WeaponDefinition w) => w.id != null && w.id.StartsWith("rotary_");

    class Trailer
    {
        public Kind kind;
        public GameObject root;
        public Transform hitch, hitchRear, socket, body;
        public Vector3 bodyPivot;               // root-local hitch point the sprung body turns about
        public Transform[] wheels = new Transform[0];
        public GameObject[] armorParts = new GameObject[MaxArmor];
        public float wheelRadius = 0.42f, track = 1.8f;
        public float length;                    // axle to hitch, horizontal, m
        public float hitchHeight;               // hitch above the axle ground point, m
        public Vector3 axle;                    // world, axle ground point
        public Vector3 heading = Vector3.forward;   // unit, XZ, axle -> hitch
        public float pitch, roll, groundY;      // smoothed
        public Vector3 velocity, acceleration;  // smoothed, world XZ (drives the hitch force)
        public Vector3 lastAxle;
        public bool hasLast;
        public float mass;
        // Suspension (body relative to the axle): heave at the axle (m) and roll (deg), with their rates.
        public float heave, heaveVel, bodyRoll, bodyRollVel, groundVelY, prevGroundVelY;
        // Copies of the truck's own wheel (with its tyre-tier lugs / chains) drawn in place of the model's wheels.
        public readonly List<Transform> skins = new List<Transform>();
        // Condition.
        public float health = -1f;
        public int armor;
        public float armorHits = -1f;           // plate durability left; negative = full
        public List<ArmorKit.Piece> kit = new List<ArmorKit.Piece>();
        public float smokeTimer;
    }

    readonly List<Trailer> trailers = new List<Trailer>();
    TruckEntity entity;
    Rigidbody body;
    CarController car;
    Vector3 lastTruckPos;
    bool hasTruckPos, needSnap = true;
    bool wasAlive = true;
    Transform holder;
    static readonly GameObject[] prefabs = new GameObject[2];
    static readonly bool[] prefabLooked = new bool[2];
    // Force the trailers put on the truck, refreshed every frame, applied every physics step.
    Vector3 hitchForce, hitchPoint;

    public int Count => trailers.Count;
    public int Layout { get; private set; }
    public bool IsHeavy => Layout == HeavyLayout;
    public event Action Changed;
    // A trailer took damage (index, amount after armor) / was destroyed (index, its world position).
    public event Action<int, float> Damaged;
    public event Action<int, Vector3> Destroyed;

    public Kind KindOf(int index) => trailers[index].kind;
    public float HealthOf(int index) => Mathf.Min(trailers[index].health, MaxHealthOf(index));
    public float MaxHealthOf(int index) => MaxOf(trailers[index]);
    // Own base health + 50% of the towing truck's max health (so upgrading the truck's health toughens its trailers too).
    public const float TruckHealthShare = 0.5f;
    float MaxOf(Trailer t) => MaxHealthOf(t.kind, t.armor) + TruckHealthShare * (entity != null && entity.Stats != null ? entity.Stats.MaxHealth : 100f);
    public int ArmorOf(int index) => trailers[index].armor;
    public float ArmorHitsOf(int index) => HitsLeft(trailers[index]);
    public int MaxArmorHitsOf(int index) => MaxArmorHits(trailers[index].kind, trailers[index].armor);
    public float ArmorFraction(int index) { int m = MaxArmorHitsOf(index); return m > 0 ? HitsLeft(trailers[index]) / m : 0f; }
    static float HitsLeft(Trailer t)
    {
        int max = MaxArmorHits(t.kind, t.armor);
        if (max <= 0) return 0f;
        return t.armorHits < 0f ? max : Mathf.Min(t.armorHits, max);
    }

    // New plates for the missing share of trailer 'index' armor (all its tiers' prices).
    public int ArmorRefitPrice(int index)
    {
        var t = trailers[index];
        if (t.armor <= 0) return 0;
        float frac = ArmorFraction(index);
        if (frac >= 0.999f) return 0;
        int sum = 0;
        for (int i = 1; i <= t.armor; i++) sum += ArmorPrice(t.kind, i);
        return Mathf.Max(1, Mathf.CeilToInt(sum * (1f - frac)));
    }

    public void RefillArmor(int index)
    {
        if (index < 0 || index >= trailers.Count) return;
        var t = trailers[index];
        t.armorHits = MaxArmorHits(t.kind, t.armor);
        ShowArmor(t);
        Persist();
        Changed?.Invoke();
    }
    public Vector3 PositionOf(int index) => trailers[index].root.transform.position;

    // Sum of trailer masses, kg (including guns).
    public float TotalMass
    {
        get
        {
            float m = 0f;
            foreach (var t in trailers) m += t.mass;
            return m;
        }
    }

    public string Report()
    {
        var sb = new System.Text.StringBuilder();
        sb.Append($"trailers {trailers.Count} (layout {Layout}), mass {TotalMass:0} kg, force {hitchForce.magnitude:0} N");
        for (int i = 0; i < trailers.Count; i++)
        {
            var t = trailers[i];
            float angle = Vector3.SignedAngle(i == 0 ? Flat(transform.forward) : trailers[i - 1].heading, t.heading, Vector3.up);
            sb.Append($" | T{i + 1} {t.kind} hp {t.health:0}/{MaxHealthOf(i):0} armor {t.armor} angle {angle:0.#} pitch {t.pitch:0.#} roll {t.roll:0.#} heave {t.heave * 100f:0.#} cm body roll {t.bodyRoll:0.#}");
        }
        return sb.ToString();
    }

    void Awake()
    {
        entity = GetComponent<TruckEntity>();
        body = GetComponent<Rigidbody>();
        car = GetComponent<CarController>();
    }

    void OnDestroy()
    {
        if (holder != null) Destroy(holder.gameObject);
    }

    static Vector3 Flat(Vector3 v)
    {
        v.y = 0f;
        return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward;
    }

    public Transform RootOf(int index) => trailers[index].root.transform;
    // Model markers: front hitch eye and the rear hitch (tail end of the trailer); null when the model has none.
    public Transform HitchOf(int index) => trailers[index].hitch;
    public Transform RearHitchOf(int index) => trailers[index].hitchRear;
    public float LengthOf(int index) => trailers[index].length;

    // Trailer-local deck box (centre, half size) for the gun clearance check.
    public void DeckOf(int index, out Vector3 center, out Vector3 half)
    {
        if (trailers[index].kind == Kind.Heavy) { center = new Vector3(0f, 0.9f, 0f); half = new Vector3(1.2f, 0.12f, 3.25f); }
        else { center = new Vector3(0f, 0.56f, 0.05f); half = new Vector3(0.85f, 0.08f, 1.3f); }
    }

    // Truck-local z of a trailer's axle with the train straight behind the truck.
    public float NominalAxleZ(int index, float pintleZ)
    {
        float z = pintleZ;
        for (int i = 0; i <= index; i++)
        {
            z -= trailers[i].length;
            if (i < index)
            {
                var t = trailers[i];
                z -= t.hitchRear != null ? -t.root.transform.InverseTransformPoint(t.hitchRear.position).z : 1.5f;
            }
        }
        return z;
    }

    // Rear coupling of the last trailer (where a further tow hooks on) and its heading; false without trailers.
    public bool RearHook(out Vector3 position, out Vector3 heading)
    {
        position = transform.position;
        heading = Flat(transform.forward);
        if (trailers.Count == 0) return false;
        var t = trailers[trailers.Count - 1];
        heading = t.heading;
        position = t.hitchRear != null ? t.hitchRear.position : t.root.transform.position - t.heading * 1.5f;
        return true;
    }

    // Local hook of the truck (TruckSpec.pintle) in world space.
    Vector3 TruckHook()
    {
        var spec = TruckSpecs.Get(entity != null && entity.Chassis != null ? entity.Chassis.Current : null);
        return transform.TransformPoint(spec.pintle);
    }

    // ---------- Building ----------

    // Small trailers only (0..Max); a heavy trailer is replaced.
    public void SetCount(int n) => SetLayout(Mathf.Clamp(n, 0, Max));

    // Sets the train (0..Max small trailers, or HeavyLayout); trailers of the same kind that stay keep their condition.
    public void SetLayout(int layout)
    {
        layout = ClampLayout(layout);
        if (layout == Layout && trailers.Count == CountOf(layout)) return;
        Kind kind = layout == HeavyLayout ? Kind.Heavy : Kind.Small;
        int n = CountOf(layout);
        if (holder == null) holder = new GameObject("Trailers_" + name).transform;
        while (trailers.Count > 0 && (trailers.Count > n || trailers[0].kind != kind)) DestroyAt(trailers.Count - 1);
        while (trailers.Count < n) trailers.Add(Build(trailers.Count, kind));
        Layout = layout;
        needSnap = true;
        PushMounts();
        RefreshMass();
        Changed?.Invoke();
    }

    void DestroyAt(int index)
    {
        var t = trailers[index];
        if (t.root != null) Destroy(t.root);
        trailers.RemoveAt(index);
    }

    // The gun sockets go to TruckWeapons as extra mounts (after the truck's own).
    void PushMounts()
    {
        var weapons = GetComponent<TruckWeapons>();
        if (weapons == null) return;
        var sockets = new Transform[trailers.Count];
        for (int i = 0; i < sockets.Length; i++) sockets[i] = trailers[i].socket;
        weapons.SetTrailerMounts(sockets);
    }

    Trailer Build(int index, Kind kind)
    {
        int k = (int)kind;
        if (!prefabLooked[k]) { prefabs[k] = Resources.Load<GameObject>(ResourcePaths[k]); prefabLooked[k] = true; }
        var t = new Trailer { kind = kind };
        GameObject go;
        if (prefabs[k] != null)
        {
            go = Instantiate(prefabs[k], holder);
            WeaponStand.MakeMoving(go);
            go.name = (kind == Kind.Heavy ? "HeavyTrailer" : "Trailer") + (index + 1);
            // The FBX may carry an extra wrapper: find the named nodes anywhere below.
            t.hitch = TruckWeapons.FindDeep(go.transform, "Hitch");
            t.hitchRear = TruckWeapons.FindDeep(go.transform, "Hitch_Rear");
            t.socket = TruckWeapons.FindDeep(go.transform, "Sock_TrailerGun");
            var wheels = new List<Transform>();
            foreach (var tr in go.GetComponentsInChildren<Transform>(true))
                if (tr.name.StartsWith("Wheel_")) wheels.Add(tr);
            t.wheels = wheels.ToArray();
            for (int a = 0; a < MaxArmor; a++)
            {
                var part = TruckWeapons.FindDeep(go.transform, "Armor_" + (a + 1));
                t.armorParts[a] = part != null ? part.gameObject : null;
            }
            // Sprung body: the deck, armor and gun socket move under a pivot at the hitch (the FBX keeps them flat
            // under the root; nested empties break its axis bake).
            var pivot = new GameObject("Body").transform;
            pivot.SetParent(t.hitch.parent, false);
            pivot.position = t.hitch.position;
            pivot.rotation = t.hitch.parent.rotation;
            foreach (var n in new[] { "TR_Body", "Sock_TrailerGun" })
            {
                var node = TruckWeapons.FindDeep(go.transform, n);
                if (node != null) node.SetParent(pivot, true);
            }
            foreach (var a in t.armorParts) if (a != null) a.transform.SetParent(pivot, true);
            t.body = pivot;
        }
        else
        {
            go = BuildPlaceholder(index, t);
        }
        t.root = go;
        foreach (var r in go.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        // Lengths from the model, relative to the trailer root (axle ground point).
        Vector3 h = go.transform.InverseTransformPoint(t.hitch.position);
        t.length = Mathf.Max(1f, h.z);
        t.hitchHeight = h.y;
        if (t.body != null) t.bodyPivot = t.body.localPosition;
        if (t.wheels.Length > 0)
        {
            Vector3 w = go.transform.InverseTransformPoint(t.wheels[0].position);
            t.wheelRadius = Mathf.Max(0.2f, w.y);
            t.track = Mathf.Max(1f, Mathf.Abs(w.x) * 2f);
        }
        t.health = MaxOf(t);
        // The FBX plate sets are single meshes; breakable plates are built in pieces instead.
        foreach (var a in t.armorParts) if (a != null) a.SetActive(false);
        BuildArmorKit(t);
        ShowArmor(t);
        SkinWheels(t);
        return t;
    }

    // Breakable plates (ARMOR_PLATES.md), trailer-root coordinates (+Z = towards the hitch), on the sprung body.
    // Tier 1 wheel skirts, tier 2 front glacis + rear plate, tier 3 bulwarks along the deck (as the FBX sets were).
    static void BuildArmorKit(Trailer t)
    {
        var root = t.root.transform;
        var b = new ArmorKit.Builder(t.body != null ? t.body : root, root);
        bool heavy = t.kind == Kind.Heavy;
        float skirtX = heavy ? 1.27f : 1.16f, skirtY = heavy ? 0.85f : 0.66f, skirtH = heavy ? 0.55f : 0.46f, skirtL = heavy ? 3.2f : 1.15f;
        int skirtN = heavy ? 2 : 1;
        // Where the skirts hang from: the deck side board (small) / the fender side (heavy), at this height.
        float hangX = heavy ? 1.2f : 0.86f, hangY = heavy ? 1.06f : 0.76f;
        foreach (int s in new[] { -1, 1 })
            for (int i = 0; i < skirtN; i++)
            {
                float w = skirtL / skirtN, z = -skirtL * 0.5f + w * (i + 0.5f);
                b.Begin($"TSkirt_{s}_{i}", 1, new Vector3(s * skirtX, skirtY, z), Quaternion.Euler(0f, 90f * s, 0f), new Vector3(s, 0.4f, 0f));
                b.Plate(w - 0.02f, skirtH, 0.03f, ArmorKit.Scrap, 3);
                b.Patch(w * 0.15f, 0f, w * 0.4f, skirtH * 0.5f, 0.03f, ArmorKit.ScrapB, 3f);
                // Hanger arms back to the deck, with a strip welded along the top edge (no gap to the body).
                float reach = skirtX - hangX, ly = Mathf.Min(hangY - skirtY, skirtH * 0.5f - 0.03f);
                foreach (float ax in new[] { -0.36f, 0.36f })
                {
                    b.Box(new Vector3(ax * (w - 0.1f), ly, -reach * 0.5f), new Vector3(0.05f, 0.05f, reach + 0.02f), ArmorKit.Steel);
                    b.Box(new Vector3(ax * (w - 0.1f), ly - 0.1f, -reach * 0.3f), new Vector3(0.035f, 0.035f, reach * 0.75f), ArmorKit.Steel, new Vector3(35f, 0f, 0f));
                }
                b.Box(new Vector3(0f, ly, -0.02f), new Vector3(w - 0.04f, 0.05f, 0.04f), ArmorKit.Steel);
                b.End();
            }
        {
            float w = heavy ? 2.5f : 1.8f, h = heavy ? 0.7f : 0.5f;
            b.Begin("TGlacis", 2, new Vector3(0f, heavy ? 1.15f : 0.82f, heavy ? 3.45f : 1.25f), Quaternion.Euler(-35f, 0f, 0f), new Vector3(0f, 0.5f, 1f));
            b.Plate(w, h, 0.035f, ArmorKit.Olive, 5);
            b.Box(new Vector3(-w * 0.3f, 0f, 0.055f), new Vector3(0.05f, h * 0.9f, 0.04f), ArmorKit.OliveDark);
            b.Box(new Vector3(w * 0.3f, 0f, 0.055f), new Vector3(0.05f, h * 0.9f, 0.04f), ArmorKit.OliveDark);
            // Struts from the plate back down to the deck front.
            foreach (float sx in new[] { -0.42f, 0f, 0.42f })
                b.Box(new Vector3(sx * w, -h * 0.05f, -0.16f), new Vector3(0.05f, 0.05f, 0.34f), ArmorKit.Steel, new Vector3(-55f, 0f, 0f));
            b.End();
            float rh = heavy ? 0.3f : 0.22f;
            b.Begin("TRear", 2, new Vector3(0f, heavy ? 1.15f : 0.86f, heavy ? -3.4f : -1.45f), Quaternion.Euler(0f, 180f, 0f), new Vector3(0f, 0.4f, -1f));
            b.Plate(w, rh, 0.03f, ArmorKit.Olive, 5);
            b.End();
        }
        {
            float bx = heavy ? 1.265f : 0.925f, by = heavy ? 1.35f : 0.95f, bh = heavy ? 0.45f : 0.34f, bl = heavy ? 6.5f : 2.5f, bz = heavy ? 0f : -0.15f;
            int n = heavy ? 3 : 2;
            foreach (int s in new[] { -1, 1 })
                for (int i = 0; i < n; i++)
                {
                    float w = bl / n, z = bz - bl * 0.5f + w * (i + 0.5f);
                    b.Begin($"TBulwark_{s}_{i}", 3, new Vector3(s * bx, by, z), Quaternion.Euler(0f, 90f * s, 0f), new Vector3(s, 0.5f, 0f));
                    b.Plate(w - 0.03f, bh, 0.035f, ArmorKit.Olive, 4);
                    b.Box(new Vector3(0f, bh * 0.5f, 0.02f), new Vector3(w - 0.03f, 0.03f, 0.08f), ArmorKit.OliveDark);
                    b.Box(new Vector3(0f, 0f, 0.055f), new Vector3(0.05f, bh * 0.9f, 0.04f), ArmorKit.OliveDark);
                    b.End();
                }
        }
        t.kit = b.pieces;
    }

    // ---------- Wheels like the truck's ----------

    int skinSignature;

    // Changes when the truck's wheel does: another chassis, or TireVisuals adding / removing tread lugs and chains.
    int WheelSignature()
    {
        var m = car != null ? car.frontLeftMesh : null;
        if (m == null) return 0;
        int sig = m.GetHashCode();
        sig = sig * 31 + m.childCount;
        for (int i = 0; i < m.childCount; i++) sig = sig * 31 + m.GetChild(i).GetHashCode();
        return sig;
    }

    // Trailer wheels are drawn as copies of the truck's front wheels (left copy on the left), scaled to the trailer's
    // wheel radius; the model's own wheels stay as hidden pivots. The copies sit beside them (not under them: the
    // placeholder wheels are scaled boxes) and SpinWheels turns them too.
    void SkinWheels(Trailer t)
    {
        foreach (var s in t.skins) if (s != null) Destroy(s.gameObject);
        t.skins.Clear();
        Transform srcL = car != null ? car.frontLeftMesh : null, srcR = car != null ? car.frontRightMesh : null;
        if (srcL == null || srcR == null)
        {
            foreach (var w in t.wheels)
                if (w != null) foreach (var r in w.GetComponentsInChildren<Renderer>(true)) r.enabled = true;
            return;
        }
        float truckR = Mathf.Max(0.1f, car.frontLeft.radius * car.frontLeft.transform.lossyScale.y);
        float k = t.wheelRadius / truckR;
        var trailerRoot = t.root.transform;
        foreach (var w in t.wheels)
        {
            if (w == null) continue;
            bool left = trailerRoot.InverseTransformPoint(w.position).x < 0f;
            var src = left ? srcL : srcR;
            var parent = w.parent != null ? w.parent : trailerRoot;
            var copy = Instantiate(src.gameObject, parent);
            copy.name = "TruckWheel_" + (left ? "L" : "R");
            foreach (var c in copy.GetComponentsInChildren<Component>(true))
                if (!(c is Transform) && !(c is MeshFilter) && !(c is Renderer)) Destroy(c);
            foreach (var r in copy.GetComponentsInChildren<Renderer>(true))
            {
                r.enabled = true;   // tracks (tyre tier 6) hide the truck's wheels; a trailer keeps round ones
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }
            var tr = copy.transform;
            tr.SetPositionAndRotation(w.position, trailerRoot.rotation);
            float parentScale = Mathf.Max(1e-4f, parent.lossyScale.x);
            tr.localScale = src.lossyScale * (k / parentScale);
            foreach (var r in w.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
            t.skins.Add(tr);
        }
        Paint(t);
    }

    // The trailer wears the towing truck's paint: Trailer_Olive gets the truck's body colour, Trailer_OliveDark a
    // darker shade of it (frame, drawbar, boxes). Runs with the wheel skins, i.e. again after a chassis change.
    static MaterialPropertyBlock paintBlock;   // created lazily: Unity forbids it in a static initializer

    void Paint(Trailer t)
    {
        if (t.root == null) return;
        if (paintBlock == null) paintBlock = new MaterialPropertyBlock();
        Color? body = TruckBodyColour();
        foreach (var r in t.root.GetComponentsInChildren<Renderer>(true))
        {
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                var m = mats[i];
                if (m == null) continue;
                bool main = m.name.StartsWith("Trailer_Olive") && !m.name.StartsWith("Trailer_OliveDark");
                bool dark = m.name.StartsWith("Trailer_OliveDark");
                if (!main && !dark) continue;
                r.GetPropertyBlock(paintBlock, i);
                if (body.HasValue)
                {
                    Color c = dark ? body.Value * 0.62f : body.Value;
                    c.a = 1f;
                    paintBlock.SetColor("_BaseColor", c);
                    paintBlock.SetColor("_Color", c);
                }
                else paintBlock.Clear();
                r.SetPropertyBlock(paintBlock, i);
            }
        }
    }

    Color? TruckBodyColour()
    {
        var ch = entity != null ? entity.Chassis : null;
        if (ch == null) return null;
        foreach (var v in ch.variants)
        {
            if (v.id != ch.Current || v.model == null) continue;
            foreach (var r in v.model.GetComponentsInChildren<Renderer>(true))
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null || !m.name.StartsWith("Body_")) continue;
                    if (m.HasProperty("_BaseColor")) return m.GetColor("_BaseColor");
                    if (m.HasProperty("_Color")) return m.GetColor("_Color");
                }
        }
        return null;
    }

    // Boxes when the FBX is missing: same sockets and sizes as the Blender model.
    GameObject BuildPlaceholder(int index, Trailer t)
    {
        bool heavy = t.kind == Kind.Heavy;
        var go = new GameObject((heavy ? "HeavyTrailer" : "Trailer") + (index + 1));
        go.transform.SetParent(holder, false);
        Transform Point(string n, Vector3 pos, Transform parent)
        {
            var p = new GameObject(n).transform;
            p.SetParent(parent, false);
            p.localPosition = pos;
            return p;
        }
        float len = heavy ? 5f : 2.62f, hh = heavy ? 0.6f : 0.55f, deckY = heavy ? 1.0f : 0.62f, r = heavy ? 0.5f : 0.42f;
        t.hitch = Point("Hitch", new Vector3(0f, hh, len), go.transform);
        t.hitchRear = Point("Hitch_Rear", new Vector3(0f, hh, heavy ? -3.45f : -1.55f), go.transform);
        t.body = Point("Body", t.hitch.localPosition, go.transform);
        Transform Box(string n, Vector3 pos, Vector3 size, Transform parent)
        {
            var b = Ps1Style.Primitive(PrimitiveType.Cube);
            Destroy(b.GetComponent<Collider>());
            b.name = n;
            b.transform.SetParent(parent, false);
            b.transform.position = go.transform.TransformPoint(pos);   // pos is trailer-local
            b.transform.localScale = size;
            return b.transform;
        }
        Box("Deck", new Vector3(0f, deckY, 0f), new Vector3(heavy ? 2.4f : 1.66f, 0.12f, heavy ? 6.5f : 2.5f), t.body);
        Box("Bar", new Vector3(0f, hh, len * 0.75f), new Vector3(0.3f, 0.09f, len * 0.5f), t.body);
        var wheels = new List<Transform>();
        foreach (float z in heavy ? new[] { -0.75f, 0.75f } : new[] { 0f })
            foreach (float x in new[] { -1f, 1f })
                wheels.Add(Box("Wheel_" + (x < 0 ? "L" : "R"), new Vector3(x, r, z), new Vector3(0.28f, r * 2f, r * 2f), go.transform));
        t.wheels = wheels.ToArray();
        t.socket = Point("Sock_TrailerGun", new Vector3(0f, deckY + 0.07f, heavy ? -0.45f : -0.1f) - t.body.localPosition, t.body);
        return go;
    }

    // Trailer masses: the frame plus the gun on it (WorldActions / the loadout say whether there is one).
    public void RefreshMass()
    {
        var loadout = GetComponent<TruckLoadout>();
        int truckMounts = GetComponent<TruckWeapons>().TruckMountCount;
        var tuning = DriveTuning.Instance;
        for (int i = 0; i < trailers.Count; i++)
        {
            var part = loadout != null ? loadout.GetWeapon(truckMounts + i) : null;
            float gun = part != null && part.weapon != null ? part.weapon.WeightKg : 0f;
            trailers[i].mass = (MassOf(trailers[i].kind) + gun) * tuning.trailerMassScale;
        }
    }

    // ---------- Condition: health, armor ----------

    // Plates left on (by durability); 'animate' flies the worn ones off.
    void ShowArmor(Trailer t, bool animate = false)
    {
        float frac = t.armor > 0 ? HitsLeft(t) / Mathf.Max(1, MaxArmorHits(t.kind, t.armor)) : 0f;
        ArmorKit.Sync(t.kit, t.armor, frac, null, t.root.transform, entity != null ? entity.Velocity : Vector3.zero, animate);
    }

    public float[] ArmorHitsArray()
    {
        var a = new float[trailers.Count];
        for (int i = 0; i < a.Length; i++) a[i] = trailers[i].armorHits;
        return a;
    }

    // Health / armor per trailer (saved in TruckState.trailerHealth / trailerArmor). Missing entries = full, no armor.
    public float[] HealthArray()
    {
        var a = new float[trailers.Count];
        for (int i = 0; i < a.Length; i++) a[i] = trailers[i].health;
        return a;
    }

    public int[] ArmorArray()
    {
        var a = new int[trailers.Count];
        for (int i = 0; i < a.Length; i++) a[i] = trailers[i].armor;
        return a;
    }

    public void WriteCondition(TruckState s)
    {
        s.trailerHealth = HealthArray();
        s.trailerArmor = ArmorArray();
        s.trailerArmorHits = ArmorHitsArray();
    }

    // Condition into the saved truck state (never while the garage previews: the committed train is in the snapshot).
    void Persist()
    {
        if (entity == null) return;
        var loadout = GetComponent<TruckLoadout>();
        if (loadout != null && loadout.Previewing) return;
        WriteCondition(entity.State);
    }

    public void SetCondition(float[] health, int[] armor, float[] armorHits = null)
    {
        for (int i = 0; i < trailers.Count; i++)
        {
            var t = trailers[i];
            t.armor = armor != null && i < armor.Length ? Mathf.Clamp(armor[i], 0, MaxArmor) : 0;
            t.armorHits = armorHits != null && i < armorHits.Length ? armorHits[i] : -1f;
            float max = MaxOf(t);
            t.health = health != null && i < health.Length && health[i] > 0f ? health[i] : max;   // not clamped: the truck's stats may not be ready yet when a save loads (HealthOf clamps for display)
            ShowArmor(t);
        }
    }

    // Armor tier bought: a full set of plates for it.
    public void SetArmor(int index, int tier)
    {
        if (index < 0 || index >= trailers.Count) return;
        var t = trailers[index];
        t.armor = Mathf.Clamp(tier, 0, MaxArmor);
        t.armorHits = MaxArmorHits(t.kind, t.armor);
        ShowArmor(t);
        Persist();
        Changed?.Invoke();
    }

    // Base repairs: 'share' of each trailer's max health.
    public void Repair(float share)
    {
        if (share <= 0f) return;
        bool any = false;
        for (int i = 0; i < trailers.Count; i++)
        {
            float max = MaxHealthOf(i);
            if (trailers[i].health >= max) continue;
            trailers[i].health = Mathf.Min(max, trailers[i].health + max * share);
            any = true;
        }
        if (any) Persist();
    }

    // Auto-repair from the Regen cards also heals the trailers (same fraction of max HP per second as the truck).
    float regenPersistTimer;
    void RegenTick(float dt)
    {
        if (dt <= 0f || entity == null || entity.Stats == null || !entity.Stats.HasRegen) return;
        float rate = entity.Stats.RegenPerSecond * dt;
        bool any = false;
        for (int i = 0; i < trailers.Count; i++)
        {
            if (trailers[i].health <= 0f) continue;
            float max = MaxHealthOf(i);
            if (trailers[i].health >= max) continue;
            trailers[i].health = Mathf.Min(max, trailers[i].health + max * rate);
            any = true;
        }
        if (!any) return;
        regenPersistTimer += dt;
        if (regenPersistTimer >= 1f) { regenPersistTimer = 0f; Persist(); }
    }

    public void RepairFull()
    {
        for (int i = 0; i < trailers.Count; i++) trailers[i].health = MaxHealthOf(i);
        Persist();
    }

    // Damage to one trailer (ant bites, blasts). Destroyed at 0: the loadout drops it with its gun (Destroyed event).
    public void Damage(int index, float amount, int sourceId)
    {
        if (index < 0 || index >= trailers.Count || amount <= 0f || DebugOptions.Invulnerable) return;
        if (entity == null || !entity.IsAlive) return;
        var t = trailers[index];
        var loadout = GetComponent<TruckLoadout>();
        bool previewing = loadout != null && loadout.Previewing;   // never lose a trailer while the garage previews
        // Plates: reduce the hit and wear off; at 0 the armor is gone (ARMOR_PLATES.md).
        if (t.armor > 0 && !previewing && HitsLeft(t) > 0f)
        {
            float raw = amount;
            amount *= ArmorDamageMult[Mathf.Clamp(t.armor, 0, MaxArmor)];
            t.armorHits = Mathf.Max(0f, HitsLeft(t) - TruckArmor.HitCost(raw));
            if (t.armorHits <= 0f)
            {
                ShowArmor(t, true);   // the last plates fly off
                t.armor = 0;
                ShowArmor(t);
                var game = GameManager.Instance;
                if (game != null && game.ui != null && entity == game.localTruck)
                    game.ui.ShowToast(SovietUI.Rich.Bad($"Броня прицепа {index + 1} разбита!") + " Новые плиты — в гараже");
                Changed?.Invoke();
            }
            else ShowArmor(t, true);
        }
        t.health = previewing ? Mathf.Max(1f, t.health - amount) : t.health - amount;
        Damaged?.Invoke(index, amount);
        if (t.health > 0f) Persist();
        else
        {
            Vector3 at = t.root.transform.position + Vector3.up * 0.8f;
            ImpactFx.Puff(at, t.kind == Kind.Heavy ? 2.5f : 1.6f, new Color(1f, 0.5f, 0.15f), 10, 3f, 0.4f, 0.9f);
            ImpactFx.Puff(at, t.kind == Kind.Heavy ? 3f : 2f, new Color(0.2f, 0.19f, 0.18f), 14, 2f, 2f, 4f);
            Sfx.Play(Sfx.Id.ExplosionBig, at);
            Destroyed?.Invoke(index, at);   // TruckLoadout.OnTrailerDestroyed removes it
        }
    }

    // Removes trailer 'index' (destroyed): the ones behind close up on the hook in front. Returns the new layout.
    public int RemoveAt(int index)
    {
        if (index < 0 || index >= trailers.Count) return Layout;
        DestroyAt(index);
        Layout = IsHeavy ? 0 : trailers.Count;
        PushMounts();
        RefreshMass();
        Changed?.Invoke();
        return Layout;
    }

    // Nearest point of a trailer deck to 'p' (XZ), for ant contact; false without trailers.
    public bool ClosestHull(Vector3 p, out int index, out Vector3 closest, out float distance)
    {
        index = -1;
        closest = p;
        distance = float.MaxValue;
        for (int i = 0; i < trailers.Count; i++)
        {
            float dist = HullDistance(i, p, out Vector3 w);
            if (dist < distance) { distance = dist; closest = w; index = i; }
        }
        return index >= 0;
    }

    // Horizontal distance from 'p' to trailer 'index' (deck box with the wheels, plus the narrow drawbar).
    public float HullDistance(int index, Vector3 p, out Vector3 closest)
    {
        closest = p;
        var t = trailers[index];
        if (t.root == null) return float.MaxValue;
        var tr = t.root.transform;
        Vector3 local = tr.InverseTransformPoint(p);
        DeckOf(index, out var c, out var half);
        half.x += 0.3f;   // wheels and fenders stick out past the deck
        float zMin = c.z - half.z, zMax = Mathf.Max(c.z + half.z, t.length - 0.3f);   // the drawbar too, short of the hitch
        Vector3 q = new Vector3(Mathf.Clamp(local.x, -half.x, half.x), Mathf.Clamp(local.y, 0f, c.y + half.y), Mathf.Clamp(local.z, zMin, zMax));
        if (local.z > c.z + half.z) q.x = Mathf.Clamp(local.x, -0.3f, 0.3f);   // narrow drawbar
        closest = tr.TransformPoint(q);
        Vector3 d = p - closest;
        d.y = 0f;
        return d.magnitude;
    }

    // Blast (exploder ants, burrow pops): every trailer within 'radius' takes damage, less towards the edge.
    // Iterates from the back so a destroyed trailer does not shift the ones still to be hit.
    public void Blast(Vector3 at, float radius, float damage, int sourceId)
    {
        for (int i = trailers.Count - 1; i >= 0; i--)
        {
            float d = HullDistance(i, at, out _);
            if (d <= radius) Damage(i, damage * Mathf.Lerp(1f, 0.4f, d / Mathf.Max(0.01f, radius)), sourceId);
        }
    }

    // ---------- Pose ----------

    void LateUpdate()
    {
        if (trailers.Count == 0 || entity == null) return;
        bool alive = entity.IsAlive;
        if (holder != null && holder.gameObject.activeSelf != alive) holder.gameObject.SetActive(alive);
        if (!alive) { wasAlive = false; return; }
        if (!wasAlive) { wasAlive = true; needSnap = true; }
        float dt = Time.deltaTime;
        RegenTick(dt);
        // Frozen time (the garage runs at timeScale 0): a trailer just built or previewed still has to be put behind the truck,
        // otherwise it stays at the world origin, inside whatever stands there.
        bool frozen = dt <= 0f;
        if (frozen)
        {
            if (!needSnap) return;
            dt = 1f / 60f;
        }
        if (Time.frameCount % 30 == 0) RefreshMass();   // the F3 mass slider acts live
        int wheelSig = WheelSignature();
        if (wheelSig != skinSignature)
        {
            skinSignature = wheelSig;
            foreach (var tr in trailers) SkinWheels(tr);
        }

        // A jump (respawn, garage pad) puts the trailers straight behind the truck.
        if (hasTruckPos && (transform.position - lastTruckPos).sqrMagnitude > 36f) needSnap = true;
        lastTruckPos = transform.position;
        hasTruckPos = true;

        Vector3 prevHeading = Flat(transform.forward);
        Vector3 hook = TruckHook();
        float maxAngle = DriveTuning.Instance.trailerMaxAngle;
        for (int i = 0; i < trailers.Count; i++)
        {
            var t = trailers[i];
            Solve(t, hook, prevHeading, maxAngle, needSnap, dt);
            Suspension(t, needSnap, dt);
            Smoke(t, dt);
            prevHeading = t.heading;
            hook = t.hitchRear != null ? t.hitchRear.position : t.root.transform.position;
        }
        needSnap = false;
        if (!frozen) UpdateHitchForce(dt);
    }

    void Solve(Trailer t, Vector3 hook, Vector3 parentHeading, float maxAngleDeg, bool snap, float dt)
    {
        Vector3 hookFlat = new Vector3(hook.x, 0f, hook.z);
        Vector3 axleFlat = new Vector3(t.axle.x, 0f, t.axle.z);
        float roll = 0f;
        if (snap || t.length <= 0f)
        {
            t.heading = parentHeading;
            axleFlat = hookFlat - parentHeading * t.length;
            t.groundY = hook.y - t.hitchHeight;
            t.pitch = t.roll = 0f;
            t.hasLast = false;
            t.velocity = t.acceleration = Vector3.zero;
        }
        else
        {
            // Rigid drawbar: the axle only rolls along the heading; solve the roll distance s so that
            // the hook stays exactly 'length' away.
            Vector3 d = hookFlat - axleFlat;
            Vector3 f = t.heading;
            float along = Vector3.Dot(d, f);
            Vector3 perp = d - f * along;
            float pm = perp.magnitude;
            float roomSq = t.length * t.length - pm * pm;
            float s;
            if (roomSq <= 0f)
            {
                // The hook outran the bar (a teleport, a very fast flick, a trailer in front destroyed): pull the axle after it.
                s = along;
                axleFlat = hookFlat - (hookFlat - axleFlat).normalized * t.length;
            }
            else
            {
                s = along - Mathf.Sqrt(roomSq);
                axleFlat += f * s;
            }
            Vector3 toHook = hookFlat - axleFlat;
            t.heading = toHook.sqrMagnitude > 1e-6f ? toHook.normalized : parentHeading;
            // Jack-knife limit: the trailer may not fold more than maxAngle against what pulls it.
            float angle = Vector3.SignedAngle(parentHeading, t.heading, Vector3.up);
            if (Mathf.Abs(angle) > maxAngleDeg)
            {
                t.heading = Quaternion.AngleAxis(Mathf.Sign(angle) * maxAngleDeg, Vector3.up) * parentHeading;
                axleFlat = hookFlat - t.heading * t.length;
            }
            // Wheels roll by the distance the axle went.
            float travelled = Vector3.Dot(axleFlat - new Vector3(t.axle.x, 0f, t.axle.z), t.heading);
            SpinWheels(t, travelled);
        }

        // Ground under the axle and at both wheels (for height, pitch and roll).
        Vector3 right = Vector3.Cross(Vector3.up, t.heading);
        float halfTrack = t.track * 0.5f;
        float gCenter = Ground(axleFlat, hook.y, t.groundY);
        float gLeft = Ground(axleFlat - right * halfTrack, hook.y, gCenter);
        float gRight = Ground(axleFlat + right * halfTrack, hook.y, gCenter);
        float targetY = (gLeft + gRight) * 0.5f;
        float targetPitch = Mathf.Atan2((hook.y - t.hitchHeight) - targetY, t.length) * Mathf.Rad2Deg;
        float targetRoll = Mathf.Atan2(gRight - gLeft, t.track) * Mathf.Rad2Deg;
        // Wheels follow the ground quickly (tyres); the sprung body smooths the rest (Suspension).
        float k = snap ? 1f : 1f - Mathf.Exp(-dt * 18f);
        float prevGround = t.groundY;
        t.groundY = Mathf.Lerp(t.groundY, targetY, k);
        if (!snap && dt > 0f) t.groundVelY = (t.groundY - prevGround) / dt;
        else t.groundVelY = 0f;
        t.pitch = Mathf.Lerp(t.pitch, targetPitch, k);
        roll = Mathf.Lerp(t.roll, targetRoll, k);
        t.roll = roll;

        Vector3 newAxle = new Vector3(axleFlat.x, t.groundY, axleFlat.z);
        // Velocity / acceleration of the axle for the hitch force (smoothed).
        if (t.hasLast && dt > 0f)
        {
            Vector3 v = (newAxle - t.lastAxle) / dt;
            v.y = 0f;
            Vector3 vNew = Vector3.Lerp(t.velocity, v, 1f - Mathf.Exp(-dt * 8f));
            Vector3 a = (vNew - t.velocity) / dt;
            if (a.sqrMagnitude > 64f) a = a.normalized * 8f;   // a jack-knife clamp or a teleport is not real acceleration
            t.acceleration = Vector3.Lerp(t.acceleration, a, 1f - Mathf.Exp(-dt * 6f));
            t.velocity = vNew;
        }
        t.lastAxle = newAxle;
        t.hasLast = true;
        t.axle = newAxle;

        Quaternion rot = Quaternion.LookRotation(t.heading, Vector3.up) * Quaternion.Euler(-t.pitch, 0f, t.roll);
        t.root.transform.SetPositionAndRotation(newAxle, rot);
    }

    // Spring-damper between the axle and the deck. Heave (m, + = deck up at the axle) is kicked by the axle's vertical
    // speed changes (bumps); roll (deg) leans the deck out of a turn. The deck pivots at the hitch, so heave shows as a
    // nod about the drawbar eye. Stiffer and lazier on the heavy trailer.
    void Suspension(Trailer t, bool snap, float dt)
    {
        if (t.body == null) return;
        if (snap)
        {
            t.heave = t.heaveVel = t.bodyRoll = t.bodyRollVel = t.prevGroundVelY = 0f;
        }
        else
        {
            bool heavy = t.kind == Kind.Heavy;
            float freq = heavy ? 1.6f : 2.2f, zeta = heavy ? 0.45f : 0.3f;
            float w = 2f * Mathf.PI * freq;
            float kSpring = w * w, damp = 2f * zeta * w;
            // Bumps: the axle is thrown up / dropped, the body lags behind (relative heave against the axle's acceleration).
            float aAxle = Mathf.Clamp((t.groundVelY - t.prevGroundVelY) / dt, -40f, 40f);
            t.prevGroundVelY = t.groundVelY;
            int steps = Mathf.Clamp(Mathf.CeilToInt(dt / 0.01f), 1, 8);
            float h = dt / steps;
            Vector3 right = Vector3.Cross(Vector3.up, t.heading);
            float aLat = Vector3.Dot(t.acceleration, right);
            float rollTarget = Mathf.Clamp(aLat * (heavy ? 0.35f : 0.55f), -4f, 4f);   // leans out of the turn
            for (int i = 0; i < steps; i++)
            {
                t.heaveVel += (-kSpring * t.heave - damp * t.heaveVel - aAxle) * h;
                t.heave = Mathf.Clamp(t.heave + t.heaveVel * h, -0.08f, 0.08f);
                t.bodyRollVel += (-kSpring * (t.bodyRoll - rollTarget) - damp * t.bodyRollVel) * h;
                t.bodyRoll = Mathf.Clamp(t.bodyRoll + t.bodyRollVel * h, -6f, 6f);
            }
            if (Mathf.Abs(t.heave) >= 0.08f) t.heaveVel *= 0.3f;   // bump stop
        }
        float nod = Mathf.Atan2(t.heave, Mathf.Max(1f, t.length)) * Mathf.Rad2Deg;   // + lifts the axle end
        t.body.localPosition = t.bodyPivot;
        t.body.localRotation = Quaternion.Euler(nod, 0f, 0f) * Quaternion.AngleAxis(t.bodyRoll, Vector3.forward);
    }

    // A badly hurt trailer smokes (below 35% health).
    void Smoke(Trailer t, float dt)
    {
        float max = MaxOf(t);
        if (t.health > max * 0.35f) return;
        t.smokeTimer -= dt;
        if (t.smokeTimer > 0f) return;
        t.smokeTimer = t.health < max * 0.15f ? 0.15f : 0.35f;
        Vector3 at = (t.body != null ? t.body.position : t.root.transform.position) + Vector3.up * 0.4f - t.heading * (t.length * 0.7f);
        ImpactFx.Puff(at, 0.7f, new Color(0.18f, 0.17f, 0.16f), 1, 2.5f, 1.5f, 2.5f);
    }

    void SpinWheels(Trailer t, float distance)
    {
        if (Mathf.Abs(distance) < 1e-4f) return;
        float deg = distance / t.wheelRadius * Mathf.Rad2Deg;
        foreach (var w in t.wheels)
            if (w != null) w.Rotate(t.root.transform.right, deg, Space.World);
        foreach (var s in t.skins)
            if (s != null) s.Rotate(t.root.transform.right, deg, Space.World);
    }

    // Terrain / floor height at a point; 'fallback' when there is none or it is a wall top.
    float Ground(Vector3 p, float hookY, float fallback)
    {
        Vector3 origin = new Vector3(p.x, Mathf.Max(hookY, fallback) + 1.2f, p.z);
        if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, 8f, ~0, QueryTriggerInteraction.Ignore))
            return Mathf.Clamp(hit.point.y, hookY - 2.5f, hookY + 0.7f);
        var terrain = Terrain.activeTerrain;
        if (terrain != null) return terrain.SampleHeight(p) + terrain.transform.position.y;
        return fallback;
    }

    // ---------- Force on the truck ----------

    // The trailer's inertia and rolling resistance pull at the hook: backwards when the truck
    // accelerates, forwards when it brakes, sideways while it turns. Computed here, applied in FixedUpdate.
    void UpdateHitchForce(float dt)
    {
        if (trailers.Count == 0 || car == null) { hitchForce = Vector3.zero; return; }
        var tuning = DriveTuning.Instance;
        var first = trailers[0];
        Vector3 f = first.heading;
        Vector3 rightDir = Vector3.Cross(Vector3.up, f);
        Surface surf = car.SurfaceUnder(2);
        float roll = tuning.RollOf(surf, car.Tire) * tuning.trailerDragScale;
        float mass = 0f;
        Vector3 inertia = Vector3.zero;
        float rolling = 0f;
        foreach (var t in trailers)
        {
            mass += t.mass;
            inertia += t.acceleration * t.mass;
            float speed = t.velocity.magnitude;
            rolling += t.mass * 9.81f * roll * Mathf.Clamp01(speed);
        }
        // Along the drawbar: what it takes to speed the trailers up plus rolling resistance (opposite to travel).
        float vAlong = Vector3.Dot(first.velocity, f);
        float along = Vector3.Dot(inertia, f) + rolling * Mathf.Sign(vAlong);
        float lateral = Vector3.Dot(inertia, rightDir) * 0.3f;
        float cap = mass * 9.81f * 0.3f;
        along = Mathf.Clamp(along, -cap, cap);
        lateral = Mathf.Clamp(lateral, -cap * 0.5f, cap * 0.5f);
        Vector3 target = -f * along - rightDir * lateral;
        hitchForce = Vector3.Lerp(hitchForce, target, 1f - Mathf.Exp(-dt * 10f));
        hitchPoint = TruckHook();
    }

    void FixedUpdate()
    {
        if (trailers.Count == 0 || body == null || body.isKinematic || !entity.IsAlive) return;
        if (hitchForce.sqrMagnitude < 1e-4f) return;
        body.AddForceAtPosition(hitchForce, hitchPoint);
    }

    // Is any trailer inside the box (the gate stays open while one is in it)?
    public bool Overlaps(Bounds bounds)
    {
        foreach (var t in trailers)
        {
            if (t.root == null) continue;
            if (bounds.Contains(t.root.transform.position) || bounds.Contains(t.hitch.position) || bounds.Contains(t.hitchRear.position))
                return true;
        }
        return false;
    }

    // Test aid: put the trailers straight behind the truck.
    public void Straighten() => needSnap = true;
}
