using System.Collections.Generic;
using System.Text;
using UnityEngine;

// Upgrade cards show on the truck (Isaac-style): every card level past a threshold bolts a
// "field mod" onto the body or the guns — door plates, exhaust stacks, scopes, ammo drums...
// A piece is the model named after its id from pieceModels when there is one (Blender kit,
// pivot at the mounting point); until then it is drawn from placeholder boxes / cylinders.
//
// Body pieces sit on sockets: a "Sock_<Name>" empty in the chassis model when the model has
// one, otherwise a point derived from the chassis' TruckSpec. Placeholders are authored in
// truck axes (+X = outward on the right side, mirrored for left sockets). Gun pieces sit on
// every mounted weapon: on its yaw / pitch pivots and muzzles. Damage also stretches the
// barrels (the <prefix>_Barrel_N objects when the weapon model has them, otherwise an
// extension tube) and moves the muzzles forward, and grows the muzzle flash.
public class TruckUpgradeVisuals : MonoBehaviour
{
    [Tooltip("Lit material for the placeholders (tinted per part).")]
    public Material material;
    [Tooltip("Real models of the pieces, matched by name to the piece ids (UP_Armor_DoorPlate...).")]
    public GameObject[] pieceModels = new GameObject[0];

    [Tooltip("Barrel length added per Damage level, as a fraction of the barrel.")]
    public float barrelGrowthPerLevel = 0.15f;
    [Tooltip("Longest barrel growth, as a fraction / in metres (the cab clearance was computed for the stock barrel).")]
    public float barrelGrowthMax = 0.6f;
    public float barrelGrowthMaxMeters = 0.5f;
    public float flashGrowthPerLevel = 0.2f;
    [Tooltip("Pop-in time of a newly bolted-on piece (unscaled seconds).")]
    public float popTime = 0.35f;
    [Tooltip("Scales the weight of every piece (0 = upgrades weigh nothing).")]
    public float massScale = 1f;
    [Tooltip("Weight of a barrel extension per metre, kg.")]
    public float barrelMassPerMeter = 40f;

    // Total weight of the bolted-on pieces, kg.
    public float PayloadMass => payloadMass;

    public enum Anchor
    {
        Roof, Hood, BumperF, BumperR, DoorL, DoorR, WindowF, GrilleF, ExhaustL, ExhaustR,
        BedFrontL, BedFrontR, BedRearL, BedRearR,
        GunBase,    // yaw pivot, at its foot
        GunSide,    // yaw pivot, left of the gun at barrel height (+X = outward)
        GunTop,     // pitch pivot, on top of the gun
        GunUnder,   // pitch pivot, under the front of the gun
        GunDrum,    // pitch pivot, left side of the gun (+X = outward)
        GunMuzzle,  // every muzzle (after the barrel growth)
        GunBarrel,  // middle of every barrel
        GunNearMuzzle,  // under every barrel, a little behind the muzzle
    }

    public enum Shape { Box, Cylinder }   // a cylinder's axis is its local Y

    public struct Part
    {
        public Shape shape;
        public Vector3 pos, euler, size;
        public Color color;
        public bool fit;     // pos.x and size.x are fractions of the truck's half width
        public bool glow;
    }

    public class Piece
    {
        public string id;
        public UpgradeType type;
        public int level;          // shown from this card level...
        public int maxLevel;       // ...up to this one (0 = no limit)
        public float mass;         // kg per placed copy (payload, see CarController.SetPayload)
        public Anchor[] anchors;
        public Part[] parts;
    }

    // ---------- Catalog ----------

    static readonly Color Scrap = new Color(0.42f, 0.38f, 0.33f);
    static readonly Color Rust = new Color(0.5f, 0.3f, 0.17f);
    static readonly Color Steel = new Color(0.22f, 0.22f, 0.24f);
    static readonly Color Chrome = new Color(0.75f, 0.75f, 0.72f);
    static readonly Color Olive = new Color(0.32f, 0.36f, 0.2f);
    static readonly Color Brass = new Color(0.75f, 0.58f, 0.2f);
    static readonly Color Rubber = new Color(0.08f, 0.08f, 0.08f);
    static readonly Color Lens = new Color(0.55f, 0.8f, 1f);
    static readonly Color Bio = new Color(0.35f, 1f, 0.3f);
    static readonly Color Laser = new Color(1f, 0.12f, 0.1f);

    static Part Box(float x, float y, float z, float sx, float sy, float sz, Color c, float ex = 0f, float ey = 0f, float ez = 0f) =>
        new Part { shape = Shape.Box, pos = new Vector3(x, y, z), size = new Vector3(sx, sy, sz), euler = new Vector3(ex, ey, ez), color = c };
    // Cylinder of diameter d and length len along its local Y, turned by the euler angles.
    static Part Cyl(float x, float y, float z, float d, float len, Color c, float ex = 0f, float ey = 0f, float ez = 0f) =>
        new Part { shape = Shape.Cylinder, pos = new Vector3(x, y, z), size = new Vector3(d, len, d), euler = new Vector3(ex, ey, ez), color = c };
    static Part Fit(Part p) { p.fit = true; return p; }
    static Part Glow(Part p) { p.glow = true; return p; }

    static Piece P(string id, UpgradeType type, int level, float mass, Anchor[] anchors, params Part[] parts) =>
        new Piece { id = id, type = type, level = level, mass = mass, anchors = anchors, parts = parts };
    static Anchor[] At(params Anchor[] a) => a;
    static Piece Until(int maxLevel, Piece p) { p.maxLevel = maxLevel; return p; }

