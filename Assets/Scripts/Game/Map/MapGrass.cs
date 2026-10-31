using System.Collections;
using UnityEngine;

// Grass tufts, dry grass and small stones over the open ground of the whole map: real 3D blade meshes like the main
// menu diorama (terrain details, drawn by the terrain itself near the camera). Built at scene start from the splat map via Surfaces (no scene rebuild needed): tufts only on the Ground
// layer, thick in Perlin patches and thin between them, never on roads, dirt, fields or the base yard. Not destructible: trucks and ammo pass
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
        // Real 3D meshes (like the main-menu diorama), not billboards: a tuft of tapered blades, a dry one, a pebble.
        data.detailPrototypes = new[]
        {
            MeshPrototype(MakeTuft(7, 0.55f, 1.3f, 0.06f, 1), new Color(0.17f, 0.40f, 0.10f), 0.8f, 1.5f, 0.7f, 1.3f),     // 0: green tufts
            MeshPrototype(MakeTuft(6, 0.9f, 1.8f, 0.045f, 2), new Color(0.55f, 0.5f, 0.24f), 0.8f, 1.4f, 0.8f, 1.4f),     // 1: tall dry grass
            MeshPrototype(MakePebble(3), new Color(0.34f, 0.31f, 0.27f), 0.5f, 1.4f, 0.5f, 1.2f),                         // 2: small stones
        };
        int protos = data.detailPrototypes.Length;

        var rng = new System.Random(5);
        const int slice = 128;
        var layers = new int[protos][,];
        for (int z0 = 0; z0 < res; z0 += slice)
        {
            int rows = Mathf.Min(slice, res - z0);
            for (int k = 0; k < protos; k++)
                if (layers[k] == null || layers[k].GetLength(0) != rows) layers[k] = new int[rows, res];
            for (int z = 0; z < rows; z++)
            for (int x = 0; x < res; x++)
            {
                for (int k = 0; k < protos; k++) layers[k][z, x] = 0;
                Vector3 w = CellToWorld(x, z0 + z);
                int raw = Surfaces.RawLayer(x, z0 + z);
                if (Mathf.Abs(w.x) < 100f && Mathf.Abs(w.z) < 100f) continue;   // the base
                if (raw == 0)
                {
                    float patch = Mathf.PerlinNoise(w.x * 0.02f + 3f, w.z * 0.02f + 9f);
                    // Lush patches are thick, the rest still carries a thin scatter so the ground is never bare.
                    layers[0][z, x] = patch > 0.4f ? (int)(1 + patch * 3f) + (rng.NextDouble() < 0.3 ? 1 : 0)
                                                   : (rng.NextDouble() < 0.25 + patch * 0.5 ? 1 : 0);
                    float dry = Mathf.PerlinNoise(w.x * 0.015f + 77f, w.z * 0.015f + 5f);
                    if (dry > 0.55f && rng.NextDouble() < 0.4) layers[1][z, x] = 1;
                }
                if (raw == 0 || raw == 1)
                {
                    float rocky = Mathf.PerlinNoise(w.x * 0.012f + 13f, w.z * 0.012f + 61f);
                    if (rng.NextDouble() < 0.03 + rocky * 0.08) layers[2][z, x] = 1 + (rng.NextDouble() < 0.25 ? 1 : 0);
                }
            }
            for (int k = 0; k < protos; k++) data.SetDetailLayer(0, z0, k, layers[k]);
            yield return null;
        }
    }

    // A detail prototype drawn as a real mesh. The source object only carries mesh + material, so it is kept inactive.
    DetailPrototype MeshPrototype(Mesh mesh, Color color, float minW, float maxW, float minH, float maxH)
    {
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        var mat = new Material(shader) { enableInstancing = true };
        mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.05f);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);
        if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 0f);   // blades are single sided strips
        var go = new GameObject("DetailMesh_" + mesh.name);
        go.transform.SetParent(transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        go.SetActive(false);
        return new DetailPrototype
        {
            prototype = go,
            usePrototypeMesh = true,
            renderMode = DetailRenderMode.VertexLit,
            minWidth = minW, maxWidth = maxW, minHeight = minH, maxHeight = maxH,
            noiseSpread = 12f,
            healthyColor = Color.white,
            dryColor = new Color(0.9f, 0.85f, 0.7f),
            useInstancing = true,
        };
    }

    // A clump of tapered blades fanning out from the ground, each leaning its own way.
    static Mesh MakeTuft(int blades, float minH, float maxH, float width, int seed)
    {
        var rng = new System.Random(seed);
        var v = new System.Collections.Generic.List<Vector3>();
        var t = new System.Collections.Generic.List<int>();
        for (int b = 0; b < blades; b++)
        {
            float h = minH + (float)rng.NextDouble() * (maxH - minH);
            float yaw = (float)rng.NextDouble() * Mathf.PI * 2f;
            Vector3 side = new Vector3(Mathf.Cos(yaw), 0f, Mathf.Sin(yaw));
            Vector3 away = new Vector3(-side.z, 0f, side.x);
            Vector3 root = away * ((float)rng.NextDouble() * 0.16f);
            float lean = 0.15f + (float)rng.NextDouble() * 0.35f;
            int i = v.Count;
            v.Add(root - side * width);
            v.Add(root + side * width);
            v.Add(root + away * (lean * 0.4f) + Vector3.up * (h * 0.55f) - side * width * 0.55f);
            v.Add(root + away * (lean * 0.4f) + Vector3.up * (h * 0.55f) + side * width * 0.55f);
            v.Add(root + away * lean + Vector3.up * h);
            t.AddRange(new[] { i, i + 2, i + 1, i + 1, i + 2, i + 3, i + 2, i + 4, i + 3 });
        }
        var mesh = new Mesh { name = "GrassTuft" + seed };
        mesh.SetVertices(v);
        mesh.SetTriangles(t, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    // A flattened rough stone: a squashed, jittered low-poly ball.
    static Mesh MakePebble(int seed)
    {
        var rng = new System.Random(seed);
        var v = new System.Collections.Generic.List<Vector3>();
        var t = new System.Collections.Generic.List<int>();
        const int ring = 6;
        v.Add(new Vector3(0f, 0.28f, 0f));   // top
        for (int r = 0; r < 2; r++)
            for (int k = 0; k < ring; k++)
            {
                float a = (k + r * 0.5f) / ring * Mathf.PI * 2f;
                float rad = (r == 0 ? 0.28f : 0.4f) * (0.8f + (float)rng.NextDouble() * 0.4f);
                v.Add(new Vector3(Mathf.Cos(a) * rad, r == 0 ? 0.18f : 0.04f, Mathf.Sin(a) * rad * 0.8f));
            }
        for (int k = 0; k < ring; k++)
        {
            int n = (k + 1) % ring;
            t.AddRange(new[] { 0, 1 + n, 1 + k });
            t.AddRange(new[] { 1 + k, 1 + n, 1 + ring + k });
            t.AddRange(new[] { 1 + n, 1 + ring + n, 1 + ring + k });
        }
        var mesh = new Mesh { name = "Pebble" + seed };
        mesh.SetVertices(v);
        mesh.SetTriangles(t, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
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
        if (terrain != null && res != 0) terrain.terrainData.detailPrototypes = new DetailPrototype[0];
    }
}
