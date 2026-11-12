using System.Collections.Generic;
using UnityEngine;

// Ground telegraphs, shock rings, pillars, puffs and lingering zones for the boss attacks (WoW / Lost Ark style "see where it lands").
// All meshes are built at runtime with vertex colours on Sprites/Default (no assets). Docs/Design/BOSSES.md.
public static class BossFx
{
    static Material mat;
    public static Material Mat
    {
        get
        {
            if (mat == null)
            {
                mat = new Material(Shader.Find("Sprites/Default")) { name = "BossFx", mainTexture = Texture2D.whiteTexture };
                mat.renderQueue = 3100;
            }
            return mat;
        }
    }

    public static float Ground(Vector3 p)
    {
        var a = AntManager.Instance;
        return a != null ? a.GroundHeight(p) : p.y;
    }

    // ---------- meshes (local space around a pivot on the ground) ----------

    class MeshBuilder
    {
        public List<Vector3> v = new List<Vector3>();
        public List<Color> c = new List<Color>();
        public List<int> t = new List<int>();
        public int Add(Vector3 p, Color col) { v.Add(p); c.Add(col); return v.Count - 1; }
        public void Tri(int a, int b, int d) { t.Add(a); t.Add(b); t.Add(d); }
        public void Quad(int a, int b, int d, int e) { Tri(a, b, d); Tri(a, d, e); }
        public Mesh Build()
        {
            var m = new Mesh { name = "BossFxMesh" };
            m.SetVertices(v); m.SetColors(c); m.SetTriangles(t, 0);
            m.RecalculateBounds();
            return m;
        }
    }

    const float Lift = 0.35f;

    static float LocalY(Vector3 pivotWorld, Vector3 localOffset, float pivotGround)
        => Ground(pivotWorld + localOffset) - pivotGround + Lift;

    // Filled disc (fan) or annulus (inner > 0) around the pivot.
    public static Mesh DiscMesh(Vector3 pivot, float radius, float inner, Color col, int seg = 40)
    {
        var b = new MeshBuilder();
        float g = Ground(pivot);
        var centre = inner <= 0f ? b.Add(new Vector3(0f, Lift, 0f), col) : -1;
        int[] outer = new int[seg + 1], inn = new int[seg + 1];
        for (int i = 0; i <= seg; i++)
        {
            float a = i / (float)seg * Mathf.PI * 2f;
            Vector3 d = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
            Vector3 po = d * radius;
            outer[i] = b.Add(new Vector3(po.x, LocalY(pivot, po, g), po.z), col);
            if (inner > 0f)
            {
                Vector3 pi = d * inner;
                inn[i] = b.Add(new Vector3(pi.x, LocalY(pivot, pi, g), pi.z), col);
            }
        }
        for (int i = 0; i < seg; i++)
        {
            if (inner <= 0f) b.Tri(centre, outer[i + 1], outer[i]);
            else b.Quad(inn[i], inn[i + 1], outer[i + 1], outer[i]);
        }
        return b.Build();
    }

