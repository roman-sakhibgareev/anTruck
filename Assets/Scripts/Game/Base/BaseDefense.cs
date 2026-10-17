using System;
using System.Collections.Generic;
using UnityEngine;

public enum StructureKind { Wall, Gate, Tower, Headquarters }

// Something of the base the ants can bite: a wall or gate segment, a tower, the HQ. Footprint
// is a box on the ground (centre, half size along its own right / forward, yaw).
public class BaseStructure : IDamageable
{
    public BaseDefense owner;
    public int id;
    public StructureKind kind;
    public int index;                  // in BaseDefense.Structures
    public int side = -1;              // walls / gate: 0 north, 1 east, 2 south, 3 west
    public Transform visual;           // scaled box (walls, gate, HQ) or root (tower / modelled wall)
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

// Walls, gate and headquarters of the player's base, built at runtime around
// BaseController.innerHalfSize from BaseDefenseSettings. Walls are split into segments with
// their own health: a damaged segment darkens and sinks, a destroyed one leaves low rubble and
// a breach. Only intact segments (and a closed gate) stop the ants (Block); an ant fits through
// a breach wider than its body (Route). Destroying the HQ loses the base. Also answers the
// ants' questions during an assault: what to bite, how to get in, is anyone inside.
public class BaseDefense : MonoBehaviour
{
    public static BaseDefense Instance { get; private set; }

    public BaseDefenseSettings settings;
    public BaseController baseController;
    public Material wallMaterial;
    public Material gateMaterial;
    public Material hqMaterial;
    public Material rubbleMaterial;

    [Header("Models (Assets/Models/Base/Walls); boxes when missing")]
    [Tooltip("Model length of a wall segment / gate leaf along X: segments are stretched to fit their run.")]
    public float modelSegmentLength = 5f;
    public GameObject wallIntact, wallIntactB, wallDamaged, wallRubble;
    public GameObject gateIntact, gateDamaged, gateRubble, gateFrame;
    public GameObject hqIntact, hqDamaged, hqRubble;
    [Tooltip("Modelled segments switch to the damaged model at or below this share of health.")]
    [Range(0f, 1f)] public float damagedModelBelow = 0.5f;

    readonly List<BaseStructure> structures = new List<BaseStructure>();
    readonly List<BaseStructure> walls = new List<BaseStructure>();     // walls + gate, per side in order
    readonly List<Breach> breaches = new List<Breach>();
    readonly List<BaseStructure>[] sides = { new List<BaseStructure>(), new List<BaseStructure>(), new List<BaseStructure>(), new List<BaseStructure>() };
    MaterialPropertyBlock block;
    bool breachesDirty = true;
    bool gatePassable;
    float half;                        // inner half size
    int wallTier = 1;
    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    public Transform GateRoot { get; private set; }
    public BaseTowers Towers { get; private set; }
    public Bounds GateClosedBounds { get; private set; }
    public BaseStructure Headquarters { get; private set; }
    public IReadOnlyList<BaseStructure> Structures => structures;
    public int WallTier => wallTier;
    public int MaxWallTier => Mathf.Max(1, settings.wallTiers.Length);
    public event Action WallTierChanged;

    // Old bio price of the removed 5-level tower ladder, cumulative per level (refund for old saves).
    static readonly int[] OldTowerSpent = { 0, 150, 450, 950, 1750 };

    public BaseDefenseSettings.WallTier WallTierDef(int t)
    {
        if (settings.wallTiers == null || settings.wallTiers.Length == 0)
            return new BaseDefenseSettings.WallTier { healthMultiplier = 1f, tint = Color.white };
        return settings.wallTiers[Mathf.Clamp(t, 1, settings.wallTiers.Length) - 1];
    }

    float BaseWallHealth(BaseStructure s) => s.kind == StructureKind.Gate ? settings.gateSegmentHealth : settings.segmentHealth;

