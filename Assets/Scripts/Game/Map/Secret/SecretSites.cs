using System.Collections.Generic;
using UnityEngine;

// Two hidden places far from the base (Docs/Design/SECRET_SITES.md): a secret research facility with an underground
// complex (only its entrance is modelled) and a secret military base. They are not on any map, stand in a dense forest
// ring, and are infested with ant eggs (SecretEgg). Ants may not build near them until half of the eggs are popped; then
// the hills come and take the place. Built at runtime from fixed seeds: no scene or map bake.
public enum SecretKind { Lab = 0, Base = 1 }

public class SecretSites : MonoBehaviour
{
    public class Site
    {
        public SecretKind kind;
        public string name;
        public Vector3 center;
        public Vector2 dir;                 // local +Z: the way out of the forest (towards the base)
        public float radius;                // built-up area, m
        public readonly List<SecretEgg> eggs = new List<SecretEgg>();
        public int popped, total;
        public bool open;                   // half of the eggs popped: ants may build here
        public float claimAt = -1f;         // Time.time when the ants move in (-1 = not scheduled / done)
        public bool claimed;
        public PoiPlan plan;
    }

    public static SecretSites Instance { get; private set; }
    public static readonly List<Site> All = new List<Site>();

    public const float KeepOutExtra = 70f;      // no hills this far beyond the built-up area while the site is closed
    public const float ClaimDelay = 90f;        // seconds from "half popped" to the first hills
    const int SiteIdBase = 100;                 // PoiBuilding.SiteIndex of secret buildings (saved like the others)

    static readonly int[,] EggCounts = { { 26, 9, 4, 1 }, { 34, 12, 6, 2 } };     // small, big, giga, mega per site kind

    public static void Build(AnthillSettings settings)
    {
        Clear();
        var terrain = Terrain.activeTerrain;
        if (terrain == null || settings == null) return;
        var root = new GameObject("SecretSites");
        Instance = root.AddComponent<SecretSites>();
        var taken = new List<Vector2>();
        foreach (var p in PoiSystem.Sites) taken.Add(p.center);
        if (settings.villages != null) foreach (var v in settings.villages) taken.Add(v.center);
        for (int k = 0; k < 2; k++)
        {
            var kind = (SecretKind)k;
            var site = new Site { kind = kind, name = kind == SecretKind.Lab ? "Объект «Дубрава-7»" : "Войсковая часть 4411", radius = kind == SecretKind.Lab ? 70f : 80f };
            int seed = 7311 + k * 1913;
            if (!PickSpot(terrain, settings, seed, site.radius, taken, out Vector3 spot)) continue;
            site.center = spot;
            Vector2 toBase = new Vector2(settings.baseCenter.x - spot.x, settings.baseCenter.z - spot.z);
            site.dir = toBase.sqrMagnitude > 1f ? toBase.normalized : Vector2.up;
            taken.Add(new Vector2(spot.x, spot.z));
            Construct(site, seed, root.transform, SiteIdBase + k);
            All.Add(site);
        }
        Physics.SyncTransforms();
    }

    public static void Clear()
    {
        if (Instance != null) Destroy(Instance.gameObject);
        Instance = null;
        All.Clear();
    }

    // ---------- placement ----------

    static bool PickSpot(Terrain terrain, AnthillSettings settings, int seed, float radius, List<Vector2> taken, out Vector3 spot)
    {
        spot = default;
        var rng = new System.Random(seed);
        Vector3 o = terrain.transform.position, size = terrain.terrainData.size;
        float margin = 260f;
        Vector2 baseXZ = new Vector2(settings.baseCenter.x, settings.baseCenter.z);
        float best = float.MaxValue;
        for (int i = 0; i < 160; i++)
        {
            float x = Mathf.Lerp(o.x + margin, o.x + size.x - margin, (float)rng.NextDouble());
            float z = Mathf.Lerp(o.z + margin, o.z + size.z - margin, (float)rng.NextDouble());
            var p = new Vector2(x, z);
            if (Vector2.Distance(p, baseXZ) < 2000f) continue;
            bool near = false;
            foreach (var t in taken) if (Vector2.Distance(p, t) < 200f) { near = true; break; }
            if (near) continue;
            // flatness over the built-up area
            float lo = float.MaxValue, hi = float.MinValue;
            for (int s = 0; s < 9; s++)
            {
                Vector2 q = p + new Vector2(((s % 3) - 1) * radius * 0.8f, ((s / 3) - 1) * radius * 0.8f);
                float h = PoiSystem.Height(q);
                lo = Mathf.Min(lo, h); hi = Mathf.Max(hi, h);
            }
            float score = hi - lo;
            if (score > 8f) continue;
            var v = new Vector3(x, PoiSystem.Height(p), z);
            if (!MapLayers.IsFreeGround(terrain, v, radius * 0.5f)) continue;
            if (score < best) { best = score; spot = v; }
        }
        if (best >= float.MaxValue) Debug.LogWarning($"[SecretSites] no spot found (taken {taken.Count}, base {baseXZ}, origin {o}, size {size})");
        return best < float.MaxValue;
    }

