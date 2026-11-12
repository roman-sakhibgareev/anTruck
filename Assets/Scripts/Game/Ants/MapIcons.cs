using System;
using UnityEngine;

// Map symbols (Docs/Design/MAP_INTEL.md). Saved in the map memory as a byte: append-only.
public enum MapIcon : byte
{
    Dot = 0, Ring = 1, Square = 2, Star = 3, Triangle = 4,
    Mound = 5,          // anthill (tinted by level)
    Ruins = 6,          // dead anthill
    Hive = 7,           // abomination hive
    Queen = 8,          // young queen on expedition
    Site = 9,           // her construction site (dashed ring)
    Swarm = 10,         // foragers / raid
    House = 11,         // village
    Town = 12,          // small town (flats)
    Factory = 13,
    Sanatorium = 14,
    Institute = 15,
    Pump = 16,          // fuel pump
    Cache = 17,         // weapon cache
    Outpost = 18,       // our outpost (flag)
    Radar = 19,         // base radar dish
    Flare = 20,         // survivors' signal flare
    ThinRing = 21,      // big rings (ant towns, nuke radius, radar range): thin, no outline
    Truck = 22,         // a parked truck (side view: bed, cab, wheels)
    HiveB = 23,         // class B giant hive: hexagon with a centre dot
    HiveC = 24,
    Boss = 25,          // ant boss / its gestating cocoon (skull-like star)
         // class C giant hive: solid hexagon with a small hole
    Count
}

// Procedural 64 px sprites for the map: white shape with a black outline, so a tint colours the shape and the
// outline stays dark and readable on any ground. Built once, on first use.
public static class MapIcons
{
    const int Res = 64;
    const float Outline = 0.14f;        // in shape units ([-1, 1] across the sprite)
    static Sprite[] sprites;

    static Sprite hairline;