    // Walls and gate to a tier: max health scales (damage share kept, destroyed stay destroyed), look tinted.
    public void SetWallTier(int t)
    {
        wallTier = Mathf.Clamp(t, 1, MaxWallTier);
        var def = WallTierDef(wallTier);
        foreach (var s in walls)
        {
            float share = s.Fraction;
            s.maxHealth = BaseWallHealth(s) * def.healthMultiplier;
            var mat = s.kind == StructureKind.Gate ? gateMaterial : wallMaterial;
            Color baseColor = mat != null ? mat.GetColor(BaseColorId) : Color.gray;
            s.color = new Color(baseColor.r * def.tint.r, baseColor.g * def.tint.g, baseColor.b * def.tint.b, baseColor.a);
            s.health = s.maxHealth * share;
            TintModels(s, def.tint);
            ApplyVisual(s);
        }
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
        for (int i = 0; i < structures.Count; i++)
        {
            if (structures[i].id == ignoreId) continue;
            var c = structures[i].collider;
            if (c == null || !c.enabled || !c.gameObject.activeInHierarchy) continue;
            if (c.Raycast(ray, out RaycastHit h, nearest)) { best = h; nearest = h.distance; found = true; structure = structures[i]; }
        }
        return found;
    }
    public IReadOnlyList<BaseStructure> Walls => walls;
    public IReadOnlyList<Breach> Breaches { get { UpdateBreaches(); return breaches; } }
    public Vector3 Center => transform.position;
    public float InnerHalf => half;
    public float OuterHalf => half + settings.wallThickness;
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
    }

    // ---------- Building ----------

