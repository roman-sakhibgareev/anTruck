using UnityEngine;

// A flat grid slab away from the base for driving tests (like BeamNG's test ground): 1 m lines, bold 10 m lines.
// Built on first use; the F1 overlay teleports the truck onto it. Counts as hard road for grip.
public static class TestPolygon
{
    public const float Size = 800f;
    public const float Height = 600f;   // top surface, above the highest terrain
    static GameObject slab;

    public static Vector3 Centre => new Vector3(2400f, Height, 0f);

    public static bool Contains(Vector3 p) =>
        slab != null && p.y > Height - 5f && Mathf.Abs(p.x - Centre.x) < Size * 0.5f && Mathf.Abs(p.z - Centre.z) < Size * 0.5f;

    public static void Ensure()
    {
        if (slab != null) return;
        slab = Ps1Style.Primitive(PrimitiveType.Cube);
        slab.name = "TestPolygon";
        slab.transform.position = Centre - Vector3.up;
        slab.transform.localScale = new Vector3(Size, 2f, Size);
        var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        var mat = new Material(shader);
        var tex = MakeGrid();
        mat.mainTexture = tex;
        if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
        var tiling = new Vector2(Size / 10f, Size / 10f);
        mat.mainTextureScale = tiling;
        if (mat.HasProperty("_BaseMap")) mat.SetTextureScale("_BaseMap", tiling);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.05f);
        var renderer = slab.GetComponent<Renderer>();
        renderer.sharedMaterial = mat;
        // A debug surface must not shade the playable map as the sun moves.
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    // One tile = 10 m: 640 px, 64 px per metre.
    static Texture2D MakeGrid()
    {
        const int n = 640, cell = 64;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 8 };
        var px = new Color32[n * n];
        var baseCol = new Color32(52, 56, 62, 255);
        var minor = new Color32(92, 98, 108, 255);
        var major = new Color32(205, 210, 220, 255);
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                Color32 c = baseCol;
                if (x % cell < 2 || y % cell < 2) c = minor;
                if (x < 5 || y < 5) c = major;
                px[y * n + x] = c;
            }
        tex.SetPixels32(px);
        tex.Apply(true);
        return tex;
    }

    public static void TeleportTruck(DebugOptions options)
    {
        Ensure();
        options.TeleportTruck(Centre, true);
    }
}