    public static readonly Piece[] Catalog =
    {
        // Armor: plates on the doors → window grille and a ram → spikes and a roof cage.
        P("UP_Armor_DoorPlate", UpgradeType.Health, 1, 100f, At(Anchor.DoorL, Anchor.DoorR),
            Box(0.04f, 0f, 0f, 0.05f, 0.8f, 0.95f, Scrap),
            Box(0.07f, 0.3f, 0f, 0.04f, 0.07f, 1.0f, Rust),
            Box(0.07f, -0.3f, 0f, 0.04f, 0.07f, 1.0f, Rust)),
        P("UP_Armor_WindowGrille", UpgradeType.Health, 2, 40f, At(Anchor.WindowF),
            Fit(Cyl(-0.6f, 0f, 0.06f, 0.04f, 0.55f, Steel)), Fit(Cyl(-0.3f, 0f, 0.06f, 0.04f, 0.55f, Steel)),
            Fit(Cyl(0f, 0f, 0.06f, 0.04f, 0.55f, Steel)), Fit(Cyl(0.3f, 0f, 0.06f, 0.04f, 0.55f, Steel)),
            Fit(Cyl(0.6f, 0f, 0.06f, 0.04f, 0.55f, Steel)),
            Fit(Cyl(0f, 0.22f, 0.07f, 0.05f, 1.5f, Rust, 0f, 0f, 90f))),
        P("UP_Armor_HoodPlate", UpgradeType.Health, 2, 60f, At(Anchor.Hood),
            Fit(Box(0f, 0.03f, 0f, 1.2f, 0.05f, 0.9f, Scrap)),
            Fit(Box(0f, 0.06f, 0.3f, 1.0f, 0.03f, 0.08f, Rust))),
        P("UP_Armor_BumperRam", UpgradeType.Health, 2, 180f, At(Anchor.BumperF),
            Fit(Box(0f, 0f, 0.2f, 2.0f, 0.32f, 0.18f, Scrap)),
            Fit(Box(-0.6f, 0f, 0.08f, 0.1f, 0.12f, 0.35f, Steel)),
            Fit(Box(0.6f, 0f, 0.08f, 0.1f, 0.12f, 0.35f, Steel))),
        P("UP_Armor_Spikes", UpgradeType.Health, 4, 60f, At(Anchor.BumperF),
            Fit(Cyl(-0.8f, 0f, 0.48f, 0.07f, 0.45f, Chrome, 90f)), Fit(Cyl(-0.4f, 0f, 0.48f, 0.07f, 0.45f, Chrome, 90f)),
            Fit(Cyl(0f, 0f, 0.48f, 0.07f, 0.45f, Chrome, 90f)), Fit(Cyl(0.4f, 0f, 0.48f, 0.07f, 0.45f, Chrome, 90f)),
            Fit(Cyl(0.8f, 0f, 0.48f, 0.07f, 0.45f, Chrome, 90f))),
        P("UP_Armor_RoofCage", UpgradeType.Health, 4, 90f, At(Anchor.Roof),
            Fit(Cyl(-0.75f, 0.2f, -0.35f, 0.05f, 0.4f, Steel)), Fit(Cyl(0.75f, 0.2f, -0.35f, 0.05f, 0.4f, Steel)),
            Fit(Cyl(-0.75f, 0.2f, 0.35f, 0.05f, 0.4f, Steel)), Fit(Cyl(0.75f, 0.2f, 0.35f, 0.05f, 0.4f, Steel)),
            Fit(Cyl(-0.75f, 0.4f, 0f, 0.05f, 0.75f, Rust, 90f)), Fit(Cyl(0.75f, 0.4f, 0f, 0.05f, 0.75f, Rust, 90f)),
            Fit(Cyl(0f, 0.4f, 0.35f, 0.05f, 1.5f, Rust, 0f, 0f, 90f))),

        // Engine: an exhaust stack → a blower through the hood → twin stacks.
        P("UP_Eng_Stack", UpgradeType.Speed, 1, 25f, At(Anchor.ExhaustR),
            Cyl(0f, 0.42f, 0f, 0.13f, 2.05f, Steel), Cyl(0f, 1.47f, 0f, 0.17f, 0.08f, Rust)),
        P("UP_Eng_Blower", UpgradeType.Speed, 2, 70f, At(Anchor.Hood),
            Box(0f, 0.12f, 0f, 0.42f, 0.24f, 0.55f, Chrome),
            Box(0f, 0.32f, 0.08f, 0.32f, 0.16f, 0.22f, Steel),
            Cyl(0.24f, 0.12f, 0.15f, 0.14f, 0.1f, Rubber, 0f, 0f, 90f)),
        P("UP_Eng_StackTwin", UpgradeType.Speed, 4, 25f, At(Anchor.ExhaustL),
            Cyl(0f, 0.42f, 0f, 0.13f, 2.05f, Steel), Cyl(0f, 1.47f, 0f, 0.17f, 0.08f, Rust)),

        // Range: a scope → a spotlight on the cab → a rangefinder mast in the bed.
        P("UP_Gun_Scope", UpgradeType.Range, 1, 3f, At(Anchor.GunTop),
            Box(0f, 0.04f, 0f, 0.05f, 0.08f, 0.12f, Steel),
            Cyl(0f, 0.12f, 0f, 0.08f, 0.42f, Steel, 90f),
            Glow(Cyl(0f, 0.12f, 0.215f, 0.085f, 0.015f, Lens, 90f))),
        P("UP_Util_Spotlight", UpgradeType.Range, 2, 15f, At(Anchor.Roof),
            Fit(Box(0.45f, 0.06f, 0.3f, 0.08f, 0.12f, 0.08f, Steel)),
            Fit(Cyl(0.45f, 0.2f, 0.3f, 0.28f, 0.24f, Steel, 90f)),
            Glow(Fit(Cyl(0.45f, 0.2f, 0.425f, 0.25f, 0.02f, Lens, 90f)))),
        P("UP_Util_Mast", UpgradeType.Range, 4, 40f, At(Anchor.BedRearL),
            Cyl(0f, 1.1f, 0f, 0.07f, 2.2f, Steel),
            Box(0f, 2.25f, 0f, 0.34f, 0.18f, 0.2f, Olive),
            Glow(Cyl(0f, 2.25f, 0.11f, 0.1f, 0.03f, Lens, 90f))),

        // Turret drive: hydraulic hoses → a bigger ring motor.
        P("UP_Gun_HydraulicHoses", UpgradeType.TurnSpeed, 1, 10f, At(Anchor.GunBase),
            Cyl(0.18f, 0.25f, 0.05f, 0.04f, 0.5f, Rubber, 0f, 0f, 25f),
            Cyl(0.2f, 0.25f, -0.06f, 0.04f, 0.5f, Rubber, 0f, 0f, 35f)),
        P("UP_Gun_RingMotor", UpgradeType.TurnSpeed, 2, 40f, At(Anchor.GunBase),
            Box(0f, 0.1f, -0.28f, 0.3f, 0.2f, 0.22f, Olive),
            Cyl(0f, 0.1f, -0.16f, 0.14f, 0.06f, Steel, 90f)),

        // Accuracy: a bipod → a laser.
        P("UP_Gun_Bipod", UpgradeType.Accuracy, 1, 5f, At(Anchor.GunNearMuzzle),
            Cyl(-0.07f, -0.14f, 0.05f, 0.025f, 0.32f, Steel, -20f, 0f, -15f),
            Cyl(0.07f, -0.14f, 0.05f, 0.025f, 0.32f, Steel, -20f, 0f, 15f)),
        P("UP_Gun_Laser", UpgradeType.Accuracy, 2, 2f, At(Anchor.GunUnder),
            Box(0f, -0.06f, -0.15f, 0.06f, 0.06f, 0.16f, Steel),
            Glow(Cyl(0f, -0.06f, -0.06f, 0.02f, 0.04f, Laser, 90f))),

        // Biomass magnet: a vacuum hose → glowing jars → more jars.
        P("UP_Util_VacuumHose", UpgradeType.BioRadius, 1, 30f, At(Anchor.BedFrontR),
            Cyl(0.1f, 0.18f, -0.3f, 0.16f, 1.2f, Rubber, 90f),
            Cyl(0.1f, 0.18f, 0.35f, 0.24f, 0.15f, Steel, 90f)),
        P("UP_Util_BioJar", UpgradeType.BioRadius, 2, 80f, At(Anchor.BedRearR),
            Glow(Cyl(0f, 0.25f, 0f, 0.3f, 0.5f, Bio)), Cyl(0f, 0.52f, 0f, 0.32f, 0.05f, Steel),
            Glow(Cyl(-0.35f, 0.25f, 0f, 0.3f, 0.5f, Bio)), Cyl(-0.35f, 0.52f, 0f, 0.32f, 0.05f, Steel)),
        P("UP_Util_BioJarRack", UpgradeType.BioRadius, 4, 80f, At(Anchor.BedRearR),
            Glow(Cyl(0f, 0.25f, 0.4f, 0.3f, 0.5f, Bio)), Cyl(0f, 0.52f, 0.4f, 0.32f, 0.05f, Steel),
            Glow(Cyl(-0.35f, 0.25f, 0.4f, 0.3f, 0.5f, Bio)), Cyl(-0.35f, 0.52f, 0.4f, 0.32f, 0.05f, Steel)),

        // Orb magnet (old XP magnet, merged into BioRadius): a whip antenna → a dish.
        P("UP_Util_AntennaWhip", UpgradeType.BioRadius, 3, 5f, At(Anchor.Roof),
            Fit(Cyl(-0.7f, 0.9f, -0.3f, 0.03f, 1.8f, Steel)),
            Fit(Cyl(-0.7f, 0.04f, -0.3f, 0.1f, 0.08f, Rubber))),
        P("UP_Util_Dish", UpgradeType.BioRadius, 5, 20f, At(Anchor.Roof),
            Fit(Cyl(-0.25f, 0.15f, -0.25f, 0.05f, 0.3f, Steel)),
            Fit(Cyl(-0.25f, 0.38f, -0.25f, 0.6f, 0.05f, Chrome, -55f)),
            Fit(Cyl(-0.25f, 0.45f, -0.2f, 0.03f, 0.22f, Steel, -55f))),

        // Damage (besides the barrel growth): a muzzle brake, a bigger one later.
        Until(3, P("UP_Gun_MuzzleBrake_S", UpgradeType.Damage, 2, 10f, At(Anchor.GunMuzzle),
            Cyl(0f, 0f, 0.07f, 0.12f, 0.16f, Steel, 90f))),
        P("UP_Gun_MuzzleBrake_M", UpgradeType.Damage, 4, 25f, At(Anchor.GunMuzzle),
            Cyl(0f, 0f, 0.13f, 0.17f, 0.28f, Steel, 90f),
            Box(0f, 0f, 0.1f, 0.24f, 0.05f, 0.06f, Rust),
            Box(0f, 0f, 0.19f, 0.24f, 0.05f, 0.06f, Rust)),

        // Fire rate: an ammo box → a belt and crates in the bed → a drum and a cooling jacket.
        P("UP_Gun_AmmoBox", UpgradeType.FireRate, 1, 30f, At(Anchor.GunSide),
            Box(0.14f, -0.12f, 0f, 0.22f, 0.22f, 0.34f, Olive),
            Box(0.14f, 0.0f, 0f, 0.23f, 0.03f, 0.35f, Steel)),
        P("UP_Gun_AmmoBelt", UpgradeType.FireRate, 2, 10f, At(Anchor.GunSide),
            Box(0.04f, 0.04f, 0f, 0.16f, 0.03f, 0.1f, Brass, 0f, 0f, -35f)),
        P("UP_Util_AmmoCrateStack", UpgradeType.FireRate, 2, 120f, At(Anchor.BedFrontL),
            Box(0f, 0.15f, 0f, 0.5f, 0.3f, 0.7f, Olive),
            Box(0f, 0.42f, 0.05f, 0.45f, 0.25f, 0.55f, Olive, 0f, 8f),
            Box(0.26f, 0.15f, 0f, 0.02f, 0.06f, 0.5f, Steel)),
        P("UP_Gun_AmmoDrum", UpgradeType.FireRate, 4, 40f, At(Anchor.GunDrum),
            Cyl(0.12f, -0.05f, 0f, 0.38f, 0.16f, Steel, 0f, 0f, 90f),
            Cyl(0.2f, -0.05f, 0f, 0.12f, 0.04f, Brass, 0f, 0f, 90f)),
        P("UP_Gun_CoolingJacket", UpgradeType.FireRate, 4, 20f, At(Anchor.GunBarrel),
            Cyl(0f, 0f, 0f, 0.13f, 0.5f, Steel, 90f),
            Cyl(0f, 0f, 0.2f, 0.15f, 0.04f, Rust, 90f),
            Cyl(0f, 0f, -0.2f, 0.15f, 0.04f, Rust, 90f)),
    };