    void Build()
    {
        half = baseController.innerHalfSize.x;
        float t = settings.wallThickness;
        float h = settings.wallHeight;
        float wc = half + t * 0.5f;           // wall centre line
        float outer = half * 2f + t * 2f;
        var root = new GameObject("Walls").transform;
        root.SetParent(transform, false);

        // North: left part, gate, right part (west → east).
        float gw = settings.gateWidth;
        float partLen = (outer - gw) * 0.5f;
        AddWallRun(root, 0, new Vector3(-outer * 0.5f, 0f, wc), Vector3.right, partLen, settings.segmentLength, StructureKind.Wall);
        GateRoot = new GameObject("Gate").transform;
        GateRoot.SetParent(root, false);
        var gateBody = GateRoot.gameObject.AddComponent<Rigidbody>();
        gateBody.isKinematic = true;
        gateBody.interpolation = RigidbodyInterpolation.Interpolate;
        AddWallRun(GateRoot, 0, new Vector3(-gw * 0.5f, 0f, wc), Vector3.right, gw, gw / Mathf.Max(1, settings.gateSegments), StructureKind.Gate);
        AddWallRun(root, 0, new Vector3(gw * 0.5f, 0f, wc), Vector3.right, partLen, settings.segmentLength, StructureKind.Wall);
        // East (north → south), south (east → west), west (south → north): corners belong to N / S.
        AddWallRun(root, 1, new Vector3(wc, 0f, half), Vector3.back, half * 2f, settings.segmentLength, StructureKind.Wall);
        AddWallRun(root, 2, new Vector3(outer * 0.5f, 0f, -wc), Vector3.left, outer, settings.segmentLength, StructureKind.Wall);
        AddWallRun(root, 3, new Vector3(-wc, 0f, -half), Vector3.forward, half * 2f, settings.segmentLength, StructureKind.Wall);
        GateClosedBounds = new Bounds(transform.TransformPoint(new Vector3(0f, h * 0.5f, wc)), new Vector3(gw, h, t));
        if (gateFrame != null)
        {
            var frame = Instantiate(gateFrame, root, false);
            frame.name = "GateFrame";
            frame.transform.localPosition = new Vector3(0f, 0f, wc);
        }

        // Headquarters in the middle.
        var hq = new BaseStructure
        {
            kind = StructureKind.Headquarters,
            center = transform.position,
            half = new Vector2(settings.hqSize.x, settings.hqSize.z) * 0.5f,
            height = settings.hqSize.y,
            maxHealth = settings.hqHealth,
            color = hqMaterial != null ? hqMaterial.GetColor(BaseColorId) : Color.gray,
        };
        if (hqIntact != null)
        {
            // Collider box on the root, intact / damaged models under it, rubble beside it.
            var hqGo = new GameObject("Headquarters");
            hqGo.transform.SetParent(transform, false);
            var box = hqGo.AddComponent<BoxCollider>();
            box.center = Vector3.up * hq.height * 0.5f;
            box.size = settings.hqSize;
            hq.intactModel = Model(hqIntact, hqGo.transform, 1f);
            if (hqDamaged != null)
            {
                hq.damagedModel = Model(hqDamaged, hqGo.transform, 1f);
                hq.damagedModel.SetActive(false);
            }
            hq.visual = hqGo.transform;
            hq.collider = box;
            hq.renderers = new Renderer[0];
            var rubble = new GameObject("Rubble");
            rubble.transform.SetParent(transform, false);
            if (hqRubble != null) Model(hqRubble, rubble.transform, 1f);
            else Box("Heap", rubble.transform, new Vector3(0f, settings.rubbleHeight * 0.5f, 0f), new Vector3(settings.hqSize.x * 1.1f, settings.rubbleHeight * 1.5f, settings.hqSize.z * 1.1f), rubbleMaterial, false);
            hq.rubble = rubble.transform;
        }
        else
        {
            var hqGo = Box("Headquarters", transform, new Vector3(0f, hq.height * 0.5f, 0f), settings.hqSize, hqMaterial, true);
            var roof = Box("Roof", hqGo.transform, new Vector3(0f, 0.55f, 0f), new Vector3(1.1f, 0.1f, 1.1f), wallMaterial, false);
            var mast = Box("Mast", hqGo.transform, new Vector3(0.3f, 0.95f, 0.3f), new Vector3(0.03f, 0.8f, 0.03f), wallMaterial, false);
            hq.visual = hqGo.transform;
            hq.collider = hqGo.GetComponent<Collider>();
            hq.renderers = new[] { hqGo.GetComponent<Renderer>(), roof.GetComponent<Renderer>(), mast.GetComponent<Renderer>() };
            hq.rubble = Box("Rubble", transform, new Vector3(0f, settings.rubbleHeight * 0.5f, 0f), new Vector3(settings.hqSize.x * 1.1f, settings.rubbleHeight * 1.5f, settings.hqSize.z * 1.1f), rubbleMaterial, false).transform;
        }
        hq.rubble.gameObject.SetActive(false);
        Headquarters = hq;
        Register(hq);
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
            sides[side].Add(s);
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
        go.transform.localScale = new Vector3(stretch, 1f, 1f);
        foreach (var c in go.GetComponentsInChildren<Collider>()) Destroy(c);
        return go;
    }

