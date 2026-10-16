using System.Collections.Generic;
using UnityEngine;

// Applies the PS1 shader to everything the editor converter could not handle: FBX-embedded materials and
// materials created at runtime (truck upgrades, tires, ammo packs, base walls...).
// Sweeps new Mesh/SkinnedMesh renderers about once a second, swaps their Lit materials for converted copies
// (one copy per source material, so batching is kept) and remembers the originals so Ps1Style.Enabled = false
// restores the old look. Also makes the terrain ground textures chunky. Plan: Docs/Design/PS1_STYLE.md
public class Ps1WorldApplier : MonoBehaviour
{
    public static float SweepInterval = 1f;
    public static float AffineMaxExtent = 8f;   // renderers bigger than this (ground, roads, chunks) never get affine UVs

    class Tracked { public Renderer r; public Material[] original; public Material[] ps1; }
    class TerrainState { public Texture2D[] tex; public FilterMode[] filter; public float pixelError; }

    static Ps1WorldApplier inst;
    readonly Dictionary<Renderer, Tracked> tracked = new Dictionary<Renderer, Tracked>();
    readonly Dictionary<Material, Material>[] cache = { new Dictionary<Material, Material>(), new Dictionary<Material, Material>() };   // [affine] source -> PS1 copy
    readonly List<Renderer> dead = new List<Renderer>();
    readonly Dictionary<Terrain, TerrainState> terrains = new Dictionary<Terrain, TerrainState>();
    float nextSweep;
    bool applied = true;   // state the tracked renderers are currently in

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        if (inst != null) return;
        var go = new GameObject("Ps1WorldApplier");
        DontDestroyOnLoad(go);
        inst = go.AddComponent<Ps1WorldApplier>();
    }

    // Force a sweep now (e.g. right after spawning a big prop group).
    public static void SweepNow() { if (inst != null && Ps1Style.Enabled) inst.Sweep(); }

    void Update()
    {
        if (Ps1Style.Enabled != applied) SetApplied(Ps1Style.Enabled);
        if (Time.unscaledTime < nextSweep) return;
        nextSweep = Time.unscaledTime + SweepInterval;
        if (Ps1Style.Enabled) Sweep();
    }

    void Sweep()
    {
        if (Ps1Style.Shader == null) return;
        var all = FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        foreach (var r in all)
        {
            if (!(r is MeshRenderer) && !(r is SkinnedMeshRenderer)) continue;
            if (tracked.ContainsKey(r)) continue;
            var mats = r.sharedMaterials;
            bool affine = r.bounds.extents.magnitude < AffineMaxExtent;
            var ps1 = new Material[mats.Length];
            bool changed = false;
            for (int i = 0; i < mats.Length; i++)
            {
                ps1[i] = mats[i];
                if (mats[i] == null || Ps1Style.IsPs1(mats[i])) continue;
                var c = Converted(mats[i], affine);
                if (c != null) { ps1[i] = c; changed = true; }
            }
            if (changed) { r.sharedMaterials = ps1; tracked[r] = new Tracked { r = r, original = mats, ps1 = ps1 }; }
            else tracked[r] = new Tracked { r = r };   // already PS1, or Unlit/particle: never revisited
        }
        Prune();
        SweepTerrain();
    }

    Material Converted(Material src, bool affine)
    {
        var map = cache[affine ? 1 : 0];
        if (map.TryGetValue(src, out var c) && c != null) return c;
        var copy = new Material(src) { name = src.name + "_ps1" };
        if (!Ps1Style.Convert(copy, affine)) { Destroy(copy); return null; }
        map[src] = copy;
        return copy;
    }

    void Prune()
    {
        if (tracked.Count < 256) return;
        dead.Clear();
        foreach (var kv in tracked) if (kv.Key == null) dead.Add(kv.Key);
        foreach (var k in dead) tracked.Remove(k);
    }

    void SetApplied(bool on)
    {
        applied = on;
        foreach (var t in tracked.Values)
        {
            if (t.r == null || t.original == null) continue;
            t.r.sharedMaterials = on ? t.ps1 : t.original;
        }
        if (on) SweepTerrain(); else RestoreTerrain();
    }

    // Terrain keeps URP Terrain/Lit (splat blending) but gets point-filtered layer textures and a coarser mesh.
    void SweepTerrain()
    {
        foreach (var t in Terrain.activeTerrains)
        {
            if (t == null || terrains.ContainsKey(t)) continue;
            var layers = t.terrainData != null ? t.terrainData.terrainLayers : null;
            if (layers == null) continue;
            var st = new TerrainState { tex = new Texture2D[layers.Length], filter = new FilterMode[layers.Length], pixelError = t.heightmapPixelError };
            for (int i = 0; i < layers.Length; i++)
            {
                var tex = layers[i] != null ? layers[i].diffuseTexture as Texture2D : null;
                if (tex == null) continue;
                st.tex[i] = tex; st.filter[i] = tex.filterMode;
                tex.filterMode = FilterMode.Point;
                tex.anisoLevel = 0;
            }
            t.heightmapPixelError = Mathf.Max(t.heightmapPixelError, 8f);
            terrains[t] = st;
        }
    }

    void RestoreTerrain()
    {
        foreach (var kv in terrains)
        {
            if (kv.Key == null) continue;
            for (int i = 0; i < kv.Value.tex.Length; i++) if (kv.Value.tex[i] != null) kv.Value.tex[i].filterMode = kv.Value.filter[i];
            kv.Key.heightmapPixelError = kv.Value.pixelError;
        }
        terrains.Clear();
    }
}