    // Weight of the pieces a card shows at 'level' (one weapon; barrel growth not counted), kg.
    public static float MassAtLevel(UpgradeType type, int level)
    {
        float kg = 0f;
        foreach (var p in Catalog)
            if (p.type == type && level >= p.level && (p.maxLevel <= 0 || level <= p.maxLevel))
                kg += p.mass * p.anchors.Length;
        return kg;
    }

    // ---------- State ----------

    struct Socket
    {
        public Transform parent;
        public Vector3 position;        // in parent space
        public Quaternion rotation;     // in parent space (placeholders are authored in it)
        public float side;              // -1 mirrors the placeholder (left side)
        public float halfWidth;
        // Real models follow the kit rule (UPGRADES_README): pivot = mount point, transform.up =
        // away from the surface, transform.forward = down on walls / truck front on flat tops.
        // A Blender Sock_ empty carries that rotation itself; derived sockets compute it.
        public Quaternion? modelRotation;
        public bool flat;                   // roof / hood / bed: real models keep the placeholder's spot on it
        public Vector3? modelPosition;      // where a real model goes when it differs from the placeholder
    }

    struct Pop
    {
        public Transform t;
        public Vector3 scale;
        public float time;
    }

    TruckEntity entity;
    TruckStats stats;
    TruckWeapons weapons;
    TruckChassis chassis;
    Transform bodyRoot;
    Collider[] bodyColliders;
    float payloadMass;
    Vector3 payloadMoment;

