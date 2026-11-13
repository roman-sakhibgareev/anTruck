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
            var go = Ps1Style.Primitive(PrimitiveType.Cylinder);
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
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);   // a new system auto-plays; the duration can't be set then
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

    // Colour of a boss liquid / silk / spore effect (projectiles, splashes and pools share it).
    public static Color EffectColor(AtkEffect eff) =>
        eff == AtkEffect.Acid ? new Color(0.45f, 1f, 0.15f) : eff == AtkEffect.Web ? new Color(0.92f, 0.95f, 1f)
        : eff == AtkEffect.Poison ? new Color(0.75f, 0.9f, 0.2f) : new Color(1f, 0.5f, 0.2f);

    // A living puddle: an irregular terrain-hugging blob (GroundDecals) with a brighter wobbling rim and a few
    // satellite splats; acid bubbles and steams, spores drift as haze, web is a silk net of spokes and rings.
    public class Zone : MonoBehaviour
    {
        public AtkEffect effect;
        public float radius, life, dpsShare, slow = 1f;
        public int sourceId;
        float t, tick, fxT, seed;
        Color col;
        GroundDecals.Decal main, rim;
        readonly List<GroundDecals.Decal> splats = new List<GroundDecals.Decal>();
        Renderer net;
        MaterialPropertyBlock netBlock;

        public void Init(Vector3 centre, float rad, float seconds, AtkEffect eff, int src, float dps)
        {
            effect = eff; radius = rad; life = seconds; sourceId = src; dpsShare = dps;
            col = EffectColor(eff);
            slow = eff == AtkEffect.Web ? 0.3f : eff == AtkEffect.Acid ? 0.6f : eff == AtkEffect.Poison ? 0.75f : 1f;
            seed = Random.value * 10f;
            centre.y = Ground(centre);
            transform.position = centre;
            if (eff == AtkEffect.Web)
            {
                main = GroundDecals.Take(centre, rad, GroundDecals.Style.Soft, new Color(col.r, col.g, col.b, 0.25f), 0.08f);
                BuildNet(centre, rad);
            }
            else
            {
                float wob = eff == AtkEffect.Acid ? 0.28f : 0.18f;
                main = GroundDecals.Take(centre, rad, eff == AtkEffect.Acid ? GroundDecals.Style.Disc : GroundDecals.Style.Soft, col, wob);
                // The rim shares the blob's edge shape (same noise phases) so it hugs the outline.
                rim = GroundDecals.Take(centre, rad, GroundDecals.Style.Ring, col, wob);
                rim.p1 = main.p1; rim.p2 = main.p2; rim.p3 = main.p3;
                rim.Rebuild(rad * 1.02f);
                int n = eff == AtkEffect.Acid ? Random.Range(2, 4) : 0;
                for (int i = 0; i < n; i++)
                {
                    float a = Random.value * Mathf.PI * 2f;
                    Vector3 p = centre + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * rad * Random.Range(0.95f, 1.2f);
                    splats.Add(GroundDecals.Take(p, rad * Random.Range(0.12f, 0.25f), GroundDecals.Style.Disc, col, 0.35f));
                }
            }
            SetScale(0.25f);
            BossSystem.RegisterZone(this);
        }

        // Silk net: radial spokes and sagging rings, thin quads laid on the ground.
        void BuildNet(Vector3 centre, float rad)
        {
            var b = new MeshBuilder();
            float g = Ground(centre);
            const int spokes = 10, rings = 4;
            float w = Mathf.Clamp(rad * 0.025f, 0.08f, 0.3f);
            float[] ang = new float[spokes];
            for (int i = 0; i < spokes; i++) ang[i] = (i + Random.Range(-0.25f, 0.25f)) / spokes * Mathf.PI * 2f;
            System.Func<float, float, Vector3> P = (a, r) =>
            {
                Vector3 l = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * r;
                l.y = Ground(centre + l) - g + 0.14f;
                return l;
            };
            System.Action<Vector3, Vector3, float> Seg = (p0, p1, alpha) =>
            {
                Vector3 d = p1 - p0; d.y = 0f;
                Vector3 side = Vector3.Cross(Vector3.up, d.sqrMagnitude > 1e-4f ? d.normalized : Vector3.forward) * w;
                Color c = new Color(1f, 1f, 1f, alpha);
                int a0 = b.Add(p0 - side, c), a1 = b.Add(p0 + side, c), b1 = b.Add(p1 + side, c), b0 = b.Add(p1 - side, c);
                b.Quad(a0, a1, b1, b0);
            };
            for (int i = 0; i < spokes; i++)
            {
                const int cuts = 4;
                for (int k = 0; k < cuts; k++) Seg(P(ang[i], rad * k / cuts), P(ang[i], rad * (k + 1) / cuts), 0.9f);
            }
            for (int r = 1; r <= rings; r++)
            {
                float rr = rad * r / (rings + 0.4f);
                for (int i = 0; i < spokes; i++)
                {
                    float a0 = ang[i], a1 = ang[(i + 1) % spokes] + (i == spokes - 1 ? Mathf.PI * 2f : 0f);
                    // Sag toward the centre between spokes, like a real orb web.
                    Vector3 p0 = P(a0, rr), p1 = P(a1, rr), pm = P((a0 + a1) * 0.5f, rr * 0.9f);
                    Seg(p0, pm, 0.75f); Seg(pm, p1, 0.75f);
                }
            }
            var go = new GameObject("WebNet");
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = b.Build();
            net = go.AddComponent<MeshRenderer>();
            net.sharedMaterial = Mat;
            net.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            netBlock = new MaterialPropertyBlock();
        }

        void SetScale(float s)
        {
            if (main != null) main.SetScale(s);
            if (rim != null) rim.SetScale(s);
            if (net != null) net.transform.localScale = new Vector3(s, 1f, s);
        }

        void OnDestroy()
        {
            BossSystem.UnregisterZone(this);
            if (main != null) main.Release();
            if (rim != null) rim.Release();
            foreach (var s in splats) s.Release();
            splats.Clear();
            if (net != null) Destroy(net.GetComponent<MeshFilter>().sharedMesh);
        }

        void Update()
        {
            t += Time.deltaTime;
            if (t >= life) { Destroy(gameObject); return; }
            float fade = Mathf.Clamp01((life - t) / 1.2f);
            // Splash-in: grows to full size in 0.25 s; shrinks a little while fading out.
            SetScale(Mathf.Lerp(0.25f, 1f, Mathf.Clamp01(t / 0.25f)) * Mathf.Lerp(0.8f, 1f, fade));
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 3.2f + seed);
            if (effect == AtkEffect.Web)
            {
                main.SetColor(new Color(col.r, col.g, col.b, 0.22f * fade));
                netBlock.SetColor("_Color", new Color(1f, 1f, 1f, 0.8f * fade));
                net.SetPropertyBlock(netBlock);
            }
            else
            {
                Color dark = Color.Lerp(col, Color.black, 0.45f), mid = Color.Lerp(dark, col, 0.35f + 0.25f * pulse);
                mid.a = (effect == AtkEffect.Acid ? 0.85f : 0.5f) * fade;
                main.SetColor(mid);
                Color rc = Color.Lerp(col, Color.white, 0.25f * pulse); rc.a = 0.9f * fade;
                rim.SetColor(rc);
                foreach (var s in splats) s.SetColor(mid);
            }
            Bubble();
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

        // Shared ImpactFx emitters (no particle system per zone); only near the camera and on the high FX tier.
        void Bubble()
        {
            if (effect == AtkEffect.Web || GameSettings.FxQuality <= 0) return;
            fxT -= Time.deltaTime;
            if (fxT > 0f) return;
            var cam = Camera.main;
            if (cam == null || (cam.transform.position - transform.position).sqrMagnitude > 110f * 110f) { fxT = 0.5f; return; }
            fxT = Random.Range(0.06f, 0.14f) * Mathf.Clamp(6f / radius, 0.5f, 1.5f);
            Vector2 q = Random.insideUnitCircle * radius * 0.8f;
            Vector3 at = transform.position + new Vector3(q.x, 0f, q.y);
            at.y = Ground(at) + 0.2f;
            if (effect == AtkEffect.Acid)
            {
                // Bubble pops: a couple of bright droplets jump up; now and then a wisp of steam.
                ImpactFx.Spray(at, Vector3.up * Random.Range(1.5f, 3f), 0.5f, Color.Lerp(col, Color.white, 0.3f), 2, 0.22f);
                if (Random.value < 0.35f) ImpactFx.Puff(at + Vector3.up * 0.3f, Random.Range(0.8f, 1.4f), new Color(0.75f, 0.95f, 0.6f), 1, 1.2f, 1f, 1.8f);
            }
            else ImpactFx.Puff(at + Vector3.up * 0.5f, Random.Range(1.2f, 2f), new Color(col.r, col.g, col.b, 0.8f), 1, 0.5f, 1.4f, 2.4f);
        }
    }

    // ---------- lobbed projectiles (spit, eggs, web balls, spore bombs) ----------

    public enum LobStyle { Acid, Egg, Web, Spore }

    static Mesh blobMesh;

    // Low-poly lumpy blob (jittered octahedron subdivided once), white vertex colours, brighter on top.
    static Mesh BlobMesh()
    {
        if (blobMesh != null) return blobMesh;
        var b = new MeshBuilder();
        Vector3[] o = { Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back };
        int[,] f = { { 0, 4, 3 }, { 0, 3, 5 }, { 0, 5, 2 }, { 0, 2, 4 }, { 1, 3, 4 }, { 1, 5, 3 }, { 1, 2, 5 }, { 1, 4, 2 } };
        var rnd = new System.Random(7);
        System.Func<Vector3, Vector3> J = p => p.normalized * (0.85f + 0.3f * (float)rnd.NextDouble());
        System.Func<Vector3, Color> C = p => { float k = 0.65f + 0.35f * (p.normalized.y * 0.5f + 0.5f); return new Color(k, k, k, 1f); };
        var mids = new Dictionary<long, Vector3>();
        System.Func<Vector3, Vector3, Vector3> M = (a, c) =>
        {
            long key = ((long)(a + c).GetHashCode());
            if (!mids.TryGetValue(key, out var m)) { m = J((a + c) * 0.5f); mids[key] = m; }
            return m;
        };
        for (int i = 0; i < 8; i++)
        {
            Vector3 a = o[f[i, 0]], c = o[f[i, 1]], d = o[f[i, 2]];
            Vector3 ac = M(a, c), cd = M(c, d), da = M(d, a);
            foreach (var tri in new[] { new[] { a, ac, da }, new[] { ac, c, cd }, new[] { da, cd, d }, new[] { ac, cd, da } })
            {
                int i0 = b.Add(tri[0], C(tri[0])), i1 = b.Add(tri[1], C(tri[1])), i2 = b.Add(tri[2], C(tri[2]));
                b.Tri(i0, i1, i2);
            }
        }
        blobMesh = b.Build();
        blobMesh.name = "BossBlob";
        return blobMesh;
    }

    // Flies a ballistic arc from 'from' to the ground at 'to' in exactly 'flight' seconds, so it lands when the
    // attack's damage resolves. Purely visual: the damage is still resolved by the boss at the strike time.
    public class Lob : MonoBehaviour
    {
        Vector3 from, to, last;
        float flight, t, arc, size, trailT, spin;
        LobStyle style;
        Color col;
        MaterialPropertyBlock block;
        Renderer rend;

        public void Init(Vector3 a, Vector3 b, float seconds, LobStyle s, Color c, float sz, float arcMul)
        {
            from = a; to = b; flight = Mathf.Max(0.15f, seconds); style = s; col = c; size = sz;
            float dist = Vector3.Distance(new Vector3(a.x, 0f, a.z), new Vector3(b.x, 0f, b.z));
            arc = Mathf.Clamp(dist * 0.28f, 3f, 22f) * arcMul + Mathf.Max(0f, b.y - a.y);
            spin = Random.Range(-400f, 400f);
            last = a;
            transform.position = a;
            gameObject.AddComponent<MeshFilter>().sharedMesh = BlobMesh();
            rend = gameObject.AddComponent<MeshRenderer>();
            rend.sharedMaterial = Mat;
            rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            block = new MaterialPropertyBlock();
            block.SetColor("_Color", c);
            rend.SetPropertyBlock(block);
            if (s == LobStyle.Web || s == LobStyle.Acid)
            {
                // Silk thread / acid streak behind the blob.
                var tr = gameObject.AddComponent<TrailRenderer>();
                tr.sharedMaterial = Mat;
                tr.time = s == LobStyle.Web ? 0.45f : 0.18f;
                tr.startWidth = s == LobStyle.Web ? 0.18f : sz * 0.8f;
                tr.endWidth = 0f;
                tr.minVertexDistance = 0.6f;
                tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                Color tc = s == LobStyle.Web ? new Color(1f, 1f, 1f, 0.85f) : new Color(c.r, c.g, c.b, 0.7f);
                tr.startColor = tc; tr.endColor = new Color(tc.r, tc.g, tc.b, 0f);
            }
            Apply(0f);
        }

        void Apply(float k)
        {
            Vector3 p = Vector3.Lerp(from, to, k);
            p.y += arc * 4f * k * (1f - k);
            transform.position = p;
            Vector3 v = p - last;
            last = p;
            // Liquid stretches along its flight and wobbles; eggs and spore pods tumble.
            if (style == LobStyle.Acid || style == LobStyle.Web)
            {
                if (v.sqrMagnitude > 1e-5f) transform.rotation = Quaternion.LookRotation(v);
                float w = 1f + 0.15f * Mathf.Sin(t * 22f);
                transform.localScale = new Vector3(size * w, size / w, size * 1.6f);
            }
            else
            {
                transform.Rotate(spin * Time.deltaTime, spin * 0.6f * Time.deltaTime, 0f, Space.Self);
                transform.localScale = style == LobStyle.Egg ? new Vector3(size, size * 1.35f, size) : Vector3.one * size;
            }
        }

        void Update()
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / flight);
            Apply(k);
            trailT -= Time.deltaTime;
            if (trailT <= 0f && GameSettings.FxQuality > 0)
            {
                trailT = 0.05f;
                if (style == LobStyle.Acid) ImpactFx.Spray(transform.position, Vector3.down * 1.5f, 0.8f, col, 1, size * 0.3f);
                else if (style == LobStyle.Spore) ImpactFx.Puff(transform.position, size * 0.8f, new Color(col.r, col.g, col.b, 0.7f), 1, 0.2f, 0.5f, 0.9f);
            }
            if (k >= 1f)
            {
                Splash(to, col, size * 2.2f, style);
                Destroy(gameObject);
            }
        }
    }

    // Launches a blob; returns it so the caller can cancel it with its attack.
    // arcMul < 1 = flatter (jets).
    public static GameObject LobTo(Vector3 from, Vector3 to, float flight, LobStyle style, Color col, float size, float arcMul = 1f)
    {
        to.y = Ground(to);
        var go = new GameObject("BossLob_" + style);
        go.AddComponent<Lob>().Init(from, to, flight, style, col, size, arcMul);
        return go;
    }

    // Spit leaving the mouth: a spray of droplets along the launch direction.
    public static void Muzzle(Vector3 at, Vector3 dir, Color col, float size)
    {
        ImpactFx.Spray(at, dir.normalized * 6f + Vector3.up * 2f, 1.5f, col, 6, size * 0.35f);
        ImpactFx.Puff(at, size, new Color(col.r, col.g, col.b, 0.6f), 2, 1f, 0.4f, 0.8f);
    }

    // Landing splash: droplets thrown out radially, a low ring and a wet slap.
    public static void Splash(Vector3 at, Color col, float r, LobStyle style)
    {
        at.y = Ground(at) + 0.3f;
        int n = style == LobStyle.Web ? 6 : 12;
        for (int i = 0; i < n; i++)
        {
            float a = i / (float)n * Mathf.PI * 2f + Random.value * 0.4f;
            Vector3 d = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
            ImpactFx.Spray(at, d * Random.Range(3f, 6f) + Vector3.up * Random.Range(3f, 6f), 0.8f, col, 1, Mathf.Clamp(r * 0.12f, 0.25f, 0.6f));
        }
        if (style == LobStyle.Spore) ImpactFx.Puff(at + Vector3.up, r * 0.8f, new Color(col.r, col.g, col.b, 0.85f), 5, 1.5f, 1.2f, 2.2f);
        else if (style == LobStyle.Egg) ImpactFx.Puff(at + Vector3.up * 0.5f, r * 0.5f, new Color(1f, 0.95f, 0.75f, 0.8f), 3, 1f, 0.6f, 1.2f);
        else ImpactFx.Puff(at + Vector3.up * 0.4f, r * 0.5f, Color.Lerp(col, Color.white, 0.4f), 2, 1.5f, 0.6f, 1.1f);
        Shockwave(at, r, 0.35f, Color.Lerp(col, Color.white, 0.3f), 0.18f);
        Sfx.Play(r > 3f ? Sfx.Id.SplashBig : Sfx.Id.SplashSmall, at, 0.8f);
    }

    // Silk strand shot from the mouth to the end of a line attack: a thin sagging line that shoots out, then fades.
    public class Strand : MonoBehaviour
    {
        LineRenderer lr;
        Vector3 a, b;
        float t;
        const float Shoot = 0.18f, Life = 2.2f;
        public void Init(Vector3 from, Vector3 to)
        {
            a = from; b = to; b.y = Ground(b) + 0.3f;
            lr = gameObject.AddComponent<LineRenderer>();
            lr.sharedMaterial = Mat;
            lr.positionCount = 12;
            lr.widthMultiplier = 0.22f;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Update();
        }
        void Update()
        {
            t += Time.deltaTime;
            if (t >= Life) { Destroy(gameObject); return; }
            float reach = Mathf.Clamp01(t / Shoot);
            float alpha = 0.9f * Mathf.Clamp01((Life - t) / 0.8f);
            lr.startColor = lr.endColor = new Color(1f, 1f, 1f, alpha);
            for (int i = 0; i < 12; i++)
            {
                float k = i / 11f * reach;
                Vector3 p = Vector3.Lerp(a, b, k);
                p.y -= Mathf.Sin(k * Mathf.PI) * 1.2f;
                lr.SetPosition(i, p);
            }
        }
    }

    public static void ShootStrand(Vector3 from, Vector3 to) => new GameObject("BossStrand").AddComponent<Strand>().Init(from, to);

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
