using System.Collections.Generic;
using UnityEngine;

// The menu's plants: the same meshes, palette and shader as the in-game terrain details (MapGrass), drawn
// instanced with this camera only. Meadow with lush/dry/flower patches, a wheat field on straw ground, a
// sunflower field, hedgerows along the field borders, and dry scrub towards the blight.
public partial class MenuBackdrop
{
    static readonly int FoliageFadeId = Shader.PropertyToID("_FoliageFade");
    static readonly int FoliageWindId = Shader.PropertyToID("_FoliageWind");
    const float MenuFoliageFadeStart = 120f, MenuFoliageFadeEnd = 175f;

    // Fields in diorama coordinates: x0, z0, x1, z1.
    // The camera sees yaw ~-20..65 deg from the origin; the ants work at x -8..58, z < 82.
    static readonly Vector4 WheatField = new Vector4(62f, 56f, 102f, 82f);
    static readonly Vector4 WheatFieldBack = new Vector4(-60f, 106f, -8f, 135f);
    static readonly Vector4 SunflowerField = new Vector4(62f, 22f, 102f, 50f);

    Mesh[] foliageMeshes;
    Material foliageMat;
    List<Matrix4x4[]>[] foliageBatches;
    int[][] foliageCounts;

    void BuildFoliage()
    {
        if (GameSettings.GrassQuality <= 0) return;   // same switch as in the game
        foliageMeshes = MapGrass.BuildMeshes();
        foliageMat = MapGrass.BuildMaterial();
        var lists = new List<Matrix4x4>[MapGrass.ProtoCount];
        for (int k = 0; k < lists.Length; k++) lists[k] = new List<Matrix4x4>();
        var toWorld = root.localToWorldMatrix;

        BuildFieldGround(WheatField, "g_dry_hill", new Color(1.35f, 1.18f, 0.6f));
        BuildFieldGround(WheatFieldBack, "g_dry_hill", new Color(1.35f, 1.18f, 0.6f));
        BuildFieldGround(SunflowerField, "g_grass_dark", Color.white);

        const float cell = 1.6f;
        for (float z = -2f; z < 165f; z += cell)
        for (float x = -110f; x < 125f; x += cell)
        {
            // Only what the camera (at the origin, looking ~22 deg right) can see.
            if (x < -12f - z * 1.0f || x > 20f + z * 1.4f) continue;
            float px = x + Rand(0f, cell), pz = z + Rand(0f, cell);
            Fill(lists, px, pz, cell, toWorld);
        }

        foliageBatches = new List<Matrix4x4[]>[MapGrass.ProtoCount];
        foliageCounts = new int[MapGrass.ProtoCount][];
        for (int k = 0; k < lists.Length; k++)
        {
            var batches = new List<Matrix4x4[]>();
            var counts = new List<int>();
            for (int i = 0; i < lists[k].Count; i += 1023)
            {
                int n = Mathf.Min(1023, lists[k].Count - i);
                var arr = new Matrix4x4[n];
                lists[k].CopyTo(i, arr, 0, n);
                batches.Add(arr);
                counts.Add(n);
            }
            foliageBatches[k] = batches;
            foliageCounts[k] = counts.ToArray();
        }
    }

    static bool In(Vector4 r, float x, float z, float pad = 0f) => x >= r.x - pad && x <= r.z + pad && z >= r.y - pad && z <= r.w + pad;

    void Fill(List<Matrix4x4>[] L, float x, float z, float cell, Matrix4x4 toWorld)
    {
        // The foragers' bands (MenuBackdrop Front/Mid distances): shorter, sparser grass so the ants stay in view.
        float camDist = new Vector2(x, z + 2.5f).magnitude;
        bool antZone = camDist < FrontDistMax + 4f || (camDist > MidDistMin - 3f && camDist < MidDistMax + 3f);
        // Grass -> blight -> dead, matching the ground gradient (MakeGroundMaterial).
        float blight = Mathf.InverseLerp(85f, 160f, z);
        if (x > 105f && z > 60f) blight = Mathf.Max(blight, 0.7f);

        if (In(WheatField, x, z) || In(WheatFieldBack, x, z))
        {
            for (int i = 0; i < 3; i++) Add(L, MapGrass.PWheat, x + Rand(-0.8f, 0.8f), z + Rand(-0.8f, 0.8f), 1f, toWorld);
            return;
        }
        if (In(SunflowerField, x, z))
        {
            for (int i = 0; i < 2; i++) Add(L, MapGrass.PSunflower, x + Rand(-0.8f, 0.8f), z + Rand(-0.8f, 0.8f), 1f, toWorld);
            return;
        }
        // Hedgerows along the field borders, with gaps.
        bool border = In(WheatField, x, z, 2.2f) || In(WheatFieldBack, x, z, 2.2f) || In(SunflowerField, x, z, 2.2f);
        if (border && Mathf.PerlinNoise(x * 0.08f + 19f, z * 0.08f + 43f) > 0.35f)
        {
            Add(L, MapGrass.PShrub, x, z, 1f, toWorld);
            return;
        }

        float patch = Mathf.PerlinNoise(x * 0.04f + 3f, z * 0.04f + 9f);
        float wet = Mathf.PerlinNoise(x * 0.02f + 41f, z * 0.02f + 17f);
        float dry = Mathf.Max(Mathf.PerlinNoise(x * 0.03f + 77f, z * 0.03f + 5f), blight * 0.95f);

        if (blight > 0.9f)
        {
            if (Rand(0f, 1f) < 0.04f) Add(L, MapGrass.PDryBush, x, z, 1f, toWorld);
            return;
        }

        float scale = antZone ? 0.6f : 1f;
        float density = antZone ? 0.75f : 1f;
        int tufts = Mathf.RoundToInt((patch > 0.4f ? 1.5f + patch * 3f : 0.6f + patch) * density * (1f - blight * 0.6f));
        int kind = wet > 0.58f && blight < 0.2f ? MapGrass.PLush : MapGrass.PGreen;
        if (dry > 0.66f) tufts /= 2;
        for (int i = 0; i < tufts; i++) Add(L, kind, x + Rand(0f, cell), z + Rand(0f, cell), scale, toWorld);
        if (dry > 0.55f && Rand(0f, 1f) < 0.25f + (dry - 0.55f) * 2.5f) Add(L, MapGrass.PDry, x + Rand(0f, cell), z + Rand(0f, cell), scale, toWorld);
        float flowers = Mathf.PerlinNoise(x * 0.07f + 131f, z * 0.07f + 57f);
        if (flowers > 0.6f && dry < 0.6f && Rand(0f, 1f) < (flowers - 0.6f) * 3f) Add(L, MapGrass.PFlowers, x + Rand(0f, cell), z + Rand(0f, cell), scale, toWorld);
        if (Rand(0f, 1f) < 0.04f) Add(L, MapGrass.PPebble, x + Rand(0f, cell), z + Rand(0f, cell), 1f, toWorld);
        if (!antZone && Rand(0f, 1f) < (dry > 0.62f ? 0.012f : 0.006f))
            Add(L, dry > 0.62f ? MapGrass.PDryBush : MapGrass.PShrub, x, z, 1f, toWorld);
    }

