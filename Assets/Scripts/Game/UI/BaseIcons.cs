using System.Collections.Generic;
using UnityEngine;

// Procedural glyph icons of the base upgrade screen (BaseWindow, Docs/Design/BASE_UPGRADES_UI.md). Each icon is a
// white 48x48 silhouette built from a few shapes; the card tints it by state. No asset dependence: replace freely.
public enum BaseIcon { Overview, Repair, Tower, Gun, Ammo, Wall, Garage, Layers, Thorns, Mines, Lamp, Paint, Radar, Camera, Magnet, Command, Uplink, Rocket, Outpost, Survivor, Mission, AmmoExplosive, AmmoPiercing, AmmoPoison, AmmoFire, AmmoElectric, AmmoFrozen }

public static class BaseIcons
{
    const int N = 96, Probe = 64, Super = 3;
    const float Fill = 0.86f;       // the longer side of every glyph spans this much of the square: all icons read at one size
    static readonly Dictionary<BaseIcon, Sprite> cache = new Dictionary<BaseIcon, Sprite>();

    public static Sprite Get(BaseIcon icon)
    {
        if (cache.TryGetValue(icon, out var s) && s != null) return s;

        // Bounding box of the raw shape, so it can be rescaled and centred.
        float x0 = 1f, y0 = 1f, x1 = 0f, y1 = 0f;
        for (int j = 0; j < Probe; j++)
            for (int i = 0; i < Probe; i++)
            {
                float fx = (i + 0.5f) / Probe, fy = (j + 0.5f) / Probe;
                if (!Shape(icon, fx, fy)) continue;
                x0 = Mathf.Min(x0, fx); x1 = Mathf.Max(x1, fx);
                y0 = Mathf.Min(y0, fy); y1 = Mathf.Max(y1, fy);
            }
        if (x1 < x0) { x0 = y0 = 0f; x1 = y1 = 1f; }
        float size = Mathf.Max(x1 - x0, y1 - y0, 0.2f), scale = Fill / size;
        float cx = (x0 + x1) * 0.5f, cy = (y0 + y1) * 0.5f;

        var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[N * N];
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                int hit = 0;
                for (int sy = 0; sy < Super; sy++)
                    for (int sx = 0; sx < Super; sx++)
                    {
                        float u = (x + (sx + 0.5f) / Super) / N - 0.5f, v = (y + (sy + 0.5f) / Super) / N - 0.5f;
                        if (Shape(icon, cx + u / scale, cy + v / scale)) hit++;
                    }
                px[y * N + x] = new Color32(255, 255, 255, (byte)(255 * hit / (Super * Super)));
            }
        tex.SetPixels32(px);
        tex.Apply();
        s = Sprite.Create(tex, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), 100f);
        cache[icon] = s;
        return s;
    }

    // ---------- shape helpers (unit square, y up) ----------

    static bool Box(float x, float y, float x0, float y0, float x1, float y1) => x >= x0 && x <= x1 && y >= y0 && y <= y1;
    static bool Disc(float x, float y, float cx, float cy, float r) => (x - cx) * (x - cx) + (y - cy) * (y - cy) <= r * r;
    static bool Ring(float x, float y, float cx, float cy, float r, float w)
    {
        float d = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
        return Mathf.Abs(d - r) <= w;
    }
    static bool Seg(float x, float y, float ax, float ay, float bx, float by, float w)
    {
        float dx = bx - ax, dy = by - ay, t = Mathf.Clamp01(((x - ax) * dx + (y - ay) * dy) / (dx * dx + dy * dy));
        float px = ax + dx * t - x, py = ay + dy * t - y;
        return px * px + py * py <= w * w;
    }
    static bool Tri(float x, float y, float ax, float ay, float bx, float by, float cx, float cy)
    {
        float d1 = (x - bx) * (ay - by) - (ax - bx) * (y - by);
        float d2 = (x - cx) * (by - cy) - (bx - cx) * (y - cy);
        float d3 = (x - ax) * (cy - ay) - (cx - ax) * (y - ay);
        bool neg = d1 < 0 || d2 < 0 || d3 < 0, pos = d1 > 0 || d2 > 0 || d3 > 0;
        return !(neg && pos);
    }

    static bool Shape(BaseIcon icon, float x, float y)
    {
        switch (icon)
        {
            case BaseIcon.Overview:     // four tiles
                return Box(x, y, .1f, .1f, .46f, .46f) || Box(x, y, .54f, .1f, .9f, .46f) || Box(x, y, .1f, .54f, .46f, .9f) || Box(x, y, .54f, .54f, .9f, .9f);
            case BaseIcon.Repair:       // wrench
                return Seg(x, y, .25f, .25f, .7f, .7f, .07f) || (Disc(x, y, .72f, .72f, .17f) && !Disc(x, y, .8f, .8f, .09f)) || Disc(x, y, .22f, .22f, .1f);
            case BaseIcon.Tower:
                return Box(x, y, .3f, .1f, .7f, .62f) || Box(x, y, .2f, .62f, .8f, .72f) || Box(x, y, .2f, .72f, .3f, .9f) || Box(x, y, .45f, .72f, .55f, .9f) || Box(x, y, .7f, .72f, .8f, .9f);
            case BaseIcon.Gun:          // barrel on a mount
                return Box(x, y, .1f, .46f, .9f, .58f) || Box(x, y, .15f, .3f, .45f, .46f) || Box(x, y, .3f, .12f, .4f, .3f);
            case BaseIcon.Ammo:         // bullet
                return Box(x, y, .38f, .1f, .62f, .6f) || Tri(x, y, .38f, .6f, .62f, .6f, .5f, .92f) || Box(x, y, .32f, .1f, .68f, .18f);
            case BaseIcon.Wall:         // bricks
                return Box(x, y, .08f, .2f, .92f, .8f) && !(Box(x, y, .08f, .48f, .92f, .52f) || Box(x, y, .08f, .2f, .92f, .24f) && false
                    || Box(x, y, .3f, .2f, .34f, .5f) || Box(x, y, .64f, .2f, .68f, .5f) || Box(x, y, .47f, .5f, .51f, .8f));
            case BaseIcon.Garage:       // house with a door
                return (Tri(x, y, .06f, .55f, .94f, .55f, .5f, .9f) || Box(x, y, .15f, .1f, .85f, .55f)) && !Box(x, y, .36f, .1f, .64f, .42f);
            case BaseIcon.Layers:       // stacked bars
                return Box(x, y, .1f, .12f, .9f, .26f) || Box(x, y, .1f, .43f, .9f, .57f) || Box(x, y, .1f, .74f, .9f, .88f);
            case BaseIcon.Thorns:       // spikes
                return Box(x, y, .06f, .1f, .94f, .22f) || Tri(x, y, .08f, .22f, .3f, .22f, .19f, .8f) || Tri(x, y, .39f, .22f, .61f, .22f, .5f, .8f) || Tri(x, y, .7f, .22f, .92f, .22f, .81f, .8f);
            case BaseIcon.Mines:        // landmine: flat dome on a base, pressure button on top
                return Box(x, y, .06f, .2f, .94f, .36f) || (Disc(x, y, .5f, .36f, .36f) && y >= .36f) || Box(x, y, .4f, .7f, .6f, .82f);
            case BaseIcon.Lamp:         // bulb
                return Disc(x, y, .5f, .6f, .27f) || Box(x, y, .4f, .12f, .6f, .34f);
            case BaseIcon.Paint:        // drop
                return Disc(x, y, .5f, .36f, .26f) || Tri(x, y, .26f, .46f, .74f, .46f, .5f, .9f);
            case BaseIcon.Radar:        // dish and arcs
                return Ring(x, y, .3f, .3f, .22f, .045f) && (x > .3f || y > .3f) || Ring(x, y, .3f, .3f, .42f, .045f) && (x > .3f && y > .3f) || Seg(x, y, .3f, .3f, .62f, .62f, .05f) || Disc(x, y, .3f, .3f, .07f);
            case BaseIcon.Camera:       // box and lens
                return (Box(x, y, .1f, .3f, .7f, .7f) && !Disc(x, y, .4f, .5f, .13f)) || Tri(x, y, .7f, .5f, .92f, .72f, .92f, .28f) || Box(x, y, .3f, .12f, .5f, .3f);
            case BaseIcon.Magnet:       // U
                return (Ring(x, y, .5f, .45f, .28f, .09f) && y < .45f) || Box(x, y, .13f, .45f, .31f, .85f) || Box(x, y, .69f, .45f, .87f, .85f);
            case BaseIcon.Command:      // star
                return Tri(x, y, .5f, .92f, .22f, .1f, .78f, .1f) || Tri(x, y, .06f, .66f, .94f, .66f, .5f, .02f) && Disc(x, y, .5f, .5f, .4f);
            case BaseIcon.Uplink:       // antenna
                return Seg(x, y, .5f, .12f, .5f, .7f, .045f) || Disc(x, y, .5f, .74f, .08f) || Ring(x, y, .5f, .74f, .22f, .04f) || Ring(x, y, .5f, .74f, .38f, .04f) && y > .5f || Box(x, y, .3f, .08f, .7f, .16f);
            case BaseIcon.Rocket:
                return Box(x, y, .4f, .2f, .6f, .7f) || Tri(x, y, .4f, .7f, .6f, .7f, .5f, .95f) || Tri(x, y, .4f, .35f, .4f, .1f, .22f, .1f) || Tri(x, y, .6f, .35f, .6f, .1f, .78f, .1f);
            case BaseIcon.Outpost:      // flag
                return Box(x, y, .22f, .08f, .3f, .92f) || Tri(x, y, .3f, .9f, .3f, .5f, .85f, .7f);
            case BaseIcon.Survivor:     // person
                return Disc(x, y, .5f, .75f, .15f) || Box(x, y, .3f, .12f, .7f, .55f) && Disc(x, y, .5f, .2f, .5f);
            case BaseIcon.AmmoExplosive: // small bullet with a blast star
                return Box(x, y, .12f, .38f, .34f, .7f) || Tri(x, y, .12f, .7f, .34f, .7f, .23f, .86f) || Box(x, y, .08f, .38f, .38f, .44f)
                    || Disc(x, y, .68f, .5f, .13f) || Seg(x, y, .68f, .5f, .68f, .92f, .045f) || Seg(x, y, .68f, .5f, .68f, .08f, .045f) || Seg(x, y, .68f, .5f, .94f, .5f, .045f)
                    || Seg(x, y, .68f, .5f, .42f, .5f, .045f) || Seg(x, y, .68f, .5f, .87f, .69f, .04f) || Seg(x, y, .68f, .5f, .87f, .31f, .04f);
            case BaseIcon.AmmoPiercing:  // arrow-pointed bullet with a line through
                return Seg(x, y, .06f, .5f, .94f, .5f, .04f) || (Box(x, y, .22f, .4f, .6f, .6f) || Tri(x, y, .6f, .6f, .6f, .4f, .86f, .5f)) || Box(x, y, .16f, .37f, .24f, .63f);
            case BaseIcon.AmmoPoison:    // drop with bubbles
                return Disc(x, y, .42f, .34f, .24f) || Tri(x, y, .21f, .42f, .63f, .42f, .42f, .84f) || Disc(x, y, .78f, .68f, .09f) || Disc(x, y, .72f, .46f, .06f);
            case BaseIcon.AmmoFire:      // flame
                return (Disc(x, y, .5f, .34f, .27f) || Tri(x, y, .24f, .42f, .76f, .42f, .52f, .92f) || Tri(x, y, .3f, .45f, .5f, .45f, .22f, .78f)) && !(Disc(x, y, .5f, .3f, .1f) || Tri(x, y, .42f, .3f, .58f, .3f, .5f, .55f));
            case BaseIcon.AmmoElectric:  // lightning bolt
                return Tri(x, y, .56f, .94f, .22f, .48f, .5f, .48f) || Tri(x, y, .46f, .06f, .78f, .54f, .5f, .54f) || Box(x, y, .38f, .46f, .62f, .56f);
            case BaseIcon.AmmoFrozen:    // snowflake
                return Seg(x, y, .5f, .08f, .5f, .92f, .04f) || Seg(x, y, .13f, .29f, .87f, .71f, .04f) || Seg(x, y, .13f, .71f, .87f, .29f, .04f)
                    || Seg(x, y, .5f, .8f, .36f, .92f, .035f) || Seg(x, y, .5f, .8f, .64f, .92f, .035f) || Seg(x, y, .5f, .2f, .36f, .08f, .035f) || Seg(x, y, .5f, .2f, .64f, .08f, .035f) || Disc(x, y, .5f, .5f, .1f);
            default:                    // Mission: scroll with a mark
                return Box(x, y, .2f, .1f, .8f, .9f) && !(Box(x, y, .3f, .66f, .7f, .72f) || Box(x, y, .3f, .46f, .7f, .52f) || Box(x, y, .3f, .26f, .55f, .32f));
        }
    }
}
