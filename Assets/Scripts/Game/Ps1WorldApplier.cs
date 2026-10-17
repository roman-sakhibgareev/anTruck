using System.Collections.Generic;
using UnityEngine;

// Applies the PS1 shader to everything the editor converter could not handle: FBX-embedded materials and
// materials created at runtime (truck upgrades, tires, ammo packs, base walls...).
// Sweeps new Mesh/SkinnedMesh renderers about once a second, swaps their Lit materials for converted copies
// (one copy per source material, so batching is kept). Also makes the terrain ground textures chunky. Plan: Docs/Design/PS1_STYLE.md
public class Ps1WorldApplier : MonoBehaviour
{
    public static float SweepInterval = 1f;


    static Ps1WorldApplier inst;
    readonly HashSet<Renderer> tracked = new HashSet<Renderer>();
    readonly Dictionary<Material, Material> cache = new Dictionary<Material, Material>();   // source -> PS1 copy
    readonly List<Renderer> dead = new List<Renderer>();
    readonly HashSet<Terrain> terrains = new HashSet<Terrain>();
    // TerrainData is a shared project asset: the layers we replace must be put back on exit, otherwise the editor keeps
    // references to destroyed clones (all layers null = pale grey checker ground in the next Play Mode).
    class TerrainBackup { public Terrain t; public TerrainData data; public TerrainLayer[] layers; public float pixelError, detailDist, detailDensity; }
    readonly List<TerrainBackup> backups = new List<TerrainBackup>();
    float nextSweep;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        if (inst != null) return;
        var go = new GameObject("Ps1WorldApplier");
        DontDestroyOnLoad(go);
        inst = go.AddComponent<Ps1WorldApplier>();
    }

    // Force a sweep now (e.g. right after spawning a big prop group).
    public static void SweepNow() { if (inst != null) inst.Sweep(); }

    void Update()
    {
        if (Time.unscaledTime < nextSweep) return;
        nextSweep = Time.unscaledTime + SweepInterval;
        Sweep();
    }

    void Sweep()
    {
        if (Ps1Style.Shader == null) return;
        var all = FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        foreach (var r in all)
        {
            if (!(r is MeshRenderer) && !(r is SkinnedMeshRenderer)) continue;
            if (!tracked.Add(r)) continue;
            var mats = r.sharedMaterials;
            var ps1 = new Material[mats.Length];
            bool changed = false;
            for (int i = 0; i < mats.Length; i++)
            {
                ps1[i] = mats[i];
                if (mats[i] == null) continue;
                if (Ps1Style.IsPs1(mats[i])) { CapTexture(mats[i]); continue; }
                var c = Converted(mats[i]);
                if (c != null) { ps1[i] = c; changed = true; }
            }
            if (changed) r.sharedMaterials = ps1;   // unchanged (already PS1, or Unlit/particle): never revisited
        }
        Prune();
        SweepTerrain();
    }

    Material Converted(Material src)
    {
        var map = cache;
        if (map.TryGetValue(src, out var c) && c != null) return c;
        var copy = new Material(src) { name = src.name + "_ps1" };
        if (!Ps1Style.Convert(copy)) { Destroy(copy); return null; }
        CapTexture(copy);
        map[src] = copy;
        return copy;
    }

    // Textures the importer cannot reach (embedded in FBX, made at runtime) are replaced by a point-filtered
    // copy of at most TexCap px. Same-size textures are left alone. UI never goes through here (world renderers only).
    public const int TexCap = 64;
    static readonly Dictionary<Texture, Texture> capped = new Dictionary<Texture, Texture>();
    static void CapTexture(Material m)
    {
        if (!m.HasProperty("_BaseMap")) return;
        var t = m.GetTexture("_BaseMap");
        if (t == null || t.dimension != UnityEngine.Rendering.TextureDimension.Tex2D) return;
        if (!capped.TryGetValue(t, out var small) || small == null)
        {
            if (t.width <= TexCap && t.height <= TexCap) { t.filterMode = FilterMode.Point; capped[t] = t; return; }
            float k = (float)TexCap / Mathf.Max(t.width, t.height);
            int w = Mathf.Max(1, Mathf.RoundToInt(t.width * k)), h = Mathf.Max(1, Mathf.RoundToInt(t.height * k));
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default);
            var prev = RenderTexture.active;
            Graphics.Blit(t, rt);
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, false) { filterMode = FilterMode.Point, wrapMode = t.wrapMode, name = t.name + "_cap" };
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply(false, true);
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            capped[t] = small = tex;
        }
        if (small != t) m.SetTexture("_BaseMap", small);
    }

    void Prune()
    {
        if (tracked.Count < 256) return;
        dead.Clear();
        foreach (var k in tracked) if (k == null) dead.Add(k);
        foreach (var k in dead) tracked.Remove(k);
    }

    // GroundRes texels per tile (tile = 6 m, 16 = ~37 cm texels, twice the old 32), GroundVariation = brightness spread per texel,
    // 3 brightness steps. Mips are kept (point filter picks the nearest mip, no blending) so distance averages out instead of shimmering.
    public static int GroundRes = 16;
    public static float GroundVariation = 0.14f;

    static Texture2D ChunkyGround(Texture2D src, int seed)
    {
        int n = GroundRes;
        var sp = SafePixels(src);
        var px = new Color32[n * n];
        var rnd = new System.Random(1234 + seed * 77);
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            // Average colour of the source block under this texel, then a stepped random shade on top.
            Color c = sp != null ? sp[(y * src.height / n) * src.width + (x * src.width / n)] : Color.gray;
            float step = Mathf.Floor((float)rnd.NextDouble() * 3f) - 1f;          // -1, 0, +1
            float k = 1f + step * GroundVariation * 0.5f + ((float)rnd.NextDouble() - 0.5f) * 0.06f;
            px[y * n + x] = new Color(Mathf.Clamp01(c.r * k), Mathf.Clamp01(c.g * k), Mathf.Clamp01(c.b * k), 0f);
        }
        var t = new Texture2D(n, n, TextureFormat.RGBA32, true, false)
        {
            name = src.name + "_ps1", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat, anisoLevel = 0
        };
        t.SetPixels32(px);
        // Hand-built mips (plain RGB average; alpha stays 0) so the alpha-0 smoothness channel cannot affect the averaging.
        var prev = px;
        for (int lv = 1, m = n / 2; m >= 1; lv++, m /= 2)
        {
            var cur = new Color32[m * m];
            for (int y = 0; y < m; y++)
            for (int x = 0; x < m; x++)
            {
                Color32 a = prev[(2 * y) * (m * 2) + 2 * x], b = prev[(2 * y) * (m * 2) + 2 * x + 1];
                Color32 c = prev[(2 * y + 1) * (m * 2) + 2 * x], d = prev[(2 * y + 1) * (m * 2) + 2 * x + 1];
                cur[y * m + x] = new Color32((byte)((a.r + b.r + c.r + d.r) / 4), (byte)((a.g + b.g + c.g + d.g) / 4), (byte)((a.b + b.b + c.b + d.b) / 4), 0);
            }
            t.SetPixels32(cur, lv);
            prev = cur;
        }
        t.Apply(false, true);
        return t;
    }

    // The source texture may not be CPU-readable (asset import); blit through a RenderTexture.
    static Color[] SafePixels(Texture2D src)
    {
        var rt = RenderTexture.GetTemporary(src.width, src.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        var prev = RenderTexture.active;
        Graphics.Blit(src, rt);
        RenderTexture.active = rt;
        var tmp = new Texture2D(src.width, src.height, TextureFormat.RGBA32, false);
        tmp.ReadPixels(new Rect(0, 0, src.width, src.height), 0, 0);
        tmp.Apply();
        RenderTexture.active = prev;
        RenderTexture.ReleaseTemporary(rt);
        var res = tmp.GetPixels();
        Destroy(tmp);
        return res;
    }

    void OnDestroy()
    {
        foreach (var b in backups)
        {
            if (b.data != null) b.data.terrainLayers = b.layers;
            if (b.t != null) { b.t.heightmapPixelError = b.pixelError; b.t.detailObjectDistance = b.detailDist; b.t.detailObjectDensity = b.detailDensity; }
        }
        backups.Clear();
        if (inst == this) inst = null;
    }

#if UNITY_EDITOR
    // Editor only. Play Mode runs without a domain reload, so a play session that ended abnormally (recompile, crash,
    // another tool stopping play) leaves the shared TerrainData in memory pointing at destroyed layer clones: all layers
    // null = grey checker ground. Put the five generated layers back (order = PrototypeSceneBuilder: MapLayers.RoadLayer).
    static readonly string[] LayerNames = { "Ground", "Dirt", "Road", "Wheat", "Sunflower" };
    public static bool RepairLayers(TerrainData data)
    {
        if (data == null) return false;
        var layers = data.terrainLayers;
        bool broken = layers == null || layers.Length == 0;
        if (!broken) foreach (var l in layers) if (l == null) { broken = true; break; }
        if (!broken) return false;
        var fixedLayers = new TerrainLayer[LayerNames.Length];
        for (int i = 0; i < fixedLayers.Length; i++)
            fixedLayers[i] = UnityEditor.AssetDatabase.LoadAssetAtPath<TerrainLayer>("Assets/Prototype/Terrain/" + LayerNames[i] + ".terrainlayer");
        foreach (var l in fixedLayers) if (l == null) return false;
        data.terrainLayers = fixedLayers;
        Debug.LogWarning("[Ps1WorldApplier] terrain layers were null (stale clones from an earlier Play Mode); restored the 5 generated layers.");
        return true;
    }
#endif

    TerrainLayer[] CloneLayers(TerrainLayer[] layers)
    {
        var cloned = new TerrainLayer[layers.Length];
        for (int i = 0; i < layers.Length; i++)
        {
            if (layers[i] == null) continue;
            var src = layers[i].diffuseTexture as Texture2D;
            var copy = Instantiate(layers[i]);
            if (src != null) copy.diffuseTexture = ChunkyGround(src, i);
            copy.normalMapTexture = null;
            copy.maskMapTexture = null;
            cloned[i] = copy;
        }
        return cloned;
    }

    // Pixelation option: texels per 6 m tile. Rebuilds the clones of already swept terrains from the saved originals.
    public static void SetGround(int res)
    {
        if (res == GroundRes) return;
        GroundRes = res;
        if (inst == null) return;
        foreach (var b in inst.backups)
        {
            if (b.data == null) continue;
            var old = b.data.terrainLayers;
            b.data.terrainLayers = inst.CloneLayers(b.layers);
            if (old != null) foreach (var l in old) if (l != null) { if (l.diffuseTexture != null) Destroy(l.diffuseTexture); Destroy(l); }
        }
    }

    // Terrain keeps URP Terrain/Lit (splat blending) but gets point-filtered layer textures and a coarser mesh.
    void SweepTerrain()
    {
        foreach (var t in Terrain.activeTerrains)
        {
            if (t == null || terrains.Contains(t)) continue;
            if (t.terrainData == null) continue;
#if UNITY_EDITOR
            RepairLayers(t.terrainData);
#endif
            var layers = t.terrainData.terrainLayers;
            if (layers == null) continue;
            // Layer textures: the generated ones are 64 px with mips and only +-5% grain, so the ground read as
            // smooth flat colour. Rebuild each as a small mip-less point texture with strong, quantised texel
            // variation. Clone the layers so the project assets are not edited.
            backups.Add(new TerrainBackup { t = t, data = t.terrainData, layers = layers, pixelError = t.heightmapPixelError,
                detailDist = t.detailObjectDistance, detailDensity = t.detailObjectDensity });
            t.terrainData.terrainLayers = CloneLayers(layers);
            foreach (var amap in t.terrainData.alphamapTextures)
                if (amap != null) { amap.filterMode = FilterMode.Point; amap.anisoLevel = 0; }
            t.heightmapPixelError = Mathf.Max(t.heightmapPixelError, 8f);
            t.detailObjectDistance = Mathf.Min(t.detailObjectDistance, 40f);   // less tiny detail (grass) in the distance
            t.detailObjectDensity *= 0.5f;
            terrains.Add(t);
        }
    }
}
