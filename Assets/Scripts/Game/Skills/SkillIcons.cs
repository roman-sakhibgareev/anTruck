using System;
using UnityEngine;

// Procedural skill glyphs (white on transparent, tint with SkillInfo.Color). Drawn once into 64x64 textures with
// 3x3 supersampling, so there are no art assets. Shapes live in a -1..1 space with y up. Doc: Docs/Design/SKILLS.md.
public static class SkillIcons
{
    const int Size = 64, Samples = 3;
    static readonly Sprite[] cache = new Sprite[SkillInfo.Count];

    public static Sprite Get(SkillType t)
    {
        int i = (int)t;
        if (cache[i] == null || cache[i].texture == null) cache[i] = Build(Shape(t));
        return cache[i];
    }

    static Sprite Build(Func<Vector2, bool> inside)
    {
        var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[Size * Size];
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                int hit = 0;
                for (int sy = 0; sy < Samples; sy++)
                    for (int sx = 0; sx < Samples; sx++)
                    {
                        var p = new Vector2(((x + (sx + 0.5f) / Samples) / Size) * 2f - 1f, ((y + (sy + 0.5f) / Samples) / Size) * 2f - 1f);
                        if (inside(p)) hit++;
                    }
                px[y * Size + x] = new Color32(255, 255, 255, (byte)(255 * hit / (Samples * Samples)));
            }
        tex.SetPixels32(px);
        tex.Apply(false, true);
        tex.hideFlags = HideFlags.HideAndDontSave;   // survive scene loads / Resources.UnloadUnusedAssets
        var sp = Sprite.Create(tex, new Rect(0, 0, Size, Size), new Vector2(0.5f, 0.5f), Size);
        sp.hideFlags = HideFlags.HideAndDontSave;
        return sp;
    }

    static Func<Vector2, bool> Shape(SkillType t)
    {
        switch (t)
        {
            case SkillType.Caltrops: return Caltrops;
            case SkillType.FrostNova: return Snowflake;
            case SkillType.Thunder: return Bolt;
            case SkillType.FireNova: return Flame;
            case SkillType.Repair: return Wrench;
            case SkillType.Unstuck: return Arrow;
            case SkillType.Magnet: return Horseshoe;
            case SkillType.HelicopterRescue: return Helicopter;
            default: return Chevrons;
        }
    }

    // ---------- shapes ----------
    static bool Caltrops(Vector2 p)
    {
        for (int k = 0; k < 4; k++)
        {
            float a = (45f + 90f * k) * Mathf.Deg2Rad;
            if (Taper(p, Vector2.zero, new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 0.95f, 0.2f, 0.02f)) return true;
        }
        return p.sqrMagnitude < 0.2f * 0.2f;
    }

    static bool Snowflake(Vector2 p)
    {
        for (int k = 0; k < 3; k++)
        {
            float a = (90f + 60f * k) * Mathf.Deg2Rad;
            var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            if (Seg(p, -d * 0.9f, d * 0.9f, 0.075f)) return true;
        }
        for (int k = 0; k < 6; k++)
        {
            float a = (90f + 60f * k) * Mathf.Deg2Rad;
            var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            var b = d * 0.55f;
            foreach (float s in new[] { -50f, 50f })
            {
                float ba = a + s * Mathf.Deg2Rad;
                if (Seg(p, b, b + new Vector2(Mathf.Cos(ba), Mathf.Sin(ba)) * 0.3f, 0.065f)) return true;
            }
        }
        return false;
    }

    static readonly Vector2[] BoltPoly =
    {
        new Vector2(0.25f, 0.95f), new Vector2(-0.45f, -0.1f), new Vector2(-0.05f, -0.1f),
        new Vector2(-0.3f, -0.95f), new Vector2(0.45f, 0.1f), new Vector2(0.05f, 0.1f), new Vector2(0.5f, 0.95f),
    };
    static bool Bolt(Vector2 p) => Poly(p, BoltPoly);

    static readonly Vector2[] FlamePoly =
    {
        new Vector2(-0.48f, -0.25f), new Vector2(-0.25f, 0.35f), new Vector2(0.05f, 0.95f),
        new Vector2(0.2f, 0.4f), new Vector2(0.48f, -0.25f),
    };
    static bool Flame(Vector2 p)
    {
        if ((p - new Vector2(0f, -0.35f)).sqrMagnitude < 0.2f * 0.2f) return false;
        return (p - new Vector2(0f, -0.3f)).sqrMagnitude < 0.55f * 0.55f || Poly(p, FlamePoly);
    }

    static bool Wrench(Vector2 p)
    {
        if ((p - new Vector2(0.62f, 0.62f)).sqrMagnitude < 0.22f * 0.22f) return false;
        return Seg(p, new Vector2(-0.65f, -0.65f), new Vector2(0.2f, 0.2f), 0.14f) || (p - new Vector2(0.4f, 0.4f)).sqrMagnitude < 0.38f * 0.38f;
    }

    static readonly Vector2[] ArrowHead = { new Vector2(0f, 0.9f), new Vector2(-0.6f, 0.1f), new Vector2(0.6f, 0.1f) };
    static bool Arrow(Vector2 p)
    {
        if (Poly(p, ArrowHead)) return true;
        if (Mathf.Abs(p.x) < 0.2f && p.y > -0.45f && p.y < 0.15f) return true;
        return Mathf.Abs(p.x) < 0.65f && p.y > -0.9f && p.y < -0.65f;
    }

    // Horseshoe magnet: a ring open at the top with two pole tips.
    static bool Horseshoe(Vector2 p)
    {
        float d = (p - new Vector2(0f, -0.1f)).magnitude;
        if (d > 0.35f && d < 0.7f && p.y < 0.35f) return true;
        return (Mathf.Abs(p.x) > 0.35f && Mathf.Abs(p.x) < 0.7f && p.y >= 0.2f && p.y < 0.85f);
    }

    static bool Helicopter(Vector2 p)
    {
        return Seg(p, new Vector2(-0.85f, 0.65f), new Vector2(0.85f, 0.65f), 0.065f)
            || Seg(p, new Vector2(0f, 0.6f), new Vector2(0f, 0.3f), 0.07f)
            || Taper(p, new Vector2(-0.4f, 0.1f), new Vector2(0.45f, 0.1f), 0.2f, 0.3f)
            || Seg(p, new Vector2(-0.85f, 0.35f), new Vector2(-0.35f, 0.1f), 0.07f)
            || Seg(p, new Vector2(-0.2f, -0.15f), new Vector2(-0.3f, -0.65f), 0.04f)
            || Seg(p, new Vector2(0.3f, -0.15f), new Vector2(0.4f, -0.65f), 0.04f)
            || Seg(p, new Vector2(-0.4f, -0.7f), new Vector2(0.5f, -0.7f), 0.09f);
    }

    static bool Chevrons(Vector2 p)
    {
        foreach (float y in new[] { 0.4f, -0.25f })
            if (Seg(p, new Vector2(-0.6f, y - 0.35f), new Vector2(0f, y + 0.25f), 0.13f) || Seg(p, new Vector2(0f, y + 0.25f), new Vector2(0.6f, y - 0.35f), 0.13f)) return true;
        return false;
    }

    // ---------- primitives ----------
    static bool Seg(Vector2 p, Vector2 a, Vector2 b, float r) => Taper(p, a, b, r, r);

    // Capsule from a (radius r0) to b (radius r1).
    static bool Taper(Vector2 p, Vector2 a, Vector2 b, float r0, float r1)
    {
        var ab = b - a;
        float h = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
        return (p - (a + ab * h)).magnitude < Mathf.Lerp(r0, r1, h);
    }

    static bool Poly(Vector2 p, Vector2[] v)
    {
        bool c = false;
        for (int i = 0, j = v.Length - 1; i < v.Length; j = i++)
            if ((v[i].y > p.y) != (v[j].y > p.y) && p.x < (v[j].x - v[i].x) * (p.y - v[i].y) / (v[j].y - v[i].y) + v[i].x) c = !c;
        return c;
    }
}
