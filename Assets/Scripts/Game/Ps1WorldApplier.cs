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
    readonly Dictionary<Material, Material> cacheMoving = new Dictionary<Material, Material>();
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

    // Sweep right before the frame is rendered (after every Update/LateUpdate that spawned something), so a new model
    // never reaches the screen with its source material. Previously a 1 s timer let it show unstyled for up to a second.
    void OnEnable()
    {
        UnityEngine.Rendering.RenderPipelineManager.beginContextRendering += OnBeginContext;
    }

    void OnDisable()
    {
        UnityEngine.Rendering.RenderPipelineManager.beginContextRendering -= OnBeginContext;
    }

    void OnBeginContext(UnityEngine.Rendering.ScriptableRenderContext ctx, List<Camera> cams)
    {
        if (Time.frameCount == lastSweepFrame) return;
        lastSweepFrame = Time.frameCount;
        Sweep();
    }

    int lastSweepFrame = -1;

    void LateUpdate()
    {
        // Fallback when no scriptable pipeline is active (and for frames with no rendering context).
        if (Time.unscaledTime < nextSweep) return;
        nextSweep = Time.unscaledTime + SweepInterval;
        if (Time.frameCount != lastSweepFrame) { lastSweepFrame = Time.frameCount; Sweep(); }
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
                if (Ps1Style.IsPs1(mats[i]) && !Ps1Style.NeedsStyle(mats[i])) { CapTexture(mats[i]); continue; }
                var c = Converted(mats[i], r is SkinnedMeshRenderer || r.GetComponentInParent<Rigidbody>() != null);
                if (c != null) { ps1[i] = c; changed = true; }
            }
            if (changed) r.sharedMaterials = ps1;   // unchanged (already PS1, or Unlit/particle): never revisited
        }
        Prune();
        SweepTerrain();
    }

    // For renderers that are pooled/reused (gibs): the sweep tracks them once and never again, so materials assigned
    // later must be converted by the assigner. Returns PS1 copies (or the originals when already PS1).
    public static Material[] ToPs1(Material[] mats, bool moving = true)
    {
        if (inst == null || mats == null || Ps1Style.Shader == null) return mats;
        var res = new Material[mats.Length];
        for (int i = 0; i < mats.Length; i++)
        {
            res[i] = mats[i];
            if (mats[i] == null || (Ps1Style.IsPs1(mats[i]) && !Ps1Style.NeedsStyle(mats[i]))) continue;
            var c = inst.Converted(mats[i], moving);
            if (c != null) res[i] = c;
        }
        return res;
    }

    // moving = skinned or physics-driven renderer: its tile is mapped in object space so it rides with the object
    Material Converted(Material src, bool moving)
    {
        var map = moving ? cacheMoving : cache;
        if (map.TryGetValue(src, out var c) && c != null) return c;
        var copy = new Material(src) { name = src.name + "_ps1" };
        if (!Ps1Style.Convert(copy)) { Destroy(copy); return null; }
        if (moving && copy.HasProperty("_WorldMap") && copy.GetFloat("_WorldMap") > 0.5f) copy.SetFloat("_ObjectSpace", 1f);
        CapTexture(copy);
        map[src] = copy;
        return copy;
    }

    // Textures the importer cannot reach (embedded in FBX, made at runtime) are replaced by a point-filtered
    // copy of at most TexCap px. Same-size textures are left alone. UI never goes through here (world renderers only).
    public const int TexCap = 64;
    static readonly Dictionary<Texture, Texture> capped = new Dictionary<Texture, Texture>();
    static readonly HashSet<Texture> keepFull = new HashSet<Texture>();

    // Runtime textures that are already pixel-exact bakes of PS1 tiles (menu ground): never shrunk.
    public static void KeepFullSize(Texture t) { if (t != null) keepFull.Add(t); }

    static void CapTexture(Material m)
    {
        if (!m.HasProperty("_BaseMap")) return;
        if (m.HasProperty("_WorldMap") && m.GetFloat("_WorldMap") > 0.5f) return;   // world tiles are already tiny
        var t = m.GetTexture("_BaseMap");
        if (t == null || t.dimension != UnityEngine.Rendering.TextureDimension.Tex2D) return;
        if (keepFull.Contains(t)) return;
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

    // Ground layers get the baked Godot-style tiles (point-sampled 32 px, 6.25 m per tile = 0.16 tiles/m) by layer name.
    static string GroundTile(string layerName)
    {
        switch (layerName)
        {
            case "Dirt": return "g_dry_hill";
            case "Road": return "g_gravel";
            case "Wheat": return "g_dry_hill";   // tinted to straw in CloneLayers: the field reads golden under the wheat details
            case "Sunflower": return "g_grass_dark";
            default: return "g_grass_mid";
        }
    }

    TerrainLayer[] CloneLayers(TerrainLayer[] layers)
    {
        var cloned = new TerrainLayer[layers.Length];
        for (int i = 0; i < layers.Length; i++)
        {
            if (layers[i] == null) continue;
            string name = layers[i].name;
            var copy = Instantiate(layers[i]);
            var tile = Ps1Style.Tile(GroundTile(name));
            if (tile != null) { copy.diffuseTexture = tile; copy.tileSize = new Vector2(6.25f, 6.25f); copy.tileOffset = Vector2.zero; }
            // Wheat stubble: warm straw tint over the dry-hill tile (Docs/Design/FOLIAGE.md).
            // Roads: lighter, sandier gravel so they read against the grass and the brown dirt patches.
            copy.diffuseRemapMax = name == "Wheat" ? new Vector4(1.35f, 1.18f, 0.6f, 1f) : name == "Road" ? new Vector4(1.7f, 1.6f, 1.25f, 1f) : Vector4.one;
            copy.diffuseRemapMin = Vector4.zero;
            copy.normalMapTexture = null;
            copy.maskMapTexture = null;
            cloned[i] = copy;
        }
        return cloned;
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
            // Grass distance/density belong to the "Трава" graphics option (GraphicsApplier), not to the PS1 pass.
            terrains.Add(t);
        }
    }
}
