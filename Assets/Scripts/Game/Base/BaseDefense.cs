using System;
using System.Collections.Generic;
using UnityEngine;

public enum StructureKind { Wall, Gate, Tower, Garage }   // Garage = the hangar, the ants' main objective (was the HQ building)

// Something of the base the ants can bite: a wall or gate segment, a tower, the garage. Footprint
// is a box on the ground (centre, half size along its own right / forward, yaw).
public class BaseStructure : IDamageable
{
    public BaseDefense owner;
    public int id;
    public StructureKind kind;
    public int index;                  // in BaseDefense.Structures
    public int side = -1;              // walls / gate: 0 north, 1 east, 2 south, 3 west
    public Transform visual;           // scaled box (walls, gate) or root (tower / modelled wall); null for the garage (the Hangar draws itself)
    public GameObject intactModel, damagedModel;   // modelled walls / gate: swapped by health instead of sinking
    public Collider collider;
    public Renderer[] renderers = new Renderer[0];
    public Transform rubble;
    public Vector3 center;             // footprint centre on the ground
    public Vector2 half;               // footprint half size: x along 'right', y along 'forward'
    public Vector3 right = Vector3.right, forward = Vector3.forward;
    public Vector3 outward;            // walls / gate: away from the base
    public float height;
    public Color color;
    public float health, maxHealth;
    public bool destroyed;
    public int layer;                  // walls: 0 = the perimeter wall, 1..2 = extra outer rings (BASE_REWORK.md)
    public bool inactive;              // an outer ring that is not built yet: invisible, no collision, never targeted

    public int Id => id;
    public bool IsAlive => !destroyed;
    public float Fraction => maxHealth > 0f ? health / maxHealth : 0f;
    public bool IsWall => kind == StructureKind.Wall || kind == StructureKind.Gate;
    public void TakeDamage(float amount, int sourceId) => owner.Damage(this, amount, sourceId);
    public void Kill(int sourceId) => owner.Damage(this, health + 1f, sourceId);

    // Closest point of the footprint to 'p' (on the ground plane, y of p).
    public Vector3 ClosestPoint(Vector3 p)
    {
        Vector3 d = p - center;
        float x = Mathf.Clamp(Vector3.Dot(d, right), -half.x, half.x);
        float z = Mathf.Clamp(Vector3.Dot(d, forward), -half.y, half.y);
        Vector3 c = center + right * x + forward * z;
        c.y = p.y;
        return c;
    }

    public float FlatDistance(Vector3 p)
    {
        Vector3 d = ClosestPoint(p) - p;
        d.y = 0f;
        return d.magnitude;
    }
}

// A gap in the walls: run of destroyed segments (or the open gate) on one side.
public class Breach
{
    public Vector3 center;
    public Vector3 outward;
    public Vector3 along;
    public float width;
    public int side;
}

// Walls, two gates and the garage target of the player's base, built at runtime around
// BaseController.innerHalfSize (a 1:2 rectangle, gates in the short ends) from BaseDefenseSettings. Walls are split into segments with
// their own health: a damaged segment darkens and sinks, a destroyed one leaves low rubble and
// a breach. Only intact segments (and a closed gate) stop the ants (Block); an ant fits through
// a breach wider than its body (Route). Destroying the garage (the Hangar footprint registered as a
// structure) loses the base. Also answers the
// ants' questions during an assault: what to bite, how to get in, is anyone inside.
public class BaseDefense : MonoBehaviour
{
    public static BaseDefense Instance { get; private set; }

    public BaseDefenseSettings settings;
    public BaseController baseController;
    public Material wallMaterial;
    public Material gateMaterial;
    public Material rubbleMaterial;

    [Header("Models (Assets/Models/Base/Walls); boxes when missing")]
    [Tooltip("Model length of a wall segment / gate leaf along X: segments are stretched to fit their run.")]
    public float modelSegmentLength = 5f;
    public GameObject wallIntact, wallIntactB, wallDamaged, wallRubble;
    public GameObject gateIntact, gateDamaged, gateRubble, gateFrame;
    [Tooltip("Modelled segments switch to the damaged model at or below this share of health.")]
    [Range(0f, 1f)] public float damagedModelBelow = 0.5f;

    readonly List<BaseStructure> structures = new List<BaseStructure>();
    readonly List<BaseStructure> walls = new List<BaseStructure>();     // walls + gate, per side in order
    readonly List<Breach> breaches = new List<Breach>();
    readonly List<BaseStructure>[] sides = { new List<BaseStructure>(), new List<BaseStructure>(), new List<BaseStructure>(), new List<BaseStructure>() };
    MaterialPropertyBlock block;
    bool breachesDirty = true;
    float halfX, halfZ;                // inner half size (x across the short ends, z along the long walls)
    readonly bool[] sidePassable = new bool[(BaseUpgrades.MaxLayers + 1) * 4];   // an open gate lets ants through: index = ring * 4 + side
    readonly List<GateUnit> gates = new List<GateUnit>();
    int wallTier = 1;
    int garageTier = 1;
    int scaledLevels = -1;             // player levels above 1 the max health was last scaled for
    int wallLayers;                    // built extra rings (0..BaseUpgrades.MaxLayers)
    int paint;                         // BaseUpgrades.Paints index, 0 = factory
    int buildLayer;                    // layer the AddWallRun calls belong to while building
    readonly GameObject[] layerRoots = new GameObject[BaseUpgrades.MaxLayers + 1];
    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    // A gate in a short end of the walls: leaves sink into the ground (BaseController moves root).
    public class GateUnit
    {
        public Transform root;
        public Rigidbody body;
        public int side;                   // 0 north (+Z), 2 south (-Z)
        public int layer;                  // 0 = perimeter gate, 1..n = gate of that extra ring
        public Vector3 closedLocal;        // root local position when closed
        public float centerX, wallLocalZ;  // gate centre line in base-local space
        public Bounds closedBounds;
    }
    public IReadOnlyList<GateUnit> Gates => gates;
    public BaseTowers Towers { get; private set; }
    // The garage as a target (named Headquarters while the HQ building existed; the API kept its name).
    public BaseStructure Headquarters { get; private set; }
    public BaseStructure Garage => Headquarters;
    public IReadOnlyList<BaseStructure> Structures => structures;
    public int WallTier => wallTier;
    public const int MaxGarageTier = 2;
    public int GarageTier => garageTier;
    public static readonly string[] WallTierNames = { "обычные", "усиленный бетон", "армированные плиты", "бронеплиты" };
    public static string WallTierName(int t) => WallTierNames[Mathf.Clamp(t, 1, WallTierNames.Length) - 1];
    public int MaxWallTier => Mathf.Max(1, settings.wallTiers.Length);
    public int WallLayers => wallLayers;
    public int Paint => paint;
    public event Action WallTierChanged;
    public event Action LayoutChanged;        // wall layers or paint changed

