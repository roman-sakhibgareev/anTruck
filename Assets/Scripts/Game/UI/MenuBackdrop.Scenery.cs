using System.Collections.Generic;
using UnityEngine;

// The menu's world in depth: bright fields and a happy village up front, an infected village
// behind them, and (far back, MenuBackdrop.BuildHives) the horror hives in the haze. The ground
// is one big texture that turns from grass to blight with distance; the sky is a gradient quad
// that follows the camera (fog does not touch it).
public partial class MenuBackdrop
{
    const float GroundHalf = 1500f;
    static readonly Color Grass = new Color(0.30f, 0.52f, 0.17f);
    static readonly Color Blight = new Color(0.33f, 0.25f, 0.22f);
    static readonly Color Dead = new Color(0.19f, 0.10f, 0.13f);
    static readonly Color SkyTop = new Color(0.34f, 0.46f, 0.68f);

    MenuScenery scenery;
    Transform sky;
    readonly Dictionary<string, Material> propMats = new Dictionary<string, Material>();

    // ---------- Ground and sky ----------

    // The in-game grass tile (CPU copy; the asset itself is not readable) and its mean colour.
    Color[] grassTile;
    int grassTileW, grassTileH;
    Color grassBase = Grass;

    void LoadGrassTile()
    {
        var tile = Ps1Style.Tile("g_grass_mid");
        if (tile == null) return;
        var rt = RenderTexture.GetTemporary(tile.width, tile.height, 0);
        Graphics.Blit(tile, rt);
        var prev = RenderTexture.active;
        RenderTexture.active = rt;
        var copy = new Texture2D(tile.width, tile.height, TextureFormat.RGBA32, false);
        copy.ReadPixels(new Rect(0, 0, tile.width, tile.height), 0, 0);
        copy.Apply();
        RenderTexture.active = prev;
        RenderTexture.ReleaseTemporary(rt);
        grassTileW = copy.width;
        grassTileH = copy.height;
        grassTile = copy.GetPixels();
        Destroy(copy);
        Color sum = Color.black;
        foreach (var c in grassTile) sum += c;
        grassBase = sum / grassTile.Length;
        grassBase.a = 1f;
    }

