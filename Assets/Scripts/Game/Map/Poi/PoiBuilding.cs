using System.Collections.Generic;
using UnityEngine;

// One destructible building of a point of interest (Docs/Design/MAP_POI.md). Always present: box colliders on the
// Scenery layer and a cheap shell mesh. Within the detail range the full mesh (window holes, slabs, roof) is built;
// damage drops its pieces in four stages: 75% HP, 45%, 15%, 0% = rubble.
public partial class PoiBuilding : MonoBehaviour
{
    public const float ArmorMm = 20f;
    public static readonly float[] StageAt = { 0.75f, 0.45f, 0.15f, 0f };

    public int SiteIndex { get; private set; }
    public int Index { get; private set; }
    public PoiBuildingSpec Spec { get; private set; }
    public float Hp { get; private set; }
    public bool Sectioned => secCount > 1;
    public int SectionCount => secCount;
    public bool NeedsDetail { get; private set; }   // sectioned and partly collapsed: the far shell would show the lost sections
    public float MaxHp { get; private set; }
    public int Stage { get; private set; }
    public bool Ruined => Stage >= 4;
    public bool DetailBuilt => detail != null;
    public Vector3 Center => transform.TransformPoint(new Vector3(0f, PoiGeometry.Y0 + height * 0.5f, 0f));

    int seed;
    int secCount = 1;
    float secW, secHw;
    float[] secHp, secMax;
    byte[] secStage;
    GameObject[] secRubble;
    Mesh[] secRubbleMesh;
    float plinth, height;
    Material[] mats;
    readonly List<BoxCollider> colliders = new List<BoxCollider>();
    GameObject shell, detail, rubble;
    PoiMesh detailData;
    Mesh detailMesh, shellMesh, rubbleMesh;

    public static PoiBuilding Of(Collider c) => c == null ? null : c.GetComponentInParent<PoiBuilding>();

    // ---- ants walk around buildings (they have no physics): footprints are pushed out of in AntManager ----
    static readonly List<PoiBuilding> all = new List<PoiBuilding>();
    float reach;   // horizontal radius around the transform that covers every tall box, plus a margin for ant radii
    void OnEnable() { if (!all.Contains(this)) all.Add(this); }
    void OnDisable() => all.Remove(this);

    // Moves a ground point (an ant of the given radius) out of every standing building's tall boxes, sliding along the wall.
    public static bool PushOut(ref Vector3 pos, float radius)
    {
        bool moved = false;
        for (int i = 0; i < all.Count; i++)
        {
            var b = all[i];
            if (b.Ruined) continue;
            Vector3 bp = b.transform.position;
            float dx = pos.x - bp.x, dz = pos.z - bp.z;
            float rr = b.reach + radius;
            if (dx * dx + dz * dz > rr * rr) continue;
            var t = b.transform;
            for (int k = 0; k < b.colliders.Count; k++)
            {
                var c = b.colliders[k];
                if (c == null || c.size.y < 1.5f) continue;
                Vector3 local = t.InverseTransformPoint(pos) - c.center;
                float ox = c.size.x * 0.5f + radius - Mathf.Abs(local.x);
                float oz = c.size.z * 0.5f + radius - Mathf.Abs(local.z);
                if (ox <= 0f || oz <= 0f) continue;
                if (ox < oz) local.x += local.x >= 0f ? ox : -ox; else local.z += local.z >= 0f ? oz : -oz;
                Vector3 world = t.TransformPoint(local + c.center);
                pos.x = world.x; pos.z = world.z;
                moved = true;
            }
        }
        return moved;
    }

    struct BroadEntry { public float x, z, rrSq; public PoiBuilding b; }
    static readonly List<BroadEntry> broad = new List<BroadEntry>();
    static int broadFrame = -1000, broadCount = -1;
    const float BroadCell = 48f;
    static readonly Dictionary<long, List<int>> broadCells = new Dictionary<long, List<int>>();   // coarse grid: buildings whose reach touches the cell
    // Buildings never move once placed, so their centre / reach are cached and refreshed every couple of seconds (or when the set changes).
    static void RefreshBroad()
    {
        if (broadCount == all.Count && Time.frameCount - broadFrame < 120) return;
        broadFrame = Time.frameCount; broadCount = all.Count;
        broad.Clear();
        foreach (var l in broadCells.Values) l.Clear();
        for (int i = 0; i < all.Count; i++)
        {
            var b = all[i];
            if (b == null) continue;
            Vector3 bp = b.transform.position;
            float rr = b.reach + 0.5f;
            int idx = broad.Count;
            broad.Add(new BroadEntry { x = bp.x, z = bp.z, rrSq = rr * rr, b = b });
            int x0 = Mathf.FloorToInt((bp.x - rr) / BroadCell), x1 = Mathf.FloorToInt((bp.x + rr) / BroadCell);
            int z0 = Mathf.FloorToInt((bp.z - rr) / BroadCell), z1 = Mathf.FloorToInt((bp.z + rr) / BroadCell);
            for (int cx = x0; cx <= x1; cx++)
                for (int cz = z0; cz <= z1; cz++)
                {
                    long key = ((long)cx << 32) | (uint)cz;
                    if (!broadCells.TryGetValue(key, out var list)) broadCells[key] = list = new List<int>();
                    list.Add(idx);
                }
        }
    }