    // Extra rings 1..n are built and standing, the rest hidden. The ring outlines feed thorns, mines and lamps.
    public void SetWallLayers(int n)
    {
        wallLayers = Mathf.Clamp(n, 0, BaseUpgrades.MaxLayers);
        foreach (var s in walls)
        {
            if (s.layer == 0) continue;
            s.inactive = s.layer > wallLayers;
        }
        for (int k = 1; k < layerRoots.Length; k++)
            if (layerRoots[k] != null) layerRoots[k].SetActive(k <= wallLayers);
        breachesDirty = true;
        LayoutChanged?.Invoke();
    }

    // Distance from the perimeter wall's outer face to the centre line of ring k (k = 0 is the perimeter itself).
    public float RingOffset(int k) => k * (settings.wallThickness + BaseUpgrades.LayerGap);

    public int ThornTier { get; private set; }
    public int LampTier { get; private set; }
    public BaseMines Mines { get; private set; }
    public CommandCenter Command { get; private set; }
    public BaseRadar Radar { get; private set; }
    public BaseCameras Cameras { get; private set; }
    public bool Previewing { get; set; }      // BasePreview shows an unbought upgrade: lamps glow by day, mines show

    public void SetThorns(int n) { ThornTier = Mathf.Clamp(n, 0, BaseUpgrades.MaxThorns); LayoutChanged?.Invoke(); }
    public void SetLamps(int n) { LampTier = Mathf.Clamp(n, 0, BaseUpgrades.MaxLamps); LayoutChanged?.Invoke(); }

    public void SetPaint(int p)
    {
        paint = Mathf.Clamp(p, 0, BaseUpgrades.PaintCount - 1);
        SetWallTier(wallTier);              // re-applies tint + paint to every wall
        LayoutChanged?.Invoke();
    }

    // Old bio price of the removed 5-level tower ladder, cumulative per level (refund for old saves).
    static readonly int[] OldTowerSpent = { 0, 150, 450, 950, 1750 };

    public BaseDefenseSettings.WallTier WallTierDef(int t)
    {
        if (settings.wallTiers == null || settings.wallTiers.Length == 0)
            return new BaseDefenseSettings.WallTier { healthMultiplier = 1f, tint = Color.white };
        return settings.wallTiers[Mathf.Clamp(t, 1, settings.wallTiers.Length) - 1];
    }

    float BaseWallHealth(BaseStructure s) => s.kind == StructureKind.Gate ? settings.gateSegmentHealth : settings.segmentHealth;

    // Levels above 1 of the local player's truck (0 without a truck).
    static int PlayerLevelsAbove1()
    {
        var game = GameManager.Instance;
        var stats = game != null && game.LocalTruck != null ? game.LocalTruck.Stats : null;
        return stats == null ? 0 : Mathf.RoundToInt(stats.LevelBonus / TruckStats.LevelBonusPerLevel);
    }

    // Every building's health factor from the player's level: the truck's level bonus (+0.7 %/level) plus the base's own growth.
    public float LevelHpScale(int levels) => 1f + levels * (TruckStats.LevelBonusPerLevel + settings.levelHpPerLevel);

    // Max health before the level scale: kind, wall tier, garage tier.
    float RawMaxHealth(BaseStructure s)
    {
        switch (s.kind)
        {
            case StructureKind.Garage: return settings.garageHealth * (garageTier >= 2 ? settings.garageMk2HealthMultiplier : 1f);
            case StructureKind.Tower: return settings.towerHealth;
            default: return BaseWallHealth(s) * WallTierDef(wallTier).healthMultiplier;
        }
    }

    // Max health of every structure to the current tiers and player level; the damage share stays (destroyed stay destroyed).
    public void RefreshMaxHealth()
    {
        scaledLevels = PlayerLevelsAbove1();
        float scale = LevelHpScale(scaledLevels);
        foreach (var s in structures)
        {
            float share = s.Fraction;
            s.maxHealth = RawMaxHealth(s) * scale;
            s.health = s.maxHealth * share;
            ApplyVisual(s);
        }
    }

    public void SetGarageTier(int t)
    {
        garageTier = Mathf.Clamp(t, 1, MaxGarageTier);
        RefreshMaxHealth();
        if (baseController != null && baseController.hangar != null) baseController.hangar.SetTier(garageTier);
        LayoutChanged?.Invoke();
    }

    // Walls and gate to a tier: max health scales (damage share kept, destroyed stay destroyed), look tinted.
    public void SetWallTier(int t)
    {
        wallTier = Mathf.Clamp(t, 1, MaxWallTier);
        var def = WallTierDef(wallTier);
        foreach (var s in walls)
        {
            var mat = s.kind == StructureKind.Gate ? gateMaterial : wallMaterial;
            Color baseColor = mat != null ? mat.GetColor(BaseColorId) : Color.gray;
            s.color = new Color(baseColor.r * def.tint.r, baseColor.g * def.tint.g, baseColor.b * def.tint.b, baseColor.a);
            TintModels(s, def.tint);
        }
        RefreshMaxHealth();
        WallTierChanged?.Invoke();
    }