    Material MakeGroundMaterial()
    {
        LoadGrassTile();
        const int w = 64, h = 1024;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, true);
        tex.wrapMode = TextureWrapMode.Clamp;
        var px = new Color[w * h];
        for (int y = 0; y < h; y++)
        {
            float z = -GroundHalf + (y + 0.5f) / h * 2f * GroundHalf;
            float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(85f, 160f, z));
            float b = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(180f, 420f, z));
            Color baseColor = Color.Lerp(Color.Lerp(grassBase, Blight, a), Dead, b);
            for (int x = 0; x < w; x++)
            {
                float n = Mathf.PerlinNoise(x * 0.35f, y * 0.06f) * 0.5f + Mathf.PerlinNoise(x * 1.7f, y * 0.4f) * 0.5f;
                px[y * w + x] = baseColor * (0.82f + 0.36f * n);
            }
        }
        tex.SetPixels(px);
        tex.Apply();
        Ps1WorldApplier.KeepFullSize(tex);
        var m = Mat(Color.white, 0f);
        m.SetTexture("_BaseMap", tex);
        m.mainTexture = tex;
        if (m.HasProperty("_WorldMap")) m.SetFloat("_WorldMap", 0f);
        if (m.HasProperty("_Grunge")) m.SetFloat("_Grunge", 0f);
        return m;
    }

    // Detailed ground around the diorama: the in-game point-sampled grass tile (6.25 m per tile, as on the map)
    // baked 1 texel = 1 tile pixel (0.195 m), with the same grass -> blight -> dead gradient as the far plane.
    // The detail fades out over the last 35 m of the patch so it blends into the flat far ground.
    const float NearHalfX = 100f, NearMinZ = -40f, NearMaxZ = 160f, GrassTileMeters = 6.25f, NearFade = 35f;

    Material MakeNearGroundMaterial()
    {
        if (grassTile == null) return null;
        int tw = grassTileW, th = grassTileH;
        float avgLum = Mathf.Max(0.01f, grassBase.grayscale);

        const int w = 1024, h = 1024;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, true);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Point;   // crisp tile pixels, like the PS1 terrain
        tex.anisoLevel = 8;
        var px = new Color[w * h];
        for (int y = 0; y < h; y++)
        {
            float z = Mathf.Lerp(NearMinZ, NearMaxZ, (y + 0.5f) / h);
            float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(85f, 160f, z));
            float b = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(180f, 420f, z));
            Color flat = Color.Lerp(Color.Lerp(grassBase, Blight, a), Dead, b);
            float edgeZ = Mathf.Min(z - NearMinZ, NearMaxZ - z);
            int ty = Mathf.FloorToInt(Mathf.Repeat(z / GrassTileMeters, 1f) * th) % th;
            for (int x = 0; x < w; x++)
            {
                float wx = Mathf.Lerp(-NearHalfX, NearHalfX, (x + 0.5f) / w);
                int tx = Mathf.FloorToInt(Mathf.Repeat(wx / GrassTileMeters, 1f) * tw) % tw;
                float detail = grassTile[ty * tw + tx].grayscale / avgLum;
                float edge = Mathf.Clamp01(Mathf.Min(edgeZ, NearHalfX - Mathf.Abs(wx)) / NearFade);
                px[y * w + x] = flat * Mathf.Lerp(1f, detail, edge);
            }
        }
        tex.SetPixels(px);
        tex.Apply();
        Ps1WorldApplier.KeepFullSize(tex);   // the PS1 pass would shrink it to 64 px and blur the tile detail away
        var m = Mat(Color.white, 0f);
        m.SetTexture("_BaseMap", tex);
        m.mainTexture = tex;
        // Not the PS1 world-tile mode: this texture maps by the plane's UVs.
        if (m.HasProperty("_WorldMap")) m.SetFloat("_WorldMap", 0f);
        if (m.HasProperty("_Grunge")) m.SetFloat("_Grunge", 0f);
        return m;
    }

    void BuildSky()
    {
        const int h = 256;
        var tex = new Texture2D(1, h, TextureFormat.RGB24, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        for (int y = 0; y < h; y++)
        {
            // Rows run from 200 m below the horizon to 1800 m above it (at the quad's distance).
            float height = y / (float)(h - 1) * SkyHeight - SkyBelow;
            float t = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 1100f, height));
            tex.SetPixel(0, y, Color.Lerp(FogColor, SkyTop, t));
        }
        tex.Apply();
        var quad = Ps1Style.Primitive(PrimitiveType.Quad);
        quad.name = "Sky";
        Destroy(quad.GetComponent<Collider>());
        quad.transform.SetParent(root, false);
        var mat = new Material(Shader.Find("Sprites/Default"));
        mat.mainTexture = tex;
        quad.GetComponent<Renderer>().sharedMaterial = mat;
        quad.transform.localScale = new Vector3(9000f, SkyHeight, 1f);
        sky = quad.transform;
    }

    const float SkyDistance = 2000f, SkyHeight = 2000f, SkyBelow = 200f;

    // Called every frame: in front of the camera (yaw only), the horizon at the camera's height.
    void UpdateSky()
    {
        if (sky == null) return;
        Vector3 fwd = cam.transform.forward;
        fwd.y = 0f;
        fwd = fwd.sqrMagnitude < 0.001f ? Vector3.forward : fwd.normalized;
        Vector3 pos = cam.transform.position + fwd * SkyDistance;
        pos.y = cam.transform.position.y - SkyBelow + SkyHeight * 0.5f;
        sky.position = pos;
        sky.rotation = Quaternion.LookRotation(fwd);
    }

    // ---------- Props ----------

    // FBX materials may not be URP ones: rebuild each with the same colour on the known shader.
    void Recolor(GameObject go, Color tint)
    {
        foreach (var r in go.GetComponentsInChildren<Renderer>(true))
        {
            var src = r.sharedMaterials;
            var dst = new Material[src.Length];
            for (int i = 0; i < src.Length; i++)
            {
                var m = src[i];
                string key = (m != null ? m.name : "none") + tint;
                if (!propMats.TryGetValue(key, out var mat))
                {
                    // Models carry their baked look (tile texture, no gloss): keep the material, tint a copy only when asked.
                    if (m != null && tint == Color.white) mat = m;
                    else if (m != null) { mat = new Material(m); mat.SetColor(BaseColorId, m.GetColor(BaseColorId) * tint); }
                    else mat = Mat(Color.gray * tint, 0f);
                    propMats[key] = mat;
                }
                dst[i] = mat;
            }
            r.sharedMaterials = dst;
        }
    }

    GameObject PlaceProp(GameObject prefab, Vector3 at, float yaw, float scale = 1f, float tilt = 0f, bool infected = false)
    {
        if (prefab == null) return null;
        var go = Instantiate(prefab, root, false);
        StripColliders(go);
        Recolor(go, infected ? new Color(0.68f, 0.5f, 0.6f, 1f) : Color.white);
        go.transform.localPosition = at;
        go.transform.localRotation = Quaternion.Euler(Rand(-tilt, tilt), yaw, Rand(-tilt, tilt));
        go.transform.localScale = Vector3.one * scale;
        return go;
    }

    GameObject Pick(GameObject[] list) => list != null && list.Length > 0 ? list[rng.Next(list.Length)] : null;

    void BuildScenery()
    {
        scenery = Resources.Load<MenuScenery>("MenuScenery");
        if (scenery == null)
        {
            Debug.LogWarning("MenuScenery asset missing (Tools > Truck Prototype > Build Menu Scenery): menu has no villages.");
            return;
        }
        BuildFields();
        BuildHappyVillage();
        BuildInfestedVillage();
    }

    // Crop patches and flowers all over the near countryside, except where the ants work.
    void BuildFields()
    {
        for (int i = 0; i < 70; i++)
        {
            float x = Rand(-120f, 170f), z = Rand(28f, 130f);
            if (x > -8f && x < 58f && z < 82f) continue;
            if (x > 105f && z > 60f) continue;      // blight side
            PlaceProp(Pick(scenery.happyFields), new Vector3(x, 0f, z), Rand(0f, 360f), Rand(1.3f, 2.4f));
        }
    }

    void BuildHappyVillage()
    {
        for (int i = 0; i < 7; i++)
        {
            float x = -70f + i * 28f + Rand(-4f, 4f), z = 80f + (i % 2) * 22f + Rand(-4f, 4f);
            float yaw = 180f + Rand(-25f, 25f);
            PlaceProp(Pick(scenery.happyHouses), new Vector3(x, 0f, z), yaw, 1.4f);
            // A picket fence and a few yard things in front of the house.
            for (int f = -1; f <= 1; f++)
                PlaceProp(scenery.happyExtras != null && scenery.happyExtras.Length > 0 ? scenery.happyExtras[0] : null,
                    new Vector3(x + f * 5.5f, 0f, z - 15f), 0f, 1.4f);
            PlaceProp(Pick(scenery.happyExtras), new Vector3(x + Rand(9f, 14f), 0f, z - Rand(3f, 10f)), Rand(0f, 360f), 1.4f);
        }
        for (int i = 0; i < 16; i++)
            PlaceProp(Pick(scenery.happyTrees), new Vector3(Rand(-90f, 100f), 0f, Rand(70f, 140f)), Rand(0f, 360f), Rand(1.3f, 2f));
    }

    // Dark bony spikes thrust out of the ground around an infected house.
    void AddSpikes(Vector3 at)
    {
        var mat = Mat(new Color(0.18f, 0.06f, 0.09f), 0.2f);
        for (int i = 0; i < 4; i++)
        {
            var spike = Ps1Style.Primitive(PrimitiveType.Capsule);
            Destroy(spike.GetComponent<Collider>());
            spike.transform.SetParent(root, false);
            float len = Rand(8f, 22f), thick = len * 0.07f;
            float a = Rand(0f, Mathf.PI * 2f), r = Rand(9f, 18f);
            Vector3 outward = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            spike.transform.localRotation = Quaternion.AngleAxis(Rand(10f, 35f), Vector3.Cross(Vector3.up, outward));
            spike.transform.localScale = new Vector3(thick, len * 0.5f, thick);
            spike.transform.localPosition = at + outward * r + spike.transform.localRotation * Vector3.up * len * 0.4f;
            spike.GetComponent<Renderer>().sharedMaterial = mat;
        }
    }

    // Same kind of village, gone wrong: ant-dirt houses at an angle, dead trees, mounds, and red
    // light leaking out of the ground.
    void BuildInfestedVillage()
    {
        for (int i = 0; i < 7; i++)
        {
            float x = 120f + i * 34f + Rand(-6f, 6f), z = 150f + (i % 3) * 22f + Rand(-6f, 6f);
            PlaceProp(Pick(scenery.infestedHouses), new Vector3(x, 0f, z), 180f + Rand(-40f, 40f), Rand(2.1f, 2.6f), 4f, true);
            AddSpikes(new Vector3(x, 0f, z));
        }
        for (int i = 0; i < 14; i++)
            PlaceProp(Pick(scenery.infestedTrees), new Vector3(Rand(100f, 340f), 0f, Rand(125f, 250f)), Rand(0f, 360f), Rand(2f, 3.2f), 0f, true);
        for (int i = 0; i < 40; i++)
            PlaceProp(Pick(scenery.infestedExtras), new Vector3(Rand(100f, 340f), 0f, Rand(125f, 255f)), Rand(0f, 360f), Rand(2f, 4.5f), 2f, true);
        // Blighted ground under the village: dark patches over the grass.
        var patch = Mat(new Color(0.22f, 0.13f, 0.14f), 0f);
        foreach (var d in new[] { new Vector4(215f, 185f, 260f, 150f), new Vector4(250f, 200f, 150f, 90f) })
        {
            var disc = Ps1Style.Primitive(PrimitiveType.Cylinder);
            Destroy(disc.GetComponent<Collider>());
            disc.transform.SetParent(root, false);
            // Raised well above the ground: at this distance a thin disc would z-fight with it.
            disc.transform.localPosition = new Vector3(d.x, 0.3f, d.y);
            disc.transform.localScale = new Vector3(d.z, 0.5f, d.w);
            disc.GetComponent<Renderer>().sharedMaterial = patch;
        }
        var red = new Color(0.9f, 0.16f, 0.18f);
        for (int i = 0; i < 5; i++)
        {
            var glow = new GameObject("InfectedGlow").AddComponent<Light>();
            glow.transform.SetParent(root, false);
            glow.transform.localPosition = new Vector3(130f + i * 48f + Rand(-10f, 10f), 4f, 175f + Rand(-15f, 25f));
            glow.type = LightType.Point;
            glow.color = red;
            glow.intensity = 14f;
            glow.range = 75f;
            glow.shadows = LightShadows.None;
        }
    }
}
