using System;
using System.Collections.Generic;
using UnityEngine;

// Placeholder visuals of the truck skills (no Blender models yet): a spiky patch for caltrops, an expanding
// ring and disc for the frost nova / thunder, ice slabs on frozen ants, a jagged lightning line, a glowing
// exhaust trail for nitro. Everything is built from code with the Sprites/Default shader (like ImpactFx).
public class SkillFx : MonoBehaviour
{
    public const int MaxBolts = 14;
    // Test aid: effects live this many times longer (screenshots).
    public static float DebugLifeScale = 1f;
    const int MaxIce = 40;

    class Fx
    {
        public GameObject go;
        public float age, life;
        public Action<Fx, float> tick;     // (fx, 0..1 progress)
        public Action onEnd;
        public bool manual;                // no GameObject: just a timer with a tick
        public Action<GameObject> recycle; // pooled objects are handed back instead of destroyed
    }

    static SkillFx instance;
    static Material spriteMat;
    static Texture2D softTex;
    static Mesh patchMesh;
    static Material caltropMat, iceMat, boltMat;
    static readonly Stack<BoltObj> boltPool = new Stack<BoltObj>();

    class BoltObj { public GameObject go; public LineRenderer core, glow; }
    readonly List<Fx> live = new List<Fx>();
    int iceCount;

    static SkillFx Instance
    {
        get
        {
            if (instance == null)
            {
                var go = new GameObject("SkillFx");
                DontDestroyOnLoad(go);
                instance = go.AddComponent<SkillFx>();
            }
            return instance;
        }
    }

    static Material Mat(Color color, Texture tex = null)
    {
        if (spriteMat == null) spriteMat = new Material(Shader.Find("Sprites/Default"));
        var m = new Material(spriteMat) { color = color };
        if (tex != null) m.mainTexture = tex;
        return m;
    }

    void Update()
    {
        float dt = Time.deltaTime;
        for (int i = live.Count - 1; i >= 0; i--)
        {
            var f = live[i];
            f.age += dt;
            if ((f.go == null && !f.manual) || f.age >= f.life)
            {
                if (f.go != null) { if (f.recycle != null) f.recycle(f.go); else Destroy(f.go); }
                f.onEnd?.Invoke();
                live.RemoveAt(i);
                continue;
            }
            f.tick?.Invoke(f, f.age / f.life);
        }
    }

    Fx Add(GameObject go, float life, Action<Fx, float> tick)
    {
        var f = new Fx { go = go, life = life * DebugLifeScale, tick = tick };
        live.Add(f);
        return f;
    }

    // ---------- Caltrops ----------

