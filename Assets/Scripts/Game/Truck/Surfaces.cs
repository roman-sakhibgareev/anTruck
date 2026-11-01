using System.Collections;
using UnityEngine;

public enum Surface { Road, Dirt, Grass, Field }

// What the ground is made of under a point: read from the terrain's splat map (the layers are
// Ground, Dirt, Road, Wheat, Sunflower — MapLayers.RoadLayer) into one byte per cell once, so
// asking costs an array lookup. The base yard counts as road.
public static class Surfaces
{
    static byte[] cells;
    static int size;
    static Terrain terrain;
    static bool building;
    static int buildFrame;   // last frame the running build advanced
    static int buildGen;     // a newer build supersedes an older one

    public static bool Ready => cells != null && !Building;

    // A build whose coroutine died with its owner (scene reload, destroyed truck) stops advancing:
    // it no longer counts, so the next Build call starts over instead of waiting forever.
    static bool Building => building && Time.frameCount - buildFrame <= 2;

    // Reads the splat map in slices over several frames; call once per scene, from a MonoBehaviour.
    public static IEnumerator Build(Terrain t)
    {
        if (t == null || Building || (terrain == t && cells != null)) yield break;
        building = true;
        buildFrame = Time.frameCount;
        int gen = ++buildGen;
        terrain = t;
        var data = t.terrainData;
        size = data.alphamapWidth;
        var result = new byte[size * size];
        int layers = data.alphamapLayers;
        const int slice = 32;   // ~2-4 ms per frame on a fast CPU (128 rows cost 6-16 ms: a hitch on weak PCs)
        for (int z0 = 0; z0 < size; z0 += slice)
        {
            int rows = Mathf.Min(slice, size - z0);
            var a = data.GetAlphamaps(0, z0, size, rows);
            for (int z = 0; z < rows; z++)
            for (int x = 0; x < size; x++)
            {
                int best = 0;
                float bestW = -1f;
                for (int l = 0; l < layers; l++)
                {
                    float w = a[z, x, l];
                    if (w > bestW) { bestW = w; best = l; }
                }
                result[(z0 + z) * size + x] = (byte)best;
            }
            yield return null;
            if (gen != buildGen) yield break;
            buildFrame = Time.frameCount;
        }
        cells = result;
        building = false;
    }

    // Dominant splat layer of one splat-map cell (0 = Ground); Build must have finished.
    public static int RawLayer(int x, int z) => cells[z * size + x];

    public static Surface At(Vector3 world)
    {
        if (TestPolygon.Contains(world)) return Surface.Road;
        var game = GameManager.Instance;
        if (game != null && game.baseController != null && game.baseController.IsInside(world)) return Surface.Road;
        if (cells == null || terrain == null) return Surface.Grass;
        var data = terrain.terrainData;
        Vector3 local = world - terrain.transform.position;
        int x = Mathf.Clamp(Mathf.RoundToInt(local.x / data.size.x * (size - 1)), 0, size - 1);
        int z = Mathf.Clamp(Mathf.RoundToInt(local.z / data.size.z * (size - 1)), 0, size - 1);
        switch (cells[z * size + x])
        {
            case 1: return Surface.Dirt;
            case MapLayers.RoadLayer: return Surface.Road;
            case 3:
            case 4: return Surface.Field;
            default: return Surface.Grass;
        }
    }

    public static bool IsSoft(Surface s) => s != Surface.Road;
}