    readonly List<GameObject> spawned = new List<GameObject>();
    readonly Dictionary<string, GameObject> models = new Dictionary<string, GameObject>();
    readonly Dictionary<Transform, Vector3> stockPositions = new Dictionary<Transform, Vector3>();
    readonly Dictionary<Transform, Vector3> stockScales = new Dictionary<Transform, Vector3>();
    readonly HashSet<string> shown = new HashSet<string>();
    readonly List<Pop> pops = new List<Pop>();
    MaterialPropertyBlock block;
    Material glowMaterial;
    bool dirty = true;
    bool builtOnce;
    string signature;

    static Mesh cubeMesh, cylinderMesh;

    void Awake()
    {
        entity = GetComponent<TruckEntity>();
        stats = GetComponent<TruckStats>();
        weapons = GetComponent<TruckWeapons>();
        chassis = GetComponent<TruckChassis>();
        damage = GetComponent<TruckDamage>();
        foreach (var m in pieceModels)
            if (m != null && m.name != "UP_Gun_AmmoBelt") models[m.name] = m;   // the belt needs stretching to the gun: placeholder for now
    }

    void OnEnable()
    {
        if (stats != null) { stats.Changed += MarkDirty; stats.Upgraded += OnUpgraded; }
        if (weapons != null) weapons.Changed += MarkDirty;
        if (damage != null) { damage.Hit += OnDamageHit; damage.Repaired += Refresh; }
        dirty = true;
    }

    void OnDisable()
    {
        if (stats != null) { stats.Changed -= MarkDirty; stats.Upgraded -= OnUpgraded; }
        if (weapons != null) weapons.Changed -= MarkDirty;
        if (damage != null) { damage.Hit -= OnDamageHit; damage.Repaired -= Refresh; }
    }

    // ---------- Parts lost to impacts (TRUCK_DAMAGE.md) ----------

    TruckDamage damage;
    [Header("Lost parts")]
    [Tooltip("Impacts below this damage never tear a part off.")]
    public float shedMinDamage = 4f;
    [Tooltip("Chance = damage / this (capped at shedMaxChance).")]
    public float shedDamageForFull = 40f;
    [Range(0f, 1f)] public float shedMaxChance = 0.6f;
    [Tooltip("Only pieces this close to the impact point (m) can come off.")]
    public float shedReach = 3f;
    [Tooltip("A torn-off part lies on the ground this long (s).")]
    public float shedLifetime = 20f;

    // A hard hit may tear off the upgrade piece nearest to the impact; the garage repair (Repaired) puts it back.
    void OnDamageHit(TruckDamage.Zone zone, Vector3 point, float dmg)
    {
        if (dmg < shedMinDamage || Random.value > Mathf.Min(shedMaxChance, dmg / Mathf.Max(1f, shedDamageForFull))) return;
        if (entity != null && entity.Loadout != null && entity.Loadout.Previewing) return;
        GameObject best = null;
        float bestD = shedReach * shedReach;
        foreach (var go in spawned)
        {
            if (go == null || !go.activeInHierarchy) continue;
            float d = (PieceCentre(go) - point).sqrMagnitude;
            if (d < bestD) { bestD = d; best = go; }
        }
        if (best == null) return;
        spawned.Remove(best);
        Detach(best, point);
    }

    static Vector3 PieceCentre(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return go.transform.position;
        Bounds b = rs[0].bounds;
        for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
        return b.center;
    }

    void Detach(GameObject go, Vector3 point)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        Bounds b = new Bounds(go.transform.position, Vector3.zero);
        for (int i = 0; i < rs.Length; i++) { if (i == 0) b = rs[0].bounds; else b.Encapsulate(rs[i].bounds); }
        var t = go.transform;
        t.SetParent(null, true);
        foreach (var child in go.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = 0;
        var box = go.AddComponent<BoxCollider>();
        Vector3 s = t.lossyScale;
        box.center = t.InverseTransformPoint(b.center);
        box.size = new Vector3(b.size.x / Mathf.Max(0.001f, Mathf.Abs(s.x)), b.size.y / Mathf.Max(0.001f, Mathf.Abs(s.y)), b.size.z / Mathf.Max(0.001f, Mathf.Abs(s.z)));
        foreach (var c in GetComponentsInChildren<Collider>()) Physics.IgnoreCollision(box, c);
        var rb = go.AddComponent<Rigidbody>();
        rb.mass = 10f;
        Vector3 away = (b.center - point); away.y = 0f;
        Vector3 truckV = entity != null && entity.Body != null ? entity.Body.linearVelocity : Vector3.zero;
        rb.linearVelocity = truckV * 0.6f + (away.sqrMagnitude > 0.01f ? away.normalized : transform.forward) * 3f + Vector3.up * 3f;
        rb.angularVelocity = Random.insideUnitSphere * 6f;
        Sfx.Play(Sfx.Id.Hit, b.center, 0.8f);
        Destroy(go, shedLifetime);
    }

