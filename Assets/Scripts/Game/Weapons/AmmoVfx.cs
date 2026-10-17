using UnityEngine;

// Visual feedback for electric and fire ammo (design: Docs/Design/AMMO_VFX.md).
//  - Electric: jagged chain-lightning bolts (pooled LineRenderers) between the shocked ant and each arc target,
//    blue-white sparks on every victim and at the muzzle.
//  - Fire: a flame burst on every ignition hit and flames that follow each burning ant while its burn lasts.
// Everything is pooled: 20 bolts (ring buffer, oldest is reused), 40 burning ants tracked, two shared particle
// systems. No per-frame allocations. Self-installing like ImpactFx; the hooks are one-liners in
// AntManager (ApplyStatus / Shock) and ProjectileSystem.Fire.
public class AmmoVfx : MonoBehaviour
{
    public static bool Enabled = true;

    const int MaxBolts = 20, MaxFlames = 40, BoltPoints = 9;
    const float BoltLife = 0.25f, BoltFlicker = 0.05f;

    static AmmoVfx instance;

    class Bolt
    {
        public LineRenderer glow, core;
        public Vector3 a, b;
        public float age = 99f, nextJitter;
        public float width;
    }

    struct Flame { public AntManager.Ant ant; public int id; public float acc; }

    Bolt[] bolts = new Bolt[MaxBolts];
    int nextBolt;
    Flame[] flames = new Flame[MaxFlames];
    int flameCount;
    ParticleSystem flame, sparks;
    readonly Vector3[] buf = new Vector3[BoltPoints];

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if (instance != null) return;
        var go = new GameObject("AmmoVfx");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<AmmoVfx>();
    }

    // ---- hooks ----

    // Electric arc from the shocked ant to one chained ant (world aim points).
    public static void Arc(Vector3 from, Vector3 to) { if (instance != null && Enabled) instance.SpawnBolt(from, to); }

    // Blue-white spark burst on an electric victim / muzzle.
    public static void Spark(Vector3 at, int count = 8) { if (instance != null && Enabled) instance.EmitSparks(at, count); }

    // A fire round just set (or re-fed) this ant: flame burst now, flames follow it while the burn lasts.
    public static void Burn(AntManager.Ant a) { if (instance != null && Enabled && a != null) instance.Ignite(a); }

    // Muzzle effect for special rounds (electric: blue sparks, fire: a small flame puff).
    public static void Muzzle(Vector3 at, Vector3 dir, AmmoType type)
    {
        if (instance == null || !Enabled) return;
        if (type == AmmoType.Electric) instance.EmitSparks(at + dir * 0.2f, 4);
        else if (type == AmmoType.Fire) instance.EmitFlames(at + dir * 0.3f, 4, 0.5f, 1f, dir);
    }

    // ---- setup ----

    void Awake()
    {
        var shader = Shader.Find("Sprites/Default");
        var soft = MakeSoft();
        flame = BuildPs("AmmoFlame", shader, soft, 220);
        sparks = BuildPs("AmmoSparks", shader, null, 160);
        var mat = new Material(shader);
        for (int i = 0; i < MaxBolts; i++)
        {
            var b = new Bolt();
            b.glow = BuildLine("BoltGlow" + i, mat, new Color(0.25f, 0.5f, 1f, 0.85f));
            b.core = BuildLine("BoltCore" + i, mat, new Color(0.9f, 0.97f, 1f, 1f));
            bolts[i] = b;
        }
    }

    LineRenderer BuildLine(string name, Material mat, Color c)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        var lr = go.AddComponent<LineRenderer>();
        lr.useWorldSpace = true;
        lr.positionCount = BoltPoints;
        lr.sharedMaterial = mat;
        lr.startColor = lr.endColor = c;
        lr.numCapVertices = 0;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        lr.alignment = LineAlignment.View;
        lr.enabled = false;
        return lr;
    }

    ParticleSystem BuildPs(string name, Shader shader, Texture2D tex, int max)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = max;
        main.startLifetime = 0.5f;
        var em = ps.emission; em.enabled = false;
        var shape = ps.shape; shape.enabled = false;
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var grad = new Gradient();
        grad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(1f, 0.45f, 0.1f), 0.5f), new GradientColorKey(new Color(0.3f, 0.05f, 0.02f), 1f) },
                     new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.5f), new GradientAlphaKey(0f, 1f) });
        // sparks keep their own start colour: a plain white->transparent fade
        if (tex == null)
            grad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                         new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.6f), new GradientAlphaKey(0f, 1f) });
        col.color = grad;
        var sz = ps.sizeOverLifetime;
        sz.enabled = true;
        sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, tex != null ? 0.3f : 0.5f));
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        var mat = new Material(shader);
        if (tex != null) mat.mainTexture = tex;
        r.sharedMaterial = mat;
        return ps;
    }

    static Texture2D MakeSoft()
    {
        const int n = 16;
        var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n * 0.5f, n * 0.5f)) / (n * 0.5f);
                t.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(1.2f - d * 1.2f)));
            }
        t.Apply();
        return t;
    }

    // ---- update ----

    static float Far(Vector3 p)
    {
        var cam = Camera.main;
        return cam != null ? Mathf.Clamp(Vector3.Distance(cam.transform.position, p) / 25f, 1f, 6f) : 1f;
    }

    void Update()
    {
        float dt = Time.deltaTime;
        float now = Time.time;

        for (int i = 0; i < MaxBolts; i++)
        {
            var b = bolts[i];
            if (b.age >= BoltLife) continue;
            b.age += dt;
            if (b.age >= BoltLife) { b.glow.enabled = b.core.enabled = false; continue; }
            if (b.age >= b.nextJitter) { b.nextJitter = b.age + BoltFlicker; Shape(b); }
            float fade = 1f - b.age / BoltLife;
            b.glow.widthMultiplier = b.width * 3f * fade;
            b.core.widthMultiplier = b.width * fade;
        }

        for (int i = flameCount - 1; i >= 0; i--)
        {
            var f = flames[i];
            var a = f.ant;
            if (a == null || !a.alive || a.id != f.id || a.fireStacks <= 0 || now >= a.fireUntil)
            {
                flames[i] = flames[--flameCount];
                flames[flameCount] = default;
                continue;
            }
            if (a.Hidden) continue;
            float h = Mathf.Max(0.3f, a.role.Height);
            f.acc += dt * (10f + 6f * a.fireStacks);
            int n = (int)f.acc;
            f.acc -= n;
            flames[i] = f;
            if (n > 0) EmitFlames(a.position + a.up * (h * Random.Range(0.2f, 0.9f)), n, h, 1f, Vector3.up);
        }
    }

    // ---- bolts ----

    void SpawnBolt(Vector3 from, Vector3 to)
    {
        var b = bolts[nextBolt];
        nextBolt = (nextBolt + 1) % MaxBolts;
        b.a = from; b.b = to;
        b.age = 0f;
        b.nextJitter = BoltFlicker;
        b.width = 0.09f * Mathf.Sqrt(Far(from));
        Shape(b);
        b.glow.enabled = b.core.enabled = true;
        EmitSparks(to, 5);
    }

    // New jagged path between the bolt's ends (called at spawn and every flicker step).
    void Shape(Bolt b)
    {
        Vector3 d = b.b - b.a;
        float len = d.magnitude;
        Vector3 dir = len > 0.001f ? d / len : Vector3.forward;
        Vector3 side = Vector3.Cross(dir, Vector3.up);
        if (side.sqrMagnitude < 0.01f) side = Vector3.right;
        side.Normalize();
        Vector3 up = Vector3.Cross(side, dir);
        float amp = Mathf.Clamp(len * 0.18f, 0.08f, 0.6f);
        for (int i = 0; i < BoltPoints; i++)
        {
            float t = i / (float)(BoltPoints - 1);
            float k = (i == 0 || i == BoltPoints - 1) ? 0f : amp;
            buf[i] = b.a + d * t + side * Random.Range(-k, k) + up * Random.Range(-k, k);
        }
        b.glow.SetPositions(buf);
        b.core.SetPositions(buf);
    }

    // ---- particles ----

    void EmitSparks(Vector3 at, int count)
    {
        float far = Far(at);
        for (int i = 0; i < count; i++)
        {
            var p = new ParticleSystem.EmitParams();
            p.position = at + Random.insideUnitSphere * 0.15f;
            p.velocity = Random.onUnitSphere * Random.Range(1.5f, 4f);
            p.startLifetime = Random.Range(0.12f, 0.3f);
            p.startSize = Random.Range(0.06f, 0.14f) * far;
            p.startColor = Color.Lerp(new Color(0.4f, 0.65f, 1f), Color.white, Random.value);
            sparks.Emit(p, 1);
        }
    }

    // 'scale' is roughly the ant height; 'spread' 0..1 horizontal drift.
    void EmitFlames(Vector3 at, int count, float scale, float spread, Vector3 dir)
    {
        float far = Mathf.Sqrt(Far(at));
        for (int i = 0; i < count; i++)
        {
            var p = new ParticleSystem.EmitParams();
            p.position = at + Random.insideUnitSphere * (0.12f * scale);
            p.velocity = dir * Random.Range(0.8f, 1.8f) + Random.insideUnitSphere * (0.5f * spread);
            p.startLifetime = Random.Range(0.3f, 0.6f);
            p.startSize = Random.Range(0.4f, 0.7f) * Mathf.Clamp(scale, 0.4f, 2f) * far;
            p.startColor = Color.Lerp(new Color(1f, 0.55f, 0.1f), new Color(1f, 0.9f, 0.35f), Random.value);
            p.rotation = Random.Range(0f, 360f);
            flame.Emit(p, 1);
        }
    }

    void Ignite(AntManager.Ant a)
    {
        float h = Mathf.Max(0.3f, a.role.Height);
        EmitFlames(a.AimPoint, 6, h, 2f, Vector3.up);
        for (int i = 0; i < flameCount; i++)
            if (flames[i].ant == a) { flames[i].id = a.id; return; }
        if (flameCount < MaxFlames) flames[flameCount++] = new Flame { ant = a, id = a.id };
    }
}
