using System.Collections;
using UnityEngine;

// Sparse grass tufts over the open ground of the whole map (terrain details, drawn by the terrain itself near the
// camera). Built at scene start from the splat map via Surfaces (no scene rebuild needed): tufts only on the Ground
// layer, in Perlin patches, never on roads, dirt, fields or the base yard. Not destructible: trucks and ammo pass
// through; only explosions clear it (Clear, called from shell bursts and exploding ants) and it does not regrow.
// Nothing is saved: a reloaded game has all the grass back. The terrain asset is left as found (prototypes emptied
// when this object is destroyed) because Play Mode edits of the TerrainData persist in the Editor.
public class MapGrass : MonoBehaviour
{
    static MapGrass instance;
    Terrain terrain;
    int res;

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
        if (data.detailPrototypes != null && data.detailPrototypes.Length > 0) yield break;   // the builder grass wins
        yield return Surfaces.Build(terrain);
        while (!Surfaces.Ready) yield return null;

        res = data.alphamapWidth;
        data.SetDetailResolution(res, 16);
        data.detailPrototypes = new[]
        {
            new DetailPrototype
            {
                prototypeTexture = MakeTexture(),
                renderMode = DetailRenderMode.GrassBillboard,
                minWidth = 1.2f, maxWidth = 2.2f, minHeight = 0.8f, maxHeight = 1.5f,
                noiseSpread = 12f,
                healthyColor = new Color(0.55f, 0.68f, 0.3f),
                dryColor = new Color(0.72f, 0.66f, 0.32f),
                useInstancing = false,
            },
        };

        var rng = new System.Random(5);
        const int slice = 128;
        var layer = new int[slice, res];
        for (int z0 = 0; z0 < res; z0 += slice)
        {
            int rows = Mathf.Min(slice, res - z0);
            if (rows != layer.GetLength(0)) layer = new int[rows, res];
            for (int z = 0; z < rows; z++)
            for (int x = 0; x < res; x++)
            {
                layer[z, x] = 0;
                Vector3 w = CellToWorld(x, z0 + z);
                if (Surfaces.RawLayer(x, z0 + z) != 0) continue;
                if (Mathf.Abs(w.x) < 100f && Mathf.Abs(w.z) < 100f) continue;   // the base
                float patch = Mathf.PerlinNoise(w.x * 0.02f + 3f, w.z * 0.02f + 9f);
                if (patch <= 0.4f) continue;
                layer[z, x] = (int)(1 + patch * 3f) + (rng.NextDouble() < 0.3 ? 1 : 0);
            }
            data.SetDetailLayer(0, z0, 0, layer);
            yield return null;
        }
    }

    Vector3 CellToWorld(int x, int z)
    {
        var size = terrain.terrainData.size;
        var pos = terrain.transform.position;
        return new Vector3(pos.x + x / (float)(res - 1) * size.x, 0f, pos.z + z / (float)(res - 1) * size.z);
    }

    // Explosion: removes the tufts within 'radius' (a ragged edge just outside it).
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
        var a = data.GetDetailLayer(x0, z0, w, h, 0);
        for (int z = 0; z < h; z++)
        for (int x = 0; x < w; x++)
        {
            float d = new Vector2((x0 + x - cx) * cell, (z0 + z - cz) * cell).magnitude;
            if (d <= radius || (d <= reach && Random.value < 0.5f)) a[z, x] = 0;
        }
        data.SetDetailLayer(x0, z0, 0, a);
    }

    void OnDestroy()
    {
        if (instance == this) instance = null;
        if (terrain != null && res != 0) terrain.terrainData.detailPrototypes = new DetailPrototype[0];
    }

    // A tuft of blades, point filtered and mip-less like the rest of the PS1 look.
    static Texture2D MakeTexture()
    {
        const int w = 32, h = 32;
        var rng = new System.Random(3);
        var px = new Color[w * h];
        for (int blade = 0; blade < 9; blade++)
        {
            float x0 = 3f + (float)rng.NextDouble() * (w - 6f);
            float lean = ((float)rng.NextDouble() - 0.5f) * 10f;
            float height = 14f + (float)rng.NextDouble() * 16f;
            float width = 1.4f + (float)rng.NextDouble() * 1.2f;
            for (int y = 0; y < height; y++)
            {
                float t = y / height;
                float cx = x0 + lean * t * t;
                float bw = width * (1f - t) + 0.3f;
                float shade = 0.55f + 0.45f * t;
                for (int x = Mathf.FloorToInt(cx - bw); x <= Mathf.CeilToInt(cx + bw); x++)
                    if (x >= 0 && x < w) px[y * w + x] = new Color(shade, shade, shade, 1f);
            }
        }
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = "GrassTuft", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point, alphaIsTransparency = true };
        tex.SetPixels(px);
        tex.Apply();
        return tex;
    }
}