    void MarkDirty() => dirty = true;
    void OnUpgraded(UpgradeType type) => dirty = true;

    void LateUpdate()
    {
        if (dirty)
        {
            dirty = false;
            string sig = Signature();
            if (sig != signature)
            {
                signature = sig;
                Rebuild();
            }
        }
        AnimatePops();
    }

    // Card levels + chassis + the weapon models currently built: a rebuild only when one changes.
    string Signature()
    {
        var sb = new StringBuilder();
        sb.Append(chassis != null ? chassis.Current : "-").Append('|');
        foreach (var l in stats.CardLevels) sb.Append(l).Append(',');
        if (weapons != null)
            for (int i = 0; i < weapons.MountCount; i++)
            {
                var slot = weapons.GetSlot(i);
                sb.Append('|').Append(slot.root != null ? slot.root.GetEntityId().ToString() : "-");
            }
        return sb.ToString();
    }

    // Forces a rebuild (debug).
    public void Refresh()
    {
        signature = null;
        dirty = true;
    }

    // ---------- Building ----------

    void Rebuild()
    {
        foreach (var go in spawned)
            if (go != null) { go.SetActive(false); Destroy(go); }
        spawned.Clear();
        RestoreStock();
        EnsureResources();

        if (bodyRoot == null)
        {
            bodyRoot = new GameObject("UpgradeVisuals").transform;
            bodyRoot.SetParent(transform, false);
        }

        var spec = TruckSpecs.Get(chassis != null ? chassis.Current : null);
        var variant = CurrentVariant();
        var model = variant != null ? variant.model : null;
        Transform colliders = variant != null && variant.collidersRoot != null ? variant.collidersRoot : (weapons != null ? weapons.collidersRoot : null);
        bodyColliders = colliders != null ? colliders.GetComponentsInChildren<Collider>() : null;
        Physics.SyncTransforms();
        int layer = model != null ? model.layer : gameObject.layer;
        var nowShown = new HashSet<string>();
        payloadMass = 0f;
        payloadMoment = Vector3.zero;

        // Gun geometry first: the barrel growth moves the muzzles the gun pieces sit on.
        var guns = new List<WeaponController>();
        if (weapons != null)
            for (int i = 0; i < weapons.MountCount; i++)
            {
                var slot = weapons.GetSlot(i);
                if (slot.controller == null) continue;
                guns.Add(slot.controller);
                GrowBarrels(slot.controller, slot.weapon, stats.GetLevel(UpgradeType.Damage), layer);
            }

        foreach (var piece in Catalog)
        {
            if (!CardPiecesEnabled) break;
            int level = stats.GetLevel(piece.type);
            if (level < piece.level || (piece.maxLevel > 0 && level > piece.maxLevel)) continue;
            foreach (var anchor in piece.anchors)
            {
                if (anchor >= Anchor.GunBase)
                {
                    for (int g = 0; g < guns.Count; g++)
                        foreach (var socket in GunSockets(guns[g], anchor))
                            Place(piece, socket, $"{piece.id}/{anchor}/{g}", layer, nowShown);
                }
                else
                    Place(piece, BodySocket(anchor, spec, model), $"{piece.id}/{anchor}", layer, nowShown);
            }
        }

        if (builtOnce)
            foreach (var go in spawned)
                if (go != null && !shown.Contains(go.name) && nowShown.Contains(go.name)) StartPop(go.transform);
        shown.Clear();
        shown.UnionWith(nowShown);
        builtOnce = true;

        if (entity != null && entity.Car != null)
            entity.Car.SetPayload("upgrades", payloadMass, payloadMass > 0f ? payloadMoment / payloadMass : Vector3.zero);
    }

    void Place(Piece piece, Socket socket, string key, int layer, HashSet<string> nowShown)
    {
        if (socket.parent == null) return;
        nowShown.Add(key);
        GameObject go;
        if (models.TryGetValue(piece.id, out var prefab))
        {
            go = Instantiate(prefab, socket.parent, false);
            WeaponStand.MakeMoving(go);
            Vector3 pos = socket.modelPosition ?? socket.position;
            if (socket.flat && piece.parts.Length > 0)
            {
                // Several pieces share the roof / hood socket: keep each at its placeholder's spot.
                var p0 = piece.parts[0];
                pos += new Vector3(p0.pos.x * (p0.fit ? socket.halfWidth : 1f) * socket.side, 0f, p0.pos.z);
            }
            go.transform.localPosition = pos;
            go.transform.localRotation = socket.modelRotation ?? socket.rotation;
            EnableGlow(go);
        }
        else
        {
            go = new GameObject();
            var root = go.transform;
            root.SetParent(socket.parent, false);
            root.localPosition = socket.position;
            root.localRotation = socket.rotation;
            foreach (var part in piece.parts) BuildPart(root, part, socket, layer);
        }
        go.name = key;
        SetLayer(go.transform, layer);
        spawned.Add(go);
        AddPayload(piece.mass, go);
    }

    // Kit glow materials (P_BioGlow) come in from the FBX without emission: turn it on.
    readonly Dictionary<Material, Material> glowCopies = new Dictionary<Material, Material>();