    // ---------- buildings, forest, eggs ----------

    static PoiBuildingSpec B(PoiRole role, PoiStyle style, float x, float z, float yaw, float w, float d, int floors, float floorH, PoiRoof roof, string name, bool portico = false)
        => new PoiBuildingSpec { role = role, style = style, roof = roof, pos = new Vector2(x, z), yaw = yaw, width = w, depth = d, floors = floors, floorH = floorH, portico = portico, name = name };

    static void Layout(Site site)
    {
        var plan = new PoiPlan { site = new PoiSite { kind = PoiKind.Institute, center = new Vector2(site.center.x, site.center.z), dir = site.dir, radius = site.radius, seed = 1 }, half = Vector2.one * site.radius };
        plan.SetFrame();
        var b = plan.buildings;
        if (site.kind == SecretKind.Lab)
        {
            b.Add(B(PoiRole.Lab, PoiStyle.Panel, 0f, 8f, 0f, 40f, 14f, 3, 3.4f, PoiRoof.Flat, "Корпус А"));
            b.Add(B(PoiRole.Lab, PoiStyle.Concrete, -34f, -22f, 90f, 30f, 12f, 2, 3.5f, PoiRoof.Flat, "Корпус Б"));
            b.Add(B(PoiRole.Dome, PoiStyle.Concrete, 36f, -18f, 0f, 22f, 22f, 1, 8f, PoiRoof.Flat, "Купол"));
            b.Add(B(PoiRole.Bunker, PoiStyle.Concrete, 0f, -40f, 0f, 14f, 10f, 1, 3.2f, PoiRoof.Flat, "Вход в подземный комплекс"));
            b.Add(B(PoiRole.Checkpoint, PoiStyle.Concrete, 8f, 44f, 0f, 9f, 6f, 1, 3.2f, PoiRoof.Flat, "КПП"));
            b.Add(B(PoiRole.Boiler, PoiStyle.Brick, -38f, 22f, 0f, 14f, 10f, 1, 6f, PoiRoof.Flat, "Котельная"));
            b.Add(B(PoiRole.Chimney, PoiStyle.Brick, -48f, 31f, 0f, 3.2f, 3.2f, 1, 28f, PoiRoof.Flat, "Труба"));
            b.Add(B(PoiRole.Garages, PoiStyle.Concrete, 40f, 24f, 90f, 30f, 8f, 1, 4f, PoiRoof.Flat, "Гаражи"));
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                    b.Add(B(PoiRole.Watchtower, PoiStyle.Concrete, sx * 56f, sz * 52f, sx * sz > 0 ? 45f : -45f, 3.6f, 3.6f, 1, 7f, PoiRoof.Flat, "Вышка"));
        }
        else
        {
            b.Add(B(PoiRole.Admin, PoiStyle.Brick, 0f, 10f, 0f, 36f, 12f, 2, 3.5f, PoiRoof.Flat, "Штаб", true));
            b.Add(B(PoiRole.Dormitory, PoiStyle.Silicate, -32f, -12f, 0f, 30f, 12f, 2, 3.2f, PoiRoof.Flat, "Казарма 1"));
            b.Add(B(PoiRole.Dormitory, PoiStyle.Silicate, 0f, -30f, 0f, 30f, 12f, 2, 3.2f, PoiRoof.Flat, "Казарма 2"));
            b.Add(B(PoiRole.Dormitory, PoiStyle.Silicate, 32f, -12f, 0f, 30f, 12f, 2, 3.2f, PoiRoof.Flat, "Казарма 3"));
            b.Add(B(PoiRole.Canteen, PoiStyle.Plaster, -34f, 26f, 0f, 20f, 12f, 1, 4f, PoiRoof.Gable, "Столовая"));
            b.Add(B(PoiRole.Bunker, PoiStyle.Concrete, 36f, 26f, 0f, 16f, 10f, 1, 3.2f, PoiRoof.Flat, "Командный бункер"));
            b.Add(B(PoiRole.Garages, PoiStyle.Brick, -40f, -50f, 0f, 40f, 9f, 1, 4f, PoiRoof.Flat, "Парк техники 1"));
            b.Add(B(PoiRole.Garages, PoiStyle.Brick, 34f, -52f, 0f, 30f, 9f, 1, 4f, PoiRoof.Flat, "Парк техники 2"));
            b.Add(B(PoiRole.Warehouse, PoiStyle.Industrial, 60f, 4f, 90f, 26f, 14f, 1, 7f, PoiRoof.Gable, "Склад"));
            b.Add(B(PoiRole.Checkpoint, PoiStyle.Brick, 8f, 56f, 0f, 8f, 5f, 1, 3.2f, PoiRoof.Flat, "КПП"));
            b.Add(B(PoiRole.WaterTower, PoiStyle.Concrete, -58f, 6f, 0f, 9f, 9f, 1, 18f, PoiRoof.Flat, "Водонапорная башня"));
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                    b.Add(B(PoiRole.Watchtower, PoiStyle.Concrete, sx * 66f, sz * 60f, sx * sz > 0 ? 45f : -45f, 3.6f, 3.6f, 1, 7f, PoiRoof.Flat, "Вышка"));
        }
        site.plan = plan;
    }