    // Strip along +Z of the pivot: length L, half width hw, cut every 3 m so it follows the terrain.
    public static Mesh StripMesh(Vector3 pivot, Vector3 dir, float length, float halfWidth, Color col)
    {
        var b = new MeshBuilder();
        float g = Ground(pivot);
        dir.y = 0f; dir.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, dir);
        int n = Mathf.Max(1, Mathf.CeilToInt(length / 3f));
        int prevL = -1, prevR = -1;
        for (int i = 0; i <= n; i++)
        {
            float z = length * i / n;
            Vector3 l = new Vector3(-halfWidth, 0f, z), r = new Vector3(halfWidth, 0f, z);
            // local axes are (right, up, dir) of the pivot's rotation; the caller rotates the pivot to face dir.
            Vector3 wl = pivot + dir * z - right * halfWidth, wr = pivot + dir * z + right * halfWidth;
            int li = b.Add(new Vector3(l.x, Ground(wl) - g + Lift, l.z), col), ri = b.Add(new Vector3(r.x, Ground(wr) - g + Lift, r.z), col);
            if (prevL >= 0) b.Quad(prevL, li, ri, prevR);
            prevL = li; prevR = ri;
        }
        return b.Build();
    }

    // Sector with its apex at the pivot, opening around +Z.
    public static Mesh ConeMesh(Vector3 pivot, Vector3 dir, float angle, float length, Color col)
    {
        var b = new MeshBuilder();
        float g = Ground(pivot);
        dir.y = 0f; dir.Normalize();
        Quaternion face = Quaternion.LookRotation(dir, Vector3.up);
        int seg = Mathf.Clamp(Mathf.CeilToInt(angle / 8f), 4, 40);
        int apex = b.Add(new Vector3(0f, Lift, 0f), col);
        int prev = -1;
        for (int i = 0; i <= seg; i++)
        {
            float a = (-angle * 0.5f + angle * i / seg) * Mathf.Deg2Rad;
            Vector3 lo = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * length;
            Vector3 w = pivot + face * lo;
            int idx = b.Add(new Vector3(lo.x, Ground(w) - g + Lift, lo.z), col);
            if (prev >= 0) b.Tri(apex, idx, prev);
            prev = idx;
        }
        return b.Build();
    }

    // ---------- telegraph ----------

    public class Telegraph : MonoBehaviour
    {
        public float duration = 1.5f;
        public Color color = new Color(1f, 0.25f, 0.1f);
        public bool growLength;       // fill grows along local Z (strips) instead of in XZ
        public bool pulse = true;
        float t;
        Transform fill;
        Renderer baseR, fillR;
        MaterialPropertyBlock block;
        bool flashing;
        float flashT;

        public void Build(Mesh baseMesh, Mesh fillMesh, Color col)
        {
            color = col;
            var baseGo = new GameObject("Base");
            baseGo.transform.SetParent(transform, false);
            baseGo.AddComponent<MeshFilter>().sharedMesh = baseMesh;
            baseR = baseGo.AddComponent<MeshRenderer>();
            baseR.sharedMaterial = Mat;
            baseR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            baseR.receiveShadows = false;
            var fillGo = new GameObject("Fill");
            fillGo.transform.SetParent(transform, false);
            fillGo.transform.localPosition = new Vector3(0f, 0.04f, 0f);
            fillGo.AddComponent<MeshFilter>().sharedMesh = fillMesh;
            fillR = fillGo.AddComponent<MeshRenderer>();
            fillR.sharedMaterial = Mat;
            fillR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            fillR.receiveShadows = false;
            fill = fillGo.transform;
            block = new MaterialPropertyBlock();
            Apply(0f);
        }

        void Apply(float p)
        {
            float pulseK = pulse ? 0.85f + 0.15f * Mathf.Sin(Time.time * 14f) : 1f;
            block.SetColor("_Color", new Color(color.r, color.g, color.b, 0.28f * pulseK));
            baseR.SetPropertyBlock(block);
            var fb = new MaterialPropertyBlock();
            fb.SetColor("_Color", new Color(Mathf.Lerp(color.r, 1f, p * 0.5f), Mathf.Lerp(color.g, 0.9f, p * 0.35f), color.b, 0.35f + 0.4f * p));
            fillR.SetPropertyBlock(fb);
        }

        public void Flash() { flashing = true; flashT = 0f; }

        void Update()
        {
            if (flashing)
            {
                flashT += Time.deltaTime;
                float k = 1f - flashT / 0.25f;
                if (k <= 0f) { Destroy(gameObject); return; }
                var fb = new MaterialPropertyBlock();
                fb.SetColor("_Color", new Color(1f, 0.95f, 0.8f, 0.8f * k));
                fillR.SetPropertyBlock(fb);
                baseR.enabled = false;
                return;
            }
            t += Time.deltaTime;
            float p = Mathf.Clamp01(t / Mathf.Max(0.01f, duration));
            if (growLength) fill.localScale = new Vector3(1f, 1f, Mathf.Max(0.001f, p));
            else fill.localScale = new Vector3(Mathf.Max(0.001f, p), 1f, Mathf.Max(0.001f, p));
            Apply(p);
        }

        public float Progress => Mathf.Clamp01(t / Mathf.Max(0.01f, duration));
    }

    public static Telegraph DiscTelegraph(Vector3 centre, float radius, float duration, Color col)
    {
        centre.y = Ground(centre);
        var go = new GameObject("TelegraphDisc");
        go.transform.position = centre;
        var tg = go.AddComponent<Telegraph>();
        tg.duration = duration;
        tg.Build(DiscMesh(centre, radius, 0f, Color.white), DiscMesh(centre, radius * 0.98f, 0f, Color.white), col);
        return tg;
    }

    public static Telegraph LineTelegraph(Vector3 from, Vector3 dir, float length, float halfWidth, float duration, Color col)
    {
        dir.y = 0f; dir.Normalize();
        from.y = Ground(from);
        var go = new GameObject("TelegraphLine");
        go.transform.position = from;
        go.transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
        var tg = go.AddComponent<Telegraph>();
        tg.duration = duration;
        tg.growLength = true;
        // Strip meshes are built in the rotated pivot frame: local +Z = dir.
        tg.Build(LocalStrip(from, dir, length, halfWidth), LocalStrip(from, dir, length, halfWidth * 0.97f), col);
        return tg;
    }

    // StripMesh already emits vertices with local x = across, z = along.
    static Mesh LocalStrip(Vector3 from, Vector3 dir, float length, float halfWidth) => StripMesh(from, dir, length, halfWidth, Color.white);

    public static Telegraph ConeTelegraph(Vector3 apex, Vector3 dir, float angle, float length, float duration, Color col)
    {
        dir.y = 0f; dir.Normalize();
        apex.y = Ground(apex);
        var go = new GameObject("TelegraphCone");
        go.transform.position = apex;
        go.transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
        var tg = go.AddComponent<Telegraph>();
        tg.duration = duration;
        tg.Build(ConeMesh(apex, dir, angle, length, Color.white), ConeMesh(apex, dir, angle, length * 0.98f, Color.white), col);
        return tg;
    }

    // ---------- one-shot effects ----------

    class Shock : MonoBehaviour
    {
        public float maxRadius, duration, width;
        public Color color;
        float t;
        Transform ring;
        Renderer r;
        public void Init(Mesh m)
        {
            var go = new GameObject("Ring");
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = m;
            r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = Mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ring = go.transform;
        }
        void Update()
        {
            t += Time.deltaTime;
            float p = t / duration;
            if (p >= 1f) { Destroy(gameObject); return; }
            float s = Mathf.Max(0.05f, p * maxRadius);
            ring.localScale = new Vector3(s, 1f, s);
            var b = new MaterialPropertyBlock();
            b.SetColor("_Color", new Color(color.r, color.g, color.b, 0.9f * (1f - p)));
            r.SetPropertyBlock(b);
        }
    }

    // Expanding ring on the ground. Mesh is an annulus of radius 1 with the given relative width, scaled up by the effect.
    public static void Shockwave(Vector3 centre, float maxRadius, float duration, Color col, float widthFraction = 0.12f)
    {
        centre.y = Ground(centre);
        var go = new GameObject("Shockwave");
        go.transform.position = centre;
        var s = go.AddComponent<Shock>();
        s.maxRadius = maxRadius; s.duration = duration; s.color = col;
        s.Init(DiscMesh(centre, 1f, 1f - widthFraction, Color.white, 48));
    }

    class Pillar : MonoBehaviour
    {
        public float duration, height, radius;
        public Color color;
        float t;
        Renderer r;
        void Start()
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, height * 0.5f, 0f);
            go.transform.localScale = new Vector3(radius * 2f, height * 0.5f, radius * 2f);
            r = go.GetComponent<Renderer>();
            r.sharedMaterial = Mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        void Update()
        {
            t += Time.deltaTime;
            float p = t / duration;
            if (p >= 1f) { Destroy(gameObject); return; }
            transform.localScale = new Vector3(1f - p * 0.6f, 1f, 1f - p * 0.6f);
            var b = new MaterialPropertyBlock();
            b.SetColor("_Color", new Color(color.r, color.g, color.b, 0.55f * (1f - p)));
            if (r != null) r.SetPropertyBlock(b);
        }
    }

    public static void Column(Vector3 at, float radius, float height, float duration, Color col)
    {
        at.y = Ground(at);
        var go = new GameObject("BossColumn");
        go.transform.position = at;
        var p = go.AddComponent<Pillar>();
        p.radius = radius; p.height = height; p.duration = duration; p.color = col;
    }

    // Particle burst (dust / sparks / ichor); one temporary particle system that destroys itself.
    public static void Puff(Vector3 at, Color col, int count, float speed, float size, float life, float gravity = 0.6f, float radius = 0.5f)
    {
        var go = new GameObject("BossPuff");
        go.transform.position = at;
        var ps = go.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.duration = 0.3f; main.loop = false; main.playOnAwake = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.6f, life);
        main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.4f, speed);
        main.startSize = new ParticleSystem.MinMaxCurve(size * 0.5f, size);
        main.startColor = new ParticleSystem.MinMaxGradient(col, Color.Lerp(col, Color.black, 0.3f));
        main.gravityModifier = gravity;
        main.maxParticles = Mathf.Max(8, count);
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        var em = ps.emission; em.enabled = true; em.rateOverTime = 0f;
        em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)Mathf.Min(count, 500)) });
        var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = radius;
        var col2 = ps.colorOverLifetime; col2.enabled = true;
        var grad = new Gradient();
        grad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
        col2.color = grad;
        var rend = go.GetComponent<ParticleSystemRenderer>();
        rend.sharedMaterial = Mat;
        rend.renderMode = ParticleSystemRenderMode.Billboard;
        ps.Play();
        Object.Destroy(go, life + 0.6f);
    }

    // ---------- lingering ground zone (acid, web, spores) ----------

    public class Zone : MonoBehaviour
    {
        public AtkEffect effect;
        public float radius, life, dpsShare, slow = 1f;
        public int sourceId;
        float t, tick;
        Renderer r;
        Color col;

        public void Init(Vector3 centre, float rad, float seconds, AtkEffect eff, int src, float dps)
        {
            effect = eff; radius = rad; life = seconds; sourceId = src; dpsShare = dps;
            col = eff == AtkEffect.Acid ? new Color(0.45f, 1f, 0.15f) : eff == AtkEffect.Web ? new Color(0.9f, 0.95f, 1f)
                : eff == AtkEffect.Poison ? new Color(0.75f, 0.9f, 0.2f) : new Color(1f, 0.5f, 0.2f);
            slow = eff == AtkEffect.Web ? 0.3f : eff == AtkEffect.Acid ? 0.6f : eff == AtkEffect.Poison ? 0.75f : 1f;
            centre.y = Ground(centre);
            transform.position = centre;
            var go = new GameObject("ZoneDisc");
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = DiscMesh(centre, rad, 0f, Color.white, 32);
            r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = Mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            BossSystem.RegisterZone(this);
        }

        void OnDestroy() { BossSystem.UnregisterZone(this); }

        void Update()
        {
            t += Time.deltaTime;
            if (t >= life) { Destroy(gameObject); return; }
            float fade = Mathf.Clamp01((life - t) / 1.2f);
            var b = new MaterialPropertyBlock();
            float wob = 0.9f + 0.1f * Mathf.Sin(Time.time * 4f + transform.position.x);
            b.SetColor("_Color", new Color(col.r, col.g, col.b, 0.38f * fade * wob));
            r.SetPropertyBlock(b);
            tick += Time.deltaTime;
            if (tick < 0.25f) return;
            float dt = tick; tick = 0f;
            foreach (var truck in TruckEntity.All)
            {
                if (truck == null || !truck.IsAlive) continue;
                Vector3 d = truck.transform.position - transform.position; d.y = 0f;
                if (d.magnitude > radius + 1.5f) continue;
                if (slow < 1f) truck.ApplySlow(slow, 0.6f);
                if (dpsShare > 0f && truck.Health != null)
                    WorldActions.ApplyDamage(truck.Id, dpsShare * truck.Health.Max * dt, sourceId, "boss");
            }
        }
    }

    public static Zone SpawnZone(Vector3 centre, float radius, float seconds, AtkEffect effect, int sourceId, float dpsShare)
    {
        var go = new GameObject("BossZone_" + effect);
        var z = go.AddComponent<Zone>();
        z.Init(centre, radius, seconds, effect, sourceId, dpsShare);
        return z;
    }

    // ---------- floating text (billboard TextMesh) ----------

    class FloatTextMb : MonoBehaviour
    {
        public float life = 1.6f;
        float t;
        TextMesh tm;
        Color c0;
        void Start() { tm = GetComponent<TextMesh>(); c0 = tm.color; }
        void Update()
        {
            t += Time.deltaTime;
            transform.position += Vector3.up * (2.2f * Time.deltaTime);
            var cam = Camera.main;
            if (cam != null) transform.rotation = cam.transform.rotation;
            float k = 1f - Mathf.Clamp01((t - life * 0.6f) / (life * 0.4f));
            if (tm != null) tm.color = new Color(c0.r, c0.g, c0.b, k);
            if (t >= life) Destroy(gameObject);
        }
    }

    public static void FloatText(Vector3 at, string text, Color col, float size = 1f)
    {
        var go = new GameObject("BossText");
        go.transform.position = at;
        var tm = go.AddComponent<TextMesh>();
        tm.text = text; tm.color = col; tm.characterSize = 0.35f * size; tm.fontSize = 64;
        tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center;
        tm.fontStyle = FontStyle.Bold;
        go.AddComponent<FloatTextMb>();
    }
}
