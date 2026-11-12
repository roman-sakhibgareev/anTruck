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
        public readonly List<(Vector2 p, float r)> reserved = new List<(Vector2, float)>();   // hero pieces: clutter keeps off
        public readonly List<SecretWall> walls = new List<SecretWall>();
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
            if (!PickSpot(terrain, settings, seed, site.radius, taken, Anchors[k], out Vector3 spot)) continue;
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

    // User-approved positions (2026-11-09, MAP_POI.md): the nearest flat meadow within 350 m of each point is used.
    static readonly Vector2[] Anchors = { new Vector2(-2550f, -750f), new Vector2(2300f, 2700f) };

    static bool PickSpot(Terrain terrain, AnthillSettings settings, int seed, float radius, List<Vector2> taken, Vector2 anchor, out Vector3 spot)
    {
        spot = default;
        var rng = new System.Random(seed);
        Vector3 o = terrain.transform.position, size = terrain.terrainData.size;
        float margin = 260f;
        Vector2 baseXZ = new Vector2(settings.baseCenter.x, settings.baseCenter.z);
        float best = float.MaxValue;
        for (int i = 0; i < 500; i++)
        {
            // first try is the anchor itself, then random points in a disc of 350 m around it
            float ang = (float)rng.NextDouble() * Mathf.PI * 2f, rr = i == 0 ? 0f : 350f * Mathf.Sqrt((float)rng.NextDouble());
            float x = Mathf.Clamp(anchor.x + Mathf.Cos(ang) * rr, o.x + margin, o.x + size.x - margin);
            float z = Mathf.Clamp(anchor.y + Mathf.Sin(ang) * rr, o.z + margin, o.z + size.z - margin);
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
            score += rr * 0.02f;    // prefer spots close to the anchor
            var v = new Vector3(x, PoiSystem.Height(p), z);
            if (!MapLayers.IsFreeGround(terrain, v, radius * 0.5f)) continue;
            if (OnCrops(terrain, p, radius)) continue;
            if (score < best) { best = score; spot = v; }
        }
        if (best >= float.MaxValue) Debug.LogWarning($"[SecretSites] no spot found (taken {taken.Count}, base {baseXZ}, origin {o}, size {size})");
        return best < float.MaxValue;
    }

    // Wheat / sunflower fields (splat layers 3, 4) bury the eggs in tall stalks: keep the sites on meadow.
    static bool OnCrops(Terrain terrain, Vector2 p, float radius)
    {
        var data = terrain.terrainData;
        if (data.alphamapLayers <= 4) return false;
        for (int s = 0; s < 9; s++)
        {
            Vector2 q = p + new Vector2(((s % 3) - 1) * radius * 0.9f, ((s / 3) - 1) * radius * 0.9f);
            int x = Mathf.Clamp(Mathf.RoundToInt((q.x - terrain.transform.position.x) / data.size.x * (data.alphamapWidth - 1)), 0, data.alphamapWidth - 1);
            int z = Mathf.Clamp(Mathf.RoundToInt((q.y - terrain.transform.position.z) / data.size.z * (data.alphamapHeight - 1)), 0, data.alphamapHeight - 1);
            var a = data.GetAlphamaps(x, z, 1, 1);
            if (a[0, 0, 3] + a[0, 0, 4] > 0.1f) return true;
        }
        return false;
    }

    // ---------- buildings, forest, eggs ----------

    static PoiBuildingSpec B(PoiRole role, PoiStyle style, float x, float z, float yaw, float w, float d, int floors, float floorH, PoiRoof roof, string name, bool portico = false)
        => new PoiBuildingSpec { role = role, style = style, roof = roof, pos = new Vector2(x, z), yaw = yaw, width = w, depth = d, floors = floors, floorH = floorH, portico = portico, name = name };

    static void Layout(Site site)
    {
        var plan = new PoiPlan { site = new PoiSite { kind = PoiKind.Institute, center = new Vector2(site.center.x, site.center.z), dir = site.dir, radius = site.radius, seed = 1 }, half = Vector2.one * site.radius };
        plan.SetFrame();
        var b = plan.buildings;
        // Local frame: +z is the gate side, x = 0 the main road. Buildings are axis-aligned (yaw 0 / 90) in ordered rows that
        // face the road; the middle stays open so a truck can drive from the gate to the far end.
        if (site.kind == SecretKind.Lab)
        {
            // west row: laboratory blocks, boiler house at the front; east: dome, garages along the road
            b.Add(B(PoiRole.Lab, PoiStyle.Clinical, -30f, 12f, 0f, 36f, 14f, 3, 3.4f, PoiRoof.Flat, "Корпус А"));
            b.Add(B(PoiRole.Lab, PoiStyle.Clinical, -30f, -14f, 0f, 30f, 12f, 2, 3.5f, PoiRoof.Flat, "Корпус Б"));
            b.Add(B(PoiRole.Dome, PoiStyle.Concrete, 34f, -4f, 0f, 22f, 22f, 1, 8f, PoiRoof.Flat, "Купол"));
            b.Add(B(PoiRole.Bunker, PoiStyle.Concrete, 0f, -40f, 0f, 22f, 16f, 1, 3.2f, PoiRoof.Flat, "Вход в подземный комплекс"));
            b.Add(B(PoiRole.Checkpoint, PoiStyle.Concrete, 10f, 46f, 0f, 9f, 6f, 1, 3.2f, PoiRoof.Flat, "КПП"));
            b.Add(B(PoiRole.Boiler, PoiStyle.Brick, -40f, 36f, 0f, 14f, 10f, 1, 6f, PoiRoof.Flat, "Котельная"));
            b.Add(B(PoiRole.Chimney, PoiStyle.Brick, -52f, 36f, 0f, 3.2f, 3.2f, 1, 28f, PoiRoof.Flat, "Труба"));
            b.Add(B(PoiRole.Garages, PoiStyle.Concrete, 38f, 26f, 90f, 30f, 8f, 1, 4f, PoiRoof.Flat, "Гаражи"));
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                    b.Add(B(PoiRole.Watchtower, PoiStyle.Concrete, sx * 56f, sz * 52f, sx * sz > 0 ? 45f : -45f, 3.6f, 3.6f, 1, 7f, PoiRoof.Flat, "Вышка"));
        }
        else
        {
            // gate -> checkpoint -> parade ground; barracks in a row on the west, services on the east, HQ closing the road,
            // vehicle parks behind it, water tower in the east corner
            b.Add(B(PoiRole.Admin, PoiStyle.Military, 0f, -26f, 0f, 36f, 12f, 2, 3.5f, PoiRoof.Gable, "Штаб", true));
            b.Add(B(PoiRole.Dormitory, PoiStyle.Military, -52f, 34f, 90f, 30f, 12f, 2, 3.2f, PoiRoof.Gable, "Казарма 1"));
            b.Add(B(PoiRole.Dormitory, PoiStyle.Military, -52f, 0f, 90f, 30f, 12f, 2, 3.2f, PoiRoof.Gable, "Казарма 2"));
            b.Add(B(PoiRole.Dormitory, PoiStyle.Military, -52f, -34f, 90f, 30f, 12f, 2, 3.2f, PoiRoof.Gable, "Казарма 3"));
            b.Add(B(PoiRole.Canteen, PoiStyle.Military, 52f, 40f, 90f, 20f, 12f, 1, 4f, PoiRoof.Gable, "Столовая"));
            b.Add(B(PoiRole.Bunker, PoiStyle.Concrete, 52f, 12f, 90f, 16f, 10f, 1, 3.2f, PoiRoof.Flat, "Командный бункер"));
            b.Add(B(PoiRole.Warehouse, PoiStyle.Industrial, 54f, -22f, 90f, 26f, 14f, 1, 7f, PoiRoof.Gable, "Склад"));
            b.Add(B(PoiRole.Garages, PoiStyle.Military, -24f, -54f, 0f, 40f, 9f, 1, 4f, PoiRoof.Flat, "Парк техники 1"));
            b.Add(B(PoiRole.Garages, PoiStyle.Military, 24f, -54f, 0f, 30f, 9f, 1, 4f, PoiRoof.Flat, "Парк техники 2"));
            b.Add(B(PoiRole.Checkpoint, PoiStyle.Military, 10f, 57f, 0f, 8f, 5f, 1, 3.2f, PoiRoof.Flat, "КПП"));
            b.Add(B(PoiRole.WaterTower, PoiStyle.Concrete, 62f, 26f, 0f, 9f, 9f, 1, 18f, PoiRoof.Flat, "Водонапорная башня"));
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
            if (spec.name.StartsWith("Вход")) continue;      // replaced by the Blender entrance (Heroes)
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
        Heroes(site, siteRoot);
        Perimeter(site, siteRoot, seed);
        PlaceEggs(site, siteRoot, seed);
    }

    static Vector2 FenceHalf(SecretKind k) => k == SecretKind.Lab ? new Vector2(62f, 58f) : new Vector2(72f, 66f);

    static Vector3 Ground(Vector2 w) => new Vector3(w.x, PoiSystem.Height(w), w.y);

    // Local (site frame) point -> world, on the ground.
    static Vector3 GroundLocal(PoiPlan plan, Vector2 local) => Ground(plan.World(local));

    // The wood the site hides in. It must not look like "a ring of trees around a secret": it uses the same species mix as the map's
    // own woods (one mix per site), thins out slowly over ~190 m in noisy copses and glades, has no cleared lane (just a thinner
    // approach), and every tree is destructible like the map's trees (a truck can plough through).
    static readonly string[][] WoodMixes =
    {
        new[] { "Tree_Pine", "Tree_Spruce", "Tree_Spruce_Small", "Tree_Pine", "Tree_Birch_A", "Tree_Spruce" },                     // pine wood
        new[] { "Tree_Oak", "Tree_Birch_A", "Tree_Willow", "Tree_Birch_Small", "Tree_Oak", "Tree_Spruce", "Tree_Maple_Autumn" },    // mixed wood
    };

    static void PlantForest(Site site, Transform parent, int seed)
    {
        var rng = new System.Random(seed ^ 0x51);
        var plan = site.plan;
        Vector2 fh = FenceHalf(site.kind);
        float reach = Mathf.Max(fh.x, fh.y) + 190f;
        var go = new GameObject("Forest") { layer = MapLayers.Scenery };
        go.transform.SetParent(parent, false);
        var mix = WoodMixes[(int)site.kind % WoodMixes.Length];
        float ox = (float)rng.NextDouble() * 500f, oz = (float)rng.NextDouble() * 500f;
        int count = 0;
        for (int tries = 0; tries < 6000 && count < 800; tries++)
        {
            Vector2 local = new Vector2(((float)rng.NextDouble() * 2f - 1f) * reach, ((float)rng.NextDouble() * 2f - 1f) * reach);
            if (Mathf.Abs(local.x) < fh.x + 6f && Mathf.Abs(local.y) < fh.y + 6f) continue;      // keep the wall line clear
            float edge = Mathf.Max(Mathf.Abs(local.x) - fh.x, Mathf.Abs(local.y) - fh.y);
            float fade = Mathf.Lerp(1f, 0.04f, Mathf.Clamp01((edge - 6f) / 180f));
            float noise = Mathf.PerlinNoise(local.x * 0.022f + ox, local.y * 0.022f + oz);       // copses and glades
            float dens = fade * Mathf.Clamp01((noise - 0.25f) * 2.2f);
            if (local.y > 0f && Mathf.Abs(local.x) < 16f) dens *= 0.3f;                          // a thinner approach, not an empty lane
            if ((float)rng.NextDouble() > dens) continue;
            string name = mix[rng.Next(mix.Length)];
            float scale = 0.8f + (float)rng.NextDouble() * 0.8f;
            Vector3 pos = GroundLocal(plan, local);
            var tree = SecretKit.Spawn(name, go.transform, pos, (float)rng.NextDouble() * 360f, scale);
            if (tree == null) continue;
            var col = new GameObject("Col") { layer = MapLayers.Scenery };
            col.transform.SetParent(tree.transform, false);
            var cap = col.AddComponent<CapsuleCollider>();
            cap.center = new Vector3(0f, 2f / scale, 0f);
            cap.radius = 0.4f; cap.height = 4f / scale;
            site.walls.Add(SecretWall.Add(tree, 90f, DestructKind.Tree, new Vector3(0.7f * scale, 5f * scale, 0.7f * scale)));
            count++;
            if (rng.NextDouble() < 0.06)
            {
                Vector3 q = pos + new Vector3((float)rng.NextDouble() * 6f - 3f, 0f, (float)rng.NextDouble() * 6f - 3f);
                q.y = PoiSystem.Height(new Vector2(q.x, q.z));
                SecretKit.Spawn(rng.NextDouble() < 0.5 ? "Stump" : "Log_Pile_Fallen", go.transform, q, (float)rng.NextDouble() * 360f, 1.1f);
            }
        }
    }

    // A solid, tall wall run a -> b (local points): opaque panels with a post at every joint and a dark cap, barbed wire on top;
    // every panel is destructible.
    static void FenceRun(Site site, Transform parent, Material wall, Material cap, float height, float hp, Vector2 a, Vector2 b)
    {
        var plan = site.plan;
        float len = Vector2.Distance(a, b);
        if (len < 0.5f) return;
        Vector2 dir = (b - a) / len;
        int n = Mathf.Max(1, Mathf.CeilToInt(len / 4f));
        float step = len / n;
        for (int i = 0; i < n; i++)
        {
            Vector2 wa = plan.World(a + dir * (i * step)), wb = plan.World(a + dir * ((i + 1) * step));
            Vector2 d = wb - wa;
            float yaw = Mathf.Atan2(-d.y, d.x) * Mathf.Rad2Deg;
            Vector2 mid = (wa + wb) * 0.5f;
            Vector3 g = Ground(mid);
            // ground may fall away along the panel: sink the base a little
            float lo = Mathf.Min(PoiSystem.Height(wa), PoiSystem.Height(wb), g.y);
            float baseY = lo - 0.4f;
            var seg = GameObject.CreatePrimitive(PrimitiveType.Cube);
            seg.name = "Wall";
            seg.layer = MapLayers.Scenery;
            seg.transform.SetParent(parent, false);
            seg.transform.SetPositionAndRotation(new Vector3(g.x, baseY + (height + 0.4f) * 0.5f, g.z), Quaternion.Euler(0f, yaw, 0f));
            seg.transform.localScale = new Vector3(step, height + 0.4f, 0.45f);
            seg.GetComponent<MeshRenderer>().sharedMaterial = wall;
            site.walls.Add(SecretWall.Add(seg, hp));
            // post at the start of the panel + a cap strip on top
            var post = GameObject.CreatePrimitive(PrimitiveType.Cube);
            post.layer = MapLayers.Scenery;
            post.transform.SetParent(seg.transform, false);
            post.transform.localPosition = new Vector3(-0.5f, 0.02f, 0f);
            post.transform.localScale = new Vector3(0.7f / step, 1.02f, 1.7f);
            post.GetComponent<MeshRenderer>().sharedMaterial = cap;
            Object.Destroy(post.GetComponent<BoxCollider>());
            var top = GameObject.CreatePrimitive(PrimitiveType.Cube);
            top.layer = MapLayers.Scenery;
            top.transform.SetParent(seg.transform, false);
            top.transform.localPosition = new Vector3(0f, 0.5f + 0.1f / (height + 0.4f), 0f);
            top.transform.localScale = new Vector3(1f, 0.25f / (height + 0.4f), 1.5f);
            top.GetComponent<MeshRenderer>().sharedMaterial = cap;
            Object.Destroy(top.GetComponent<BoxCollider>());
            if (i % 2 == 0)
                SecretKit.Spawn("Barbed_Wire_Roll", parent, new Vector3(g.x, baseY + height + 0.65f, g.z), yaw, 0.7f);
        }
    }

    // A plain concrete block (gate pillar, lintel), destructible.
    static void Block(Site site, Transform parent, Vector2 local, float yawLocal, Vector3 size, float baseY, Material mat, float hp)
    {
        var plan = site.plan;
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = "Gate_Block";
        go.layer = MapLayers.Scenery;
        go.transform.SetParent(parent, false);
        Vector3 g = GroundLocal(plan, local);
        go.transform.SetPositionAndRotation(g + Vector3.up * (baseY + size.y * 0.5f), Quaternion.Euler(0f, plan.WorldYaw(yawLocal), 0f));
        go.transform.localScale = size;
        go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        site.walls.Add(SecretWall.Add(go, hp));
    }

    // Walls, open gate with pillars, checkpoint dressing, lamps and the clutter of a site.
    static void Perimeter(Site site, Transform parent, int seed)
    {
        var plan = site.plan;
        var rng = new System.Random(seed ^ 0x77);
        var root = new GameObject("Perimeter").transform;
        root.SetParent(parent, false);
        Vector2 h = FenceHalf(site.kind);
        bool lab = site.kind == SecretKind.Lab;
        var wallMat = PoiMaterials.Get(lab ? "Mat_SecretWall_Lab" : "Mat_SecretWall_Base", lab ? new Color(0.70f, 0.73f, 0.71f) : new Color(0.46f, 0.49f, 0.40f), 0.08f);
        var capMat = PoiMaterials.Get("Mat_SecretWall_Cap", new Color(0.25f, 0.25f, 0.24f), 0.1f);
        float height = lab ? 4.6f : 5.2f;          // a secret object: nobody sees over it
        float hp = lab ? 350f : 600f;
        const float gateHalf = 4.2f;
        float pil = gateHalf + 0.7f;               // pillar centre
        Vector2 c0 = new Vector2(-h.x, -h.y), c1 = new Vector2(h.x, -h.y), c2 = new Vector2(h.x, h.y), c3 = new Vector2(-h.x, h.y);
        FenceRun(site, root, wallMat, capMat, height, hp, c0, c1);
        FenceRun(site, root, wallMat, capMat, height, hp, c1, c2);
        FenceRun(site, root, wallMat, capMat, height, hp, c3, c0);
        FenceRun(site, root, wallMat, capMat, height, hp, c2, new Vector2(pil + 0.7f, h.y));        // front edge, right of the gate
        FenceRun(site, root, wallMat, capMat, height, hp, new Vector2(-pil - 0.7f, h.y), c3);       // front edge, left of the gate
        // the entrance stays OPEN: two heavy pillars with a lintel, the gate leaves swung back against the inside of the wall
        var concrete = PoiMaterials.Get("Mat_Poi_Concrete_Wall", new Color(0.60f, 0.60f, 0.57f), 0.08f);
        var dark = PoiMaterials.Get("Mat_Poi_Dark_Metal", new Color(0.20f, 0.19f, 0.18f), 0.2f);
        for (int s = -1; s <= 1; s += 2)
            Block(site, root, new Vector2(s * pil, h.y), 0f, new Vector3(1.4f, height + 1.2f, 1.6f), 0f, concrete, hp * 1.5f);
        Block(site, root, new Vector2(0f, h.y), 0f, new Vector3(pil * 2f + 1.4f, 0.9f, 1.6f), height + 1.4f, dark, hp);
        float leaf = Mathf.Min(1.9f, (height * 0.75f) / 2.39f);
        for (int s = -1; s <= 1; s += 2)
        {
            Vector2 lp = new Vector2(s * (gateHalf - 0.1f), h.y - 0.8f - 4.1f * leaf * 0.5f);
            var g = SecretKit.Spawn("Gate_Metal_Soviet", root, GroundLocal(plan, lp), plan.WorldYaw(90f), leaf);
            if (g != null) { SecretKit.AddBox(g); site.walls.Add(SecretWall.Add(g, 250f)); }
        }
        // checkpoint dressing: offset barriers and hedgehogs force a slalom outside the gate, sandbag nests inside
        Dress(site, root, "Hedgehog_Antitank", new Vector2(-6f, h.y + 11f), 20f, 1f, true);
        Dress(site, root, "Hedgehog_Antitank", new Vector2(6.5f, h.y + 13f), 70f, 1f, true);
        Dress(site, root, "Concrete_Barriers", new Vector2(-7f, h.y + 5f), 0f, 1f, true);
        Dress(site, root, "Concrete_Barriers", new Vector2(7f, h.y + 8f), 0f, 1f, true);
        Dress(site, root, "Sandbag_Nest", new Vector2(-9.5f, h.y - 4f), 180f, 1f, true);
        Dress(site, root, "Sandbag_Nest", new Vector2(9.5f, h.y - 4f), 180f, 1f, true);
        for (float z = h.y - 8f; z > -h.y + 10f; z -= 26f)
        {
            Dress(site, root, "Streetlamp_Soviet", new Vector2(-6f, z), 0f, 1f, false);
            Dress(site, root, "Streetlamp_Soviet", new Vector2(6f, z), 180f, 1f, false);
        }
        if (lab) LabYard(site, root); else BaseYard(site, root);
    }

    // Blender hero pieces (SX_Kit.fbx): the lab's underground-complex entrance and radar, the base's camo shelters and flag.
    static void Heroes(Site site, Transform parent)
    {
        var plan = site.plan;
        var root = new GameObject("Heroes").transform;
        root.SetParent(parent, false);
        if (site.kind == SecretKind.Lab)
        {
            var e = HeroAt(site, root, "SX_LabEntrance", new Vector2(0f, -40f), 0f, 11f);
            if (e != null)
            {
                // Blender (x, y, z) -> Unity (-x, z, -y)
                Col(e, new Vector3(0f, 2.6f, -0.5f), new Vector3(14f, 5.2f, 4f));       // portal block
                Col(e, new Vector3(0f, 1.5f, -5.5f), new Vector3(18f, 3f, 11f));         // earth berm
                Col(e, new Vector3(-9f, 1.5f, 4f), new Vector3(3.2f, 2.8f, 3f));         // guard booth
                Smashable(site, e, "SX_LabEntrance", 3f);
            }
            HeroAt(site, root, "SX_DishSite", new Vector2(-46f, -44f), 20f, 7f, true);
            Boardable(HeroAt(site, root, "Killdozer", new Vector2(26f, -44f), 0f, 9f, true), "Killdozer");   // the lab's hidden find: drivable
        }
        else
        {
            HeroAt(site, root, "SX_CamoShelter", new Vector2(-36f, -38f), 0f, 8f);
            HeroAt(site, root, "SX_CamoShelter", new Vector2(36f, -38f), 0f, 8f);
            HeroAt(site, root, "SX_Flagpole", new Vector2(-14f, -10f), 0f, 3f, true);
            Boardable(HeroAt(site, root, "BMP2", new Vector2(-36f, -38f), 0f, 8f, true), "BMP2");   // parked under the camo net: the base's hidden find, drivable
        }
    }

    // The parked model becomes a vehicle the player can board with E (SecretVehicles.cs).
    static void Boardable(GameObject model, string id)
    {
        if (model == null) return;
        var holder = new GameObject("Vehicle_" + id);
        holder.transform.SetParent(model.transform.parent, false);
        holder.transform.position = model.transform.position;
        model.transform.SetParent(holder.transform, true);
        var sv = holder.AddComponent<SecretVehicle>();
        sv.vehicleId = id;
        sv.model = model;
    }

    static GameObject HeroAt(Site site, Transform parent, string model, Vector2 local, float localYaw, float reserve, bool box = false)
    {
        var plan = site.plan;
        var go = SecretKit.Spawn(model, parent, GroundLocal(plan, local), plan.WorldYaw(localYaw));
        if (go == null) return null;
        site.reserved.Add((local, reserve));
        if (box) SecretKit.AddBox(go);
        // Everything but the drivable finds (Killdozer / BMP-2) can be shot or rammed to pieces.
        if (model != "Killdozer" && model != "BMP2") Smashable(site, go, model);
        return go;
    }

    // Makes a placed kit prop destructible (SecretWall): debris kind and toughness by what it is. Needs a collider (SecretKit.AddBox / Col).
    static void Smashable(Site site, GameObject go, string model, float hpScale = 1f)
    {
        if (go == null || go.GetComponentInChildren<BoxCollider>() == null) return;
        DestructKind kind = DestructKind.Prop;
        if (model.StartsWith("Fuel_Tank") || model.StartsWith("Gas_Cyl") || model.StartsWith("Jerry")) kind = DestructKind.Barrel;
        else if (model.StartsWith("Ammo_Crates") || model.StartsWith("Cable_Drum") || model.StartsWith("Pipe")) kind = DestructKind.Crate;
        else if (model.StartsWith("Van_") || model.StartsWith("Tractor") || model.StartsWith("Trailer")) kind = DestructKind.Vehicle;
        else if (model.StartsWith("Tent")) kind = DestructKind.Shed;
        else if (model.Contains("Mast") || model.StartsWith("SX_Flagpole")) kind = DestructKind.Pole;
        else if (model.StartsWith("Concrete") || model.StartsWith("Hedgehog") || model.StartsWith("Sandbag") || model.StartsWith("Transformer") || model.StartsWith("SX_")) kind = DestructKind.ConcreteWall;
        site.walls.Add(SecretWall.Add(go, MapDestructibles.Params(kind).hp * hpScale, kind));
    }

    static void Col(GameObject go, Vector3 center, Vector3 size)
    {
        var h = new GameObject("Col") { layer = MapLayers.Scenery };
        h.transform.SetParent(go.transform, false);
        var bc = h.AddComponent<BoxCollider>();
        bc.center = center; bc.size = size;
    }

    static void Dress(Site site, Transform parent, string model, Vector2 local, float localYaw, float scale, bool solid)
    {
        var plan = site.plan;
        var go = SecretKit.Spawn(model, parent, GroundLocal(plan, local), plan.WorldYaw(localYaw), scale);
        if (go == null) return;
        if (solid) SecretKit.AddBox(go);
        Smashable(site, go, model);
    }

    static readonly Dictionary<string, float> footprint = new Dictionary<string, float>();

    // Half the larger side of a kit model's footprint (m), cached.
    static float Footprint(string model, float scale)
    {
        if (!footprint.TryGetValue(model, out float r))
        {
            var sz = SecretKit.Size(model);
            r = Mathf.Max(sz.x, sz.z) * 0.5f;
            footprint[model] = r;
        }
        return r * scale;
    }

    // One prop at a chosen spot: skipped when it would sit in a building or on another prop; remembered so later props and eggs keep off.
    static bool Put(Site site, Transform parent, string model, float x, float z, float yaw, bool solid, float scale = 1f)
    {
        var l = new Vector2(x, z);
        if (SecretKit.Get(model) == null) return false;
        float r = Footprint(model, scale);
        if (site.plan.InBuilding(l, r * 0.8f + 1f)) return false;
        foreach (var q in site.reserved) if (Vector2.Distance(q.p, l) < (q.r + r) * 0.8f) return false;
        Dress(site, parent, model, l, yaw, scale, solid);
        site.reserved.Add((l, r));
        return true;
    }

    // A straight line of identical props, spaced by their size plus a gap.
    static void Row(Site site, Transform parent, string model, float x, float z, float dx, float dz, int count, float yaw, bool solid, float gap = 2f)
    {
        float step = Footprint(model, 1f) * 2f + gap;
        for (int i = 0; i < count; i++) Put(site, parent, model, x + dx * step * i, z + dz * step * i, yaw, solid);
    }

    // Lab yard: services behind the boiler house, vehicles at the garages, roadside barriers, sandbag posts at the entrance.
    static void LabYard(Site site, Transform root)
    {
        Row(site, root, "Fuel_Tank_Horizontal", -22f, 40f, 0f, 1f, 2, 90f, true);
        Row(site, root, "Pipe_Stack", -32f, 48f, 1f, 0f, 2, 0f, true);
        Row(site, root, "Gas_Cylinders", -48f, 26f, 1f, 0f, 2, 0f, true, 1f);
        Put(site, root, "Transformer_Substation", -54f, 0f, 90f, true);
        Put(site, root, "Radio_Mast", -54f, -32f, 0f, true);
        Row(site, root, "Cable_Drum", 50f, 8f, 0f, 1f, 3, 0f, true, 1f);
        Row(site, root, "Van_UAZ452_Bukhanka", 49f, 22f, 0f, 1f, 2, 90f, true);
        for (int i = 0; i < 2; i++)
        {
            Put(site, root, "Concrete_Barriers", -9f, 34f - i * 60f, 90f, true);
            Put(site, root, "Concrete_Barriers", 9f, 34f - i * 60f, 90f, true);
        }
        Put(site, root, "Sandbag_Nest", -13f, -33f, 0f, true);
        Put(site, root, "Sandbag_Nest", 13f, -33f, 0f, true);
        Put(site, root, "Stump", -56f, 20f, 0f, false, 1.2f);
        Put(site, root, "Stump", 55f, -30f, 0f, false, 1.2f);
    }

    // Base yard: tent camp west of the road, fuel depot and ammo store east, motor pool in front of the vehicle parks,
    // roadside barriers and sandbag posts guarding the HQ.
    static void BaseYard(Site site, Transform root)
    {
        for (int r = 0; r < 2; r++) Row(site, root, "Tent_Military", -40f, 26f + r * 14f, 1f, 0f, 3, 0f, true, 3f);
        Put(site, root, "Campfire_Logs", -30f, 20f, 0f, false);
        Row(site, root, "Fuel_Tank_Horizontal", 60f, -50f, 0f, 1f, 2, 90f, true);
        Put(site, root, "Trailer_Tank_Rusty", 48f, -52f, 90f, true);
        Row(site, root, "Jerrycans_Group", 66f, -38f, 0f, 1f, 3, 0f, true, 1f);
        Row(site, root, "Ammo_Crates_Stack", 43f, -12f, 0f, -1f, 4, 0f, true, 1f);
        Row(site, root, "Van_UAZ452_Bukhanka", 12f, -44f, 1f, 0f, 3, 0f, true);
        Put(site, root, "Tractor_Old", -14f, -44f, 0f, true);
        Put(site, root, "Radio_Mast", 28f, -22f, 0f, true);
        Put(site, root, "Transformer_Substation", -28f, -22f, 0f, true);
        for (int i = 0; i < 3; i++)
        {
            Put(site, root, "Concrete_Barriers", -10f, 40f - i * 26f, 90f, true);
            Put(site, root, "Concrete_Barriers", 10f, 40f - i * 26f, 90f, true);
        }
        Put(site, root, "Sandbag_Nest", -22f, -10f, 0f, true);
        Put(site, root, "Sandbag_Nest", 22f, -10f, 0f, true);
        Put(site, root, "Sandbag_Nest", 36f, 20f, 270f, true);
        Put(site, root, "Sandbag_Nest", -38f, 10f, 90f, true);
        Row(site, root, "Hedgehog_Antitank", -28f, 56f, 1f, 0f, 2, 0f, true, 4f);
        Row(site, root, "Hedgehog_Antitank", 22f, 56f, 1f, 0f, 3, 0f, true, 4f);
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
                    Vector2 fh = FenceHalf(site.kind);
                    Vector2 local = new Vector2(((float)rng.NextDouble() * 2f - 1f) * (fh.x - r - 3f), ((float)rng.NextDouble() * 2f - 1f) * (fh.y - r - 3f));
                    if (plan.InBuilding(local, r + 3.5f)) continue;
                    bool onProp = false;
                    foreach (var q in site.reserved) if (Vector2.Distance(q.p, local) < q.r + r + 1f) { onProp = true; break; }
                    if (onProp) continue;
                    if (Mathf.Abs(local.x) < 7f && local.y > fh.y - 24f) continue;               // keep the gate clear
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
        SecretEgg.BlastWild(center, radius, damage);
        for (int i = 0; i < All.Count; i++)
        {
            var s = All[i];
            float dx = center.x - s.center.x, dz = center.z - s.center.z;
            float reach = s.radius + 30f + radius;
            if (dx * dx + dz * dz > reach * reach) continue;
            foreach (var w in s.walls)
            {
                if (w == null || w.Broken) continue;
                float wd = Vector3.Distance(w.transform.position, center);
                if (wd < radius + 3f) w.Hurt(damage * (1f - Mathf.Clamp01(wd / (radius + 3f)) * 0.5f), (w.transform.position - center).normalized);
            }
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
                    Vector3 hp = truck.ClosestHullPoint(e.transform.position);   // nearest hull point, not the pivot
                    float ex = hp.x - e.transform.position.x, ez = hp.z - e.transform.position.z;
                    float r = e.Radius + 0.8f;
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
            foreach (var w in s.walls) if (w != null) w.Restore();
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