    static void Construct(Site site, int seed, Transform parent, int siteId)
    {
        Layout(site);
        var plan = site.plan;
        var siteRoot = new GameObject(site.name).transform;
        siteRoot.SetParent(parent, false);
        for (int bi = 0; bi < plan.buildings.Count; bi++)
        {
            var spec = plan.buildings[bi];
            float hi = float.MinValue, lo = float.MaxValue;
            foreach (var c in plan.Corners(spec, 0.6f))
            {
                float h = PoiSystem.Height(c);
                hi = Mathf.Max(hi, h); lo = Mathf.Min(lo, h);
            }
            Vector2 p = plan.World(spec.pos);
            float centre = PoiSystem.Height(p);
            hi = Mathf.Max(hi, centre); lo = Mathf.Min(lo, centre);
            float floor = hi + 0.05f;
            var b = PoiBuilding.Create(siteRoot, siteId, bi, spec, seed * 131 + bi * 7919, new Vector3(p.x, floor, p.y), plan.WorldYaw(spec.yaw), floor - lo + 0.6f);
            PoiSystem.Buildings.Add(b);
        }
        PlantForest(site, siteRoot, seed);
        PlaceEggs(site, siteRoot, seed);
    }

    // A dense conifer ring around the site with one lane towards the base; trunks are solid, the crowns one merged mesh.
    static void PlantForest(Site site, Transform parent, int seed)
    {
        var rng = new System.Random(seed ^ 0x51);
        var plan = site.plan;
        float inner = site.radius + 4f, outer = site.radius + 120f;
        var verts = new List<Vector3>(); var tris = new List<int>(); var cols = new List<Color32>();
        var go = new GameObject("Forest") { layer = MapLayers.Scenery };
        go.transform.SetParent(parent, false);
        int count = 0;
        for (int tries = 0; tries < 2600 && count < 900; tries++)
        {
            float a = (float)rng.NextDouble() * Mathf.PI * 2f;
            float r = Mathf.Sqrt(Mathf.Lerp(inner * inner, outer * outer, (float)rng.NextDouble()));
            Vector2 local = new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * r;
            if (local.y > 0f && Mathf.Abs(local.x) < 8f) continue;                      // the lane out (towards +Z)
            Vector2 w = plan.World(local);
            Vector3 pos = new Vector3(w.x, PoiSystem.Height(w), w.y);
            float scale = 0.8f + (float)rng.NextDouble() * 0.7f;
            AddTree(verts, tris, cols, pos, scale, rng);
            var cap = go.AddComponent<CapsuleCollider>();
            cap.center = go.transform.InverseTransformPoint(pos + Vector3.up * 2.5f);
            cap.radius = 0.45f * scale; cap.height = 5f;
            count++;
        }
        var mesh = new Mesh { name = "SecretForest", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        mesh.SetVertices(verts); mesh.SetColors(cols); mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals(); mesh.RecalculateBounds();
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        var mat = PoiMaterials.Get("Mat_Secret_Forest", Color.white, 0.05f);
        mr.sharedMaterial = mat;
    }

    static void AddTree(List<Vector3> v, List<int> t, List<Color32> c, Vector3 pos, float s, System.Random rng)
    {
        float g = 0.75f + (float)rng.NextDouble() * 0.25f;
        var trunk = new Color32(70, 48, 30, 255);
        var leaf = new Color32((byte)(18 * g), (byte)(66 * g), (byte)(30 * g), 255);
        Ring(v, t, c, pos, 0.4f * s, 0.25f * s, 0f, 3f * s, 5, trunk, false);
        for (int k = 0; k < 3; k++)
            Ring(v, t, c, pos, (3.4f - k * 0.9f) * s, 0f, (2.2f + k * 2.6f) * s, (5.4f + k * 2.6f) * s, 7, leaf, true);
    }

    // Faceted frustum / cone: base ring at y0, top at y1 (rt = 0 -> point).
    static void Ring(List<Vector3> v, List<int> t, List<Color32> c, Vector3 pos, float rb, float rt, float y0, float y1, int sides, Color32 col, bool cone)
    {
        if (cone) { rt = 0f; }
        for (int i = 0; i < sides; i++)
        {
            float a0 = i * Mathf.PI * 2f / sides, a1 = (i + 1) * Mathf.PI * 2f / sides;
            Vector3 b0 = pos + new Vector3(Mathf.Sin(a0) * rb, y0, Mathf.Cos(a0) * rb), b1 = pos + new Vector3(Mathf.Sin(a1) * rb, y0, Mathf.Cos(a1) * rb);
            Vector3 t0 = pos + new Vector3(Mathf.Sin(a0) * rt, y1, Mathf.Cos(a0) * rt), t1 = pos + new Vector3(Mathf.Sin(a1) * rt, y1, Mathf.Cos(a1) * rt);
            int n = v.Count;
            v.Add(b0); v.Add(b1); v.Add(t1); v.Add(t0);
            for (int k = 0; k < 4; k++) c.Add(col);
            t.Add(n); t.Add(n + 3); t.Add(n + 2); t.Add(n); t.Add(n + 2); t.Add(n + 1);
        }
    }

    static void PlaceEggs(Site site, Transform parent, int seed)
    {
        var rng = new System.Random(seed ^ 0x6e);
        var plan = site.plan;
        int ki = (int)site.kind;
        var placed = new List<(Vector2 p, float r)>();
        int id = 0;
        for (int kind = 3; kind >= 0; kind--)       // big ones first so they find room
        {
            int n = EggCounts[ki, kind];
            float r = SecretEgg.RadiusOf((SecretEgg.Kind)kind);
            for (int e = 0; e < n; e++)
            {
                for (int tries = 0; tries < 60; tries++)
                {
                    float a = (float)rng.NextDouble() * Mathf.PI * 2f;
                    float d = Mathf.Sqrt((float)rng.NextDouble()) * (site.radius + 18f);
                    Vector2 local = new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * d;
                    if (plan.InBuilding(local, r + 3.5f)) continue;
                    bool clash = false;
                    foreach (var q in placed) if (Vector2.Distance(q.p, local) < q.r + r + 2f) { clash = true; break; }
                    if (clash) continue;
                    placed.Add((local, r));
                    Vector2 w = plan.World(local);
                    var egg = SecretEgg.Create(parent, (SecretEgg.Kind)kind, new Vector3(w.x, PoiSystem.Height(w), w.y), id++, site, (float)rng.NextDouble() * 360f);
                    site.eggs.Add(egg);
                    break;
                }
            }
        }
        site.total = site.eggs.Count;
    }

    // ---------- rules ----------

    // Ants may not build near a closed secret site (any hill / expedition spot check passes through MapLayers.IsFreeGround).
    public static bool Blocks(Vector3 pos, float radius)
    {
        for (int i = 0; i < All.Count; i++)
        {
            var s = All[i];
            if (s.open) continue;
            float dx = pos.x - s.center.x, dz = pos.z - s.center.z;
            float r = s.radius + KeepOutExtra + radius;
            if (dx * dx + dz * dz < r * r) return true;
        }
        return false;
    }

    public static void OnEggPopped(SecretEgg egg)
    {
        var s = egg.Site;
        if (s == null) return;
        s.popped++;
        if (!s.open && s.popped * 2 >= s.total)
        {
            s.open = true;
            s.claimAt = Time.time + ClaimDelay;
            var gm = GameManager.Instance;
            if (gm != null && gm.ui != null) gm.ui.ShowToast(s.name + ": яйца вскрыты, муравьи идут занимать территорию");
        }
    }

    // Eggs in range of an explosion burst (shots and blasts, CommandCenter and ProjectileSystem).
    public static void Blast(Vector3 center, float radius, float damage)
    {
        for (int i = 0; i < All.Count; i++)
        {
            var s = All[i];
            float dx = center.x - s.center.x, dz = center.z - s.center.z;
            float reach = s.radius + 30f + radius;
            if (dx * dx + dz * dz > reach * reach) continue;
            for (int k = s.eggs.Count - 1; k >= 0; k--)
            {
                var e = s.eggs[k];
                if (e == null || e.Popped) continue;
                float d = Vector3.Distance(e.transform.position, center) - e.Radius;
                if (d < radius) e.Hurt(damage * (1f - Mathf.Clamp01(d / radius) * 0.5f));
            }
        }
    }

    void Update()
    {
        // Touch pops: a truck within an egg's radius + its own half-width.
        var trucks = TruckEntity.All;
        for (int i = 0; i < All.Count; i++)
        {
            var s = All[i];
            for (int t = 0; t < trucks.Count; t++)
            {
                var truck = trucks[t];
                if (truck == null || !truck.IsAlive) continue;
                Vector3 tp = truck.transform.position;
                float dx = tp.x - s.center.x, dz = tp.z - s.center.z;
                float reach = s.radius + 40f;
                if (dx * dx + dz * dz > reach * reach) continue;
                for (int k = s.eggs.Count - 1; k >= 0; k--)
                {
                    var e = s.eggs[k];
                    if (e == null || e.Popped) continue;
                    float ex = tp.x - e.transform.position.x, ez = tp.z - e.transform.position.z;
                    float r = e.Radius + 2.4f;
                    if (ex * ex + ez * ez < r * r) e.Pop();
                }
            }
            if (s.open && !s.claimed && s.claimAt > 0f && Time.time >= s.claimAt)
            {
                s.claimed = true;
                var hills = AnthillSystem.Instance;
                if (hills != null) hills.ClaimSecretSite(s.center, s.radius, 2);
            }
        }
    }

    // ---------- save ----------

    public static int[] CapturePopped()
    {
        var list = new List<int>();
        for (int si = 0; si < All.Count; si++)
            foreach (var e in All[si].eggs) if (e != null && e.Popped) list.Add(si * 1000 + e.Id);
        return list.ToArray();
    }

    // Restores the eggs (null = a new game: all back, sites closed).
    public static void ResetWorld(int[] popped)
    {
        var set = new HashSet<int>(popped ?? new int[0]);
        for (int si = 0; si < All.Count; si++)
        {
            var s = All[si];
            s.popped = 0; s.open = false; s.claimed = false; s.claimAt = -1f;
            foreach (var e in s.eggs)
            {
                if (e == null) continue;
                bool gone = set.Contains(si * 1000 + e.Id);
                e.Restore(gone);
                if (gone) s.popped++;
            }
            if (popped != null && s.popped * 2 >= s.total) { s.open = true; s.claimed = true; }
        }
    }
}