    // Ants climb over buildings: top of the highest standing tall box whose footprint covers the point (-infinity when none).
    public static float TopAt(Vector3 pos)
    {
        float top = float.NegativeInfinity;
        RefreshBroad();
        if (!broadCells.TryGetValue(((long)Mathf.FloorToInt(pos.x / BroadCell) << 32) | (uint)Mathf.FloorToInt(pos.z / BroadCell), out var near) || near.Count == 0) return top;
        for (int n = 0; n < near.Count; n++)
        {
            // Broad phase on cached floats: this runs for every ant every frame, and transform reads are native calls.
            var e = broad[near[n]];
            float dx = pos.x - e.x, dz = pos.z - e.z;
            if (dx * dx + dz * dz > e.rrSq) continue;
            var b = e.b;
            if (b == null || b.Ruined) continue;
            var t = b.transform;
            for (int k = 0; k < b.colliders.Count; k++)
            {
                var c = b.colliders[k];
                if (c == null || c.size.y < 1.5f) continue;
                Vector3 local = t.InverseTransformPoint(pos) - c.center;
                if (Mathf.Abs(local.x) > c.size.x * 0.5f + 0.2f || Mathf.Abs(local.z) > c.size.z * 0.5f + 0.2f) continue;
                top = Mathf.Max(top, t.TransformPoint(c.center + new Vector3(0f, c.size.y * 0.5f, 0f)).y);
            }
        }
        return top;
    }

    void UpdateReach()
    {
        reach = 0f;
        foreach (var c in colliders)
        {
            if (c == null || c.size.y < 1.5f) continue;
            float d = new Vector2(c.center.x, c.center.z).magnitude + new Vector2(c.size.x, c.size.z).magnitude * 0.5f;
            reach = Mathf.Max(reach, d);
        }
    }

    public static PoiBuilding Create(Transform parent, int siteIndex, int index, PoiBuildingSpec spec, int seed, Vector3 pos, float yaw, float plinthDepth)
    {
        var go = new GameObject($"{spec.name} #{index}");
        go.layer = MapLayers.Scenery;
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
        var b = go.AddComponent<PoiBuilding>();
        b.SiteIndex = siteIndex;
        b.Index = index;
        b.Spec = spec;
        b.seed = seed;
        b.plinth = plinthDepth;
        b.height = PoiGeometry.TopOf(spec);
        b.mats = PoiMaterials.For(spec);
        b.MaxHp = MaxHpOf(spec, b.height);
        b.baseMaxHp = b.MaxHp;
        b.Hp = b.MaxHp;
        b.Stage = 0;
        b.SetupSections();
        b.MakeColliders();
        b.MakeShell();
        return b;
    }

    static float MaxHpOf(PoiBuildingSpec s, float h)
    {
        float vol = s.width * s.depth * h;
        if (s.role == PoiRole.Chimney || s.role == PoiRole.WaterTower) vol *= 0.8f;
        return Mathf.Clamp(1500f * Mathf.Pow(Mathf.Max(1f, vol) / 256f, 0.55f), 800f, 40000f);
    }

    public static int StageOf(float hp, float max)
    {
        float f = max > 0f ? hp / max : 0f;
        if (f <= 0f) return 4;
        if (f <= StageAt[2]) return 3;
        if (f <= StageAt[1]) return 2;
        if (f <= StageAt[0]) return 1;
        return 0;
    }

    // ---- colliders ----

    void MakeColliders()
    {
        foreach (var c in colliders) if (c != null) Destroy(c);
        colliders.Clear();
        var s = Spec;
        float k = Stage >= 3 ? 0.55f : 1f;
        float h = height * k;
        switch (s.role)
        {
            case PoiRole.Chimney:
            case PoiRole.WaterTower:
            {
                float r = s.role == PoiRole.Chimney ? Mathf.Max(1.3f, s.floorH * 0.05f) * 1.6f : 4.6f;
                AddBox(new Vector3(0f, h * 0.5f, 0f), new Vector3(r, h, r));
                break;
            }
            case PoiRole.Fountain:
                AddBox(new Vector3(0f, 0.45f, 0f), new Vector3(s.width * 0.9f, 0.9f, s.width * 0.9f));
                break;
            case PoiRole.Church:
            {
                float nh = (s.floors * s.floorH + 2f) * k, th = (PoiGeometry.ChurchTowerH + 3f) * k;
                AddBox(new Vector3(0f, nh * 0.5f, 0f), new Vector3(s.width, nh, s.depth));
                AddBox(new Vector3(PoiGeometry.ChurchTowerX(s), th * 0.5f, 0f), new Vector3(PoiGeometry.ChurchTowerW, th, PoiGeometry.ChurchTowerW));
                break;
            }
            case PoiRole.Dome:
                AddBox(new Vector3(0f, h * 0.5f, 0f), new Vector3(s.width * 0.86f, h, s.width * 0.86f));
                AddBox(new Vector3(0f, 2.4f, s.width * 0.5f + 1.5f), new Vector3(8f, 4.8f, 5f));
                break;
            default:
                if (secCount > 1)
                {
                    for (int sk = 0; sk < secCount; sk++)
                    {
                        if (secStage[sk] >= 4) continue;
                        float hk = height * (secStage[sk] >= 3 ? 0.55f : 1f);
                        AddBox(new Vector3(SecX(sk), hk * 0.5f, 0f), new Vector3(secW, hk, s.depth));
                    }
                }
                else AddBox(new Vector3(0f, h * 0.5f, 0f), new Vector3(s.width, h, s.depth));
                if (s.portico) AddBox(new Vector3(0f, PoiGeometry.Y0 + 0.2f, s.depth * 0.5f + 2.4f), new Vector3(Mathf.Min(s.width * 0.45f, 20f) + 1.2f, 0.4f, 4.8f));
                break;
        }
        UpdateReach();
    }

