using System.Collections.Generic;
using UnityEngine;

// Procedural placeholder art for the Soviet-style UI: worn painted metal plates, yellowed
// paper cards, ant droppings and a tiny top-down ant. Everything is generated once, cached,
// and meant to be replaced by hand-painted textures later (the sprite keys stay the same).
static class SovietTextures
{
    static readonly Dictionary<string, Sprite> cache = new Dictionary<string, Sprite>();

    // ---------- noise ----------

    static float Hash(int x, int y, int seed)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * 982451653);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xFFFFFF) / (float)0xFFFFFF;
        }
    }

    static float ValueNoise(float x, float y, int seed)
    {
        int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y);
        float fx = x - xi, fy = y - yi;
        fx = fx * fx * (3f - 2f * fx);
        fy = fy * fy * (3f - 2f * fy);
        float a = Hash(xi, yi, seed), b = Hash(xi + 1, yi, seed);
        float c = Hash(xi, yi + 1, seed), d = Hash(xi + 1, yi + 1, seed);
        return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
    }

    static float Fbm(float x, float y, int seed, int octaves)
    {
        float sum = 0f, amp = 0.5f, norm = 0f;
        for (int i = 0; i < octaves; i++)
        {
            sum += ValueNoise(x, y, seed + i * 31) * amp;
            norm += amp;
            x *= 2f; y *= 2f; amp *= 0.5f;
        }
        return sum / norm;
    }

    static Texture2D NewTexture(int w, int h)
    {
        return new Texture2D(w, h, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
            hideFlags = HideFlags.HideAndDontSave,
        };
    }

    // border = (left, bottom, right, top) in pixels; the texture is drawn 1:1 on a 100-ppu canvas.
    static Sprite ToSprite(Texture2D tex, Color[] pixels, Vector4 border)
    {
        tex.SetPixels(pixels);
        tex.Apply(false, false);
        var sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);
        sprite.hideFlags = HideFlags.HideAndDontSave;
        return sprite;
    }

    static Color Shade(Color c, float k) => new Color(Mathf.Clamp01(c.r * k), Mathf.Clamp01(c.g * k), Mathf.Clamp01(c.b * k), c.a);

    // ---------- painted metal ----------

    // Scuffed sheet metal: brushed grain, bevelled edge, groove frame, paint chips down to bare
    // steel and rust, corner rivets, scratches and optional chewed-off corners.
    public static Sprite Metal(string key, int w, int h, int seed, Color lo, Color hi, int border, bool rivets, float chips, int bites)
    {
        if (cache.TryGetValue(key, out var cached)) return cached;
        var tex = NewTexture(w, h);
        var px = new Color[w * h];
        var steel = new Color(0.50f, 0.50f, 0.47f);
        var rust = new Color(0.43f, 0.21f, 0.09f);
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int d = Mathf.Min(Mathf.Min(x, y), Mathf.Min(w - 1 - x, h - 1 - y));
                var c = Color.Lerp(lo, hi, Fbm(x * 0.045f, y * 0.045f, seed, 4));
                float grain = (Hash(0, y, seed + 11) - 0.5f) * 0.07f + (Hash(x, y, seed) - 0.5f) * 0.05f;
                c = new Color(c.r + grain, c.g + grain, c.b + grain, 1f);

                if (d < 2) c = new Color(0.05f, 0.05f, 0.04f, 1f);
                else if (d < 5) c = Shade(c, (d == x || d == h - 1 - y) ? 1.28f : 0.72f);
                if (border >= 14)
                {
                    if (d >= border - 8 && d < border - 6) c = Shade(c, 0.68f);
                    else if (d >= border - 6 && d < border - 5) c = Shade(c, 1.15f);
                }

                float chip = Fbm(x * 0.11f, y * 0.11f, seed + 7, 3) + Mathf.Clamp01(1f - d / (border * 1.6f)) * 0.08f * chips;
                float thr = 0.77f - 0.03f * chips;
                if (chip > thr + 0.05f) c = Color.Lerp(c, rust, 0.8f);
                else if (chip > thr) c = Color.Lerp(c, steel, 0.85f);

                // Rust running down from the top edge.
                float s = Fbm(x * 0.35f, y * 0.025f, seed + 3, 3);
                float a = Mathf.Clamp01((s - 0.66f) * 4f) * (0.35f + 0.65f * y / h) * 0.5f;
                px[y * w + x] = Color.Lerp(c, rust, a);
            }
        }

        if (rivets)
        {
            float o = border * 0.5f, r = Mathf.Max(3f, border * 0.2f);
            DrawRivet(px, w, h, o, o, r);
            DrawRivet(px, w, h, w - 1 - o, o, r);
            DrawRivet(px, w, h, o, h - 1 - o, r);
            DrawRivet(px, w, h, w - 1 - o, h - 1 - o, r);
        }

        var rng = new System.Random(seed);
        for (int i = 0; i < Mathf.Max(6, w * h / 1400); i++)
        {
            float sx = rng.Next(w), sy = rng.Next(h);
            float ang = (float)(rng.NextDouble() * Mathf.PI * 2.0);
            int len = rng.Next(8, 40);
            for (int t = 0; t < len; t++)
            {
                int ix = Mathf.RoundToInt(sx + Mathf.Cos(ang) * t), iy = Mathf.RoundToInt(sy + Mathf.Sin(ang) * t);
                if (ix < 0 || iy < 0 || ix >= w || iy >= h) break;
                px[iy * w + ix] = Color.Lerp(px[iy * w + ix], new Color(0.75f, 0.72f, 0.62f), 0.17f);
            }
        }

        for (int k = 0; k < bites; k++) Bite(px, w, h, seed, k, rng.Next(4));

        var sprite = ToSprite(tex, px, new Vector4(border, border, border, border));
        cache[key] = sprite;
        return sprite;
    }

    static void DrawRivet(Color[] px, int w, int h, float cx, float cy, float r)
    {
        for (int y = Mathf.FloorToInt(cy - r - 1); y <= Mathf.CeilToInt(cy + r + 1); y++)
        {
            for (int x = Mathf.FloorToInt(cx - r - 1); x <= Mathf.CeilToInt(cx + r + 1); x++)
            {
                if (x < 0 || y < 0 || x >= w || y >= h) continue;
                float dist = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                if (dist > r + 1f) continue;
                float lit = (-(x - cx) + (y - cy)) / (2f * r);
                var c = dist > r * 0.8f ? new Color(0.09f, 0.09f, 0.08f) : Color.Lerp(new Color(0.3f, 0.3f, 0.28f), new Color(0.75f, 0.74f, 0.68f), 0.5f + 0.45f * lit);
                px[y * w + x] = Color.Lerp(px[y * w + x], c, Mathf.Clamp01(r + 1f - dist));
            }
        }
    }

    // A ragged bite out of one corner: the plate looks chewed by ants.
    static void Bite(Color[] px, int w, int h, int seed, int k, int corner)
    {
        float cx = (corner & 1) == 0 ? 1f : w - 2f;
        float cy = (corner & 2) == 0 ? 1f : h - 2f;
        float r = 6f + Hash(k, corner, seed) * 6f;
        int reach = Mathf.CeilToInt(r * 1.4f) + 2;
        for (int y = Mathf.Max(0, (int)cy - reach); y <= Mathf.Min(h - 1, (int)cy + reach); y++)
        {
            for (int x = Mathf.Max(0, (int)cx - reach); x <= Mathf.Min(w - 1, (int)cx + reach); x++)
            {
                float dx = x - cx, dy = y - cy;
                float dist = Mathf.Sqrt(dx * dx + dy * dy);
                float ang = Mathf.Atan2(dy, dx);
                float rr = r * (0.75f + 0.5f * Hash(Mathf.RoundToInt(ang * 5f), k, seed + 5));
                if (dist < rr) px[y * w + x] = new Color(0f, 0f, 0f, 0f);
                else if (dist < rr + 2f) px[y * w + x] = Shade(px[y * w + x], 0.45f);
            }
        }
    }

    // ---------- yellowed paper ----------

    // Poster card: stained cream paper, folded crease, scorched edges and a red header band of
    // `header` pixels at the top. Slice the sprite with a top border of header + 6.
    public static Sprite Paper(string key, int w, int h, int seed, int header)
    {
        if (cache.TryGetValue(key, out var cached)) return cached;
        var tex = NewTexture(w, h);
        var px = new Color[w * h];
        var brown = new Color(0.50f, 0.34f, 0.15f);
        var rng = new System.Random(seed);
        float ringX = rng.Next(w / 4, w * 3 / 4), ringY = rng.Next(h / 4, h * 3 / 4), ringR = 22f;
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int d = Mathf.Min(Mathf.Min(x, y), Mathf.Min(w - 1 - x, h - 1 - y));
                var c = Color.Lerp(new Color(0.78f, 0.70f, 0.50f), new Color(0.91f, 0.85f, 0.67f), Fbm(x * 0.035f, y * 0.035f, seed, 3));
                float fiber = (Hash(x, y, seed) - 0.5f) * 0.06f + (Hash(x / 9, y, seed + 2) - 0.5f) * 0.04f;
                c = new Color(c.r + fiber, c.g + fiber, c.b + fiber, 1f);

                float stain = Fbm(x * 0.02f, y * 0.02f, seed + 5, 3);
                if (stain > 0.6f) c = Color.Lerp(c, brown, Mathf.Clamp01((stain - 0.6f) * 3f));
                float ring = Mathf.Abs(Mathf.Sqrt((x - ringX) * (x - ringX) + (y - ringY) * (y - ringY)) - ringR);
                if (ring < 1.8f) c = Color.Lerp(c, brown, 0.35f);

                if (Mathf.Abs(x - w / 2) <= 1) c = Shade(c, x == w / 2 ? 0.86f : 1.06f);
                if (Mathf.Abs(y - (h - header) / 2) <= 1) c = Shade(c, y == (h - header) / 2 ? 0.88f : 1.05f);

                if (d < 14) c = Shade(c, 0.7f + 0.3f * d / 14f);
                if (d < 2) c = new Color(0.1f, 0.08f, 0.05f, 1f);

                if (y >= h - header && d >= 2)
                {
                    var red = new Color(0.64f, 0.10f, 0.07f);
                    float n = (Hash(x, y, seed + 9) - 0.5f) * 0.1f + (Fbm(x * 0.08f, y * 0.08f, seed + 4, 3) - 0.5f) * 0.25f;
                    c = new Color(red.r + n, red.g + n * 0.4f, red.b + n * 0.4f, 1f);
                    if (y == h - header) c = new Color(0.12f, 0.03f, 0.02f, 1f);
                }
                else if (y == h - header - 4 || y == h - header - 5)
                {
                    c = Color.Lerp(c, new Color(0.64f, 0.10f, 0.07f), 0.85f);
                }
                px[y * w + x] = c;
            }
        }
        var sprite = ToSprite(tex, px, new Vector4(18, 18, 18, header + 6));
        cache[key] = sprite;
        return sprite;
    }

    // ---------- ant droppings ----------

    // A few dark pellets with a gloss highlight and a faint yellow-brown acid stain around them.
    public static Sprite Dropping(int variant)
    {
        variant = Mathf.Abs(variant) % 4;
        string key = "dropping" + variant;
        if (cache.TryGetValue(key, out var cached)) return cached;
        const int size = 32;
        var tex = NewTexture(size, size);
        var px = new Color[size * size];
        var rng = new System.Random(300 + variant);
        int blobs = 2 + variant % 3;
        var centres = new Vector3[blobs];
        for (int i = 0; i < blobs; i++)
            centres[i] = new Vector3(16f + (float)(rng.NextDouble() - 0.5) * 12f, 16f + (float)(rng.NextDouble() - 0.5) * 12f, 3f + (float)rng.NextDouble() * 3f);
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float stainDist = Mathf.Sqrt((x - 16f) * (x - 16f) + (y - 16f) * (y - 16f));
                float stain = Mathf.Clamp01(1f - stainDist / (11f + Hash(Mathf.RoundToInt(Mathf.Atan2(y - 16f, x - 16f) * 3f), variant, 4) * 3f)) * 0.3f;
                var c = new Color(0.55f, 0.36f, 0.12f, stain);
                foreach (var b in centres)
                {
                    float dist = Mathf.Sqrt((x - b.x) * (x - b.x) + (y - b.y) * (y - b.y));
                    float cover = Mathf.Clamp01(b.z + 0.6f - dist);
                    if (cover <= 0f) continue;
                    float lit = Mathf.Clamp01(1f - Mathf.Sqrt((x - b.x + b.z * 0.35f) * (x - b.x + b.z * 0.35f) + (y - b.y - b.z * 0.35f) * (y - b.y - b.z * 0.35f)) / (b.z * 0.6f));
                    var blob = Color.Lerp(new Color(0.11f, 0.065f, 0.035f), new Color(0.42f, 0.30f, 0.20f), lit * lit);
                    c = Color.Lerp(c, new Color(blob.r, blob.g, blob.b, 1f), cover);
                    c.a = Mathf.Max(c.a, cover);
                }
                px[y * size + x] = c;
            }
        }
        var sprite = ToSprite(tex, px, Vector4.zero);
        cache[key] = sprite;
        return sprite;
    }

    // ---------- ant ----------

    // Two walk frames of a 32x32 ant seen from above, head towards +Y.
    public static Sprite Ant(int frame)
    {
        frame &= 1;
        string key = "ant" + frame;
        if (cache.TryGetValue(key, out var cached)) return cached;
        const int size = 32;
        var tex = NewTexture(size, size);
        var px = new Color[size * size];

        var segments = new List<(Vector2 a, Vector2 b)>();
        for (int side = -1; side <= 1; side += 2)
        {
            for (int pair = 0; pair < 3; pair++)
            {
                float y = 21.5f - pair * 2.4f;
                float swing = ((pair + frame) % 2 == 0 ? 2.2f : -2.2f);
                var knee = new Vector2(16f + side * 6f, y + 2.5f + swing * 0.5f);
                var foot = new Vector2(16f + side * 10f, y + (pair - 1) * 4f + swing);
                segments.Add((new Vector2(16f + side * 1.5f, y), knee));
                segments.Add((knee, foot));
            }
            segments.Add((new Vector2(16f + side * 1.2f, 28.5f), new Vector2(16f + side * 3f, 30.5f)));
            segments.Add((new Vector2(16f + side * 3f, 30.5f), new Vector2(16f + side * 5f, 31f)));
        }

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                var p = new Vector2(x + 0.5f, y + 0.5f);
                float legDist = 99f;
                foreach (var s in segments) legDist = Mathf.Min(legDist, SegDist(p, s.a, s.b));
                float cover = Mathf.Clamp01(1.1f - legDist / 0.85f);
                var c = new Color(0.10f, 0.05f, 0.03f, 1f);

                float head = Ellipse(p, 16f, 26f, 3.1f, 3.1f);
                float thorax = Ellipse(p, 16f, 20f, 2.6f, 4.2f);
                float abdomen = Ellipse(p, 16f, 10.5f, 4.4f, 6.4f);
                float body = Mathf.Max(head, Mathf.Max(thorax, abdomen));
                if (body > 0f)
                {
                    float shine = Mathf.Clamp01(1f - ((p.x - 14.5f) * (p.x - 14.5f) + (p.y - 12f) * (p.y - 12f)) / 30f);
                    c = Color.Lerp(new Color(0.16f, 0.07f, 0.04f), new Color(0.40f, 0.20f, 0.10f), shine * 0.6f * (abdomen > 0f ? 1f : 0.3f));
                    cover = Mathf.Max(cover, body);
                }
                c.a = cover;
                px[y * size + x] = c;
            }
        }
        var sprite = ToSprite(tex, px, Vector4.zero);
        cache[key] = sprite;
        return sprite;
    }

    // ---------- squashed ant goo ----------

    static readonly Color GooDark = new Color(0.30f, 0.38f, 0.05f);
    static readonly Color GooLight = new Color(0.62f, 0.72f, 0.14f);

    // Top-down splat: wobbly puddle, flung droplets and a few streaks, 96x96.
    public static Sprite Splat(int variant)
    {
        variant = Mathf.Abs(variant) % 3;
        string key = "splat" + variant;
        if (cache.TryGetValue(key, out var cached)) return cached;
        const int size = 96;
        var tex = NewTexture(size, size);
        var px = new Color[size * size];
        var rng = new System.Random(900 + variant);
        float c = size * 0.5f;
        var drops = new List<Vector3>();
        for (int i = 0; i < 14; i++)
        {
            float a = (float)(rng.NextDouble() * Mathf.PI * 2.0);
            float d = 20f + (float)rng.NextDouble() * 24f;
            drops.Add(new Vector3(c + Mathf.Cos(a) * d, c + Mathf.Sin(a) * d, 1.4f + (float)rng.NextDouble() * 3.2f));
        }
        var streaks = new List<(Vector2 a, Vector2 b)>();
        for (int i = 0; i < 6; i++)
        {
            float a = (float)(rng.NextDouble() * Mathf.PI * 2.0);
            float len = 22f + (float)rng.NextDouble() * 20f;
            streaks.Add((new Vector2(c, c), new Vector2(c + Mathf.Cos(a) * len, c + Mathf.Sin(a) * len)));
        }
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = x - c, dy = y - c;
                float dist = Mathf.Sqrt(dx * dx + dy * dy);
                float ang = Mathf.Atan2(dy, dx);
                float rr = 14f + 6f * Hash(Mathf.RoundToInt(ang * 4f), variant, 77) + 3f * Mathf.Sin(ang * 5f + variant);
                float cover = Mathf.Clamp01(rr + 0.7f - dist);
                float depth = Mathf.Clamp01(1f - dist / rr);
                foreach (var d in drops)
                {
                    float dd = Mathf.Sqrt((x - d.x) * (x - d.x) + (y - d.y) * (y - d.y));
                    float cv = Mathf.Clamp01(d.z + 0.7f - dd);
                    if (cv > cover) { cover = cv; depth = Mathf.Clamp01(1f - dd / d.z) * 0.8f; }
                }
                foreach (var s in streaks)
                {
                    float sd = SegDist(new Vector2(x, y), s.a, s.b);
                    float cv = Mathf.Clamp01(1.9f - sd) * (1f - Vector2.Distance(new Vector2(x, y), s.a) / 60f);
                    if (cv > cover) { cover = cv; depth = 0.35f; }
                }
                var col = Color.Lerp(GooDark, GooLight, depth);
                float shine = Mathf.Clamp01(1f - ((x - c + 4f) * (x - c + 4f) + (y - c - 4f) * (y - c - 4f)) / 40f);
                col = Color.Lerp(col, new Color(0.95f, 1f, 0.7f), shine * 0.55f * depth);
                col.a = cover;
                px[y * size + x] = col;
            }
        }
        var sprite = ToSprite(tex, px, Vector4.zero);
        cache[key] = sprite;
        return sprite;
    }

    // Vertical drip: rounded tip at the bottom, transparent fade at the top; sliced (0, 5, 0, 8), stretch the height.
    public static Sprite Drip()
    {
        if (cache.TryGetValue("drip", out var cached)) return cached;
        const int w = 8, h = 32;
        var tex = NewTexture(w, h);
        var px = new Color[w * h];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                float fx = x + 0.5f - 4f;
                bool inside;
                float cover;
                if (y < 5)
                {
                    float dd = Mathf.Sqrt(fx * fx + (y + 0.5f - 4f) * (y + 0.5f - 4f));
                    cover = Mathf.Clamp01(4f + 0.5f - dd);
                    inside = cover > 0f;
                }
                else
                {
                    cover = Mathf.Clamp01(3.2f - Mathf.Abs(fx) + 0.5f);
                    inside = cover > 0f;
                }
                if (!inside) { px[y * w + x] = new Color(0f, 0f, 0f, 0f); continue; }
                float lit = Mathf.Clamp01(0.5f - fx * 0.25f);
                var col = Color.Lerp(GooDark, GooLight, lit);
                if (Mathf.Abs(fx + 1.2f) < 0.6f) col = Color.Lerp(col, new Color(0.95f, 1f, 0.7f), 0.5f);
                // Top 8 px fade in from transparent so the drip melts into the puddle it runs from.
                cover *= Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((h - 1 - y) / 7f));
                col.a = cover;
                px[y * w + x] = col;
            }
        }
        var sprite = ToSprite(tex, px, new Vector4(0f, 5f, 0f, 8f));
        cache["drip"] = sprite;
        return sprite;
    }

    // ---------- HUD bars and dials ----------

    // Soft vertical gradient with grain; tinted per bar with Image.color.
    public static Sprite BarFill()
    {
        if (cache.TryGetValue("barfill", out var cached)) return cached;
        const int w = 64, h = 32;
        var tex = NewTexture(w, h);
        var px = new Color[w * h];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                float v = Mathf.Lerp(0.68f, 1f, (float)y / (h - 1)) + (Hash(x, y, 91) - 0.5f) * 0.12f + (Fbm(x * 0.15f, y * 0.4f, 92, 2) - 0.5f) * 0.2f;
                if (y == h - 2) v += 0.18f;
                px[y * w + x] = new Color(v, v, v, 1f);
            }
        }
        var sprite = ToSprite(tex, px, Vector4.zero);
        cache["barfill"] = sprite;
        return sprite;
    }

    // Round metal cap for the needle pivot.
    public static Sprite Hub()
    {
        if (cache.TryGetValue("hub", out var cached)) return cached;
        const int s = 32;
        var tex = NewTexture(s, s);
        var px = new Color[s * s];
        DrawRivet(px, s, s, 15.5f, 15.5f, 14f);
        for (int i = 0; i < px.Length; i++) if (px[i].a < 0.01f) px[i] = new Color(0f, 0f, 0f, 0f);
        var sprite = ToSprite(tex, px, Vector4.zero);
        cache["hub"] = sprite;
        return sprite;
    }

    // Instrument dial like a truck dashboard: black bezel, aged cream face with stains, ink ticks
    // and a red zone from redFrom to max. Angles: 0 = up, clockwise positive.
    public static Texture2D DialFace(int size, float max, float redFrom, float major, float minor, float startAngle, float sweep, Texture2D reuse, float redBelow = -1f)
    {
        var tex = reuse != null ? reuse : new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
        var px = new Color[size * size];
        float c = (size - 1) * 0.5f;
        var ink = new Color(0.10f, 0.08f, 0.06f);
        var red = new Color(0.70f, 0.10f, 0.07f);
        var brown = new Color(0.50f, 0.34f, 0.15f);
        float degPerUnit = sweep / max;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = x - c, dy = y - c;
                float r = Mathf.Sqrt(dx * dx + dy * dy) / c;
                var col = new Color(0f, 0f, 0f, 0f);
                if (r <= 1f)
                {
                    if (r > 0.93f)
                    {
                        float lit = Mathf.Clamp((-dx + dy) / c, -1f, 1f);
                        float v = 0.08f + 0.06f * lit + (Hash(x, y, 5) - 0.5f) * 0.03f;
                        col = new Color(v, v, v * 0.95f, 1f);
                        if (r < 0.945f) col = new Color(0.55f, 0.55f, 0.5f, 1f);          // chrome lip
                        if (r > 0.985f) col.a = Mathf.Clamp01((1f - r) / 0.015f);          // antialiased outer edge
                    }
                    else
                    {
                        col = Color.Lerp(new Color(0.72f, 0.66f, 0.48f), new Color(0.90f, 0.85f, 0.68f), Fbm(x * 0.03f, y * 0.03f, 41, 3));
                        float edge = Mathf.SmoothStep(0f, 1f, (r - 0.72f) / 0.21f);
                        col = Shade(col, 1f - 0.28f * edge);
                        float stain = Fbm(x * 0.025f, y * 0.025f, 43, 3);
                        if (stain > 0.6f) col = Color.Lerp(col, brown, Mathf.Clamp01((stain - 0.6f) * 2.5f));
                        float n = (Hash(x, y, 7) - 0.5f) * 0.05f;
                        col = new Color(col.r + n, col.g + n, col.b + n, 1f);

                        float ang = Mathf.Atan2(dx, dy) * Mathf.Rad2Deg;
                        float t = (ang - startAngle) / sweep;
                        if (t >= -0.002f && t <= 1.002f)
                        {
                            float value = t * max;
                            if (r > 0.83f && r < 0.9f) col = value >= redFrom || value < redBelow ? red : Color.Lerp(col, ink, 0.35f);
                            if (IsTick(value, major, degPerUnit, 1.2f) && r > 0.66f && r <= 0.9f) col = value >= redFrom || value < redBelow ? red : ink;
                            else if (minor > 0f && IsTick(value, minor, degPerUnit, 0.75f) && r > 0.77f && r <= 0.9f) col = value >= redFrom || value < redBelow ? red : ink;
                        }
                    }
                }
                px[y * size + x] = col;
            }
        }
        tex.SetPixels(px);
        tex.Apply();
        return tex;
    }

    static bool IsTick(float value, float step, float degPerUnit, float halfDeg)
    {
        float nearest = Mathf.Round(value / step) * step;
        return Mathf.Abs(value - nearest) * degPerUnit < halfDeg;
    }

    static float Ellipse(Vector2 p, float cx, float cy, float rx, float ry)
    {
        float v = Mathf.Sqrt((p.x - cx) * (p.x - cx) / (rx * rx) + (p.y - cy) * (p.y - cy) / (ry * ry));
        return Mathf.Clamp01((1f - v) * Mathf.Min(rx, ry) + 0.5f);
    }

    static float SegDist(Vector2 p, Vector2 a, Vector2 b)
    {
        var ab = b - a;
        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(0.0001f, ab.sqrMagnitude));
        return Vector2.Distance(p, a + ab * t);
    }
}