    // Placeholder look of tier 2: every material of the wall models multiplied by the tier tint.
    void TintModels(BaseStructure s, Color tint)
    {
        foreach (var model in new[] { s.intactModel, s.damagedModel })
        {
            if (model == null) continue;
            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    var b = new MaterialPropertyBlock();
                    Color c = mats[i] != null && mats[i].HasProperty(BaseColorId) ? mats[i].GetColor(BaseColorId) : Color.white;
                    if (paint > 0) { c = Color.white; BasePaint.Fill(b, paint); }   // the camo texture carries the colour
                    b.SetColor(BaseColorId, new Color(c.r * tint.r, c.g * tint.g, c.b * tint.b, c.a));
                    r.SetPropertyBlock(b, i);
                }
            }
        }
    }

    // Nearest standing structure along from->to (bullet impacts); false if none.
    public bool Raycast(Vector3 from, Vector3 to, out RaycastHit best, out BaseStructure structure, int ignoreId = -1)
    {
        best = default;
        structure = null;
        Vector3 d = to - from;
        float len = d.magnitude;
        if (len < 1e-4f) return false;
        var ray = new Ray(from, d / len);
        float nearest = len;
        bool found = false;
        // A tower's shot flies over the walls and the gate (extra wall rings would otherwise swallow every shot at the
        // ants chewing the outer ring); other structures still block it. Truck and other shooters are unaffected.
        bool fromTower = false;
        if (ignoreId >= 0)
            for (int i = 0; i < structures.Count; i++)
                if (structures[i].id == ignoreId) { fromTower = structures[i].kind == StructureKind.Tower; break; }
        for (int i = 0; i < structures.Count; i++)
        {
            if (structures[i].id == ignoreId) continue;
            if (fromTower && (structures[i].kind == StructureKind.Wall || structures[i].kind == StructureKind.Gate)) continue;
            var c = structures[i].collider;
            if (c == null || !c.enabled || !c.gameObject.activeInHierarchy) continue;
            if (c.Raycast(ray, out RaycastHit h, nearest)) { best = h; nearest = h.distance; found = true; structure = structures[i]; }
        }
        return found;
    }
    public IReadOnlyList<BaseStructure> Walls => walls;
    public IReadOnlyList<Breach> Breaches { get { UpdateBreaches(); return breaches; } }
    public Vector3 Center => transform.position;
    public float InnerHalfX => halfX;
    public float InnerHalfZ => halfZ;
    public float OuterHalfX => halfX + settings.wallThickness;
    public float OuterHalfZ => halfZ + settings.wallThickness;
    // The larger half size, for code that only needs a radius-like number.
    public float InnerHalf => Mathf.Max(halfX, halfZ);
    public float OuterHalf => Mathf.Max(OuterHalfX, OuterHalfZ);
    // Same, including the standing extra wall rings (ant avoidance, line-of-sight and proximity checks).
    public float FarHalfX => OuterHalfX + RingOffset(wallLayers);
    public float FarHalfZ => OuterHalfZ + RingOffset(wallLayers);
    public float FarHalf => Mathf.Max(FarHalfX, FarHalfZ);
    // Materialized ants inside the walls, plus abstract storming raids already through.
    public int AntsInside { get; private set; }
    public int AbstractAntsInside { get; set; }
    public bool Invaded => AntsInside + AbstractAntsInside > 0;
    public bool HeadquartersLost => Headquarters != null && Headquarters.destroyed;
    // Game time of the last damage to anything of the base.
    public float LastAttackTime { get; private set; } = -999f;

    // (structure, damage, source id)
    public event Action<BaseStructure, float, int> Damaged;
    public event Action<BaseStructure> Destroyed;
    public event Action HeadquartersDestroyed;

    void Awake()
    {
        Instance = this;
        block = new MaterialPropertyBlock();
        Build();
        Towers = GetComponent<BaseTowers>();
        if (Towers != null) Towers.Build(this);
        gameObject.AddComponent<WallThorns>().Init(this);
        Mines = gameObject.AddComponent<BaseMines>();
        Mines.Init(this);
        gameObject.AddComponent<BaseLamps>().Init(this);
        Command = gameObject.AddComponent<CommandCenter>();
        Command.Init(this);
        Radar = gameObject.AddComponent<BaseRadar>();
        Radar.Init(this);
        Cameras = gameObject.AddComponent<BaseCameras>();
        Cameras.Init(this);
    }

    // ---------- Building ----------

    void Build()
    {
        if (baseController.innerHalfSize.x < 64f)       // scenes built before the 128x128 base keep 32 serialized
        {
            baseController.innerHalfSize = new Vector2(64f, 64f);
            var pad = baseController.transform.Find("Pad");
            if (pad != null) pad.localScale = new Vector3(128f, pad.localScale.y, 128f);
        }
        {
            // Scenes built with the old 6 cm pad: the wheels (on the terrain collider) sank into it. Lay it flatter.
            var pad = baseController.transform.Find("Pad");
            if (pad != null && pad.localScale.y > 0.02f)
            {
                pad.localScale = new Vector3(pad.localScale.x, 0.015f, pad.localScale.z);
                pad.localPosition = new Vector3(pad.localPosition.x, 0.0075f, pad.localPosition.z);
            }
        }
        halfX = baseController.innerHalfSize.x;
        halfZ = baseController.innerHalfSize.y;
        float t = settings.wallThickness;
        float h = settings.wallHeight;
        float wcX = halfX + t * 0.5f, wcZ = halfZ + t * 0.5f;      // wall centre lines
        float outerX = halfX * 2f + t * 2f;
        var root = new GameObject("Walls").transform;
        root.SetParent(transform, false);

        // North (side 0) and south (side 2): left part, gate, right part. The corners belong to them.
        float gw = settings.gateWidth;
        float partLen = (outerX - gw) * 0.5f;
        AddGatedRun(root, 0, wcZ, outerX, gw, partLen);
        AddGatedRun(root, 2, -wcZ, outerX, gw, partLen);
        // East (north → south) and west (south → north) walls between the corners.
        AddWallRun(root, 1, new Vector3(wcX, 0f, halfZ), Vector3.back, halfZ * 2f, settings.segmentLength, StructureKind.Wall);
        AddWallRun(root, 3, new Vector3(-wcX, 0f, -halfZ), Vector3.forward, halfZ * 2f, settings.segmentLength, StructureKind.Wall);
        for (int k = 1; k <= BaseUpgrades.MaxLayers; k++) BuildRing(k);

        // The garage: the hangar footprint is the ants' main objective. It has no model of its own
        // here (the Hangar draws itself and blocks the truck), only health and a footprint.
        var hangar = baseController.hangar;
        Vector3 gc = hangar != null ? hangar.transform.position : transform.position;
        Vector3 gr = hangar != null ? hangar.transform.right : transform.right;
        Vector3 gf = hangar != null ? hangar.transform.forward : transform.forward;
        Vector2 gh = hangar != null ? new Vector2(hangar.outerSize.x, hangar.outerSize.z) * 0.5f : new Vector2(14f, 19f);
        var garage = new BaseStructure
        {
            kind = StructureKind.Garage,
            center = gc,
            right = gr,
            forward = gf,
            half = gh,
            height = hangar != null ? hangar.outerSize.y : 10f,
            maxHealth = settings.garageHealth,
            color = Color.gray,
        };
        Headquarters = garage;
        Register(garage);
    }

    // An extra wall ring around the perimeter wall (BASE_REWORK.md) with its own pair of gates on the gate lines, opened
    // by trucks like the perimeter gates. Built hidden with the base so structure ids and save indices stay stable.
    void BuildRing(int k)
    {
        float t = settings.wallThickness;
        float d = RingOffset(k);
        float hx = halfX + d, hz = halfZ + d;
        float wcX = hx + t * 0.5f, wcZ = hz + t * 0.5f, outerX = hx * 2f + t * 2f;
        float gw = settings.gateWidth, partLen = (outerX - gw) * 0.5f;
        var root = new GameObject("Walls_Layer" + k).transform;
        root.SetParent(transform, false);
        buildLayer = k;
        float seg = settings.segmentLength;
        AddGatedRun(root, 0, wcZ, outerX, gw, partLen);
        AddGatedRun(root, 2, -wcZ, outerX, gw, partLen);
        AddWallRun(root, 1, new Vector3(wcX, 0f, hz), Vector3.back, hz * 2f, seg, StructureKind.Wall);
        AddWallRun(root, 3, new Vector3(-wcX, 0f, -hz), Vector3.forward, hz * 2f, seg, StructureKind.Wall);
        buildLayer = 0;
        layerRoots[k] = root.gameObject;
        root.gameObject.SetActive(false);
    }

    // A wall along X at local z with the gate in the middle (west → east on the north side, east → west on the south).
    void AddGatedRun(Transform root, int side, float z, float outerX, float gw, float partLen)
    {
        float dirSign = side == 0 ? 1f : -1f;                    // direction along the run
        Vector3 dir = Vector3.right * dirSign;
        AddWallRun(root, side, new Vector3(-dirSign * outerX * 0.5f, 0f, z), dir, partLen, settings.segmentLength, StructureKind.Wall);
        var unit = new GateUnit { side = side, layer = buildLayer, centerX = 0f, wallLocalZ = z };
        unit.root = new GameObject((side == 0 ? "Gate_N" : "Gate_S") + (buildLayer > 0 ? "_L" + buildLayer : "")).transform;
        unit.root.SetParent(root, false);
        unit.body = unit.root.gameObject.AddComponent<Rigidbody>();
        unit.body.isKinematic = true;
        unit.body.interpolation = RigidbodyInterpolation.Interpolate;
        AddWallRun(unit.root, side, new Vector3(-dirSign * gw * 0.5f, 0f, z), dir, gw, gw / Mathf.Max(1, settings.gateSegments), StructureKind.Gate);
        AddWallRun(root, side, new Vector3(dirSign * gw * 0.5f, 0f, z), dir, partLen, settings.segmentLength, StructureKind.Wall);
        unit.closedLocal = unit.root.localPosition;
        unit.closedBounds = new Bounds(transform.TransformPoint(new Vector3(0f, settings.wallHeight * 0.5f, z)), new Vector3(gw, settings.wallHeight, settings.wallThickness));
        if (gateFrame != null && buildLayer == 0)
        {
            var frame = Instantiate(gateFrame, root, false);
            frame.name = side == 0 ? "GateFrame_N" : "GateFrame_S";
            frame.transform.localPosition = new Vector3(0f, 0f, z);
            frame.transform.localRotation = Quaternion.Euler(0f, side == 0 ? 0f : 180f, 0f);
        }
        gates.Add(unit);
    }

    void AddWallRun(Transform parent, int side, Vector3 startLocal, Vector3 dir, float length, float segLen, StructureKind kind)
    {
        int n = Mathf.Max(1, Mathf.RoundToInt(length / segLen));
        float len = length / n;
        float t = settings.wallThickness, h = settings.wallHeight;
        Vector3 outwardLocal = side == 0 ? Vector3.forward : side == 1 ? Vector3.right : side == 2 ? Vector3.back : Vector3.left;
        for (int i = 0; i < n; i++)
        {
            Vector3 local = startLocal + dir * (len * (i + 0.5f));
            var s = new BaseStructure
            {
                kind = kind,
                side = side,
                half = new Vector2(len * 0.5f, t * 0.5f),
                height = h,
                maxHealth = kind == StructureKind.Gate ? settings.gateSegmentHealth : settings.segmentHealth,
                layer = buildLayer,
                inactive = buildLayer > 0,
            };
            var mat = kind == StructureKind.Gate ? gateMaterial : wallMaterial;
            s.color = mat != null ? mat.GetColor(BaseColorId) : Color.gray;
            bool gate = kind == StructureKind.Gate;
            var intact = gate ? gateIntact : (wallIntactB != null && i % 3 == 1 ? wallIntactB : wallIntact);
            var damaged = gate ? gateDamaged : wallDamaged;
            var rubbleModel = gate ? gateRubble : wallRubble;
            var rotation = Quaternion.LookRotation(outwardLocal);
            // Gate leaves: the second one is the mirror image of the first.
            float stretch = len / modelSegmentLength * (gate && i % 2 == 1 ? -1f : 1f);
            if (intact != null)
            {
                // Collider box on the root, models under it (stretched along the wall).
                var go = new GameObject($"{kind}_{side}_{i}");
                go.transform.SetParent(parent, false);
                go.transform.localPosition = local;
                go.transform.localRotation = rotation;
                var box = go.AddComponent<BoxCollider>();
                box.center = Vector3.up * h * 0.5f;
                box.size = new Vector3(len - 0.02f, h, t);
                s.intactModel = Model(intact, go.transform, stretch);
                if (damaged != null)
                {
                    s.damagedModel = Model(damaged, go.transform, stretch);
                    s.damagedModel.SetActive(false);
                }
                s.visual = go.transform;
                s.collider = box;
                // Damage shows as the damaged model, no tint (the models have several materials).
                s.renderers = new Renderer[0];
            }
            else
            {
                var go = Box($"{kind}_{side}_{i}", parent, local + Vector3.up * h * 0.5f, new Vector3(len - 0.02f, h, t), mat, true);
                go.transform.localRotation = rotation;
                // Box scale is (length, height, thickness) in the rotated frame: x along the wall.
                s.visual = go.transform;
                s.collider = go.GetComponent<Collider>();
                s.renderers = new[] { go.GetComponent<Renderer>() };
            }
            if (rubbleModel != null)
            {
                var rubble = new GameObject("Rubble");
                rubble.transform.SetParent(parent, false);
                rubble.transform.localPosition = local;
                rubble.transform.localRotation = rotation;
                Model(rubbleModel, rubble.transform, stretch);
                rubble.SetActive(false);
                s.rubble = rubble.transform;
            }
            else
            {
                var rubble = Box("Rubble", parent, local + Vector3.up * settings.rubbleHeight * 0.5f, new Vector3(len, settings.rubbleHeight, t * 1.6f), rubbleMaterial, false);
                rubble.transform.localRotation = rotation;
                rubble.SetActive(false);
                s.rubble = rubble.transform;
            }
            s.forward = transform.TransformDirection(outwardLocal);
            s.right = Vector3.Cross(Vector3.up, s.forward);
            s.outward = s.forward;
            s.center = transform.TransformPoint(local);
            Register(s);
            walls.Add(s);
            if (buildLayer == 0) sides[side].Add(s);
        }
    }

    void Register(BaseStructure s)
    {
        s.owner = this;
        s.id = EntityIds.Next();
        s.index = structures.Count;
        s.health = s.maxHealth;
        structures.Add(s);
        WorldActions.Register(s);
    }

    // Towers (BaseTowers) register their structures here too.
    public void AddStructure(BaseStructure s) => Register(s);

    static GameObject Model(GameObject prefab, Transform parent, float stretch)
    {
        var go = Instantiate(prefab, parent, false);
        go.name = prefab.name;
        // Some wall prefabs still carry imported URP/Lit materials. Use the same matte
        // world shader as the rest of the base before tier/paint property blocks are applied.
        Ps1Style.ConvertHierarchy(go);
        go.transform.localScale = new Vector3(stretch, 1f, 1f);
        foreach (var c in go.GetComponentsInChildren<Collider>()) Destroy(c);
        return go;
    }

    static GameObject Box(string name, Transform parent, Vector3 localPos, Vector3 size, Material mat, bool collider)
    {
        var go = Ps1Style.Primitive(PrimitiveType.Cube);
        go.name = name;
        if (!collider) Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = size;
        if (mat != null) go.GetComponent<Renderer>().sharedMaterial = mat;
        return go;
    }

    // ---------- New world / save ----------

    // Entity ids restart with every game: register again with fresh ids, everything repaired.
    public void ResetAll()
    {
        foreach (var s in structures)
        {
            WorldActions.Unregister(s.id);
            s.id = EntityIds.Next();
            WorldActions.Register(s);
            SetHealth(s, s.maxHealth);
        }
        AbstractAntsInside = 0;
        LastAttackTime = -999f;
        paint = 0;
        garageTier = 1;
        SetWallTier(1);
        SetGarageTier(1);
        SetWallLayers(0);
        ThornTier = 0;
        LampTier = 0;
        if (Towers != null) Towers.ResetAll();
        if (Mines != null) Mines.ResetAll();
        if (Command != null) Command.ResetAll();
        if (Radar != null) Radar.ResetAll();
        if (Cameras != null) Cameras.ResetAll();
        GigaMagnet.Reset();
        LayoutChanged?.Invoke();
    }

    public void Capture(BaseState state)
    {
        state.structureHealth = new float[structures.Count];
        for (int i = 0; i < structures.Count; i++) state.structureHealth[i] = structures[i].health;
        state.baseUpgradesVersion = 2;
        state.towerTier = 1;
        state.wallTier = wallTier;
        state.garageTier = garageTier;
        state.wallLayers = wallLayers;
        state.thornTier = ThornTier;
        state.paint = paint;
        state.lampTier = LampTier;
        if (Towers != null) Towers.Capture(state);
        if (Mines != null) Mines.Capture(state);
        if (Command != null) Command.Capture(state);
        if (Radar != null) Radar.Capture(state);
        if (Cameras != null) Cameras.Capture(state);
        state.magnetBuilt = GigaMagnet.Built;
        state.magnetCooldown = GigaMagnet.Cooldown;
    }

    public void Restore(BaseState state)
    {
        ResetAll();
        if (state.baseUpgradesVersion < 1)
        {
            // Old save: the 5 tower stat levels are gone; both tiers start at 1 and what was paid is returned.
            if (baseController != null) baseController.Storage += OldTowerSpent[Mathf.Clamp(state.towerLevel, 1, OldTowerSpent.Length) - 1];
            state.towerLevel = 1;
            state.towerTier = 1;
            state.wallTier = 1;
            state.baseUpgradesVersion = 1;
        }
        // The wall list grew with the outer rings and 4 more towers, so old per-index health no longer fits: it is ignored below.
        // Version 2 (BASE_REWORK.md): guns per tower; a version 1 save keeps its shared tier as the gun of every tower (BaseTowers.Restore).
        paint = Mathf.Clamp(state.paint, 0, BaseUpgrades.PaintCount - 1);
        SetWallTier(Mathf.Max(1, state.wallTier));
        SetGarageTier(Mathf.Max(1, state.garageTier));
        SetWallLayers(state.wallLayers);
        ThornTier = Mathf.Clamp(state.thornTier, 0, BaseUpgrades.MaxThorns);
        LampTier = Mathf.Clamp(state.lampTier, 0, BaseUpgrades.MaxLamps);
        if (Towers != null) Towers.Restore(state);
        if (Mines != null) Mines.Restore(state);
        if (Command != null) Command.Restore(state);
        if (Radar != null) Radar.Restore(state);
        if (Cameras != null) Cameras.Restore(state);
        GigaMagnet.Restore(state.magnetBuilt, state.magnetCooldown);
        LayoutChanged?.Invoke();
        if (state.structureHealth == null || state.structureHealth.Length != structures.Count) return;
        for (int i = 0; i < structures.Count; i++) SetHealth(structures[i], state.structureHealth[i]);
    }

    // ---------- Damage / repair ----------

    public void Damage(BaseStructure s, float amount, int sourceId)
    {
        if (s.destroyed || amount <= 0f || DebugOptions.BaseInvincible) return;
        LastAttackTime = GameManager.Instance != null ? GameManager.Instance.GameTime : Time.time;
        SetHealth(s, s.health - amount);
        Damaged?.Invoke(s, amount, sourceId);
    }

    // Also used for repairs (health up) and restoring (from 0 to max).
    public void SetHealth(BaseStructure s, float health)
    {
        bool wasDestroyed = s.destroyed;
        s.health = Mathf.Clamp(health, 0f, s.maxHealth);
        s.destroyed = s.health <= 0f;
        ApplyVisual(s);
        if (s.destroyed != wasDestroyed) breachesDirty = true;
        if (s.destroyed && !wasDestroyed)
        {
            StructureViews.Burst(s.center + Vector3.up * s.height * 0.4f, Mathf.Max(s.half.x, s.half.y), rubbleMaterial, s.kind == StructureKind.Garage ? 40 : 10);
            Destroyed?.Invoke(s);
            if (s == Headquarters) HeadquartersDestroyed?.Invoke();
        }
    }

    // Darker and lower with damage; destroyed → rubble only (no collision).
    void ApplyVisual(BaseStructure s)
    {
        if (s.kind == StructureKind.Tower)
        {
            s.owner.TowerVisual?.Invoke(s);
            return;
        }
        float f = s.Fraction;
        if (s.visual != null)
        {
            s.visual.gameObject.SetActive(!s.destroyed);
            if (s.intactModel != null)
            {
                bool damaged = s.damagedModel != null && f <= damagedModelBelow;
                s.intactModel.SetActive(!damaged);
                if (s.damagedModel != null) s.damagedModel.SetActive(damaged);
            }
            else if (s.IsWall)
            {
                float h = s.height * Mathf.Lerp(settings.damagedMinHeight, 1f, f);
                Vector3 scale = s.visual.localScale;
                s.visual.localScale = new Vector3(scale.x, h, scale.z);
                Vector3 p = s.visual.localPosition;
                s.visual.localPosition = new Vector3(p.x, h * 0.5f, p.z);
            }
            block.Clear();
            Color shade = paint > 0 ? WallTierDef(wallTier).tint : s.color;
            if (paint > 0) BasePaint.Fill(block, paint);
            block.SetColor(BaseColorId, Color.Lerp(shade * 0.35f, shade, f));
            foreach (var r in s.renderers)
                if (r != null) r.SetPropertyBlock(f < 0.999f || paint > 0 ? block : null);
        }
        if (s.rubble != null) s.rubble.gameObject.SetActive(s.destroyed);
    }

    // Tower visuals are handled by BaseTowers.
    public Action<BaseStructure> TowerVisual;

    // ---------- Frame ----------

    void Update()
    {
        // The player gained a level: the whole base gets sturdier.
        if (Time.frameCount % 30 == 0 && PlayerLevelsAbove1() != scaledLevels) RefreshMaxHealth();
        for (int i = 0; i < gates.Count; i++)
        {
            int slot = gates[i].layer * 4 + gates[i].side;
            bool passable = baseController != null && baseController.GateOpenAt(i) >= settings.gatePassableOpen;
            if (passable != sidePassable[slot])
            {
                sidePassable[slot] = passable;
                breachesDirty = true;
            }
        }
        var ants = AntManager.Instance;
        int inside = 0;
        if (ants != null)
            for (int i = 0; i < ants.Alive.Count; i++)
                if (IsInside(ants.Alive[i].position)) inside++;
        AntsInside = inside;
    }

    // ---------- Geometry for the ants ----------

    // The test polygon (y=600) lies above the base in x/z: nothing of the base exists up there.
    static bool OnPolygon(Vector3 p) => p.y > TestPolygon.Height - 50f;

    public bool IsInside(Vector3 p)
    {
        if (OnPolygon(p)) return false;
        Vector3 l = p - Center;
        return Mathf.Abs(l.x) < halfX && Mathf.Abs(l.z) < halfZ;
    }

    public bool NearBase(Vector3 p, float margin)
    {
        if (OnPolygon(p)) return false;
        Vector3 l = p - Center;
        return Mathf.Abs(l.x) < FarHalfX + margin && Mathf.Abs(l.z) < FarHalfZ + margin;
    }

    bool Blocks(BaseStructure s)
    {
        if (s.destroyed || s.inactive) return false;
        if (s.kind == StructureKind.Gate && sidePassable[s.layer * 4 + s.side]) return false;
        return true;
    }

    // Pushes an ant body out of every intact wall segment, the closed gates, towers, the garage and the
    // hangar. The body is a circle (radius) stretched along its heading: the nose (or tail) points
    // into the wall by up to halfLength, so an ant facing a wall stops with its head at the wall
    // surface instead of half inside it. Returns true if it touched something.
    public bool Block(ref Vector3 pos, float radius, Vector3 heading = default, float halfLength = 0f)
    {
        if (!NearBase(pos, radius + halfLength + 6f)) return false;
        heading.y = 0f;
        if (heading.sqrMagnitude > 1e-4f) heading.Normalize();
        else halfLength = 0f;
        bool touched = false;
        for (int i = 0; i < structures.Count; i++)
        {
            var s = structures[i];
            if (!Blocks(s)) continue;
            touched |= PushOut(ref pos, s.center, s.right, s.forward, s.half, radius, heading, halfLength);
        }
        var hangar = baseController != null ? baseController.hangar : null;
        if (hangar != null)
        {
            // The hangar is solid for ants (whole footprint, door included): nothing of theirs belongs inside.
            var t = hangar.transform;
            touched |= PushOut(ref pos, t.position, t.right, t.forward, new Vector2(hangar.outerSize.x, hangar.outerSize.z) * 0.5f + Vector2.one * 0.3f, radius, heading, halfLength);
        }
        return touched;
    }

    // Distance from the footprint at which an ant with this body stops against it, for its heading.
    public float Standoff(BaseStructure s, Vector3 pos, Vector3 heading, float radius, float halfLength)
    {
        Vector3 to = s.ClosestPoint(pos) - pos;
        to.y = 0f;
        float d = to.magnitude;
        heading.y = 0f;
        if (d < 1e-3f || heading.sqrMagnitude < 1e-4f) return radius;
        return radius + halfLength * Mathf.Abs(Vector3.Dot(heading.normalized, to / d));
    }

    static bool PushOut(ref Vector3 pos, Vector3 center, Vector3 right, Vector3 forward, Vector2 half, float radius, Vector3 heading, float halfLength)
    {
        Vector3 rel = pos - center;
        float lx = Vector3.Dot(rel, right), lz = Vector3.Dot(rel, forward);
        float cx = Mathf.Clamp(lx, -half.x, half.x), cz = Mathf.Clamp(lz, -half.y, half.y);
        Vector3 d = right * (lx - cx) + forward * (lz - cz);
        d.y = 0f;
        float dist = d.magnitude;
        float eff = radius;
        if (halfLength > 0f && dist > 1e-3f) eff += halfLength * Mathf.Abs(Vector3.Dot(heading, d / dist));
        if (dist >= eff) return false;
        if (dist > 1e-3f)
        {
            pos += d / dist * (eff - dist);
            return true;
        }
        // Centre inside the footprint: out through the nearest face.
        float px = half.x - Mathf.Abs(lx), pz = half.y - Mathf.Abs(lz);
        if (px < pz) pos += right * Mathf.Sign(lx == 0f ? 1f : lx) * (px + radius);
        else pos += forward * Mathf.Sign(lz == 0f ? 1f : lz) * (pz + radius);
        return true;
    }

    // True if a standing wall / closed gate lies between the two points (weapon line of sight): the
    // segment crosses a wall footprint below the wall top. Analytic, no physics query.
    public bool LineBlocked(Vector3 from, Vector3 to)
    {
        if (OnPolygon(from) && OnPolygon(to)) return false;
        // Quick reject: the segment must reach the wall ring (outer rectangle) at all.
        float rx = FarHalfX, rz = FarHalfZ;
        Vector3 a = from - Center, b = to - Center;
        if ((a.x > rx && b.x > rx) || (a.x < -rx && b.x < -rx) || (a.z > rz && b.z > rz) || (a.z < -rz && b.z < -rz)) return false;
        for (int i = 0; i < walls.Count; i++)
        {
            var s = walls[i];
            if (!Blocks(s)) continue;
            Vector3 l0 = from - s.center, l1 = to - s.center;
            float x0 = Vector3.Dot(l0, s.right), z0 = Vector3.Dot(l0, s.forward);
            float x1 = Vector3.Dot(l1, s.right), z1 = Vector3.Dot(l1, s.forward);
            float t0 = 0f, t1 = 1f;
            if (!Slab(x0, x1 - x0, s.half.x, ref t0, ref t1) || !Slab(z0, z1 - z0, s.half.y, ref t0, ref t1)) continue;
            float y = from.y + (to.y - from.y) * t0;
            if (y < s.center.y + s.height) return true;
        }
        return false;
    }

    // Ground path check, height ignored: true if the flat segment crosses a standing wall / closed gate
    // footprint; t = fraction of the segment where it first enters one. For ant leaps and acid (nothing
    // of theirs passes a wall, over its top or not).
    public bool CrossesWall(Vector3 from, Vector3 to, out float t)
    {
        t = 1f;
        if (OnPolygon(from) && OnPolygon(to)) return false;
        float rx = FarHalfX, rz = FarHalfZ;
        Vector3 a = from - Center, b = to - Center;
        if ((a.x > rx && b.x > rx) || (a.x < -rx && b.x < -rx) || (a.z > rz && b.z > rz) || (a.z < -rz && b.z < -rz)) return false;
        bool hit = false;
        for (int i = 0; i < walls.Count; i++)
        {
            var s = walls[i];
            if (!Blocks(s)) continue;
            Vector3 l0 = from - s.center, l1 = to - s.center;
            float x0 = Vector3.Dot(l0, s.right), z0 = Vector3.Dot(l0, s.forward);
            float x1 = Vector3.Dot(l1, s.right), z1 = Vector3.Dot(l1, s.forward);
            float t0 = 0f, t1 = 1f;
            if (!Slab(x0, x1 - x0, s.half.x, ref t0, ref t1) || !Slab(z0, z1 - z0, s.half.y, ref t0, ref t1)) continue;
            if (t0 < t) t = t0;
            hit = true;
        }
        return hit;
    }

    public bool CrossesWall(Vector3 from, Vector3 to) => CrossesWall(from, to, out _);

    static bool Slab(float o, float d, float half, ref float t0, ref float t1)
    {
        if (Mathf.Abs(d) < 1e-6f) return Mathf.Abs(o) <= half;
        float a = (-half - o) / d, b = (half - o) / d;
        if (a > b) { float t = a; a = b; b = t; }
        t0 = Mathf.Max(t0, a);
        t1 = Mathf.Min(t1, b);
        return t0 <= t1;
    }

    void UpdateBreaches()
    {
        if (!breachesDirty) return;
        breachesDirty = false;
        breaches.Clear();
        for (int side = 0; side < 4; side++)
        {
            var list = sides[side];
            int start = -1;
            for (int i = 0; i <= list.Count; i++)
            {
                bool open = i < list.Count && !Blocks(list[i]);
                if (open && start < 0) start = i;
                if (!open && start >= 0)
                {
                    AddBreach(list, start, i - 1, side);
                    start = -1;
                }
            }
        }
    }

    void AddBreach(List<BaseStructure> list, int a, int b, int side)
    {
        var first = list[a];
        var last = list[b];
        Vector3 p0 = first.center - first.right * first.half.x;
        Vector3 p1 = last.center + last.right * last.half.x;
        // 'right' may point either way along the wall: take the two outer ends.
        Vector3 q0 = first.center + first.right * first.half.x;
        Vector3 q1 = last.center - last.right * last.half.x;
        if ((q1 - q0).sqrMagnitude > (p1 - p0).sqrMagnitude)
        {
            p0 = q0;
            p1 = q1;
        }
        var br = new Breach
        {
            center = (p0 + p1) * 0.5f,
            width = Vector3.Distance(p0, p1),
            outward = first.outward,
            along = first.right,
            side = side,
        };
        breaches.Add(br);
    }

    // Widest-enough breach nearest to 'from' for a body of this radius, or null.
    public Breach BestBreach(Vector3 from, float bodyRadius)
    {
        UpdateBreaches();
        Breach best = null;
        float bestDist = float.MaxValue;
        float need = (bodyRadius + settings.breachMargin) * 2f;
        foreach (var b in breaches)
        {
            if (b.width < need) continue;
            float d = Vector3.Distance(Flat(from), Flat(b.center));
            if (d < bestDist)
            {
                bestDist = d;
                best = b;
            }
        }
        return best;
    }

    // Next point to walk to on the way from 'from' to 'to' with this body: straight if both
    // are on the same side of the walls, else through a breach wide enough. False = no way.
    public bool Route(Vector3 from, Vector3 to, float bodyRadius, out Vector3 next)
    {
        next = to;
        bool fromIn = IsInside(from), toIn = IsInside(to);
        if (fromIn == toIn)
        {
            if (!fromIn) next = OutsideWaypoint(from, to, bodyRadius);
            return true;
        }
        var b = BestBreach(from, bodyRadius);
        if (b == null)
        {
            next = from;
            return false;
        }
        Vector3 rel = from - b.center;
        rel.y = 0f;
        float across = Vector3.Dot(rel, b.outward);        // > 0 outside
        float along = Mathf.Abs(Vector3.Dot(rel, b.along));
        float gap = bodyRadius + 3f;
        Vector3 near = b.center + b.outward * (fromIn ? -gap : gap);
        Vector3 far = b.center + b.outward * (fromIn ? gap * 2f : -gap * 2f);
        bool lined = along < b.width * 0.5f - bodyRadius && Mathf.Abs(across) < gap + 1f;
        next = lined ? far : near;
        next.y = to.y;
        return true;
    }

    // Four visible perimeter corners provide a shortest route around the rectangular base.
    Vector3 OutsideWaypoint(Vector3 from, Vector3 to, float radius)
    {
        float hx = FarHalfX + radius + 1f, hz = FarHalfZ + radius + 1f;
        Vector3 a = from - Center, b = to - Center;
        if (!CutsRectangle(a, b, hx - 0.05f, hz - 0.05f)) return to;
        float best = float.PositiveInfinity;
        Vector3 next = to;
        for (int first = 0; first < 4; first++)
        {
            Vector3 start = RouteCorner(first, hx, hz);
            if (CutsRectangle(a, start, hx - 0.05f, hz - 0.05f)) continue;
            for (int direction = -1; direction <= 1; direction += 2)
            {
                Vector3 last = start;
                float length = Flat(start - a).magnitude;
                for (int step = 0; step < 4; step++)
                {
                    Vector3 corner = RouteCorner((first + direction * step + 4) % 4, hx, hz);
                    length += Flat(corner - last).magnitude;
                    last = corner;
                    if (CutsRectangle(corner, b, hx - 0.05f, hz - 0.05f)) continue;
                    float total = length + Flat(b - corner).magnitude;
                    if (total < best)
                    {
                        best = total;
                        Vector3 firstStep = Flat(start - a).sqrMagnitude < 1f && step > 0
                            ? RouteCorner((first + direction + 4) % 4, hx, hz) : start;
                        next = Center + firstStep;
                        next.y = to.y;
                    }
                }
            }
        }
        return next;
    }

    static Vector3 RouteCorner(int i, float hx, float hz) =>
        new Vector3(i == 0 || i == 3 ? -hx : hx, 0f, i < 2 ? -hz : hz);

    static bool CutsRectangle(Vector3 a, Vector3 b, float hx, float hz)
    {
        float near = 0f, far = 1f;
        return ClipRouteAxis(a.x, b.x - a.x, hx, ref near, ref far)
            && ClipRouteAxis(a.z, b.z - a.z, hz, ref near, ref far) && far > near;
    }

    static bool ClipRouteAxis(float start, float delta, float half, ref float near, ref float far)
    {
        if (Mathf.Abs(delta) < 0.0001f) return Mathf.Abs(start) < half;
        float t0 = (-half - start) / delta, t1 = (half - start) / delta;
        near = Mathf.Max(near, Mathf.Min(t0, t1));
        far = Mathf.Min(far, Mathf.Max(t0, t1));
        return far > near;
    }

    static Vector3 Flat(Vector3 v)
    {
        v.y = 0f;
        return v;
    }

    // Nearest intact structure of the given kinds to 'from' (flat distance to its footprint).
    public BaseStructure Nearest(Vector3 from, bool walls, bool towers, bool garage)
    {
        BaseStructure best = null;
        float bestDist = float.MaxValue;
        foreach (var s in structures)
        {
            if (s.destroyed || s.inactive) continue;
            bool ok = s.IsWall ? walls : s.kind == StructureKind.Tower ? towers : garage;
            if (!ok) continue;
            float d = s.FlatDistance(from);
            if (d < bestDist)
            {
                bestDist = d;
                best = s;
            }
        }
        return best;
    }

    // ---------- Repair (garage) ----------

    // Damaged but standing structures of a kind: missing health and the price to fix it.
    public int RepairCost(StructureKind kind, out float missing, out int count)
    {
        missing = 0f;
        count = 0;
        foreach (var s in structures)
        {
            if (s.kind != kind || s.destroyed || s.inactive || s.health >= s.maxHealth) continue;
            missing += s.maxHealth - s.health;
            count++;
        }
        return Mathf.CeilToInt(missing * settings.repairCostPerHp * Balance.Prices);
    }

    // Destroyed structures of a kind and the price to put them back.
    public int RebuildCost(StructureKind kind, out int count)
    {
        count = 0;
        float hp = 0f;
        foreach (var s in structures)
        {
            if (s.kind != kind || !s.destroyed || s.inactive) continue;
            hp += s.maxHealth;
            count++;
        }
        return Mathf.CeilToInt(hp * settings.repairCostPerHp * settings.rebuildCostFactor * Balance.Prices);
    }

    public void Repair(StructureKind kind)
    {
        foreach (var s in structures)
            if (s.kind == kind && !s.destroyed && !s.inactive) SetHealth(s, s.maxHealth);
    }

    public void Rebuild(StructureKind kind)
    {
        foreach (var s in structures)
            if (s.kind == kind && s.destroyed && !s.inactive) SetHealth(s, s.maxHealth);
    }

    public int TotalHealth(StructureKind kind, out float max)
    {
        float hp = 0f;
        max = 0f;
        int n = 0;
        foreach (var s in structures)
        {
            if (s.kind != kind || s.inactive) continue;
            hp += s.health;
            max += s.maxHealth;
            n++;
        }
        return Mathf.RoundToInt(hp);
    }

    // ---------- Debug ----------

    public void DebugDamageWalls(float fraction)
    {
        foreach (var s in walls) if (!s.destroyed && !s.inactive) Damage(s, s.maxHealth * fraction, 0);
    }

    public void DebugRepairAll()
    {
        foreach (var s in structures) SetHealth(s, s.maxHealth);
    }

    void OnDrawGizmos()
    {
        UnityEngine.Gizmos.color = Color.red;
        foreach (var b in breaches) UnityEngine.Gizmos.DrawLine(b.center, b.center + b.outward * 6f);
    }
}
