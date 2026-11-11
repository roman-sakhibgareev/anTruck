using UnityEngine;

// Camo paint of the base (BASE_REWORK.md): one small point-filtered blotch texture per variant, mapped in world
// space through a MaterialPropertyBlock so it needs no UVs and works on any wall / tower model.
public static class BasePaint
{
    static readonly Texture2D[] cache = new Texture2D[BaseUpgrades.Paints.Length];
    static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
    static readonly int WorldMapId = Shader.PropertyToID("_WorldMap");
    static readonly int TilingId = Shader.PropertyToID("_Tiling");
    const int Size = 64;

    public static Texture2D Texture(int paint)
    {
        paint = Mathf.Clamp(paint, 0, cache.Length - 1);
        if (paint == 0) return null;
        if (cache[paint] != null) return cache[paint];
        var p = BaseUpgrades.Paints[paint];
        var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false) { name = "BaseCamo" + paint, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat };
        var px = new Color[Size * Size];
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float n = Noise(x, y, 8, paint * 31) * 0.65f + Noise(x, y, 16, paint * 57 + 5) * 0.35f;
                float m = Noise(x, y, 8, paint * 91 + 17);
                Color c = n > 0.62f ? p.c : (m > 0.55f ? p.b : p.a);
                px[y * Size + x] = c;
            }
        tex.SetPixels(px);
        tex.Apply(false, true);
        cache[paint] = tex;
        return tex;
    }

    // Mk2 garage walls: grey reinforced panels with dark seams and rivets (world-mapped like the camo).
    static Texture2D panels;
    public static Texture2D GaragePanels()
    {
        if (panels != null) return panels;
        var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false) { name = "GaragePanels", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat };
        var px = new Color[Size * Size];
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                int lx = x % 32, ly = y % 16;                          // 2 m x 1 m panels at tiling 0.12
                float shade = 0.82f + Noise(x, y, 8, 301) * 0.14f;
                bool seam = lx == 0 || ly == 0;
                bool rivet = (lx == 3 || lx == 29) && (ly == 3 || ly == 13);
                float v = seam ? 0.36f : rivet ? 1.05f : shade;
                px[y * Size + x] = new Color(v * 0.95f, v * 0.98f, v, 1f);
            }
        tex.SetPixels(px);
        tex.Apply(false, true);
        return panels = tex;
    }

    // Applies the paint to a property block (paint 0 leaves it untouched: the material's own look).
    public static void Fill(MaterialPropertyBlock b, int paint)
    {
        var tex = Texture(paint);
        if (tex == null) return;
        b.SetTexture(BaseMapId, tex);
        b.SetFloat(WorldMapId, 1f);
        b.SetFloat(TilingId, 0.12f);
    }

    public static void FillGaragePanels(MaterialPropertyBlock b)
    {
        b.SetTexture(BaseMapId, GaragePanels());
        b.SetFloat(WorldMapId, 1f);
        b.SetFloat(TilingId, 0.12f);
    }

    // Tileable value noise: a cell grid of 'cells' x 'cells' random values, smoothly interpolated, wrapping at the edges.
    static float Noise(int x, int y, int cells, int seed)
    {
        float fx = (float)x / Size * cells, fy = (float)y / Size * cells;
        int x0 = Mathf.FloorToInt(fx), y0 = Mathf.FloorToInt(fy);
        float tx = Smooth(fx - x0), ty = Smooth(fy - y0);
        float a = Hash(x0 % cells, y0 % cells, seed), b = Hash((x0 + 1) % cells, y0 % cells, seed);
        float c = Hash(x0 % cells, (y0 + 1) % cells, seed), d = Hash((x0 + 1) % cells, (y0 + 1) % cells, seed);
        return Mathf.Lerp(Mathf.Lerp(a, b, tx), Mathf.Lerp(c, d, tx), ty);
    }

    static float Smooth(float t) => t * t * (3f - 2f * t);

    static float Hash(int x, int y, int seed)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * 2147483647);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
        }
    }
}
