using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// Ground foliage over the whole map as terrain details (drawn by the terrain itself near the camera, GPU instanced):
// meadow tufts in green / lush / dry zones, flower patches, pebbles, wheat on wheat fields, sunflowers on sunflower
// fields, sparse dry grass on dirt. Built at scene start from the splat map via Surfaces (no scene rebuild needed);
// never on roads or the base yard. Docs/Design/FOLIAGE.md.
// Low-end rules: opaque low-poly meshes (no alpha cards), no shadow casting, ONE shared material with a point-sampled
// palette texture (colours come from mesh UVs), so extra plant kinds add few state changes. Draw distance/density are
// the "Трава" graphics option (GraphicsApplier).
// Not destructible: trucks and ammo pass through; only explosions clear it (Clear, called from shell bursts and
// exploding ants) and it does not regrow. Nothing is saved: a reloaded game has all of it back. Prototypes are prefab
// assets baked onto the terrain by Build Scene (Editor/FoliageBaker): a player cannot draw runtime-made mesh
// prototypes. Only the density layers are computed here; they are wiped again on exit (Play Mode edits of the
// TerrainData persist in the Editor).
public class MapGrass : MonoBehaviour
{
    static MapGrass instance;
    Terrain terrain;
    int res;
    Material material;
    bool baked;   // prototypes are FoliageBaker prefab assets (not runtime objects)

    // Palette slots (one texel each in a 16x1 point-sampled texture).
    const int GrassBase = 0, GrassMid = 1, GrassTip = 2, LushBase = 3, LushTip = 4, DryBase = 5, DryTip = 6,
        Stone = 7, StoneLight = 8, WheatStalk = 9, WheatEar = 10, Leaf = 11, Petal = 12, SeedHead = 13, White = 14, Blue = 15;
    static readonly Color[] Palette =
    {
        new Color(0.10f, 0.24f, 0.06f), new Color(0.17f, 0.40f, 0.10f), new Color(0.33f, 0.55f, 0.16f),
        new Color(0.06f, 0.20f, 0.07f), new Color(0.14f, 0.38f, 0.12f),
        new Color(0.42f, 0.38f, 0.18f), new Color(0.66f, 0.60f, 0.32f),
        new Color(0.34f, 0.31f, 0.27f), new Color(0.45f, 0.42f, 0.37f),
        new Color(0.62f, 0.52f, 0.22f), new Color(0.86f, 0.70f, 0.30f),
        new Color(0.20f, 0.36f, 0.10f), new Color(0.95f, 0.75f, 0.10f), new Color(0.25f, 0.15f, 0.06f),
        new Color(0.92f, 0.92f, 0.85f), new Color(0.30f, 0.40f, 0.85f),
    };

    // Prototype indices (detail layers).
    public const int PGreen = 0, PLush = 1, PDry = 2, PFlowers = 3, PPebble = 4, PWheat = 5, PSunflower = 6, PShrub = 7, PDryBush = 8, ProtoCount = 9;

    // Per prototype: min/max width, min/max height scale.
    public static readonly Vector4[] SizeRange =
    {
        new Vector4(0.8f, 1.5f, 0.7f, 1.3f),     // green
        new Vector4(0.9f, 1.6f, 0.8f, 1.4f),     // lush
        new Vector4(0.8f, 1.4f, 0.8f, 1.4f),     // dry
        new Vector4(0.8f, 1.3f, 0.8f, 1.2f),     // flowers
        new Vector4(0.5f, 1.4f, 0.5f, 1.2f),     // pebble
        new Vector4(0.9f, 1.2f, 0.9f, 1.15f),    // wheat
        new Vector4(0.9f, 1.15f, 0.85f, 1.1f),   // sunflower
        new Vector4(1.2f, 2.0f, 1.2f, 1.9f),     // shrub: hedge height ~1.2-2 m
        new Vector4(1.0f, 1.6f, 0.9f, 1.5f),     // dry bush
    };

    // Plant meshes in prototype order (also drawn by the main-menu diorama, MenuBackdrop.Foliage).
    public static Mesh[] BuildMeshes() => new[]
    {
        MakeTuft(7, 0.55f, 1.3f, 0.06f, 1, GrassBase, GrassMid, GrassTip),
        MakeTuft(9, 0.8f, 1.6f, 0.07f, 4, LushBase, LushTip, GrassMid),
        MakeTuft(6, 0.9f, 1.8f, 0.045f, 2, DryBase, DryTip, DryTip),
        MakeFlowers(5), MakePebble(3), MakeWheat(6), MakeSunflowers(7), MakeShrub(8), MakeDryBush(9),
    };