    static GameObject Box(string name, Transform parent, Vector3 localPos, Vector3 size, Material mat, bool collider)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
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
        SetWallTier(1);
        if (Towers != null) Towers.SetTier(1);
    }

    public void Capture(BaseState state)
    {
        state.structureHealth = new float[structures.Count];
        for (int i = 0; i < structures.Count; i++) state.structureHealth[i] = structures[i].health;
        state.baseUpgradesVersion = 1;
        state.towerTier = Towers != null ? Towers.Tier : 1;
        state.wallTier = wallTier;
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
        SetWallTier(Mathf.Max(1, state.wallTier));
        if (Towers != null) Towers.SetTier(Mathf.Max(1, state.towerTier));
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
            StructureViews.Burst(s.center + Vector3.up * s.height * 0.4f, Mathf.Max(s.half.x, s.half.y), rubbleMaterial, s.kind == StructureKind.Headquarters ? 30 : 10);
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
            block.SetColor(BaseColorId, Color.Lerp(s.color * 0.35f, s.color, f));
            foreach (var r in s.renderers)
                if (r != null) r.SetPropertyBlock(f < 0.999f ? block : null);
        }
        if (s.rubble != null) s.rubble.gameObject.SetActive(s.destroyed);
    }

    // Tower visuals are handled by BaseTowers.
    public Action<BaseStructure> TowerVisual;

    // ---------- Frame ----------

    void Update()
    {
        bool passable = baseController != null && baseController.GateOpen >= settings.gatePassableOpen;
        if (passable != gatePassable)
        {
            gatePassable = passable;
            breachesDirty = true;
        }
        var ants = AntManager.Instance;
        int inside = 0;
        if (ants != null)
            for (int i = 0; i < ants.Alive.Count; i++)
                if (IsInside(ants.Alive[i].position)) inside++;
        AntsInside = inside;
    }

    // ---------- Geometry for the ants ----------

    public bool IsInside(Vector3 p)
    {
        Vector3 l = p - Center;
        return Mathf.Abs(l.x) < half && Mathf.Abs(l.z) < half;
    }

    public bool NearBase(Vector3 p, float margin)
    {
        Vector3 l = p - Center;
        float r = OuterHalf + margin;
        return Mathf.Abs(l.x) < r && Mathf.Abs(l.z) < r;
    }

    bool Blocks(BaseStructure s)
    {
        if (s.destroyed) return false;
        if (s.kind == StructureKind.Gate && gatePassable) return false;
        return true;
    }

    // Pushes an ant body out of every intact wall segment, the closed gate, towers, the HQ and the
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
        // Quick reject: the segment must reach the wall ring (outer square) at all.
        float r = OuterHalf;
        Vector3 a = from - Center, b = to - Center;
        if ((a.x > r && b.x > r) || (a.x < -r && b.x < -r) || (a.z > r && b.z > r) || (a.z < -r && b.z < -r)) return false;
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
        if (fromIn == toIn) return true;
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

    static Vector3 Flat(Vector3 v)
    {
        v.y = 0f;
        return v;
    }

    // Nearest intact structure of the given kinds to 'from' (flat distance to its footprint).
    public BaseStructure Nearest(Vector3 from, bool walls, bool towers, bool hq)
    {
        BaseStructure best = null;
        float bestDist = float.MaxValue;
        foreach (var s in structures)
        {
            if (s.destroyed) continue;
            bool ok = s.IsWall ? walls : s.kind == StructureKind.Tower ? towers : hq;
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
            if (s.kind != kind || s.destroyed || s.health >= s.maxHealth) continue;
            missing += s.maxHealth - s.health;
            count++;
        }
        return Mathf.CeilToInt(missing * settings.repairCostPerHp);
    }

    // Destroyed structures of a kind and the price to put them back.
    public int RebuildCost(StructureKind kind, out int count)
    {
        count = 0;
        float hp = 0f;
        foreach (var s in structures)
        {
            if (s.kind != kind || !s.destroyed) continue;
            hp += s.maxHealth;
            count++;
        }
        return Mathf.CeilToInt(hp * settings.repairCostPerHp * settings.rebuildCostFactor);
    }

    public void Repair(StructureKind kind)
    {
        foreach (var s in structures)
            if (s.kind == kind && !s.destroyed) SetHealth(s, s.maxHealth);
    }

    public void Rebuild(StructureKind kind)
    {
        foreach (var s in structures)
            if (s.kind == kind && s.destroyed) SetHealth(s, s.maxHealth);
    }

    public int TotalHealth(StructureKind kind, out float max)
    {
        float hp = 0f;
        max = 0f;
        int n = 0;
        foreach (var s in structures)
        {
            if (s.kind != kind) continue;
            hp += s.health;
            max += s.maxHealth;
            n++;
        }
        return Mathf.RoundToInt(hp);
    }

    // ---------- Debug ----------

    public void DebugDamageWalls(float fraction)
    {
        foreach (var s in walls) if (!s.destroyed) Damage(s, s.maxHealth * fraction, 0);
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