    void EnableGlow(GameObject go)
    {
        foreach (var r in go.GetComponentsInChildren<Renderer>())
        {
            var mats = r.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] == null || !mats[i].name.Contains("Glow")) continue;
                if (!glowCopies.TryGetValue(mats[i], out var copy))
                {
                    copy = new Material(mats[i]) { name = mats[i].name + "_Emissive" };
                    var c = copy.HasProperty("_BaseColor") ? copy.GetColor("_BaseColor") : Bio;
                    copy.EnableKeyword("_EMISSION");
                    copy.SetColor("_EmissionColor", c * 2f);
                    copy.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                    glowCopies[mats[i]] = copy;
                }
                mats[i] = copy;
                changed = true;
            }
            if (changed) r.sharedMaterials = mats;
        }
    }

    // Card pieces are cosmetic: no mass penalty (user request). Set true to weigh the truck down again.
    const bool CardsAddMass = false;
    // Level-up cards no longer bolt random pieces onto the truck or guns (2026-10-22). Pieces are derived from card
    // levels on every Rebuild (nothing is saved), so old saves just show no pieces. Flip to restore them.
    const bool CardPiecesEnabled = false;
    // Damage card barrel lengthening / muzzle flash growth, off with the pieces (2026-10-22).
    const bool BarrelGrowthEnabled = false;

    // The piece's weight at the middle of its meshes.
    void AddPayload(float mass, GameObject go)
    {
        if (!CardsAddMass || mass <= 0f) return;
        var renderers = go.GetComponentsInChildren<Renderer>();
        Vector3 center = go.transform.position;
        if (renderers.Length > 0)
        {
            var b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
            center = b.center;
        }
        mass *= massScale;
        payloadMass += mass;
        payloadMoment += transform.InverseTransformPoint(center) * mass;
    }

    void BuildPart(Transform root, Part part, Socket socket, int layer)
    {
        Vector3 pos = part.pos, size = part.size, euler = part.euler;
        if (part.fit)
        {
            pos.x *= socket.halfWidth;
            if (part.shape == Shape.Box) size.x *= socket.halfWidth;
            else if (Mathf.Abs(euler.z) > 45f) size.y *= socket.halfWidth;   // lying across the truck
        }
        if (socket.side < 0f)
        {
            pos.x = -pos.x;
            euler.y = -euler.y;
            euler.z = -euler.z;
        }
        var go = new GameObject("Part", typeof(MeshFilter), typeof(MeshRenderer));
        go.layer = layer;
        var t = go.transform;
        t.SetParent(root, false);
        t.localPosition = pos;
        t.localRotation = Quaternion.Euler(euler);
        t.localScale = part.shape == Shape.Box ? size : new Vector3(size.x, size.y * 0.5f, size.z);
        go.GetComponent<MeshFilter>().sharedMesh = part.shape == Shape.Box ? cubeMesh : cylinderMesh;
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = part.glow ? glowMaterial : material;
        block.Clear();
        block.SetColor("_BaseColor", part.color);
        if (part.glow) block.SetColor("_EmissionColor", part.color * 1.6f);
        r.SetPropertyBlock(block);
    }

    // ---------- Sockets ----------

    TruckChassis.Variant CurrentVariant()
    {
        if (chassis == null) return null;
        foreach (var v in chassis.variants)
            if (v.id == chassis.Current) return v;
        return chassis.variants.Length > 0 ? chassis.variants[0] : null;
    }

    static string SocketName(Anchor a)
    {
        switch (a)
        {
            case Anchor.BedFrontL: case Anchor.BedFrontR: case Anchor.BedRearL: case Anchor.BedRearR: return "Sock_Bed";
            default: return "Sock_" + a;
        }
    }

    Socket BodySocket(Anchor a, TruckSpec s, GameObject model)
    {
        float cabMid = (s.cabRear + s.windshield) * 0.5f;
        float hoodY = s.cabRoof * 0.62f;
        float bedX = Mathf.Max(0.3f, s.halfWidth - 0.4f);
        Vector3 p;
        float side = 1f;
        switch (a)
        {
            case Anchor.Roof: p = new Vector3(0f, s.cabRoof, cabMid); break;
            case Anchor.Hood: p = new Vector3(0f, hoodY, (s.windshield + s.zFront) * 0.5f); break;
            case Anchor.BumperF: p = new Vector3(0f, 0.65f, s.zFront); break;
            case Anchor.BumperR: p = new Vector3(0f, 0.75f, s.zRear); break;
            case Anchor.DoorL: p = new Vector3(-s.halfWidth * 0.92f, s.cabRoof * 0.55f, cabMid); side = -1f; break;
            case Anchor.DoorR: p = new Vector3(s.halfWidth * 0.92f, s.cabRoof * 0.55f, cabMid); break;
            case Anchor.WindowF: p = new Vector3(0f, s.cabRoof * 0.8f, s.windshield); break;
            case Anchor.GrilleF: p = new Vector3(0f, hoodY * 0.8f, s.zFront); break;
            case Anchor.ExhaustL: p = new Vector3(-s.halfWidth * 0.95f, s.cabRoof * 0.67f, s.cabRear - 0.12f); side = -1f; break;
            case Anchor.ExhaustR: p = new Vector3(s.halfWidth * 0.95f, s.cabRoof * 0.67f, s.cabRear - 0.12f); break;
            case Anchor.BedFrontL: p = new Vector3(-bedX, s.platformHeight, s.cabRear - 0.55f); side = -1f; break;
            case Anchor.BedFrontR: p = new Vector3(bedX, s.platformHeight, s.cabRear - 0.55f); break;
            case Anchor.BedRearL: p = new Vector3(-bedX, s.platformHeight, s.zRear + 0.55f); side = -1f; break;
            default: p = new Vector3(bedX, s.platformHeight, s.zRear + 0.55f); break;
        }

        if (a == Anchor.BumperF || a == Anchor.BumperR)
        {
            // Bumpers sit at different heights: take the outermost body point of a few probes.
            Vector3 dir = Outward(a), best = p;
            float bestAlong = float.MinValue;
            for (float y = 0.5f; y <= 1.31f; y += 0.2f)
            {
                var probe = new Vector3(p.x, y, p.z);
                if (TrySnap(ref probe, dir) && probe.z * dir.z > bestAlong + 0.05f) { bestAlong = probe.z * dir.z; best = probe; }
            }
            p = best;
        }
        else TrySnap(ref p, Outward(a) != Vector3.zero ? Outward(a) : new Vector3(side, 0f, 0f));

        Vector3 outward = Outward(a);
        if (outward == Vector3.zero) outward = new Vector3(side, 0f, 0f);   // exhausts: on the cab side
        bool flat = outward.y > 0.5f;
        var socket = new Socket
        {
            parent = bodyRoot, position = p, rotation = Quaternion.identity, side = side, halfWidth = s.halfWidth, flat = flat,
            modelRotation = Quaternion.LookRotation(flat ? Vector3.forward : Vector3.down, outward),
        };
        // A Blender socket wins (left/right sockets share one bed socket: keep the corner offset).
        var sock = model != null ? TruckWeapons.FindDeep(model.transform, SocketName(a)) : null;
        if (sock != null)
        {
            Vector3 local = transform.InverseTransformPoint(sock.position);
            if (SocketName(a) == "Sock_Bed") local += new Vector3(p.x, 0f, p.z - (s.cabRear + s.zRear) * 0.5f);
            socket.position = local;
            socket.modelRotation = Quaternion.Inverse(transform.rotation) * sock.rotation;
        }
        return socket;
    }

    static Vector3 Outward(Anchor a)
    {
        switch (a)
        {
            case Anchor.Roof: case Anchor.Hood:
            case Anchor.BedFrontL: case Anchor.BedFrontR: case Anchor.BedRearL: case Anchor.BedRearR: return Vector3.up;
            case Anchor.DoorL: return Vector3.left;
            case Anchor.DoorR: return Vector3.right;
            case Anchor.BumperF: case Anchor.WindowF: case Anchor.GrilleF: return Vector3.forward;
            case Anchor.BumperR: return Vector3.back;
            default: return Vector3.zero;
        }
    }

    // The spec only knows the overall body box: move the socket along 'outward' onto the
    // chassis' body colliders (a narrow cab on a wide truck, the real roof / bed floor height).
    bool TrySnap(ref Vector3 p, Vector3 outward)
    {
        if (outward == Vector3.zero || bodyColliders == null) return false;
        var ray = new Ray(transform.TransformPoint(p + outward * 4f), transform.TransformDirection(-outward));
        float best = float.MaxValue;
        Vector3 hitPoint = Vector3.zero;
        foreach (var c in bodyColliders)
            if (c != null && c.enabled && !c.isTrigger && c.Raycast(ray, out var hit, 8f) && hit.distance < best)
            {
                best = hit.distance;
                hitPoint = hit.point;
            }
        if (best == float.MaxValue) return false;
        float along = Vector3.Dot(transform.InverseTransformPoint(hitPoint), outward);
        float current = Vector3.Dot(p, outward);
        if (Mathf.Abs(along - current) > 1.2f) return false;
        p += outward * (along - current);
        return true;
    }

    IEnumerable<Socket> GunSockets(WeaponController gun, Anchor a)
    {
        Transform yaw = gun.yawPivot, pitch = gun.pitchPivot;
        if (yaw == null || pitch == null) yield break;
        Bounds pb = LocalBounds(pitch, pitch), yb = LocalBounds(yaw, yaw);
        Vector3 pitchInYaw = yaw.InverseTransformPoint(pitch.position);
        float muzzleZ = pb.max.z;
        foreach (var m in gun.muzzles)
            if (m != null) muzzleZ = Mathf.Max(muzzleZ, pitch.InverseTransformPoint(m.position).z);

        // Kit rotations (see Socket.modelRotation), in the pivot's frame.
        Quaternion alongBarrel = Quaternion.LookRotation(Vector3.down, Vector3.forward);
        var s = new Socket { rotation = Quaternion.identity, side = 1f, halfWidth = 1f, modelRotation = Quaternion.identity };
        switch (a)
        {
            case Anchor.GunBase:
                // Hoses on the right of the base, the rod rising along the model's -Y (= forward here).
                s.parent = yaw; s.position = new Vector3(0f, yb.min.y, 0f);
                s.modelPosition = new Vector3(Mathf.Max(yb.max.x, 0.12f), yb.min.y + 0.15f, 0f);
                s.modelRotation = Quaternion.LookRotation(Vector3.up, Vector3.right);
                yield return s; break;
            case Anchor.GunSide:
                s.parent = yaw; s.side = -1f;
                s.position = new Vector3(Mathf.Min(yb.min.x, -0.12f), pitchInYaw.y, pitchInYaw.z);
                s.modelPosition = s.position + new Vector3(-0.15f, -0.3f, 0f);
                yield return s; break;
            case Anchor.GunTop:
                s.parent = pitch; s.position = new Vector3(0f, pb.max.y, Mathf.Lerp(pb.center.z, muzzleZ, 0.15f));
                yield return s; break;
            case Anchor.GunUnder:
                s.parent = pitch; s.position = new Vector3(0f, pb.min.y, Mathf.Lerp(pb.center.z, muzzleZ, 0.6f));
                s.modelRotation = Quaternion.LookRotation(Vector3.forward, Vector3.down);
                yield return s; break;
            case Anchor.GunDrum:
                // Placeholder on the left side; the kit's pan magazine sits on top of the gun.
                s.parent = pitch; s.side = -1f; s.position = new Vector3(pb.min.x, pb.center.y, pb.center.z);
                s.modelPosition = new Vector3(0f, pb.max.y, Mathf.Lerp(pb.center.z, pb.min.z, 0.3f));
                yield return s; break;
            case Anchor.GunMuzzle:
            case Anchor.GunBarrel:
            case Anchor.GunNearMuzzle:
                foreach (var m in gun.muzzles)
                {
                    if (m == null) continue;
                    Vector3 mp = pitch.InverseTransformPoint(m.position);
                    s.parent = pitch;
                    s.modelRotation = alongBarrel;
                    if (a == Anchor.GunMuzzle) { s.position = mp; s.modelPosition = null; }
                    else if (a == Anchor.GunBarrel)
                    {
                        // The kit jacket is 0.68 m long from its pivot: end it at the muzzle.
                        s.position = new Vector3(mp.x, mp.y, Mathf.Lerp(pb.center.z, mp.z, 0.55f));
                        s.modelPosition = mp - Vector3.forward * 0.72f;
                    }
                    else
                    {
                        s.position = new Vector3(mp.x, pb.min.y, Mathf.Lerp(pb.center.z, muzzleZ, 0.6f));
                        s.modelPosition = mp - Vector3.forward * 0.25f;
                    }
                    yield return s;
                }
                break;
        }
    }

    // Bounds of the meshes under 'root' in 'frame' space (our own pieces left out).
    static Bounds LocalBounds(Transform root, Transform frame)
    {
        bool any = false;
        var b = new Bounds(Vector3.zero, Vector3.one * 0.2f);
        foreach (var mf in root.GetComponentsInChildren<MeshFilter>())
        {
            if (mf.sharedMesh == null || mf.GetComponentInParent<UpgradePiece>() != null) continue;
            var mb = mf.sharedMesh.bounds;
            Vector3 c = mb.center, e = mb.extents;
            for (int i = 0; i < 8; i++)
            {
                var corner = c + new Vector3((i & 1) == 0 ? -e.x : e.x, (i & 2) == 0 ? -e.y : e.y, (i & 4) == 0 ? -e.z : e.z);
                var p = frame.InverseTransformPoint(mf.transform.TransformPoint(corner));
                if (!any) { b = new Bounds(p, Vector3.zero); any = true; }
                else b.Encapsulate(p);
            }
        }
        return b;
    }

    // ---------- Barrels ----------

    void GrowBarrels(WeaponController gun, WeaponDefinition weapon, int level, int layer)
    {
        if (!BarrelGrowthEnabled) { gun.flashScale = 1f; return; }   // muzzles stay at the stock barrel tip
        gun.flashScale = 1f + flashGrowthPerLevel * level;
        if (level <= 0 || gun.pitchPivot == null) return;
        Transform pitch = gun.pitchPivot;
        string prefix = weapon != null ? weapon.ModelPrefix : "";
        float growth = Mathf.Min(barrelGrowthPerLevel * level, barrelGrowthMax);

        foreach (var m in gun.muzzles)
        {
            if (m == null) continue;
            Vector3 mp = pitch.InverseTransformPoint(m.position);
            float length = Mathf.Max(0.3f, mp.z);
            float extra = Mathf.Min(length * growth, barrelGrowthMaxMeters);

            // A separate barrel object (Blender kit): stretch it along the barrel.
            Transform barrel = FindBarrelOf(m, prefix);
            if (barrel != null)
            {
                if (!stockScales.ContainsKey(barrel)) stockScales[barrel] = barrel.localScale;
                Vector3 axis = barrel.InverseTransformDirection(pitch.forward);
                Vector3 abs = new Vector3(Mathf.Abs(axis.x), Mathf.Abs(axis.y), Mathf.Abs(axis.z));
                Vector3 scale = stockScales[barrel];
                float k = 1f + growth;
                if (abs.x >= abs.y && abs.x >= abs.z) scale.x *= k;
                else if (abs.y >= abs.z) scale.y *= k;
                else scale.z *= k;
                barrel.localScale = scale;
                AddPayload(extra * barrelMassPerMeter, barrel.gameObject);
                continue;   // the muzzle is a child of the barrel and moved with it
            }

            // No barrel object: an extension tube, and the muzzle moves to its end.
            if (!stockPositions.ContainsKey(m)) stockPositions[m] = m.localPosition;
            var tube = new GameObject("UPV_BarrelExtension");
            tube.AddComponent<UpgradePiece>();
            tube.transform.SetParent(pitch, false);
            tube.transform.localPosition = mp;
            spawned.Add(tube);
            var socket = new Socket { side = 1f, halfWidth = 1f };
            BuildPart(tube.transform, Cyl(0f, 0f, extra * 0.5f, 0.075f, extra, Steel, 90f), socket, layer);
            BuildPart(tube.transform, Cyl(0f, 0f, 0.02f, 0.1f, 0.05f, Rust, 90f), socket, layer);
            AddPayload(extra * barrelMassPerMeter, tube);
            m.position = pitch.TransformPoint(mp + Vector3.forward * extra);
        }
    }

    static Transform FindBarrelOf(Transform muzzle, string prefix)
    {
        if (string.IsNullOrEmpty(prefix)) return null;
        for (var t = muzzle.parent; t != null; t = t.parent)
            if (t.name.StartsWith(prefix + "_Barrel")) return t;
        return null;
    }

    void RestoreStock()
    {
        foreach (var pair in stockPositions)
            if (pair.Key != null) pair.Key.localPosition = pair.Value;
        foreach (var pair in stockScales)
            if (pair.Key != null) pair.Key.localScale = pair.Value;
        stockPositions.Clear();
        stockScales.Clear();
    }

    // ---------- Helpers ----------

    void EnsureResources()
    {
        if (block == null) block = new MaterialPropertyBlock();
        if (material == null) material = Ps1Style.Born(new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "UpgradePlaceholder" }, true);
        if (glowMaterial == null)
        {
            glowMaterial = new Material(material) { name = "UpgradePlaceholderGlow" };
            glowMaterial.EnableKeyword("_EMISSION");
            glowMaterial.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        }
        if (cubeMesh == null) cubeMesh = PrimitiveMesh(PrimitiveType.Cube);
        if (cylinderMesh == null) cylinderMesh = PrimitiveMesh(PrimitiveType.Cylinder);
    }

    static Mesh PrimitiveMesh(PrimitiveType type)
    {
        var go = Ps1Style.Primitive(type);
        var mesh = go.GetComponent<MeshFilter>().sharedMesh;
        Destroy(go);
        return mesh;
    }

    static void SetLayer(Transform t, int layer)
    {
        if (t.GetComponent<UpgradePiece>() == null) t.gameObject.AddComponent<UpgradePiece>();
        foreach (var child in t.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = layer;
        foreach (var r in t.GetComponentsInChildren<Renderer>(true))
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
    }

    void StartPop(Transform t)
    {
        pops.Add(new Pop { t = t, scale = t.localScale });
        t.localScale = Vector3.zero;
    }

    void AnimatePops()
    {
        for (int i = pops.Count - 1; i >= 0; i--)
        {
            var p = pops[i];
            if (p.t == null) { pops.RemoveAt(i); continue; }
            p.time += Time.unscaledDeltaTime;
            float x = Mathf.Clamp01(p.time / popTime);
            // Overshoot a little, then settle: the piece "clanks" into place.
            float s = 1f + 0.35f * Mathf.Sin(x * Mathf.PI) * (1f - x) - (1f - x) * (1f - x) * (1f - x);
            p.t.localScale = x >= 1f ? p.scale : p.scale * Mathf.Max(0f, s);
            if (x >= 1f) pops.RemoveAt(i);
            else pops[i] = p;
        }
    }

    // ---------- Debug ----------

    public string Report()
    {
        var sb = new StringBuilder();
        sb.Append($"{spawned.Count} objects, payload {payloadMass:0} kg at {(payloadMass > 0f ? payloadMoment / payloadMass : Vector3.zero):F2}; levels ");
        foreach (var l in stats.CardLevels) sb.Append(l).Append(' ');
        foreach (var go in spawned)
            if (go != null) sb.Append("\n  ").Append(go.name).Append(" @ ").Append(go.transform.position.ToString("F2"));
        return sb.ToString();
    }
}