    public static Material BuildMaterial() => MakeMaterial();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if (instance != null) return;
        var go = new GameObject("MapGrass");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<MapGrass>();
    }

    IEnumerator Start()
    {
        // The scene may load after this object (menu -> game): wait for a terrain.
        while (terrain == null)
        {
            terrain = FindAnyObjectByType<Terrain>();
            if (terrain == null) yield return new WaitForSeconds(1f);
        }
        var data = terrain.terrainData;
        // Build Scene bakes the plants as prefab assets onto the terrain (FoliageBaker): the only kind a player build
        // can draw. Without them (scene not rebuilt yet) runtime GameObject prototypes are made: Editor only, a
        // player logs "only implemented in editor" for each and draws nothing.
        baked = data.detailPrototypes != null && data.detailPrototypes.Length == ProtoCount && !HasStalePrototypes(data);
        if (!baked && !Application.isEditor)
            Debug.LogWarning("[MapGrass] terrain has no baked foliage prototypes (run Build Scene before building): no grass.");
        yield return Surfaces.Build(terrain);
        while (!Surfaces.Ready) yield return null;

        res = data.alphamapWidth;
        // Layer values below are instance counts per cell (max 16). Unity 6 terrains default to Coverage mode
        // (0..255 coverage), which turned small counts into ~1% of the grass.
        data.SetDetailScatterMode(DetailScatterMode.InstanceCountMode);
        data.SetDetailResolution(res, 16);

        if (!baked)
        {
            material = MakeMaterial();
            var meshes = BuildMeshes();
            var protos = new DetailPrototype[ProtoCount];
            for (int k = 0; k < ProtoCount; k++) protos[k] = MeshPrototype(meshes[k], k);
            data.detailPrototypes = protos;
        }

        // The layers are computed on a worker thread (~1.5 s of Perlin noise on a fast CPU: on the main thread it
        // dropped the first seconds to ~10 fps); the main thread only hands them to the terrain, one layer per frame.
        // Two slices in flight: the worker fills the next slice while the current one is being applied.
        var rng = new System.Random(5);
        const int slice = 128;
        Vector3 origin = terrain.transform.position, size = data.size;
        // Snapshot Unity objects on the main thread; density slices run on a worker.
        // The old +/-100 m exclusion left a broad bald strip outside the 128 m base.
        var defense = BaseDefense.Instance;
        Matrix4x4 worldToBase = defense != null ? defense.transform.worldToLocalMatrix : Matrix4x4.identity;
        Vector2 baseHalf = defense != null ? new Vector2(defense.OuterHalfX, defense.OuterHalfZ) : Vector2.zero;
        int[][,] Compute(int z0)
        {
            int rows = Mathf.Min(slice, res - z0);
            var L = new int[ProtoCount][,];
            for (int k = 0; k < ProtoCount; k++) L[k] = new int[rows, res];
            for (int z = 0; z < rows; z++)
            for (int x = 0; x < res; x++)
            {
                var w = new Vector3(origin.x + x / (float)(res - 1) * size.x, 0f, origin.z + (z0 + z) / (float)(res - 1) * size.z);
                Vector3 local = worldToBase.MultiplyPoint3x4(w);
                if (Mathf.Abs(local.x) < baseHalf.x && Mathf.Abs(local.z) < baseHalf.y) continue;
                Fill(L, z, x, Surfaces.RawLayer(x, z0 + z), w, rng);
                Bushes(L, z, x, z0 + z, w, rng);
            }
            return L;
        }
        var next = System.Threading.Tasks.Task.Run(() => Compute(0));
        for (int z0 = 0; z0 < res; z0 += slice)
        {
            while (!next.IsCompleted) yield return null;
            if (next.IsFaulted) { Debug.LogException(next.Exception); yield break; }
            var layers = next.Result;
            int nz = z0 + slice;
            if (nz < res) next = System.Threading.Tasks.Task.Run(() => Compute(nz));
            for (int k = 0; k < ProtoCount; k++)
            {
                if (this == null || terrain == null) yield break;
                data.SetDetailLayer(0, z0, k, layers[k]);
                yield return null;
            }
        }
    }

    // ---------- Per frame: shader globals and the truck's lane through crops ----------

    static readonly int FadeId = Shader.PropertyToID("_FoliageFade");
    static readonly int WindId = Shader.PropertyToID("_FoliageWind");
    // Wind: sway in metres at 1 m height, speed, extra strength of the slow gust waves.
    public static Vector3 Wind = new Vector3(0.05f, 1.6f, 0.06f);

    Vector3 lastFlat;
    bool haveLastFlat;
    float nextFlat;

    void Update()
    {
        if (terrain == null) return;
        // Plants shrink away over the last ~40% of the detail distance (the terrain cut itself is then invisible).
        float dist = terrain.detailObjectDistance;
        Shader.SetGlobalVector(FadeId, new Vector4(dist * 0.6f, dist * 0.97f, 0f, 0f));
        Shader.SetGlobalVector(WindId, Wind);

        if (res == 0 || Time.time < nextFlat) return;
        nextFlat = Time.time + 0.15f;
        var game = GameManager.Instance;
        var truck = game != null ? game.LocalTruck : null;
        if (truck == null) { haveLastFlat = false; return; }
        Vector3 p = truck.transform.position;
        float ground = terrain.SampleHeight(p) + terrain.transform.position.y;
        // Airborne, on the test polygon (y = 600) or teleported: no lane.
        if (p.y - ground > 3f) { haveLastFlat = false; return; }
        if (!haveLastFlat || (p - lastFlat).sqrMagnitude > 900f) { lastFlat = p; haveLastFlat = true; return; }
        if ((p - lastFlat).sqrMagnitude < 9f) return;   // ~one cell per step, so meadow cells are not halved over and over
        Flatten(lastFlat, p, 1.6f);
        lastFlat = p;
    }

    // The truck's lane: crops and flowers are crushed, meadow grass is halved per pass (so it thins, not goes bald).
    // Pebbles stay. Not saved, like explosion clearing.
    void Flatten(Vector3 a, Vector3 b, float halfWidth)
    {
        var data = terrain.terrainData;
        if (data.detailPrototypes == null || data.detailPrototypes.Length != ProtoCount) return;
        float cell = data.size.x / (res - 1);
        Vector3 o = terrain.transform.position;
        Vector2 a2 = new Vector2(a.x - o.x, a.z - o.z) / cell, b2 = new Vector2(b.x - o.x, b.z - o.z) / cell;
        float hw = halfWidth / cell;
        int x0 = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(a2.x, b2.x) - hw), 0, res - 1), x1 = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(a2.x, b2.x) + hw), 0, res - 1);
        int z0 = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(a2.y, b2.y) - hw), 0, res - 1), z1 = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(a2.y, b2.y) + hw), 0, res - 1);
        int w = x1 - x0 + 1, h = z1 - z0 + 1;
        if (w <= 0 || h <= 0) return;
        Vector2 ab = b2 - a2;
        float len2 = Mathf.Max(ab.sqrMagnitude, 1e-4f);
        var hit = new bool[h, w];
        bool any = false;
        for (int z = 0; z < h; z++)
        for (int x = 0; x < w; x++)
        {
            var c = new Vector2(x0 + x, z0 + z);
            float t = Mathf.Clamp01(Vector2.Dot(c - a2, ab) / len2);
            if ((a2 + ab * t - c).sqrMagnitude <= hw * hw) { hit[z, x] = true; any = true; }
        }
        if (!any) return;
        for (int k = 0; k < ProtoCount; k++)
        {
            if (k == PPebble) continue;
            bool crush = k == PWheat || k == PSunflower || k == PFlowers || k == PShrub || k == PDryBush;
            var layer = data.GetDetailLayer(x0, z0, w, h, k);
            bool changed = false;
            for (int z = 0; z < h; z++)
            for (int x = 0; x < w; x++)
            {
                if (!hit[z, x] || layer[z, x] == 0) continue;
                layer[z, x] = crush ? 0 : layer[z, x] / 2;
                changed = true;
            }
            if (changed) data.SetDetailLayer(x0, z0, k, layer);
        }
    }

    // What grows in one detail cell (~3.1 m). raw = splat layer: 0 Ground, 1 Dirt, 2 Road, 3 Wheat, 4 Sunflower.
    static void Fill(int[][,] L, int z, int x, int raw, Vector3 w, System.Random rng)
    {
        switch (raw)
        {
            case 0:
            {
                float patch = Mathf.PerlinNoise(w.x * 0.02f + 3f, w.z * 0.02f + 9f);
                float wet = Mathf.PerlinNoise(w.x * 0.007f + 41f, w.z * 0.007f + 17f);    // big damp meadows: darker, taller
                float dry = Mathf.PerlinNoise(w.x * 0.015f + 77f, w.z * 0.015f + 5f);     // dry steppe patches
                // Lush patches are thick, the rest still carries a thin scatter so the ground is never bare.
                int tufts = patch > 0.4f ? (int)(1 + patch * 3f) + (rng.NextDouble() < 0.3 ? 1 : 0)
                                         : (rng.NextDouble() < 0.25 + patch * 0.5 ? 1 : 0);
                if (dry > 0.66f) tufts /= 2;
                if (wet > 0.58f) L[PLush][z, x] = tufts + (rng.NextDouble() < 0.5 ? 1 : 0);
                else L[PGreen][z, x] = tufts;
                if (dry > 0.55f && rng.NextDouble() < 0.25 + (dry - 0.55f) * 2.5f) L[PDry][z, x] = 1 + (dry > 0.7f && rng.NextDouble() < 0.5 ? 1 : 0);
                float flowers = Mathf.PerlinNoise(w.x * 0.035f + 131f, w.z * 0.035f + 57f);
                if (flowers > 0.66f && dry < 0.6f && rng.NextDouble() < (flowers - 0.66f) * 3f) L[PFlowers][z, x] = 1 + (rng.NextDouble() < 0.3 ? 1 : 0);
                Pebbles(L, z, x, w, rng);
                break;
            }
            case 1:
                if (rng.NextDouble() < 0.12) L[PDry][z, x] = 1;
                Pebbles(L, z, x, w, rng);
                break;
            case 3:
            {
                // Dense crop with a few thin spots, so the field reads as one golden mass.
                float thin = Mathf.PerlinNoise(w.x * 0.05f + 7f, w.z * 0.05f + 3f);
                L[PWheat][z, x] = (thin < 0.25f ? 2 : 4) + (rng.NextDouble() < 0.5 ? 1 : 0);
                break;
            }
            case 4:
                L[PSunflower][z, x] = 3 + (rng.NextDouble() < 0.4 ? 1 : 0);
                break;
        }
    }

    // Shrubs (decor only: no collider, the truck crushes them like crops; the baked destructible bushes are separate).
    // Hedgerows along field borders, a few by the roads, scrub patches in meadows, dry bushes in dry zones and on dirt.
    // zAbs = absolute detail row (neighbour lookups); z = row inside the current slice.
    void Bushes(int[][,] L, int z, int x, int zAbs, Vector3 w, System.Random rng)
    {
        int raw = Surfaces.RawLayer(x, zAbs);
        if (raw != 0 && raw != 1) return;
        bool fieldEdge = false, roadEdge = false;
        for (int d = 0; d < 4; d++)
        {
            int nx = Mathf.Clamp(x + (d == 0 ? 1 : d == 1 ? -1 : 0), 0, res - 1);
            int nz = Mathf.Clamp(zAbs + (d == 2 ? 1 : d == 3 ? -1 : 0), 0, res - 1);
            int n = Surfaces.RawLayer(nx, nz);
            if (n == 3 || n == 4) fieldEdge = true;
            else if (n == 2) roadEdge = true;
        }
        float dry = Mathf.PerlinNoise(w.x * 0.015f + 77f, w.z * 0.015f + 5f);
        float scrub = Mathf.PerlinNoise(w.x * 0.011f + 211f, w.z * 0.011f + 97f);
        float gap = Mathf.PerlinNoise(w.x * 0.06f + 19f, w.z * 0.06f + 43f);   // hedges have gaps
        int bush = dry > 0.62f || raw == 1 ? PDryBush : PShrub;
        int n0 = 0;
        if (fieldEdge && gap > 0.35f) n0 = 2 + (rng.NextDouble() < 0.5 ? 1 : 0);
        else if (roadEdge && rng.NextDouble() < 0.12) n0 = 1;
        else if (scrub > 0.68f && rng.NextDouble() < (scrub - 0.68f) * 1.6f) n0 = 1;
        else if (raw == 1 && rng.NextDouble() < 0.03) n0 = 1;
        if (n0 > 0) L[bush][z, x] = n0;
    }

    static void Pebbles(int[][,] L, int z, int x, Vector3 w, System.Random rng)
    {
        float rocky = Mathf.PerlinNoise(w.x * 0.012f + 13f, w.z * 0.012f + 61f);
        if (rng.NextDouble() < 0.03 + rocky * 0.08) L[PPebble][z, x] = 1 + (rng.NextDouble() < 0.25 ? 1 : 0);
    }

    static Material MakeMaterial()
    {
        var tex = new Texture2D(Palette.Length, 1, TextureFormat.RGBA32, false)
        { name = "FoliagePalette", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
        tex.SetPixels(Palette);
        tex.Apply(false, true);
        // Own shader (distance fade + wind, Resources/Shaders/Foliage.shader); URP Lit as a fallback.
        var shader = Resources.Load<Shader>("Shaders/Foliage");
        if (shader == null || !shader.isSupported) shader = Shader.Find("Universal Render Pipeline/Lit");
        var mat = new Material(shader) { name = "Foliage", enableInstancing = true };
        mat.SetTexture("_BaseMap", tex);
        mat.SetColor("_BaseColor", Color.white);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.05f);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);
        if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 0f);   // blades and petals are single sided
        return mat;
    }

    // A detail prototype drawn as a real mesh with the shared foliage material. The source object only carries
    // mesh + material, so it is kept inactive.
    DetailPrototype MeshPrototype(Mesh mesh, int k)
    {
        var go = new GameObject("DetailMesh_" + mesh.name);
        go.transform.SetParent(transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = material;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;   // thousands of tufts in the shadow pass cost a lot for little look
        mr.receiveShadows = true;
        go.SetActive(false);
        return Prototype(go, k);
    }

    // Detail prototype k drawn from 'source' (a mesh + foliage material object: a baked prefab or a runtime object).
    public static DetailPrototype Prototype(GameObject source, int k)
    {
        var s = SizeRange[k];
        return new DetailPrototype
        {
            prototype = source,
            usePrototypeMesh = true,
            renderMode = DetailRenderMode.VertexLit,
            minWidth = s.x, maxWidth = s.y, minHeight = s.z, maxHeight = s.w,
            noiseSpread = 12f,
            healthyColor = Color.white,
            dryColor = new Color(0.9f, 0.85f, 0.7f),
            useInstancing = true,
        };
    }

    static bool HasStalePrototypes(TerrainData data)
    {
        foreach (var p in data.detailPrototypes)
            if (p.usePrototypeMesh ? p.prototype == null : p.prototypeTexture == null) return true;
        return false;
    }

    // ---------- Meshes. Every face has its own vertices with one palette colour (flat PS1 colour bands). ----------

    class Builder
    {
        readonly List<Vector3> v = new List<Vector3>();
        readonly List<Vector3> n = new List<Vector3>();
        readonly List<Vector2> uv = new List<Vector2>();
        readonly List<int> t = new List<int>();

        static Vector2 Uv(int col) => new Vector2((col + 0.5f) / Palette.Length, 0.5f);

        public void Tri(Vector3 a, Vector3 b, Vector3 c, int col, Vector3? normal = null)
        {
            Vector3 nn = normal ?? Vector3.up;
            int i = v.Count;
            v.Add(a); v.Add(b); v.Add(c);
            n.Add(nn); n.Add(nn); n.Add(nn);
            var u = Uv(col); uv.Add(u); uv.Add(u); uv.Add(u);
            t.Add(i); t.Add(i + 1); t.Add(i + 2);
        }

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, int col, Vector3? normal = null)
        {
            Tri(a, c, b, col, normal);
            Tri(b, c, d, col, normal);
        }

        // A tapered blade: lower quad in 'low', middle band in 'mid', tip triangle in 'tip'. Normals point up so the
        // grass is lit like the ground under it (no dark back faces).
        public void Blade(Vector3 root, float yaw, float h, float width, float lean, int low, int mid, int tip)
        {
            Vector3 side = new Vector3(Mathf.Cos(yaw), 0f, Mathf.Sin(yaw));
            Vector3 away = new Vector3(-side.z, 0f, side.x);
            Vector3 m1 = root + away * (lean * 0.15f) + Vector3.up * (h * 0.35f);
            Vector3 m2 = root + away * (lean * 0.45f) + Vector3.up * (h * 0.7f);
            Vector3 top = root + away * lean + Vector3.up * h;
            Quad(root - side * width, root + side * width, m1 - side * width * 0.8f, m1 + side * width * 0.8f, low);
            Quad(m1 - side * width * 0.8f, m1 + side * width * 0.8f, m2 - side * width * 0.5f, m2 + side * width * 0.5f, mid);
            Tri(m2 - side * width * 0.5f, m2 + side * width * 0.5f, top, tip);
        }

        public Mesh Build(string name)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(v);
            mesh.SetNormals(n);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    static float R(System.Random rng, float a, float b) => a + (float)rng.NextDouble() * (b - a);

    // A clump of tapered blades fanning out from the ground, each leaning its own way.
    static Mesh MakeTuft(int blades, float minH, float maxH, float width, int seed, int low, int mid, int tip)
    {
        var rng = new System.Random(seed);
        var b = new Builder();
        for (int i = 0; i < blades; i++)
        {
            float yaw = R(rng, 0f, Mathf.PI * 2f);
            Vector3 root = new Vector3(Mathf.Cos(yaw + 1.3f), 0f, Mathf.Sin(yaw + 1.3f)) * R(rng, 0f, 0.16f);
            b.Blade(root, yaw, R(rng, minH, maxH), width, R(rng, 0.15f, 0.5f), low, mid, tip);
        }
        return b.Build("GrassTuft" + seed);
    }

    // Short grass with chamomile (white) and cornflower (blue) heads on thin stems.
    static Mesh MakeFlowers(int seed)
    {
        var rng = new System.Random(seed);
        var b = new Builder();
        for (int i = 0; i < 5; i++)
            b.Blade(new Vector3(R(rng, -0.2f, 0.2f), 0f, R(rng, -0.2f, 0.2f)), R(rng, 0f, 6.3f), R(rng, 0.35f, 0.6f), 0.05f, R(rng, 0.1f, 0.3f), GrassBase, GrassMid, GrassTip);
        for (int i = 0; i < 6; i++)
        {
            Vector3 root = new Vector3(R(rng, -0.35f, 0.35f), 0f, R(rng, -0.35f, 0.35f));
            float h = R(rng, 0.45f, 0.75f);
            b.Blade(root, R(rng, 0f, 6.3f), h, 0.015f, R(rng, 0.02f, 0.08f), Leaf, Leaf, Leaf);
            Vector3 top = root + Vector3.up * h;
            float s = 0.07f;
            int col = i % 3 == 2 ? Blue : White;
            b.Quad(top + new Vector3(-s, 0f, -s), top + new Vector3(s, 0f, -s), top + new Vector3(-s, 0.01f, s), top + new Vector3(s, 0.01f, s), col);
            if (col == White) b.Quad(top + new Vector3(-s * 0.4f, 0.015f, -s * 0.4f), top + new Vector3(s * 0.4f, 0.015f, -s * 0.4f),
                                    top + new Vector3(-s * 0.4f, 0.02f, s * 0.4f), top + new Vector3(s * 0.4f, 0.02f, s * 0.4f), Petal);
        }
        return b.Build("Flowers" + seed);
    }

    // A clump of ripe wheat: straight thin stalks with a crossed diamond ear on top.
    static Mesh MakeWheat(int seed)
    {
        var rng = new System.Random(seed);
        var b = new Builder();
        for (int i = 0; i < 11; i++)   // wheat is the heaviest foliage per cell: keep the clump lean
        {
            float a = R(rng, 0f, 6.3f);
            Vector3 root = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * Mathf.Sqrt(R(rng, 0f, 1f)) * 0.5f;
            float h = R(rng, 0.85f, 1.15f);
            float yaw = R(rng, 0f, 6.3f);
            Vector3 lean = new Vector3(R(rng, -0.08f, 0.08f), 0f, R(rng, -0.08f, 0.08f));
            Vector3 side = new Vector3(Mathf.Cos(yaw), 0f, Mathf.Sin(yaw)) * 0.02f;
            Vector3 top = root + lean + Vector3.up * h;
            b.Quad(root - side, root + side, top - side, top + side, WheatStalk);
            // Ear: two crossed diamonds.
            Vector3 up = (top - root).normalized;
            Vector3 e0 = top, e1 = top + up * 0.1f, e2 = top + up * 0.22f;
            Vector3 s1 = side * 3f, s2 = new Vector3(-side.z, 0f, side.x) * 3f;
            b.Quad(e0, e1 - s1, e1 + s1, e2, WheatEar);
            b.Quad(e0, e1 - s2, e1 + s2, e2, WheatEar);
        }
        return b.Build("Wheat" + seed);
    }

    // Three sunflowers: stalk, two leaves, a head (seed disc + petal ring), all heads facing the same way.
    static Mesh MakeSunflowers(int seed)
    {
        var rng = new System.Random(seed);
        var b = new Builder();
        Vector3 face = new Vector3(0f, 0.35f, 1f).normalized;   // heads turned to one side and a bit up
        Vector3 fr = Vector3.Cross(Vector3.up, face).normalized;
        Vector3 fu = Vector3.Cross(face, fr).normalized;
        for (int p = 0; p < 3; p++)
        {
            Vector3 root = new Vector3(R(rng, -0.6f, 0.6f), 0f, R(rng, -0.6f, 0.6f));
            float h = R(rng, 1.45f, 1.9f);
            Vector3 top = root + Vector3.up * h;
            b.Quad(root - fr * 0.035f, root + fr * 0.035f, top - fr * 0.03f, top + fr * 0.03f, Leaf);
            // Big leaves (seen from the high camera they are what makes the field read as green plants, not floating heads).
            for (int l = 0; l < 3; l++)
            {
                float y = h * (0.35f + l * 0.18f);
                float a = l * 2.1f + R(rng, -0.4f, 0.4f);
                Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Vector3 baseP = root + Vector3.up * y;
                Vector3 perp = new Vector3(-dir.z, 0f, dir.x);
                b.Quad(baseP, baseP + dir * 0.28f - perp * 0.17f + Vector3.up * 0.06f, baseP + dir * 0.28f + perp * 0.17f + Vector3.up * 0.06f,
                       baseP + dir * 0.55f - Vector3.up * 0.08f, LushTip);
            }
            // Head: hexagonal seed disc and a ring of petals around it.
            Vector3 c = top + face * 0.06f;
            const int k = 6;
            for (int i = 0; i < k; i++)
            {
                float a0 = i * Mathf.PI * 2f / k, a1 = (i + 1) * Mathf.PI * 2f / k;
                Vector3 d0 = fr * Mathf.Cos(a0) + fu * Mathf.Sin(a0), d1 = fr * Mathf.Cos(a1) + fu * Mathf.Sin(a1);
                b.Tri(c, c + d0 * 0.13f, c + d1 * 0.13f, SeedHead, face);
                b.Quad(c + d0 * 0.13f, c + d1 * 0.13f, c + d0 * 0.26f - face * 0.02f, c + d1 * 0.26f - face * 0.02f, Petal, face);
            }
        }
        return b.Build("Sunflowers" + seed);
    }

    // One leaf puff: a jittered octahedron (8 faces), lighter on top, darker underneath; normals bent outwards from
    // the centre so the clump shades like a soft ball.
    static void Puff(Builder b, System.Random rng, Vector3 c, float r, int top, int top2, int bottom)
    {
        Vector3 up = c + Vector3.up * r * R(rng, 0.8f, 1.1f), down = c - Vector3.up * r * 0.55f;
        var ring = new Vector3[4];
        float a0 = R(rng, 0f, 6.3f);
        for (int k = 0; k < 4; k++)
        {
            float a = a0 + k * Mathf.PI * 0.5f;
            ring[k] = c + new Vector3(Mathf.Cos(a), R(rng, -0.15f, 0.15f), Mathf.Sin(a)) * r * R(rng, 0.85f, 1.15f);
        }
        for (int k = 0; k < 4; k++)
        {
            Vector3 p = ring[k], q = ring[(k + 1) % 4];
            Vector3 nTop = ((p + q + up) / 3f - c).normalized + Vector3.up * 0.4f;
            Vector3 nBot = ((p + q + down) / 3f - c).normalized;
            b.Tri(up, q, p, k % 2 == 0 ? top : top2, nTop.normalized);
            b.Tri(down, p, q, bottom, nBot);
        }
    }

    // A leafy shrub: five puffs in a low mound, with a few yellow blossoms (gorse / broom look).
    static Mesh MakeShrub(int seed)
    {
        var rng = new System.Random(seed);
        var b = new Builder();
        for (int i = 0; i < 5; i++)
        {
            float a = i * 1.26f + R(rng, -0.3f, 0.3f);
            float d = i == 0 ? 0f : R(rng, 0.25f, 0.45f);
            float r = i == 0 ? 0.5f : R(rng, 0.3f, 0.42f);
            Vector3 c = new Vector3(Mathf.Cos(a) * d, (i == 0 ? 0.6f : 0.35f) + R(rng, -0.05f, 0.1f), Mathf.Sin(a) * d);
            Puff(b, rng, c, r, LushTip, GrassMid, LushBase);
        }
        for (int i = 0; i < 4; i++)
        {
            float a = R(rng, 0f, 6.3f);
            Vector3 p = new Vector3(Mathf.Cos(a) * R(rng, 0.2f, 0.4f), R(rng, 0.75f, 1.05f), Mathf.Sin(a) * R(rng, 0.2f, 0.4f));
            const float s = 0.06f;
            b.Quad(p + new Vector3(-s, 0f, -s), p + new Vector3(s, 0f, -s), p + new Vector3(-s, 0.02f, s), p + new Vector3(s, 0.02f, s), Petal);
        }
        return b.Build("Shrub" + seed);
    }

    // A dry bush: a fan of bare twigs around a small brown core.
    static Mesh MakeDryBush(int seed)
    {
        var rng = new System.Random(seed);
        var b = new Builder();
        Puff(b, rng, new Vector3(0f, 0.25f, 0f), 0.3f, DryBase, DryTip, DryBase);
        for (int i = 0; i < 10; i++)
        {
            float yaw = R(rng, 0f, 6.3f);
            Vector3 root = new Vector3(R(rng, -0.12f, 0.12f), 0f, R(rng, -0.12f, 0.12f));
            b.Blade(root, yaw, R(rng, 0.6f, 1.15f), 0.025f, R(rng, 0.3f, 0.65f), DryBase, DryBase, DryTip);
        }
        return b.Build("DryBush" + seed);
    }

    // A flattened rough stone: a squashed, jittered low-poly ball, two greys.
    static Mesh MakePebble(int seed)
    {
        var rng = new System.Random(seed);
        var b = new Builder();
        const int ring = 6;
        Vector3 topP = new Vector3(0f, 0.28f, 0f);
        var r0 = new Vector3[ring];
        var r1 = new Vector3[ring];
        for (int k = 0; k < ring; k++)
        {
            float a0 = k / (float)ring * Mathf.PI * 2f, a1 = (k + 0.5f) / ring * Mathf.PI * 2f;
            float rad0 = 0.28f * R(rng, 0.8f, 1.2f), rad1 = 0.4f * R(rng, 0.8f, 1.2f);
            r0[k] = new Vector3(Mathf.Cos(a0) * rad0, 0.18f, Mathf.Sin(a0) * rad0 * 0.8f);
            r1[k] = new Vector3(Mathf.Cos(a1) * rad1, 0.04f, Mathf.Sin(a1) * rad1 * 0.8f);
        }
        for (int k = 0; k < ring; k++)
        {
            int n = (k + 1) % ring;
            b.Tri(topP, r0[n], r0[k], StoneLight, Vector3.Cross(r0[n] - topP, r0[k] - topP).normalized);
            b.Tri(r0[k], r0[n], r1[k], Stone, Vector3.Cross(r0[n] - r0[k], r1[k] - r0[k]).normalized);
            b.Tri(r0[n], r1[n], r1[k], Stone, Vector3.Cross(r1[n] - r0[n], r1[k] - r0[n]).normalized);
        }
        return b.Build("Pebble" + seed);
    }

    Vector3 CellToWorld(int x, int z)
    {
        var size = terrain.terrainData.size;
        var pos = terrain.transform.position;
        return new Vector3(pos.x + x / (float)(res - 1) * size.x, 0f, pos.z + z / (float)(res - 1) * size.z);
    }

    // Explosion: removes the foliage within 'radius' (a ragged edge just outside it).
    public static void Clear(Vector3 center, float radius)
    {
        var g = instance;
        if (g == null || g.terrain == null || g.res == 0) return;
        var data = g.terrain.terrainData;
        if (data.detailPrototypes == null || data.detailPrototypes.Length == 0) return;
        float cell = data.size.x / (g.res - 1);
        float reach = radius * 1.3f;
        Vector3 local = center - g.terrain.transform.position;
        int cx = Mathf.RoundToInt(local.x / cell), cz = Mathf.RoundToInt(local.z / cell);
        int r = Mathf.CeilToInt(reach / cell);
        int x0 = Mathf.Clamp(cx - r, 0, g.res - 1), z0 = Mathf.Clamp(cz - r, 0, g.res - 1);
        int x1 = Mathf.Clamp(cx + r, 0, g.res - 1), z1 = Mathf.Clamp(cz + r, 0, g.res - 1);
        int w = x1 - x0 + 1, h = z1 - z0 + 1;
        if (w <= 0 || h <= 0) return;
        for (int k = 0; k < data.detailPrototypes.Length; k++)
        {
            var a = data.GetDetailLayer(x0, z0, w, h, k);
            for (int z = 0; z < h; z++)
            for (int x = 0; x < w; x++)
            {
                float d = new Vector2((x0 + x - cx) * cell, (z0 + z - cz) * cell).magnitude;
                if (d <= radius || (d <= reach && Random.value < 0.5f)) a[z, x] = 0;
            }
            data.SetDetailLayer(x0, z0, k, a);
        }
    }

    void OnDestroy()
    {
        if (instance == this) instance = null;
        if (terrain == null || res == 0) return;
        // Play Mode edits of the TerrainData persist in the Editor: runtime prototypes are dropped, baked ones keep
        // their prototypes but lose the density layers (a later save would otherwise store a whole map of grass).
        if (!baked) terrain.terrainData.detailPrototypes = new DetailPrototype[0];
        else if (Application.isEditor) terrain.terrainData.SetDetailResolution(res, 16);
    }
}