    void AddBox(Vector3 center, Vector3 size)
    {
        var c = gameObject.AddComponent<BoxCollider>();
        c.center = center;
        c.size = size;
        colliders.Add(c);
    }

    // ---- visuals ----

    GameObject Child(string name, Mesh mesh)
    {
        var go = new GameObject(name);
        go.layer = MapLayers.Scenery;
        go.transform.SetParent(transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterials = mats;
        return go;
    }

    void MakeShell()
    {
        if (shell != null) Destroy(shell);
        if (shellMesh != null) Destroy(shellMesh);
        var data = PoiGeometry.Shell(Spec);
        shellMesh = data.ToMesh("PoiShell", -1);
        shell = Child("Shell", shellMesh);
        shell.transform.localScale = new Vector3(1f, Stage >= 3 && !Sectioned ? 0.55f : 1f, 1f);
        shell.SetActive(detail == null && !Ruined && !NeedsDetail);
    }

    // Builds (or frees) the full mesh. PoiSystem streams it by distance.
    public void SetDetail(bool on)
    {
        if (Ruined) on = false;
        if (on == (detail != null)) return;
        if (on)
        {
            detailData = PoiGeometry.Build(Spec, seed, plinth);
            detailMesh = detailData.ToMesh("PoiBuilding", Sectioned ? 0 : Stage);
            detail = Child("Detail", detailMesh);
            if (Sectioned) ApplySectionMesh();
        }
        else
        {
            Destroy(detail);
            Destroy(detailMesh);
            detail = null;
            detailMesh = null;
            detailData = null;
        }
        if (shell != null) shell.SetActive(detail == null && !Ruined && !NeedsDetail);
    }

    // ---- damage ----

    public bool Shot(float caliberMm, Vector3 point, Vector3 dir) => Hurt(MapDestructibles.PropDamage(caliberMm) * ArmorFactor(caliberMm), point, dir);

    public static float ArmorFactor(float caliberMm)
    {
        float ratio = caliberMm / ArmorMm;
        return ratio < 0.25f ? 0f : ratio < 1f ? ratio * ratio : 1f;
    }

    // Truck contact: a heavy fast hit hurts the building (and smashes small ones: fountain, booths, towers).
    public bool Ram(Vector3 point, Vector3 normal, Vector3 truckVelocity, float truckMass, out float keep, out float damageScale)
    {
        keep = 1f; damageScale = 1f;
        if (Ruined) return false;
        float approach = -Vector3.Dot(truckVelocity, normal);
        if (approach < 2f) return false;
        float momentum = truckMass * approach;
        bool small = Spec.width * Spec.depth < 40f || Spec.role == PoiRole.Fountain || Spec.role == PoiRole.Watchtower;
        if (small && momentum > 60000f)
        {
            Hurt(Hp + 1f, point, -normal);
            keep = 0.5f; damageScale = 0.4f;
            return true;
        }
        Hurt(truckMass * approach / 400f, point, -normal);
        return true;
    }

    // Returns true when this hit turned it into rubble.
    public bool Hurt(float dmg, Vector3 point, Vector3 dir)
    {
        if (dmg <= 0f || Ruined) return false;
        if (Sectioned) return HurtSections(dmg, point, dir);
        if (IsInfested(0)) dmg *= InfestTaken;
        Hp = Mathf.Max(0f, Hp - dmg);
        int s = StageOf(Hp, MaxHp);
        if (s == Stage) return false;
        SetStage(s, true, point, dir);
        return s >= 4;
    }

    // ---- infestation (INFESTED_BUILDINGS in MAP_POI.md): a hill built in / on the building fills it with dirt, sticks and
    // stones. The building stays, tougher, and falls apart differently (it leaves a dirt heap instead of clean rubble). ----

    public const float InfestHpMult = 1.6f, InfestTaken = 0.6f;
    static readonly Color DustClean = new Color(0.62f, 0.58f, 0.52f), DustInfested = new Color(0.34f, 0.25f, 0.16f);
    static readonly float[] InfestHeight = { 1f, 0.95f, 0.85f, 0.7f, 0.3f };
    static Material[] infestMats;
    bool[] secInf;                 // per section (length 1 for a building without sections)
    GameObject[] infObj;
    Mesh[] infMesh;
    float baseMaxHp;

    int InfN => Mathf.Max(1, secCount);
    public bool IsInfested(int k) => secInf != null && k >= 0 && k < secInf.Length && secInf[k];
    public bool AnyInfested { get { if (secInf != null) foreach (bool b in secInf) if (b) return true; return false; } }
    public bool[] InfestMask() => AnyInfested ? (bool[])secInf.Clone() : null;

    void InfRange(int k, out float xa, out float xb)
    {
        if (secCount > 1) { xa = -secHw + k * secW; xb = xa + secW; }
        else { xa = -Spec.width * 0.5f; xb = Spec.width * 0.5f; }
    }

    // The hill's dome (a circle of 'radius' at the world point) fills every standing section it overlaps. Returns how many
    // sections were newly infested.
    public int Infest(Vector3 center, float radius)
    {
        if (Ruined) return 0;
        Vector3 l = transform.InverseTransformPoint(center);
        float hd = Spec.depth * 0.5f;
        int n = 0;
        for (int k = 0; k < InfN; k++)
        {
            if (IsInfested(k) || (secCount > 1 && secStage[k] >= 4)) continue;
            InfRange(k, out float xa, out float xb);
            float dx = Mathf.Max(Mathf.Abs(l.x - (xa + xb) * 0.5f) - (xb - xa) * 0.5f, 0f);
            float dz = Mathf.Max(Mathf.Abs(l.z) - hd, 0f);
            if (dx * dx + dz * dz > radius * radius * 0.64f) continue;
            MarkInfested(k, true);
            n++;
        }
        if (n > 0) RefreshInfest();
        return n;
    }

    void MarkInfested(int k, bool scaleHp)
    {
        if (secInf == null) { secInf = new bool[InfN]; infObj = new GameObject[InfN]; infMesh = new Mesh[InfN]; }
        if (secInf[k]) return;
        secInf[k] = true;
        if (secCount > 1)
        {
            float old = secMax[k];
            secMax[k] *= InfestHpMult;
            if (scaleHp) secHp[k] *= InfestHpMult;
            MaxHp += secMax[k] - old;
            Aggregate();
        }
        else
        {
            MaxHp = baseMaxHp * InfestHpMult;
            if (scaleHp) Hp *= InfestHpMult;
        }
        BuildInfest(k);
    }

    // Back to a clean building (new game, save restore). HP is set again by the caller.
    public void ClearInfestation()
    {
        if (secInf == null) return;
        for (int k = 0; k < secInf.Length; k++)
        {
            if (infObj[k] != null) Destroy(infObj[k]);
            if (infMesh[k] != null) Destroy(infMesh[k]);
        }
        secInf = null; infObj = null; infMesh = null;
        MaxHp = baseMaxHp;
        if (secCount > 1) for (int k = 0; k < secCount; k++) secMax[k] = baseMaxHp / secCount;
    }

    public void SetInfestMask(bool[] mask)
    {
        ClearInfestation();
        if (mask == null) return;
        for (int k = 0; k < mask.Length && k < InfN; k++) if (mask[k]) MarkInfested(k, false);
        RefreshInfest();
    }

    // The dirt heap sinks with the damage of its section (the building underneath shows holes); a collapsed section leaves a low heap.
    void RefreshInfest()
    {
        if (secInf == null) return;
        for (int k = 0; k < secInf.Length; k++)
        {
            if (infObj[k] == null) continue;
            int st = secCount > 1 ? secStage[k] : Stage;
            infObj[k].transform.localScale = new Vector3(1f, InfestHeight[Mathf.Clamp(st, 0, 4)], 1f);
        }
    }

    void BuildInfest(int k)
    {
        InfRange(k, out float xa, out float xb);
        var rng = new System.Random(seed * 31 + k * 977 + 5);
        float R() => (float)rng.NextDouble();
        float hd = Spec.depth * 0.5f, H = height, len = xb - xa;
        bool cover = Spec.width * Spec.depth < 160f && H < 9f;   // a small house is buried completely
        var m = new PoiMesh();
        int lumps = Mathf.Clamp(Mathf.RoundToInt(len * Spec.depth / (cover ? 3f : 4f)) + 12, 16, 200);
        float wallTop = H * (cover ? 0.95f : 0.7f);
        for (int i = 0; i < lumps; i++)
        {
            bool roof = R() < (cover ? 0.4f : 0.3f);
            float x = xa + R() * len;
            float y = roof ? H * (0.8f + R() * 0.3f) : R() * wallTop;
            float z = roof ? (R() * 2f - 1f) * hd * 0.85f : (R() < 0.5f ? 1f : -1f) * (hd + 0.1f + R() * 0.4f);
            if (cover && !roof && R() < 0.5f) z *= 0.5f;
            if (!roof && R() < 0.3f)   // the building's end faces (only at the outer ends)
            {
                bool lo = k == 0 || secCount <= 1, hi = k == InfN - 1;
                if (lo || hi) { bool atLo = lo && (!hi || R() < 0.5f); x = atLo ? xa - 0.2f - R() * 0.4f : xb + 0.2f + R() * 0.4f; z = (R() * 2f - 1f) * hd; }
            }
            float sx = Mathf.Min(2f + R() * 3.5f, len), sy = 1.5f + R() * 2.5f, sz = 1.4f + R() * 2.2f;
            m.Begin(PoiMesh.MatWall, PoiPart.Detail);
            m.Box(new Vector3(x, PoiGeometry.Y0 + y, z), new Vector3(sx, sy, sz) * 0.5f, Quaternion.Euler((R() - 0.5f) * 30f, R() * 360f, (R() - 0.5f) * 30f));
            m.End();
        }
        int sticks = lumps / 2;
        for (int i = 0; i < sticks; i++)
        {
            float x = xa + R() * len, y = R() * H * 0.9f, z = (R() * 2f - 1f) * (hd + 0.6f);
            m.Begin(PoiMesh.MatTrim, PoiPart.Detail);
            m.Box(new Vector3(x, PoiGeometry.Y0 + y, z), new Vector3(0.12f, 0.12f, 1f + R() * 1.4f), Quaternion.Euler((R() - 0.5f) * 90f, R() * 360f, (R() - 0.5f) * 60f));
            m.End();
        }
        int stones = lumps / 2;
        for (int i = 0; i < stones; i++)
        {
            float x = xa + R() * len, y = R() * H * 0.5f, z = (R() < 0.5f ? 1f : -1f) * (hd + 0.4f + R() * 0.8f);
            float sz = 0.3f + R() * 0.6f;
            m.Begin(PoiMesh.MatDark, PoiPart.Detail);
            m.Box(new Vector3(x, PoiGeometry.Y0 + y, z), new Vector3(sz, sz * 0.7f, sz), Quaternion.Euler(R() * 360f, R() * 360f, R() * 360f));
            m.End();
        }
        infMesh[k] = m.ToMesh("PoiInfest", -1);
        var go = new GameObject("Infest" + k);
        go.layer = MapLayers.Scenery;
        go.transform.SetParent(transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = infMesh[k];
        go.AddComponent<MeshRenderer>().sharedMaterials = InfestMaterials();
        infObj[k] = go;
    }

    static Material[] InfestMaterials()
    {
        if (infestMats != null && infestMats[0] != null) return infestMats;
        var dirt = PoiMaterials.Get("Mat_Poi_Infest_Dirt", new Color(0.30f, 0.21f, 0.13f), 0.05f);
        var stick = PoiMaterials.Get("Mat_Poi_Infest_Stick", new Color(0.20f, 0.14f, 0.09f), 0.05f);
        var stone = PoiMaterials.Get("Mat_Poi_Infest_Stone", new Color(0.42f, 0.40f, 0.37f), 0.1f);
        infestMats = new[] { dirt, stick, dirt, dirt, stone };
        return infestMats;
    }

    // Puts it at an HP (save restore / debug), without effects.
    public void ResetTo(float hp)
    {
        if (Sectioned) { var f = new float[secCount]; for (int k = 0; k < secCount; k++) f[k] = secMax[k] * Mathf.Clamp01(hp / MaxHp); ResetSections(f); return; }
        hp = Mathf.Clamp(hp, 0f, MaxHp);
        if (Ruined && hp > 0f)
        {
            if (rubble != null) { Destroy(rubble); Destroy(rubbleMesh); rubble = null; rubbleMesh = null; }
            Stage = 0;
            Hp = MaxHp;
            MakeColliders();
            MakeShell();
        }
        Hp = hp;
        int s = StageOf(Hp, MaxHp);
        if (s != Stage) SetStage(s, false, Center, Vector3.zero);
        RefreshInfest();
    }

    void SetStage(int stage, bool fx, Vector3 point, Vector3 dir)
    {
        int old = Stage;
        Stage = stage;
        RefreshInfest();
        if (stage >= 4) { Collapse(fx, point, dir); return; }
        // The far shell cannot show damage: a damaged building keeps its full mesh at any distance (PoiSystem
        // frees it only beyond DamagedRange), so shelling a town from afar shows the holes.
        if (detail == null && stage > 0) SetDetail(true);
        else if (detail != null)
        {
            if (fx && stage > old) ThrowDropped(old, stage, point, dir);
            detailData.SetStage(detailMesh, stage);
        }
        if ((old >= 3) != (stage >= 3))
        {
            MakeColliders();
            if (shell != null) shell.transform.localScale = new Vector3(1f, stage >= 3 ? 0.55f : 1f, 1f);
        }
        if (fx && stage > old)
        {
            Vector3 c = Center;
            float size = Mathf.Clamp(Mathf.Max(Spec.width, Spec.depth) * 0.25f, 2f, 9f);
            ImpactFx.Puff(Vector3.Lerp(c, point, 0.5f), size, IsInfested(0) ? DustInfested : DustClean, 4 + stage * 2, 1.5f, 2f, 4f);
            Sfx.Play(Sfx.Id.Hit, point, 1f, 0.45f);   // masonry cracking, not an explosion (those read as exploder ants)
        }
    }

    // Throws some of the pieces this stage drops as tumbling chunks (the rest just vanish in the dust).
    void ThrowDropped(int from, int to, Vector3 point, Vector3 dir, int sec = -1)
    {
        if (GibPool.Crowded) return;
        var cands = new List<int>();
        for (int i = 0; i < detailData.pieces.Count; i++)
        {
            var p = detailData.pieces[i];
            if (p.drop <= from || p.drop > to || p.part == PoiPart.Glass) continue;
            if (sec >= 0 && p.sec != sec) continue;
            Vector3 sz = p.Size;
            if (Mathf.Max(sz.x, Mathf.Max(sz.y, sz.z)) > 9f) continue;
            cands.Add(i);
        }
        if (cands.Count == 0) return;
        // Prefer the pieces nearest to the hit.
        Vector3 local = transform.InverseTransformPoint(point);
        cands.Sort((a, b) => (detailData.pieces[a].Center - local).sqrMagnitude.CompareTo((detailData.pieces[b].Center - local).sqrMagnitude));
        int n = Mathf.Min(IsInfested(sec >= 0 ? sec : 0) ? 4 : 8, cands.Count);   // dirt holds an infested wall together
        dir.y = 0f;
        Vector3 c0 = Center;
        for (int k = 0; k < n; k++)
        {
            int i = cands[k];
            var mesh = detailData.PieceMesh(i, out Vector3 lc);
            Vector3 wp = transform.TransformPoint(lc);
            Vector3 away = wp - c0; away.y = 0f;
            Vector3 fly = (away.normalized * 0.7f + (dir.sqrMagnitude > 1e-4f ? dir.normalized : Vector3.zero) * 0.4f + Vector3.up * 0.4f).normalized;
            var p = detailData.pieces[i];
            Vector3 sz = p.Size;
            float mass = Mathf.Clamp(sz.x * sz.y * sz.z * 0.6f, 0.6f, 6f);
            GibPool.ThrowPiece(mesh, new[] { mats[p.mat] }, wp, transform.rotation, Vector3.one, fly, mass * Random.Range(2f, 5f), mass * 1.5f, mass);
            Destroy(mesh, GibPool.Lifetime + GibPool.ShrinkTime + 2f);
        }
    }

    void Collapse(bool fx, Vector3 point, Vector3 dir, bool burst = true)
    {
        foreach (var c in colliders) if (c != null) Destroy(c);
        colliders.Clear();
        if (fx && detail != null) ThrowDropped(2, 4, point, dir);
        SetDetail(false);
        if (shell != null) shell.SetActive(false);
        Vector3 fall = transform.InverseTransformDirection(dir);
        if (fall.sqrMagnitude < 1e-4f) fall = new Vector3(PoiGeometry.Hash(seed, 77) - 0.5f, 0f, PoiGeometry.Hash(seed, 78) - 0.5f);
        var data = PoiGeometry.Rubble(Spec, seed, plinth, fall);
        rubbleMesh = data.ToMesh("PoiRubble", -1);
        rubble = Child("Rubble", rubbleMesh);
        if (!fx || !burst) return;
        var s = Spec;
        Vector3 basePos = transform.position + Vector3.up * PoiGeometry.Y0;
        DebrisSystem.Burst(DestructKind.House, basePos, Mathf.Min(s.width * 0.5f, 12f), Mathf.Min(s.depth * 0.5f, 12f), transform.eulerAngles.y,
            Mathf.Min(height, 14f), dir, new[] { mats[PoiMesh.MatWall], mats[PoiMesh.MatTrim] }, MapDestructibles.AnyMaterial());
        float size = Mathf.Clamp(Mathf.Max(s.width, s.depth) * 0.35f, 3f, 14f);
        ImpactFx.Puff(basePos + Vector3.up * height * 0.3f, size, new Color(0.6f, 0.56f, 0.5f), 10, 2f, 3f, 6f);
        ImpactFx.Puff(basePos + Vector3.up * height * 0.5f, size * 0.7f, new Color(0.15f, 0.14f, 0.13f), 5, 3f, 4f, 7f);
        Sfx.Play(Sfx.Id.Hit, basePos, 1f, 0.35f);
        Sfx.Play(Sfx.Id.Hit, basePos, 1f, 0.5f);
    }

    // ---- sections (long buildings fall apart piece by piece, see MAP_POI_DETAILS.md) ----

    float SecX(int k) => -secHw + (k + 0.5f) * secW;

    void SetupSections()
    {
        secCount = PoiGeometry.SectionCount(Spec);
        if (secCount <= 1) { secCount = 1; return; }
        secW = Spec.width / secCount;
        secHw = Spec.width * 0.5f;
        secHp = new float[secCount]; secMax = new float[secCount]; secStage = new byte[secCount];
        secRubble = new GameObject[secCount]; secRubbleMesh = new Mesh[secCount];
        for (int k = 0; k < secCount; k++) { secMax[k] = MaxHp / secCount; secHp[k] = secMax[k]; }
    }

    public float[] SectionHp() => Sectioned ? (float[])secHp.Clone() : null;

    int SectionAt(float lx) => Mathf.Clamp(Mathf.FloorToInt((lx + secHw) / secW), 0, secCount - 1);

    void Aggregate()
    {
        float sum = 0f; int mx = 0; bool all = true, any = false;
        for (int k = 0; k < secCount; k++)
        {
            sum += secHp[k];
            if (secStage[k] >= 4) any = true; else { all = false; mx = Mathf.Max(mx, secStage[k]); }
        }
        Hp = sum;
        Stage = all ? 4 : mx;
        NeedsDetail = any && !all;
    }

    void ApplySectionMesh()
    {
        if (detail != null) detailData.SetStages(detailMesh, secStage, -secHw, secW, PoiGeometry.Y0);
    }

    // Damage lands on the section under the hit; a nearby neighbour gets a share (shells and blasts near a boundary).
    bool HurtSections(float dmg, Vector3 point, Vector3 dir)
    {
        float lx = transform.InverseTransformPoint(point).x;
        int near = SectionAt(lx);
        while (near > 0 && secStage[near] >= 4 && lx < -secHw + near * secW) near--;
        int nc = 0;
        int[] changed = null;
        for (int k = 0; k < secCount; k++)
        {
            if (secStage[k] >= 4) continue;
            float x0 = -secHw + k * secW, x1 = x0 + secW;
            float d = lx < x0 ? x0 - lx : lx > x1 ? lx - x1 : 0f;
            float w = k == near ? 1f : Mathf.Clamp01(1f - d / 5f) * 0.5f;
            if (w <= 0f) continue;
            if (IsInfested(k)) w *= InfestTaken;
            secHp[k] = Mathf.Max(0f, secHp[k] - dmg * w);
            if (StageOf(secHp[k], secMax[k]) != secStage[k]) { if (changed == null) changed = new int[secCount]; changed[nc++] = k; }
        }
        return ApplySectionStages(changed, nc, point, dir);
    }

    bool ApplySectionStages(int[] changed, int nc, Vector3 point, Vector3 dir)
    {
        bool whole = false;
        for (int i = 0; i < nc; i++)
        {
            int k = changed[i];
            int st = StageOf(secHp[k], secMax[k]);
            int old = secStage[k];
            secStage[k] = (byte)st;
            Aggregate();
            if (st >= 4) { if (CollapseSection(k, point, dir)) whole = true; }
            else
            {
                if (detail == null) SetDetail(true);
                if (detail != null && st > old) ThrowDropped(old, st, point, dir, k);
                if ((old >= 3) != (st >= 3)) MakeColliders();
                SectionPuff(k, st, point);
            }
        }
        Aggregate();
        if (nc > 0 && !whole) ApplySectionMesh();
        if (nc > 0) RefreshInfest();
        return whole;
    }

    void SectionPuff(int k, int stage, Vector3 point)
    {
        Vector3 c = transform.TransformPoint(new Vector3(SecX(k), PoiGeometry.Y0 + height * 0.5f, 0f));
        float size = Mathf.Clamp(secW * 0.3f, 2f, 8f);
        ImpactFx.Puff(Vector3.Lerp(c, point, 0.5f), size, IsInfested(k) ? DustInfested : DustClean, 4 + stage * 2, 1.5f, 2f, 4f);
        Sfx.Play(Sfx.Id.Hit, point, 1f, 0.45f);
    }

    // Returns true when this was the last standing section (the whole building is rubble).
    bool CollapseSection(int k, Vector3 point, Vector3 dir, bool fx = true)
    {
        if (fx && detail != null) ThrowDropped(2, 4, point, dir, k);
        bool all = Stage >= 4;
        if (all)
        {
            DestroySectionRubble();
            NeedsDetail = false;
            Collapse(false, point, dir, false);
        }
        else
        {
            MakeColliders();
            MakeSectionRubble(k, dir);
            if (shell != null) shell.SetActive(false);
            if (detail == null) SetDetail(true);
            ApplySectionMesh();
        }
        if (fx)
        {
            Vector3 basePos = transform.TransformPoint(new Vector3(SecX(k), PoiGeometry.Y0, 0f));
            DebrisSystem.Burst(DestructKind.House, basePos, Mathf.Min(secW * 0.5f, 12f), Mathf.Min(Spec.depth * 0.5f, 12f), transform.eulerAngles.y,
                Mathf.Min(height, 14f), dir, new[] { mats[PoiMesh.MatWall], mats[PoiMesh.MatTrim] }, MapDestructibles.AnyMaterial());
            float size = Mathf.Clamp(secW * 0.45f, 3f, 12f);
            ImpactFx.Puff(basePos + Vector3.up * height * 0.3f, size, IsInfested(k) ? DustInfested : new Color(0.6f, 0.56f, 0.5f), 10, 2f, 3f, 6f);
            ImpactFx.Puff(basePos + Vector3.up * height * 0.5f, size * 0.7f, new Color(0.15f, 0.14f, 0.13f), 5, 3f, 4f, 7f);
            Sfx.Play(Sfx.Id.Hit, basePos, 1f, 0.35f);
        }
        RefreshInfest();
        return all;
    }

    void MakeSectionRubble(int k, Vector3 dir)
    {
        if (secRubble[k] != null) return;
        float xa = -secHw + k * secW;
        var data = PoiGeometry.RubbleSection(Spec, seed + k * 7919, xa, xa + secW, dir);
        secRubbleMesh[k] = data.ToMesh("PoiRubbleSec", -1);
        secRubble[k] = Child("Rubble" + k, secRubbleMesh[k]);
    }

    void DestroySectionRubble()
    {
        if (secRubble == null) return;
        for (int k = 0; k < secCount; k++)
        {
            if (secRubble[k] != null) Destroy(secRubble[k]);
            if (secRubbleMesh[k] != null) Destroy(secRubbleMesh[k]);
            secRubble[k] = null; secRubbleMesh[k] = null;
        }
    }

    // Save restore / debug: sets every section's HP without effects. False when the section count does not match.
    public bool ResetSections(float[] hps)
    {
        if (!Sectioned || hps == null || hps.Length != secCount) return false;
        if (rubble != null) { Destroy(rubble); Destroy(rubbleMesh); rubble = null; rubbleMesh = null; }
        DestroySectionRubble();
        for (int k = 0; k < secCount; k++)
        {
            secHp[k] = Mathf.Clamp(hps[k], 0f, secMax[k]);
            secStage[k] = (byte)StageOf(secHp[k], secMax[k]);
        }
        Aggregate();
        MakeColliders();
        if (Stage >= 4) { Collapse(false, Center, Vector3.zero, false); RefreshInfest(); return true; }
        for (int k = 0; k < secCount; k++) if (secStage[k] >= 4) MakeSectionRubble(k, Vector3.zero);
        if ((Stage > 0 || NeedsDetail) && detail == null) SetDetail(true);
        ApplySectionMesh();
        if (shell != null) shell.SetActive(detail == null && !NeedsDetail);
        RefreshInfest();
        return true;
    }

    void OnDestroy()
    {
        DestroySectionRubble();
        if (infMesh != null) foreach (var im in infMesh) if (im != null) Destroy(im);
        if (detailMesh != null) Destroy(detailMesh);
        if (shellMesh != null) Destroy(shellMesh);
        if (rubbleMesh != null) Destroy(rubbleMesh);
    }
}

// Shared materials of the POI buildings, per style and roof (world-mapped PS1 tiles, no UVs needed).
public static class PoiMaterials
{
    static readonly Dictionary<int, Material[]> cache = new Dictionary<int, Material[]>();
    static readonly Dictionary<string, Material> single = new Dictionary<string, Material>();

    // Village colour schemes (tint = index + 1): wall, trim, roof.
    public static readonly (Color wall, Color trim, Color roof)[] Palette =
    {
        (new Color(0.90f, 0.89f, 0.84f), new Color(0.55f, 0.40f, 0.30f), new Color(0.58f, 0.25f, 0.20f)),  // 1 whitewash, red roof
        (new Color(0.90f, 0.89f, 0.84f), new Color(0.40f, 0.52f, 0.62f), new Color(0.30f, 0.45f, 0.33f)),  // 2 whitewash, green roof (church)
        (new Color(0.80f, 0.68f, 0.42f), new Color(0.90f, 0.89f, 0.84f), new Color(0.30f, 0.33f, 0.38f)),  // 3 ochre, slate
        (new Color(0.62f, 0.74f, 0.82f), new Color(0.90f, 0.89f, 0.84f), new Color(0.42f, 0.29f, 0.22f)),  // 4 pale blue, brown
        (new Color(0.66f, 0.78f, 0.62f), new Color(0.90f, 0.89f, 0.84f), new Color(0.24f, 0.24f, 0.25f)),  // 5 pale green, dark
        (new Color(0.56f, 0.28f, 0.21f), new Color(0.74f, 0.71f, 0.65f), new Color(0.44f, 0.47f, 0.46f)),  // 6 brick, grey
        (new Color(0.43f, 0.33f, 0.24f), new Color(0.30f, 0.23f, 0.17f), new Color(0.22f, 0.21f, 0.21f)),  // 7 weathered wood, dark
    };
    public const int ChurchTint = 2;

    public static Material[] For(PoiBuildingSpec s)
    {
        int key = ((int)s.style * 8 + (int)s.roof) * 16 + s.tint;
        if (cache.TryGetValue(key, out var m) && m[0] != null) return m;
        Color wall, trim;
        switch (s.style)
        {
            case PoiStyle.Brick: wall = new Color(0.56f, 0.28f, 0.21f); trim = new Color(0.74f, 0.71f, 0.65f); break;
            case PoiStyle.Panel: wall = new Color(0.70f, 0.70f, 0.67f); trim = new Color(0.52f, 0.53f, 0.52f); break;
            case PoiStyle.Silicate: wall = new Color(0.86f, 0.84f, 0.78f); trim = new Color(0.58f, 0.58f, 0.56f); break;
            case PoiStyle.Concrete: wall = new Color(0.60f, 0.60f, 0.57f); trim = new Color(0.44f, 0.44f, 0.43f); break;
            case PoiStyle.Industrial: wall = new Color(0.52f, 0.56f, 0.58f); trim = new Color(0.46f, 0.32f, 0.26f); break;
            case PoiStyle.Military: wall = new Color(0.52f, 0.57f, 0.38f); trim = new Color(0.38f, 0.42f, 0.29f); break;     // olive drab
            case PoiStyle.Clinical: wall = new Color(0.92f, 0.95f, 0.93f); trim = new Color(0.36f, 0.58f, 0.62f); break;      // lab white and teal
            default: wall = new Color(0.86f, 0.78f, 0.58f); trim = new Color(0.90f, 0.89f, 0.84f); break;   // plaster: sanatorium yellow, white trim
        }
        Color roof = s.roof == PoiRoof.Gable ? new Color(0.44f, 0.47f, 0.46f) : s.roof == PoiRoof.Sawtooth ? new Color(0.40f, 0.42f, 0.44f) : new Color(0.27f, 0.26f, 0.25f);
        string sfx = "";
        if (s.tint > 0 && s.tint <= Palette.Length)
        {
            var p = Palette[s.tint - 1];
            wall = p.wall; trim = p.trim; roof = p.roof;
            sfx = "_t" + s.tint;
        }
        m = new[]
        {
            Get($"Mat_Poi_{s.style}_Wall{sfx}", wall, 0.08f),
            Get($"Mat_Poi_{s.style}_Trim{sfx}", trim, 0.08f),
            Get("Mat_Poi_Glass", new Color(0.20f, 0.26f, 0.30f), 0.6f),
            Get($"Mat_Poi_{s.roof}_Roof{sfx}", roof, 0.1f),
            Get("Mat_Poi_Dark_Metal", new Color(0.20f, 0.19f, 0.18f), 0.2f),
        };
        cache[key] = m;
        return m;
    }

    public static Material Get(string name, Color color, float smooth)
    {
        if (single.TryGetValue(name, out var mat) && mat != null) return mat;
        var sh = Shader.Find("Universal Render Pipeline/Lit");
        mat = new Material(sh != null ? sh : Shader.Find("Standard")) { name = name };
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smooth);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);
        Ps1Style.Convert(mat);
        single[name] = mat;
        return mat;
    }
}
