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
                if (mats[i] == null || Ps1Style.IsPs1(mats[i])) continue;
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
        map[src] = copy;
        return copy;
    }

    void Prune()
    {
        if (tracked.Count < 256) return;
        dead.Clear();
        foreach (var k in tracked) if (k == null) dead.Add(k);
        foreach (var k in dead) tracked.Remove(k);
    }

    // Terrain keeps URP Terrain/Lit (splat blending) but gets point-filtered layer textures and a coarser mesh.
    void SweepTerrain()
    {
        foreach (var t in Terrain.activeTerrains)
        {
            if (t == null || terrains.Contains(t)) continue;
            var layers = t.terrainData != null ? t.terrainData.terrainLayers : null;
            if (layers == null) continue;
            for (int i = 0; i < layers.Length; i++)
            {
                var tex = layers[i] != null ? layers[i].diffuseTexture as Texture2D : null;
                if (tex == null) continue;
                tex.filterMode = FilterMode.Point;
                tex.anisoLevel = 0;
            }
            t.heightmapPixelError = Mathf.Max(t.heightmapPixelError, 8f);
            t.detailObjectDistance = Mathf.Min(t.detailObjectDistance, 40f);   // less tiny detail (grass) in the distance
            t.detailObjectDensity *= 0.5f;
            terrains.Add(t);
        }
    }
}