    void Add(List<Matrix4x4>[] L, int k, float x, float z, float scale, Matrix4x4 toWorld)
    {
        var s = MapGrass.SizeRange[k];
        float w = Rand(s.x, s.y) * scale, h = Rand(s.z, s.w) * scale;
        L[k].Add(toWorld * Matrix4x4.TRS(new Vector3(x, 0f, z), Quaternion.Euler(0f, Rand(0f, 360f), 0f), new Vector3(w, h, w)));
    }

    // Field ground: the same tile and tint the PS1 terrain pass uses for this splat layer (Ps1WorldApplier).
    void BuildFieldGround(Vector4 r, string tileName, Color tint)
    {
        var tile = Ps1Style.Tile(tileName);
        if (tile == null) return;
        var plane = GameObject.CreatePrimitive(PrimitiveType.Plane);
        plane.name = "Field_" + tileName;
        Destroy(plane.GetComponent<Collider>());
        plane.transform.SetParent(root, false);
        float sx = r.z - r.x, sz = r.w - r.y;
        plane.transform.localPosition = new Vector3((r.x + r.z) * 0.5f, 0.04f, (r.y + r.w) * 0.5f);
        plane.transform.localScale = new Vector3(sx / 10f, 1f, sz / 10f);
        var m = Mat(tint, 0f);
        m.SetTexture("_BaseMap", tile);
        m.mainTexture = tile;
        m.SetTextureScale("_BaseMap", new Vector2(sx / GrassTileMeters, sz / GrassTileMeters));
        if (m.HasProperty("_WorldMap")) m.SetFloat("_WorldMap", 0f);
        if (m.HasProperty("_Grunge")) m.SetFloat("_Grunge", 0f);
        plane.GetComponent<Renderer>().sharedMaterial = m;
    }

    void DrawFoliage()
    {
        if (foliageBatches == null || foliageMat == null) return;
        var rp = new RenderParams(foliageMat)
        {
            camera = cam,
            shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off,
            receiveShadows = true,
            layer = gameObject.layer,
            // Culling box of the whole near patch (the default box is empty and may cull everything).
            worldBounds = new Bounds(root.position + new Vector3(0f, 2f, 80f), new Vector3(260f, 10f, 200f)),
        };
        for (int k = 0; k < foliageBatches.Length; k++)
        {
            var batches = foliageBatches[k];
            for (int b = 0; b < batches.Count; b++)
                Graphics.RenderMeshInstanced(rp, foliageMeshes[k], 0, batches[b], foliageCounts[k][b]);
        }
    }

    // MapGrass.Update sets the fade from the terrain's detail distance; the menu wants its whole near ground.
    void PushFoliageGlobals()
    {
        if (foliageBatches == null) return;
        Shader.SetGlobalVector(FoliageFadeId, new Vector4(MenuFoliageFadeStart, MenuFoliageFadeEnd, 0f, 0f));
        Shader.SetGlobalVector(FoliageWindId, MapGrass.Wind);
    }

    void DestroyFoliage()
    {
        if (foliageMeshes != null) foreach (var m in foliageMeshes) if (m != null) Destroy(m);
        if (foliageMat != null)
        {
            if (foliageMat.HasProperty("_BaseMap")) Destroy(foliageMat.GetTexture("_BaseMap"));
            Destroy(foliageMat);
        }
        foliageMeshes = null;
        foliageMat = null;
        foliageBatches = null;
    }
}