    // A ring of about 'thicknessPx' at any drawn size (the radar reach is ~1000 px across on the zoomed map).
    public static Sprite Ring(float drawnPx)
    {
        if (drawnPx < 140f) return Get(MapIcon.ThinRing);
        if (hairline == null)
        {
            const int res = 512;
            var tex = new Texture2D(res, res, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, name = "MapRingHair" };
            var px = new Color32[res * res];
            for (int y = 0; y < res; y++)
            for (int x = 0; x < res; x++)
            {
                float dx = (x + 0.5f) / res * 2f - 1f, dy = (y + 0.5f) / res * 2f - 1f;
                float r = Mathf.Sqrt(dx * dx + dy * dy) * res * 0.5f;            // pixels from the centre
                float a = Mathf.Clamp01(1f - Mathf.Abs(r - (res * 0.5f - 3f)) / 1.6f);
                px[y * res + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            hairline = Sprite.Create(tex, new Rect(0, 0, res, res), new Vector2(0.5f, 0.5f));
        }
        return hairline;
    }

    public static Sprite Get(MapIcon icon)
    {
        if (sprites == null) sprites = new Sprite[(int)MapIcon.Count];
        int i = (int)icon;
        if (i < 0 || i >= sprites.Length) i = 0;
        if (sprites[i] == null) sprites[i] = Build((MapIcon)i);
        return sprites[i];
    }

    static Sprite Build(MapIcon icon)
    {
        switch (icon)
        {
            case MapIcon.Ring: return Make((x, y) => { float r = Len(x, y); return r > 0.5f && r < 0.74f; });
            case MapIcon.ThinRing: return Make((x, y) => { float r = Len(x, y); return r > 0.88f && r < 0.98f; }, 0f);
            case MapIcon.Square: return Make((x, y) => Box(x, y, 0f, 0f, 0.66f, 0.66f));
            case MapIcon.Star: return Make((x, y) => StarShape(x, y, 0.86f, 0.38f));
            case MapIcon.Flare: return Make((x, y) => StarShape(x, y, 0.86f, 0.24f) || Len(x, y) < 0.3f);
            case MapIcon.Triangle: return Make((x, y) => Tri(x, y, 0f, 0.84f, -0.66f, -0.74f, 0.66f, -0.74f));
            case MapIcon.Mound:
                return Make((x, y) =>
                {
                    bool dome = y > -0.62f && Ell(x, y, 0f, -0.62f, 0.82f, 1.25f);
                    bool hole = Ell(x, y, 0f, -0.5f, 0.22f, 0.26f);
                    return dome && !hole;
                });
            case MapIcon.Ruins:
                return Make((x, y) =>
                {
                    bool dome = y > -0.55f && Ell(x, y, 0f, -0.55f, 0.86f, 0.8f);
                    bool crack = Mathf.Abs(x - 0.18f * Mathf.Sin(y * 9f)) < 0.09f;
                    return dome && !crack;
                });
            case MapIcon.Hive:
                return Make((x, y) => Hex(x, y, 0.8f) && !Hex(x, y, 0.3f));
            case MapIcon.HiveB:
                return Make((x, y) => Hex(x, y, 0.8f) && (!Hex(x, y, 0.55f) || Len(x, y) < 0.22f));
            case MapIcon.HiveC:
                return Make((x, y) => Hex(x, y, 0.8f) && !Hex(x, y, 0.2f));
            case MapIcon.Boss:
                return Make((x, y) => (StarShape(x, y, 0.92f, 0.5f) && Len(x, y) > 0.16f));
            case MapIcon.Queen:
                return Make((x, y) =>
                    Box(x, y, 0f, -0.42f, 0.7f, 0.24f)
                    || Tri(x, y, -0.7f, -0.2f, -0.3f, -0.2f, -0.62f, 0.62f)
                    || Tri(x, y, -0.28f, -0.2f, 0.28f, -0.2f, 0f, 0.8f)
                    || Tri(x, y, 0.3f, -0.2f, 0.7f, -0.2f, 0.62f, 0.62f));
            case MapIcon.Site:
                return Make((x, y) =>
                {
                    float r = Len(x, y);
                    if (r < 0.52f || r > 0.76f) return false;
                    float a = Mathf.Atan2(y, x) + Mathf.PI;
                    return Mathf.Repeat(a, Mathf.PI / 4f) < Mathf.PI / 6.5f;
                });
            case MapIcon.Swarm:
                return Make((x, y) => Len(x, y) < 0.7f);   // one dot (size = headcount); it was three dots, which read as noise
            case MapIcon.House:
                return Make((x, y) =>
                {
                    bool body = Box(x, y, 0f, -0.32f, 0.56f, 0.42f);
                    bool roof = Tri(x, y, -0.8f, 0.1f, 0.8f, 0.1f, 0f, 0.8f);
                    bool door = Box(x, y, 0f, -0.5f, 0.15f, 0.25f);
                    return (body || roof) && !door;
                });
            case MapIcon.Town:
                return Make((x, y) =>
                {
                    bool tall = Box(x, y, -0.3f, -0.05f, 0.34f, 0.72f);
                    bool low = Box(x, y, 0.42f, -0.36f, 0.32f, 0.42f);
                    bool win = (Box(x, y, -0.3f, 0.35f, 0.14f, 0.1f) || Box(x, y, -0.3f, 0f, 0.14f, 0.1f) || Box(x, y, -0.3f, -0.35f, 0.14f, 0.1f)
                                || Box(x, y, 0.42f, -0.3f, 0.12f, 0.1f));
                    return (tall || low) && !win;
                });
            case MapIcon.Factory:
                return Make((x, y) =>
                {
                    bool body = Box(x, y, 0f, -0.36f, 0.8f, 0.38f);
                    bool teeth = Tri(x, y, -0.8f, 0f, -0.3f, 0f, -0.8f, 0.42f) || Tri(x, y, -0.3f, 0f, 0.2f, 0f, -0.3f, 0.42f);
                    bool chimney = Box(x, y, 0.5f, 0.3f, 0.13f, 0.56f);
                    return body || teeth || chimney;
                });
            case MapIcon.Sanatorium:
                return Make((x, y) =>
                {
                    bool body = Box(x, y, 0f, -0.1f, 0.74f, 0.66f);
                    bool cross = Box(x, y, 0f, -0.1f, 0.13f, 0.45f) || Box(x, y, 0f, -0.1f, 0.45f, 0.13f);
                    return body && !cross;
                });
            case MapIcon.Institute:
                return Make((x, y) =>
                {
                    bool body = Box(x, y, 0f, -0.42f, 0.76f, 0.34f);
                    bool dome = y > -0.1f && Len(x, y + 0.1f) < 0.5f;
                    bool mast = Box(x, y, 0f, 0.58f, 0.06f, 0.3f);
                    bool win = Box(x, y, -0.4f, -0.45f, 0.12f, 0.12f) || Box(x, y, 0.4f, -0.45f, 0.12f, 0.12f);
                    return (body || dome || mast) && !win;
                });
            case MapIcon.Pump:
                return Make((x, y) => Len(x, y + 0.26f) < 0.5f || Tri(x, y, -0.44f, -0.04f, 0.44f, -0.04f, 0f, 0.84f));
            case MapIcon.Cache:
                return Make((x, y) =>
                {
                    bool box = Box(x, y, 0f, 0f, 0.66f, 0.56f);
                    bool slats = Mathf.Abs(x - y * 1.15f) < 0.09f || Mathf.Abs(x + y * 1.15f) < 0.09f || Mathf.Abs(Mathf.Abs(y) - 0.56f) < 0.06f;
                    return box && !slats;
                });
            case MapIcon.Outpost:
                return Make((x, y) => Box(x, y, -0.54f, 0f, 0.08f, 0.82f) || Tri(x, y, -0.46f, 0.82f, -0.46f, 0.02f, 0.76f, 0.42f));
            case MapIcon.Radar:
                return Make((x, y) =>
                {
                    // Dish: a disc cut by a tilted line, on a stand, with the feed horn.
                    float dx = x + 0.08f, dy = y - 0.22f;
                    bool dish = Len(dx, dy) < 0.62f && (dx * 0.7f - dy * 0.7f) < -0.12f;
                    bool stand = Tri(x, y, -0.32f, -0.82f, 0.32f, -0.82f, 0f, -0.05f);
                    bool feed = Len(x - 0.34f, y + 0.02f) < 0.12f;
                    return dish || stand || feed;
                });
            case MapIcon.Truck:
                return Make((x, y) =>
                {
                    bool bed = Box(x, y, -0.36f, 0.12f, 0.46f, 0.3f);
                    bool cab = Box(x, y, 0.5f, 0.02f, 0.3f, 0.4f);
                    bool frame = Box(x, y, 0f, -0.2f, 0.84f, 0.1f);
                    bool wheels = Len(x + 0.46f, y + 0.4f) < 0.22f || Len(x - 0.5f, y + 0.4f) < 0.22f;
                    bool window = Box(x, y, 0.58f, 0.12f, 0.14f, 0.15f);
                    return (bed || cab || frame || wheels) && !window;
                });
            default: return Make((x, y) => Len(x, y) < 0.64f);
        }
    }

    // ---------- shape helpers (shape units: x right, y up, [-1, 1]) ----------

    static float Len(float x, float y) => Mathf.Sqrt(x * x + y * y);

    static bool Box(float x, float y, float cx, float cy, float hx, float hy) => Mathf.Abs(x - cx) <= hx && Mathf.Abs(y - cy) <= hy;

    static bool Ell(float x, float y, float cx, float cy, float rx, float ry)
    {
        float u = (x - cx) / rx, v = (y - cy) / ry;
        return u * u + v * v <= 1f;
    }

    static bool Tri(float x, float y, float ax, float ay, float bx, float by, float cx, float cy)
    {
        float d1 = (x - bx) * (ay - by) - (ax - bx) * (y - by);
        float d2 = (x - cx) * (by - cy) - (bx - cx) * (y - cy);
        float d3 = (x - ax) * (cy - ay) - (cx - ax) * (y - ay);
        bool neg = d1 < 0f || d2 < 0f || d3 < 0f, pos = d1 > 0f || d2 > 0f || d3 > 0f;
        return !(neg && pos);
    }

    static bool Hex(float x, float y, float r)
    {
        x = Mathf.Abs(x); y = Mathf.Abs(y);
        return y <= r * 0.866f && x * 0.866f + y * 0.5f <= r * 0.866f;
    }

    // Five-pointed star, tip up: point-in-polygon over its 10 corners.
    static bool StarShape(float x, float y, float outer, float inner)
    {
        bool inPoly = false;
        for (int i = 0, j = 9; i < 10; j = i++)
        {
            float ri = (i & 1) == 0 ? outer : inner, rj = (j & 1) == 0 ? outer : inner;
            float ai = Mathf.PI * 0.5f + i * Mathf.PI / 5f, aj = Mathf.PI * 0.5f + j * Mathf.PI / 5f;
            float xi = Mathf.Cos(ai) * ri, yi = Mathf.Sin(ai) * ri - 0.06f, xj = Mathf.Cos(aj) * rj, yj = Mathf.Sin(aj) * rj - 0.06f;
            if ((yi > y) != (yj > y) && x < (xj - xi) * (y - yi) / (yj - yi) + xi) inPoly = !inPoly;
        }
        return inPoly;
    }

    // White fill (3x3 supersampled) plus a black outline ring around it; alpha covers both.
    static Sprite Make(Func<float, float, bool> inside, float outline = Outline)
    {
        var tex = new Texture2D(Res, Res, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, name = "MapIcon" };
        var px = new Color32[Res * Res];
        float k = 2f / Res;
        for (int py = 0; py < Res; py++)
        for (int pxi = 0; pxi < Res; pxi++)
        {
            float cx = (pxi + 0.5f) * k - 1f, cy = (py + 0.5f) * k - 1f;
            int hits = 0;
            for (int sy = 0; sy < 3; sy++)
            for (int sx = 0; sx < 3; sx++)
                if (inside(cx + (sx - 1) * k / 3f, cy + (sy - 1) * k / 3f)) hits++;
            float fill = hits / 9f;
            float ring = 0f;
            if (fill < 1f && outline > 0f)
            {
                int near = 0;
                for (int d = 0; d < 16 && near == 0; d++)
                {
                    float a = d * Mathf.PI / 8f;
                    float ox = Mathf.Cos(a), oy = Mathf.Sin(a);
                    if (inside(cx + ox * outline, cy + oy * outline) || inside(cx + ox * outline * 0.5f, cy + oy * outline * 0.5f)) near++;
                }
                ring = near > 0 ? 0.92f : 0f;
            }
            byte c = (byte)Mathf.RoundToInt(fill * 255f);
            byte alpha = (byte)Mathf.RoundToInt(Mathf.Max(fill, ring) * 255f);
            px[py * Res + pxi] = new Color32(c, c, c, alpha);
        }
        tex.SetPixels32(px);
        tex.Apply(false, true);
        return Sprite.Create(tex, new Rect(0, 0, Res, Res), new Vector2(0.5f, 0.5f));
    }
}
