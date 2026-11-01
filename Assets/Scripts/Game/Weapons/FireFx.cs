using UnityEngine;

// Shared fire look (Docs/Design/AMMO_VFX.md "Fire look"): procedural flame-tongue flipbook, additive glow cores,
// rising embers, soot smoke. Used by burning ants (AmmoVfx) and the truck engine / wreck fire (TruckDamageFx).
// Everything is generated at runtime; materials and textures are built once and shared.
public static class FireFx
{
    const int Cols = 4, Rows = 2, Cell = 32;

    static Material flameMat, glowMat, emberMat, sootMat;
    static Texture2D flameTex, softTex;

    // Alpha-blended flame tongues (reads in daylight), additive copy for the hot core, additive dots for embers,
    // alpha soft puffs for soot.
    public static Material Flame { get { Ensure(); return flameMat; } }
    public static Material Glow { get { Ensure(); return glowMat; } }
    public static Material Ember { get { Ensure(); return emberMat; } }
    public static Material Soot { get { Ensure(); return sootMat; } }

    static void Ensure()
    {
        if (flameMat != null) return;
        flameTex = MakeFlameSheet();
        softTex = MakeSoft();
        flameMat = MakeMat("FireFlame", flameTex, false);
        glowMat = MakeMat("FireGlow", flameTex, true);
        emberMat = MakeMat("FireEmber", softTex, true);
        sootMat = MakeMat("FireSoot", softTex, false);
    }

    static Material MakeMat(string name, Texture2D tex, bool additive)
    {
        // Templates are real assets (Resources/Fx): a player build only ships the transparent variant of the URP
        // particle shader when a material asset uses it; runtime keywords alone gave opaque black squares there.
        var template = Resources.Load<Material>(additive ? "Fx/ParticleAdditive" : "Fx/ParticleAlpha");
        if (template != null)
        {
            var t = new Material(template) { name = name };
            if (t.HasProperty("_BaseMap")) t.SetTexture("_BaseMap", tex);
            t.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent + (additive ? 2 : 1);
            return t;
        }
        var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        bool urp = shader != null;
        if (!urp) shader = Shader.Find("Sprites/Default");
        var m = new Material(shader) { name = name };
        if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
        if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
        if (urp && m.HasProperty("_Surface"))
        {
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", additive ? 2f : 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)(additive ? UnityEngine.Rendering.BlendMode.One : UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha));
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            if (additive) m.EnableKeyword("_BLENDMODE_ADD");
        }
        m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent + (additive ? 2 : 1);
        return m;
    }

    // ---- particle system builders ----