    // A scatter of small spikes on the ground. The caller owns the object (destroyed when the patch expires).
    public static Transform CaltropPatch(Vector3 ground)
    {
        if (patchMesh == null) patchMesh = BuildPatchMesh();
        var go = new GameObject("CaltropPatch");
        go.transform.position = ground + Vector3.up * 0.03f;
        go.transform.rotation = Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f);
        if (caltropMat == null) caltropMat = Mat(new Color(0.18f, 0.18f, 0.2f));
        if (High) ImpactFx.Puff(ground + Vector3.up * 0.2f, 0.7f, new Color(0.6f, 0.52f, 0.38f), 2, 0.4f, 0.4f, 0.8f);
        if (KitModel.SpawnWith("SKILL_Caltrop_Patch", go.transform, Vector3.zero, Quaternion.identity, Vector3.one, caltropMat) != null) return go.transform;
        go.AddComponent<MeshFilter>().sharedMesh = patchMesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = caltropMat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        return go.transform;
    }

    static Mesh BuildPatchMesh()
    {
        var verts = new List<Vector3>();
        var tris = new List<int>();
        var rng = new System.Random(11);
        for (int i = 0; i < 9; i++)
        {
            float ang = (float)rng.NextDouble() * Mathf.PI * 2f;
            float rad = Mathf.Sqrt((float)rng.NextDouble()) * 1.3f;
            Vector3 c = new Vector3(Mathf.Cos(ang) * rad, 0f, Mathf.Sin(ang) * rad);
            float h = 0.28f + (float)rng.NextDouble() * 0.12f, s = 0.12f;
            int b = verts.Count;
            verts.Add(c + new Vector3(-s, 0f, -s));
            verts.Add(c + new Vector3(s, 0f, -s));
            verts.Add(c + new Vector3(s, 0f, s));
            verts.Add(c + new Vector3(-s, 0f, s));
            verts.Add(c + new Vector3(0f, h, 0f));
            tris.AddRange(new[] { b, b + 4, b + 1, b + 1, b + 4, b + 2, b + 2, b + 4, b + 3, b + 3, b + 4, b });
        }
        var m = new Mesh { name = "CaltropPatch" };
        m.SetVertices(verts);
        m.SetTriangles(tris, 0);
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    // ---------- Nova (frost / thunder / fire / heal ...) ----------

    enum Flavour { Plain, Frost, Fire, Thunder, Heal, Magnet, Warp }

    // Skill FX tier: 0 = few particles, no lights/trails/steam; 1 = rich (extra ground fill, ring burst, embers, trails).
    static bool High => GameSettings.FxQuality > 0;

    // Flavour is guessed from the colour the caller passes (TruckSkills stays unchanged).
    static Flavour FlavourOf(Color c)
    {
        Color.RGBToHSV(c, out float h, out float s, out _);
        if (s < 0.25f) return Flavour.Thunder;
        if (h < 0.12f) return Flavour.Fire;
        if (h < 0.2f) return Flavour.Warp;
        if (h < 0.42f) return Flavour.Heal;
        if (h < 0.52f) return Flavour.Magnet;
        return Flavour.Frost;
    }

    // Ground-hugging ring that grows to 'radius' and fades (plus a soft fill and particles on the high tier).
    public static void Nova(Vector3 center, float radius, Color color, float life) => NovaImpl(center, radius, color, life, true);

    // A quiet range marker: no bright particle burst, ground fill or rapidly expanding wave.
    public static void MagnetPulse(Vector3 center, float radius, float life)
    {
        var color = new Color(0.4f, 0.95f, 0.75f, 0f);
        var ring = GroundDecals.Take(center, radius, GroundDecals.Style.Ring, color);
        var f = Instance.Add(null, life, (fx, t) =>
        {
            float fade = Mathf.Sin(t * Mathf.PI);
            color.a = 0.16f * fade * fade;
            ring.SetColor(color);
        });
        f.manual = true;
        f.onEnd = ring.Release;
    }

    static void NovaImpl(Vector3 center, float radius, Color color, float life, bool particles)
    {
        bool high = High;
        var ring = GroundDecals.Take(center, 0.2f, GroundDecals.Style.Ring, color);
        var fill = high ? GroundDecals.Take(center, 0.2f, GroundDecals.Style.Soft, color) : null;
        if (particles) NovaParticles(center, radius, color, FlavourOf(color), high);
        var f = Instance.Add(null, life, (fx, t) =>
        {
            float k = Mathf.Min(1f, t * 3f);
            float grow = 1f - (1f - k) * (1f - k);
            float r = radius * Mathf.Max(0.05f, grow);
            if (t < 0.45f) { ring.Rebuild(r); if (fill != null) fill.Rebuild(r); }
            float fade = 1f - t;
            var rc = Color.Lerp(color, Color.white, 0.35f);
            rc.a = Mathf.Min(1f, color.a * 1.7f) * fade;
            ring.SetColor(rc);
            if (fill != null) { var fc = color; fc.a = color.a * 0.8f * fade; fill.SetColor(fc); }
        });
        f.manual = true;
        f.onEnd = () => { ring.Release(); if (fill != null) fill.Release(); };
    }

    // Burst of bits along the rim, plus flavour extras on the high tier. All through the pooled ImpactFx systems.
    static void NovaParticles(Vector3 center, float radius, Color color, Flavour fl, bool high)
    {
        if (fl == Flavour.Plain) return;
        int n = high ? 20 : 5;
        Color bit = Color.Lerp(color, Color.white, 0.4f); bit.a = 1f;
        for (int i = 0; i < n; i++)
        {
            float a = (i + UnityEngine.Random.value) * (Mathf.PI * 2f / n);
            Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            ImpactFx.Spray(center + dir * radius * 0.5f + Vector3.up * 0.3f, dir * radius * 1.1f + Vector3.up * 2.5f, 1f, bit, 1, 0.3f);
        }
        if (!high) return;
        float cr = Mathf.Min(radius, 8f);
        for (int i = 0; i < 12; i++)
        {
            Vector2 q = UnityEngine.Random.insideUnitCircle * cr;
            Vector3 p = center + new Vector3(q.x, 0.3f, q.y);
            switch (fl)
            {
                case Flavour.Frost: ImpactFx.Spray(p, Vector3.up * 4f, 1f, new Color(0.85f, 0.97f, 1f), 1, 0.25f); break;
                case Flavour.Fire: ImpactFx.Spray(p, Vector3.up * 6f, 1.5f, new Color(1f, UnityEngine.Random.Range(0.3f, 0.7f), 0.05f), 1, 0.3f); break;
                case Flavour.Thunder: ImpactFx.Spray(p, Vector3.up * 5f, 3f, new Color(0.9f, 0.95f, 1f), 1, 0.2f); break;
                case Flavour.Heal: ImpactFx.Spray(p, Vector3.up * 3f, 0.4f, new Color(0.6f, 1f, 0.6f), 1, 0.28f); break;
                default: ImpactFx.Spray(p, Vector3.up * 2.5f, 1f, bit, 1, 0.25f); break;
            }
        }
        if (fl == Flavour.Fire) ImpactFx.Puff(center + Vector3.up * 0.5f, Mathf.Min(2f, radius * 0.25f), new Color(0.25f, 0.22f, 0.2f), 4, 1.2f, 0.8f, 1.4f);
        else if (fl == Flavour.Frost) ImpactFx.Puff(center + Vector3.up * 0.4f, 1.5f, new Color(0.85f, 0.95f, 1f), 3, 0.6f, 0.7f, 1.2f);
    }

    // A slab of ice around a frozen ant's feet.
    public static void IceChunk(Vector3 feet, float antHeight)
    {
        var inst = Instance;
        if (inst.iceCount >= MaxIce) return;
        inst.iceCount++;
        if (iceMat == null) iceMat = Mat(new Color(0.65f, 0.9f, 1f, 0.55f));
        if (High) ImpactFx.Spray(feet + Vector3.up * 0.3f, Vector3.up * 3f, 2f, new Color(0.85f, 0.97f, 1f), 4, 0.22f);
        var go = new GameObject("IceChunk");
        go.transform.position = feet + Vector3.up * (antHeight * 0.35f);
        go.transform.rotation = Quaternion.Euler(UnityEngine.Random.Range(-8f, 8f), UnityEngine.Random.Range(0f, 90f), UnityEngine.Random.Range(-8f, 8f));
        go.transform.localScale = new Vector3(antHeight * 1.2f, antHeight * 0.8f, antHeight * 1.6f);
        if (KitModel.SpawnWith("SKILL_Ice_Slab", go.transform, Vector3.zero, Quaternion.identity, Vector3.one, iceMat) == null)
        {
            var cube = Ps1Style.Primitive(PrimitiveType.Cube);
            Destroy(cube.GetComponent<Collider>());
            cube.transform.SetParent(go.transform, false);
            var r = cube.GetComponent<Renderer>();
            r.sharedMaterial = iceMat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }
        inst.Add(go, SkillInfo.FrostStun, null).onEnd = () => inst.iceCount--;
    }

    // ---------- Lightning ----------

    // Jagged bright line from the sky to 'target', gone in a quarter of a second. Pooled; the high tier adds a wide
    // glow line and sparks at the strike.
    public static void Bolt(Vector3 target)
    {
        bool high = High;
        var b = boltPool.Count > 0 ? boltPool.Pop() : null;
        if (b == null || b.go == null)
        {
            if (boltMat == null) boltMat = new Material(Shader.Find("Sprites/Default"));
            b = new BoltObj { go = new GameObject("Bolt") };
            b.core = b.go.AddComponent<LineRenderer>();
            var gg = new GameObject("Glow");
            gg.transform.SetParent(b.go.transform, false);
            b.glow = gg.AddComponent<LineRenderer>();
            foreach (var lr in new[] { b.core, b.glow })
            {
                lr.sharedMaterial = boltMat;
                lr.numCapVertices = 2;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                lr.receiveShadows = false;
                lr.useWorldSpace = true;
            }
            b.core.startColor = b.core.endColor = new Color(0.9f, 0.93f, 1f);
            b.glow.startColor = b.glow.endColor = new Color(0.45f, 0.55f, 1f, 0.35f);
        }
        b.go.SetActive(true);
        int steps = high ? 9 : 5;
        // Slanted, so a camera looking steeply down sees a line and not a dot; a flash marks the strike.
        Vector2 side = UnityEngine.Random.insideUnitCircle.normalized * 14f;
        Vector3 top = target + new Vector3(side.x, 36f, side.y);
        NovaImpl(new Vector3(target.x, target.y - 0.8f, target.z), high ? 2.2f : 1.8f, new Color(0.9f, 0.95f, 1f, 0.9f), 0.3f, false);
        b.core.positionCount = steps + 1;
        b.glow.positionCount = steps + 1;
        for (int i = 0; i <= steps; i++)
        {
            float k = i / (float)steps;
            Vector3 p = Vector3.Lerp(top, target, k);
            if (i > 0 && i < steps) p += new Vector3(UnityEngine.Random.Range(-1.5f, 1.5f), 0f, UnityEngine.Random.Range(-1.5f, 1.5f));
            b.core.SetPosition(i, p);
            b.glow.SetPosition(i, p);
        }
        b.glow.enabled = high;
        b.core.widthMultiplier = 0.35f;
        b.glow.widthMultiplier = 1.1f;
        if (high) ImpactFx.Spray(target + Vector3.up * 0.3f, Vector3.up * 4f, 4f, new Color(0.85f, 0.92f, 1f), 6, 0.2f);
        var fx = Instance.Add(b.go, 0.25f, (f, t) =>
        {
            b.core.widthMultiplier = 0.35f * (1f - t);
            b.glow.widthMultiplier = 1.1f * (1f - t);
        });
        fx.recycle = go => { go.SetActive(false); boltPool.Push(b); };
    }

    // ---------- Nitro ----------

    // Exhaust flame at the rear of the truck; the high tier adds a glowing trail and a light. Created inactive; the
    // caller toggles it. The tier is read when the object is built.
    public static GameObject NitroTrail(Transform truck, TruckEntity entity)
    {
        bool high = High;
        var go = new GameObject("NitroTrail");
        go.transform.SetParent(truck, false);
        go.transform.localPosition = entity.hullCenter + new Vector3(0f, -0.2f, -entity.hullSize.z * 0.5f - 0.1f);
        if (high)
        {
            var tr = go.AddComponent<TrailRenderer>();
            tr.time = 0.6f;
            tr.widthCurve = new AnimationCurve(new Keyframe(0f, 0.9f), new Keyframe(1f, 0f));
            tr.colorGradient = Gradient(new Color(1f, 0.85f, 0.3f, 0.95f), new Color(1f, 0.3f, 0.05f, 0f));
            tr.sharedMaterial = Mat(Color.white);
            tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            tr.minVertexDistance = 0.2f;
            var light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.55f, 0.15f);
            light.range = 7f;
            light.intensity = 2.5f;
            light.shadows = LightShadows.None;
        }
        BuildFlame(go.transform, high);
        go.SetActive(false);
        return go;
    }

    static void BuildFlame(Transform parent, bool high)
    {
        if (softTex == null) softTex = MakeSoft();
        var fg = new GameObject("Flame");
        fg.transform.SetParent(parent, false);
        fg.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);   // +Z of the emitter points backwards
        var ps = fg.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = true;
        main.playOnAwake = true;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = high ? 90 : 30;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.2f, 0.4f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(4f, 8f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.45f, 0.8f);
        var em = ps.emission; em.rateOverTime = high ? 80f : 25f;
        var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = 7f; shape.radius = 0.12f;
        var col = ps.colorOverLifetime; col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.95f, 0.5f), 0f), new GradientColorKey(new Color(1f, 0.45f, 0.1f), 0.5f), new GradientColorKey(new Color(0.3f, 0.25f, 0.25f), 1f) },
                  new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0.7f, 0.5f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        var sz = ps.sizeOverLifetime; sz.enabled = true;
        sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0.2f)));
        var r = fg.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.sharedMaterial = Mat(Color.white, softTex);
    }

    static Texture2D MakeSoft()
    {
        const int n = 32;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n / 2f, n / 2f)) / (n / 2f);
            float a = Mathf.Clamp01(1f - d);
            tex.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
        }
        tex.Apply();
        return tex;
    }

    static Gradient Gradient(Color a, Color b)
    {
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(a, 0f), new GradientColorKey(b, 1f) }, new[] { new GradientAlphaKey(a.a, 0f), new GradientAlphaKey(b.a, 1f) });
        return g;
    }
}