    public static ParticleSystem NewSystem(Transform parent, string name, Material mat, int max, bool flipbook)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = max;
        main.startRotation = new ParticleSystem.MinMaxCurve(-0.25f, 0.25f); // radians: tongues stay upright
        // off until a caller opts into continuous emission (truck fire); burning ants use Emit()
        var em = ps.emission; em.enabled = false;
        var shape = ps.shape; shape.enabled = false;
        if (flipbook)
        {
            var tsa = ps.textureSheetAnimation;
            tsa.enabled = true;
            tsa.numTilesX = Cols;
            tsa.numTilesY = Rows;
            tsa.animation = ParticleSystemAnimationType.WholeSheet;
            // normalized 0..1 across the sheet: a random constant picks one tongue per particle (flicker comes from noise)
            tsa.frameOverTime = new ParticleSystem.MinMaxCurve(0f, 0.999f);
        }
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.maxParticleSize = 2f;
        return ps;
    }

    // Hot white-yellow -> orange -> deep red, fading in fast and out slowly.
    public static Gradient FlameGradient(float alpha)
    {
        return new Gradient
        {
            colorKeys = new[]
            {
                new GradientColorKey(new Color(1f, 0.95f, 0.7f), 0f),
                new GradientColorKey(new Color(1f, 0.62f, 0.16f), 0.3f),
                new GradientColorKey(new Color(0.85f, 0.22f, 0.05f), 0.7f),
                new GradientColorKey(new Color(0.3f, 0.06f, 0.02f), 1f)
            },
            alphaKeys = new[]
            {
                new GradientAlphaKey(0f, 0f), new GradientAlphaKey(alpha, 0.1f),
                new GradientAlphaKey(alpha * 0.85f, 0.55f), new GradientAlphaKey(0f, 1f)
            }
        };
    }

    // Swell quickly, then lick up and thin out.
    public static AnimationCurve FlameSize()
    {
        return new AnimationCurve(new Keyframe(0f, 0.45f), new Keyframe(0.25f, 1f), new Keyframe(1f, 0.35f));
    }

    public static void Turbulence(ParticleSystem ps, float strength, float freq)
    {
        var n = ps.noise;
        n.enabled = true;
        n.strength = strength;
        n.frequency = freq;
        n.scrollSpeed = 1.2f;
        n.octaveCount = 1;
        n.quality = ParticleSystemNoiseQuality.Low;
        n.damping = true;
    }

    // ---- textures ----

    // Cols x Rows flame tongues: wide soft base, a wavy tapering tip, a brighter inner core (rgb), each one different.
    static Texture2D MakeFlameSheet()
    {
        int w = Cols * Cell, h = Rows * Cell;
        var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "FireSheet" };
        var px = new Color32[w * h];
        var rnd = new System.Random(1337);
        for (int f = 0; f < Cols * Rows; f++)
        {
            int ox = (f % Cols) * Cell, oy = (f / Cols) * Cell;
            float phase = (float)rnd.NextDouble() * 6.28f;
            float sway = 0.08f + (float)rnd.NextDouble() * 0.1f;
            float tall = 0.8f + (float)rnd.NextDouble() * 0.2f;
            float fork = (float)rnd.NextDouble() < 0.5f ? 0f : 0.35f + (float)rnd.NextDouble() * 0.3f;
            float seed = (float)rnd.NextDouble() * 100f;
            for (int y = 0; y < Cell; y++)
                for (int x = 0; x < Cell; x++)
                {
                    float u = (x + 0.5f) / Cell * 2f - 1f;   // -1..1
                    float v = (y + 0.5f) / Cell;             // 0 bottom .. 1 top
                    float vt = v / tall;
                    float a = 0f, core = 0f;
                    if (vt < 1f)
                    {
                        // centreline wanders more towards the tip
                        float cx = Mathf.Sin(vt * 4.5f + phase) * sway * vt * 2f;
                        // width: round bottom, taper to the tip
                        float width = 0.62f * Mathf.Pow(1f - vt, 0.75f) * Mathf.Clamp01(vt * 5f + 0.35f);
                        float n = Mathf.PerlinNoise(x * 0.23f + seed, y * 0.17f - seed) - 0.5f;
                        float d = Mathf.Abs(u - cx + n * 0.25f * vt);
                        // optional second tongue splitting off near the top
                        if (fork > 0f && vt > fork)
                        {
                            float k = (vt - fork) / (1f - fork);
                            float d2 = Mathf.Abs(u - cx - Mathf.Sign(Mathf.Sin(phase)) * k * 0.45f);
                            d = Mathf.Min(d + k * 0.2f, d2);
                        }
                        float e = width > 0.001f ? d / width : 9f;
                        a = Mathf.Clamp01(1.25f - e * 1.25f);
                        a = a * a * (3f - 2f * a);
                        core = Mathf.Clamp01(1f - e * 1.6f) * Mathf.Clamp01(1.1f - vt * 1.3f);
                    }
                    // rgb: white core, slightly darker edges (particle colour tints it)
                    float lum = Mathf.Lerp(0.72f, 1f, core);
                    byte l = (byte)(lum * 255f);
                    px[(oy + y) * w + ox + x] = new Color32(l, l, l, (byte)(a * 255f));
                }
        }
        t.SetPixels32(px);
        t.Apply();
        return t;
    }

    static Texture2D MakeSoft()
    {
        const int n = 32;
        var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "FireSoft" };
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n * 0.5f, n * 0.5f)) / (n * 0.5f);
                float a = Mathf.Clamp01(1f - d);
                t.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
            }
        t.Apply();
        return t;
    }
}

// Children of a truck/wreck fire that follow its emission rate (embers, glow, soot) and an optional flickering light.
// TruckDamageFx.SetRate drives it, so callers keep using one ParticleSystem handle.
public class FireRig : MonoBehaviour
{
    public ParticleSystem[] links;
    public float[] ratios;
    public Light lamp;
    public float lampIntensity = 2.2f, maxRate = 26f;
    float rate, seed;

    void Awake() { seed = Random.value * 100f; }

    public void SetRate(float r)
    {
        rate = r;
        for (int i = 0; i < links.Length; i++)
        {
            var em = links[i].emission;
            em.rateOverTime = r * ratios[i];
        }
    }

    void Update()
    {
        if (lamp == null) return;
        float k = Mathf.Clamp01(rate / maxRate);
        lamp.enabled = k > 0.01f;
        if (!lamp.enabled) return;
        float t = Time.time * 9f + seed;
        float flick = 0.7f + 0.3f * Mathf.PerlinNoise(t, seed) + 0.15f * Mathf.Sin(t * 2.3f);
        lamp.intensity = lampIntensity * Mathf.Sqrt(k) * flick;
        lamp.transform.localPosition = new Vector3(0f, 0.4f + 0.1f * Mathf.Sin(t * 0.7f), 0f);
    }
}
