using System.Collections.Generic;
using System.IO;
using UnityEngine;

// Blood: on a hit red sprites fly out of the wound, mostly on along the bullet's path (the
// Counter-Strike 1.6 headshot spray) and some back, then fall and stay on the ground as flat
// splats for good. Splats are kept in 3 m cells; when a cell collects 8 of them they are merged
// into one bigger stain (up to 5 m), so a fight in one place costs a handful of quads instead of
// hundreds and the ground never "forgets". Only the global cap (MaxDecals) drops the cell farthest
// from the camera. All drawn with GPU instancing, no GameObjects. Self-installing; call Blood.Hit / Blood.Pool from anywhere.
public class Blood : MonoBehaviour
{
    struct Particle
    {
        public Vector3 position, velocity;
        public float size, age, life;
        public bool queen;   // dark-blue queen blood
        public bool trail;   // a drop of a flying limb's trail: small, rarely leaves a splat
    }

    // Blood cloud of a body blown apart: soft puffs that swell, drift and fade (alpha-blended, 4 fade steps).
    struct Puff
    {
        public Vector3 position, velocity;
        public float size, age, life;
    }

    public static bool Enabled = true;
    // Multiplier on the number of sprites per hit and on sprite sizes (debug menu).
    public static float Amount = 1f;
    public static float SizeScale = 1f;
    public static int MaxDecals
    {
        get => maxDecals;
        set
        {
            maxDecals = Mathf.Clamp(value, 0, 40000);
            if (instance != null) instance.Trim();
        }
    }
    public static int DecalCount => instance != null ? instance.decalTotal : 0;
    public static int ParticleCount => instance != null ? instance.particleCount : 0;

    static Blood instance;
    static int maxDecals = 12000;

    const int MaxParticles = 2500;
    const int BatchSize = 1000;

    Mesh quad;
    Material material, decalMaterial, queenMaterial, queenSprayMaterial;
    // Dark-blue drops left behind a queen on the move: a ring buffer (the oldest drop is overwritten), not saved.
    readonly Matrix4x4[] queenDrops = new Matrix4x4[256];
    int queenHead, queenCount;
    Particle[] particles = new Particle[MaxParticles];
    int particleCount;
    struct Decal
    {
        public Matrix4x4 matrix;
        public Vector3 position, normal;
        public float size, roll;
    }

    class Cell
    {
        public readonly List<Decal> decals = new List<Decal>();
        public Vector3 center;
        public bool capped;
        public bool merged;     // holds one big stain (decals[0]) that later drops only grow
    }

    const float CellSize = 3f, MaxStain = 5f, DrawRadius = 220f;
    const float BigSplat = 2.4f;     // a splat this wide opens its cell as a stain at once (kill puddles, loaded saves)
    const float GrowShare = 0.6f;    // share of a drop's area added to the stain
    const int MergeAt = 8;
    // Pools: a capped 5 m stain is absorbed into a coarse 12 m cell whose pool keeps growing (up to 14 m, a fuller
    // blob than a stain), so a lasting fight turns the ground into one puddle/lake instead of repeated stains.
    const float PoolCell = 12f, MaxPool = 14f, PoolCover = 0.35f, PoolFill = 0.5f, PoolLift = 0.025f;
    class PoolBlob { public Vector3 position, normal; public float cover; public Decal decal; }
    readonly Dictionary<long, PoolBlob> pools = new Dictionary<long, PoolBlob>();
    Material poolMaterial;
    readonly Dictionary<long, Cell> cells = new Dictionary<long, Cell>();
    int decalTotal;
    readonly Matrix4x4[] batch = new Matrix4x4[BatchSize];
    System.Random rng = new System.Random(11);
    float decalLift;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if (instance != null) return;
        var go = new GameObject("Blood");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<Blood>();
        foreach (var arg in System.Environment.GetCommandLineArgs()) if (arg == "-bloodtest") instance.selfTest = true;
    }

    // A bullet (or ram) hits at 'point' flying along 'direction'.
    static readonly Unity.Profiling.ProfilerMarker MkHit = new Unity.Profiling.ProfilerMarker("Fx.BloodHit");
    public static void Hit(Vector3 point, Vector3 direction, float damage, bool kill, bool queen = false)
    {
        if (instance != null && Enabled) { using (MkHit.Auto()) instance.Spray(point, direction, damage, kill, queen); }
    }

    // Gore burst of a body blown apart: blood sprays in every direction (mostly outward and up), plus
    // splats around. Capped per frame so a big blast on a crowd stays cheap.
    public static void Burst(Vector3 point, Vector3 away, float scale)
    {
        if (instance != null && Enabled) instance.BurstSpray(point, away, scale);
    }

    // One drop of the trail behind a flying limb ('velocity' = the limb's).
    public static void Trail(Vector3 point, Vector3 velocity)
    {
        if (instance != null && Enabled) instance.TrailDrop(point, velocity);
    }

    // Blood mist where a body was blown apart; 'scale' = body size (1 worker .. 3 giant), 'power' 0..1 blast strength.
    public static void Cloud(Vector3 point, float scale, float power)
    {
        if (instance != null && Enabled) instance.SpawnCloud(point, scale, power);
    }

    // One dark-blue drop on the ground behind a queen (her blood is not the green of the workers').
    public static void QueenDrop(Vector3 ground, Vector3 normal, float size)
    {
        if (instance != null && Enabled && instance.queenMaterial != null) instance.AddQueenDrop(ground, normal, size);
    }

    void AddQueenDrop(Vector3 ground, Vector3 normal, float size)
    {
        decalLift = decalLift > 0.045f ? 0.012f : decalLift + 0.0025f;
        Vector3 pos = ground + normal * (0.035f + decalLift);
        var rot = Quaternion.LookRotation(-normal, Quaternion.AngleAxis(Range(0f, 360f), normal) * Vector3.forward);
        queenDrops[queenHead] = Matrix4x4.TRS(pos, rot, new Vector3(size, size, 1f));
        queenHead = (queenHead + 1) % queenDrops.Length;
        if (queenCount < queenDrops.Length) queenCount++;
    }

    // Puddle where something died.
    public static void Pool(Vector3 position, float size)
    {
        if (instance != null && Enabled) instance.Puddle(position, size);
    }

    public static void Clear()
    {
        if (instance == null) return;
        instance.particleCount = 0;
        instance.puffCount = 0;
        instance.cells.Clear();
        instance.pools.Clear();
        instance.decalTotal = 0;
    }

    void Awake()
    {
        quad = new Mesh { name = "BloodQuad" };
        quad.vertices = new[] { new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(0.5f, 0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f) };
        quad.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
        quad.normals = new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back };
        quad.triangles = new[] { 0, 2, 1, 0, 3, 2 };

        // Material assets (made by Editor/BloodMaterials) so the player build keeps the alpha-clip + instancing variants.
        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Unlit/Transparent Cutout");
        material = MakeMaterial(Resources.Load<Material>("Blood/BloodSpray"), shader, new Color(0.38f, 0.42f, 0.14f), MakeSplat(1));
        decalMaterial = MakeMaterial(Resources.Load<Material>("Blood/BloodDecal"), shader, new Color(0.22f, 0.26f, 0.08f), MakeSplat(2));
        poolMaterial = MakeMaterial(Resources.Load<Material>("Blood/BloodDecal"), shader, new Color(0.19f, 0.23f, 0.07f), MakePool());
        queenMaterial = MakeMaterial(Resources.Load<Material>("Blood/BloodDecal"), shader, new Color(0.04f, 0.055f, 0.2f) + new Color(0.07f, 0.035f, 0.01f), MakeSplat(3));
        queenSprayMaterial = MakeMaterial(Resources.Load<Material>("Blood/BloodSpray"), shader, new Color(0.04f, 0.055f, 0.2f) + new Color(0.07f, 0.035f, 0.01f), MakeSplat(1));
        cloudMaterial = MakeCloudMaterial();
        puffProps = new MaterialPropertyBlock();
    }

    // ---------- Blood cloud ----------

    const int MaxPuffs = 400, PuffsPerFrame = 60, FadeSteps = 4;
    static readonly Color CloudColor = new Color(0.36f, 0.4f, 0.13f, 0.55f);
    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor"), ColorId = Shader.PropertyToID("_Color");
    Material cloudMaterial;
    MaterialPropertyBlock puffProps;
    readonly Puff[] puffs = new Puff[MaxPuffs];
    int puffCount, puffFrame, puffUsed;
    readonly Matrix4x4[][] puffBatch = { new Matrix4x4[MaxPuffs], new Matrix4x4[MaxPuffs], new Matrix4x4[MaxPuffs], new Matrix4x4[MaxPuffs] };
    readonly int[] puffBatchCount = new int[FadeSteps];

    // Same runtime setup as the tyre tracks (URP Unlit, transparent, instanced).
    static Material MakeCloudMaterial()
    {
        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Sprites/Default");
        var template = Resources.Load<Material>("Fx/TyreTrack");   // keeps the transparent + instancing variants in a player build
        var m = template != null && template.shader == shader ? new Material(template) { name = "BloodCloud" } : new Material(shader) { enableInstancing = true, name = "BloodCloud" };
        var tex = MakePuff();
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", CloudColor);
        if (m.HasProperty("_Color")) m.SetColor("_Color", CloudColor);
        if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
        if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
        if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f);
        if (m.HasProperty("_Surface"))
        {
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        }
        m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        return m;
    }

    // A lumpy soft blob (PS1: low-res, point filtered).
    static Texture2D MakePuff()
    {
        const int n = 16;
        var rnd = new System.Random(5);
        var pixels = new Color[n * n];
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f;
            float r = Mathf.Sqrt(u * u + v * v);
            float a = Mathf.Clamp01(1f - r) * (0.75f + 0.25f * (float)rnd.NextDouble());
            a = a * a * (3f - 2f * a);
            float shade = 0.8f + 0.2f * (float)rnd.NextDouble();
            pixels[y * n + x] = new Color(shade, shade, shade, a);
        }
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point };
        tex.SetPixels(pixels);
        tex.Apply();
        return tex;
    }

    void SpawnCloud(Vector3 point, float scale, float power)
    {
        if (puffFrame != Time.frameCount) { puffFrame = Time.frameCount; puffUsed = 0; }
        int count = Mathf.RoundToInt((4f + 3f * scale) * Mathf.Lerp(0.8f, 1.3f, power) * Amount);
        count = Mathf.Min(count, PuffsPerFrame - puffUsed, MaxPuffs - puffCount);
        for (int i = 0; i < count; i++)
        {
            Vector3 dir = (Random.onUnitSphere + Vector3.up * 0.4f).normalized;
            puffs[puffCount++] = new Puff
            {
                position = point + Jitter(0.25f * scale),
                velocity = dir * Range(1f, 3.5f) * Mathf.Lerp(0.7f, 1.6f, power) * Mathf.Sqrt(scale),
                size = Range(0.9f, 1.6f) * scale * Mathf.Lerp(0.8f, 1.3f, power) * SizeScale,
                life = Range(0.9f, 1.6f) * Mathf.Lerp(0.85f, 1.2f, power),
            };
        }
        puffUsed += Mathf.Max(0, count);
    }

    void DrawCloud(Camera cam, float dt)
    {
        if (puffCount == 0 || cloudMaterial == null) return;
        float drag = Mathf.Max(0f, 1f - 3f * dt);
        for (int k = 0; k < FadeSteps; k++) puffBatchCount[k] = 0;
        Quaternion face = cam.transform.rotation;
        for (int i = puffCount - 1; i >= 0; i--)
        {
            ref Puff p = ref puffs[i];
            p.age += dt;
            if (p.age >= p.life) { puffs[i] = puffs[--puffCount]; continue; }
            p.velocity *= drag;
            p.velocity.y += 0.4f * dt;   // a mist hangs and drifts up a little
            p.position += p.velocity * dt;
            float t = p.age / p.life;
            float size = p.size * (0.45f + 0.75f * Mathf.Sqrt(t));   // swells fast, then slowly
            int step = Mathf.Min(FadeSteps - 1, (int)(t * FadeSteps));
            puffBatch[step][puffBatchCount[step]++] = Matrix4x4.TRS(p.position, face, Vector3.one * size);
        }
        // Unlit: dim at night so the mist does not glow.
        var cycle = DayNightCycle.Instance;
        float shade = cycle != null ? Mathf.Lerp(1f, 0.35f, cycle.Night) : 1f;
        var rp = new RenderParams(cloudMaterial)
        {
            shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off,
            receiveShadows = false,
            worldBounds = new Bounds(cam.transform.position, Vector3.one * 2000f),
        };
        for (int k = 0; k < FadeSteps; k++)
        {
            int n = puffBatchCount[k];
            if (n == 0) continue;
            var c = CloudColor;
            c.r *= shade; c.g *= shade; c.b *= shade;
            c.a *= 1f - (k + 0.5f) / FadeSteps;
            puffProps.SetColor(BaseColorId, c);
            puffProps.SetColor(ColorId, c);
            rp.matProps = puffProps;
            Graphics.RenderMeshInstanced(rp, quad, 0, puffBatch[k], n, 0);
        }
    }

    void TrailDrop(Vector3 point, Vector3 velocity)
    {
        if (particleCount >= MaxParticles - 200) return;   // keep room for hits
        particles[particleCount++] = new Particle
        {
            position = point,
            velocity = velocity * 0.2f + Jitter(0.6f),
            size = Range(0.12f, 0.24f) * SizeScale,
            life = 1.2f,
            trail = true,
        };
    }

    Material MakeMaterial(Material asset, Shader shader, Color color, Texture2D tex)
    {
        var m = asset != null ? new Material(asset) { enableInstancing = true } : new Material(shader) { enableInstancing = true };
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
        if (m.HasProperty("_Color")) m.SetColor("_Color", color);
        if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
        if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
        if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f);
        if (m.HasProperty("_AlphaClip"))
        {
            m.SetFloat("_AlphaClip", 1f);
            m.SetFloat("_Cutoff", 0.5f);
            m.EnableKeyword("_ALPHATEST_ON");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
        }
        return m;
    }

    // An irregular blob with a few droplets around it.
    static Texture2D MakeSplat(int seed)
    {
        const int n = 24;   // PS1: chunky point-filtered splat
        var rnd = new System.Random(seed * 977);
        var pixels = new Color[n * n];
        float[] lobes = new float[8];
        float[] phase = new float[8];
        for (int i = 0; i < lobes.Length; i++)
        {
            lobes[i] = 0.1f + (float)rnd.NextDouble() * 0.18f;
            phase[i] = (float)rnd.NextDouble() * 6.28f;
        }
        var drops = new Vector3[7];
        for (int i = 0; i < drops.Length; i++)
        {
            float a = (float)rnd.NextDouble() * 6.28f;
            float r = 0.62f + (float)rnd.NextDouble() * 0.3f;
            drops[i] = new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, 0.04f + (float)rnd.NextDouble() * 0.06f);
        }
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f;
            float r = Mathf.Sqrt(u * u + v * v), a = Mathf.Atan2(v, u);
            float edge = 0.42f;
            for (int i = 0; i < lobes.Length; i++) edge += lobes[i] * 0.35f * Mathf.Sin(a * (i + 2) + phase[i]) / (1f + i * 0.4f);
            bool inside = r < edge;
            for (int i = 0; i < drops.Length && !inside; i++)
                inside = Mathf.Sqrt((u - drops[i].x) * (u - drops[i].x) + (v - drops[i].y) * (v - drops[i].y)) < drops[i].z;
            float shade = 0.85f + 0.15f * Mathf.Sin(u * 7f + v * 5f);
            pixels[y * n + x] = new Color(shade, shade, shade, inside ? 1f : 0f);
        }
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point };
        tex.SetPixels(pixels);
        tex.Apply();
        return tex;
    }

    // A fat irregular puddle (fills ~80% of the quad) with a few drops at the rim.
    static Texture2D MakePool()
    {
        const int n = 32;
        var rnd = new System.Random(4242);
        var pixels = new Color[n * n];
        float[] amp = new float[6], phase = new float[6];
        for (int i = 0; i < amp.Length; i++) { amp[i] = 0.03f + (float)rnd.NextDouble() * 0.06f; phase[i] = (float)rnd.NextDouble() * 6.28f; }
        var drops = new Vector3[6];
        for (int i = 0; i < drops.Length; i++)
        {
            float a = (float)rnd.NextDouble() * 6.28f, r = 0.82f + (float)rnd.NextDouble() * 0.1f;
            drops[i] = new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, 0.04f + (float)rnd.NextDouble() * 0.04f);
        }
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f;
            float r = Mathf.Sqrt(u * u + v * v), a = Mathf.Atan2(v, u);
            float edge = 0.76f;
            for (int i = 0; i < amp.Length; i++) edge += amp[i] * Mathf.Sin(a * (i + 2) + phase[i]);
            bool inside = r < edge;
            for (int i = 0; i < drops.Length && !inside; i++)
                inside = Mathf.Sqrt((u - drops[i].x) * (u - drops[i].x) + (v - drops[i].y) * (v - drops[i].y)) < drops[i].z;
            float shade = 0.88f + 0.12f * Mathf.Sin(u * 5f + v * 4f);
            pixels[y * n + x] = new Color(shade, shade, shade, inside ? 1f : 0f);
        }
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point };
        tex.SetPixels(pixels);
        tex.Apply();
        return tex;
    }

    float Rand() => (float)rng.NextDouble();
    float Range(float a, float b) => a + (float)rng.NextDouble() * (b - a);

    void Spray(Vector3 point, Vector3 direction, float damage, bool kill, bool queen)
    {
        if (direction.sqrMagnitude < 1e-4f) direction = Vector3.up;
        direction.Normalize();
        int count = Mathf.RoundToInt(Mathf.Clamp(5f + damage * 0.35f, 5f, 16f) * (kill ? 2f : 1f) * Amount);
        for (int i = 0; i < count && particleCount < MaxParticles; i++)
        {
            bool forward = Rand() < 0.7f;
            Vector3 dir;
            float speed;
            if (forward)
            {
                dir = (direction + Jitter(0.28f)).normalized;
                speed = Range(7f, 18f) * (kill ? 1.25f : 1f);
            }
            else
            {
                dir = (-direction * 0.5f + Vector3.up * Range(0.2f, 1f) + Jitter(0.7f)).normalized;
                speed = Range(2f, 7f);
            }
            particles[particleCount++] = new Particle
            {
                position = point + Jitter(0.2f),
                velocity = dir * speed,
                size = Range(0.18f, 0.55f) * SizeScale * (kill ? 1.25f : 1f),
                life = 3f,
                queen = queen,
            };
        }
        // A drop right under the wound.
        if (Rand() < (kill ? 1f : 0.4f))
        {
            if (queen) AddQueenSplat(point + direction * Range(0f, 2f), Range(0.8f, 1.6f) * SizeScale);
            else AddSplat(point + direction * Range(0f, 2f), Range(0.8f, 1.6f) * SizeScale);
        }
    }

    const int BurstParticlesPerFrame = 160;
    int burstFrame, burstUsed;

    void BurstSpray(Vector3 point, Vector3 away, float scale)
    {
        if (burstFrame != Time.frameCount) { burstFrame = Time.frameCount; burstUsed = 0; }
        if (away.sqrMagnitude < 1e-4f) away = Vector3.up;
        away.Normalize();
        int count = Mathf.RoundToInt(10f * scale * Amount);
        count = Mathf.Min(count, BurstParticlesPerFrame - burstUsed, MaxParticles - particleCount);
        for (int i = 0; i < count; i++)
        {
            Vector3 dir = (away * 0.8f + Vector3.up * Range(0.2f, 1.1f) + Jitter(1f)).normalized;
            particles[particleCount++] = new Particle
            {
                position = point + Jitter(0.3f),
                velocity = dir * Range(5f, 20f),
                size = Range(0.2f, 0.6f) * SizeScale,
                life = 3f,
            };
        }
        burstUsed += Mathf.Max(0, count);
        // Splats right around the body (cheap: merged per cell).
        int splats = scale > 2f ? 4 : 2;
        for (int i = 0; i < splats; i++)
            AddSplat(point + new Vector3(Range(-1f, 1f), 0f, Range(-1f, 1f)) * (1.2f * scale), Range(1.0f, 2.2f) * SizeScale);
    }

    Vector3 Jitter(float amount) => new Vector3(Range(-amount, amount), Range(-amount, amount), Range(-amount, amount));

    void Puddle(Vector3 position, float size)
    {
        int n = Mathf.Max(1, Mathf.RoundToInt(size * 2f * Amount));
        for (int i = 0; i < n; i++)
        {
            Vector2 o = new Vector2(Range(-1f, 1f), Range(-1f, 1f)) * size * 0.8f;
            AddSplat(position + new Vector3(o.x, 0f, o.y), Range(1.6f, 3.2f) * size * SizeScale);
        }
    }

    void AddQueenSplat(Vector3 position, float size)
    {
        var ants = AntManager.Instance;
        if (ants == null || queenMaterial == null) return;
        position.y = ants.GroundHeight(position);
        AddQueenDrop(position, ants.GroundNormal(position), size);
    }

    void AddSplat(Vector3 position, float size)
    {
        var ants = AntManager.Instance;
        if (ants == null || maxDecals <= 0) return;
        position.y = ants.GroundHeight(position);
        AddDecalAt(position, ants.GroundNormal(position), size);
    }

    void AddDecalAt(Vector3 ground, Vector3 normal, float size)
    {
        // Tiny height steps so overlapping splats never fight for the same depth.
        decalLift = decalLift > 0.045f ? 0.012f : decalLift + 0.0025f;
        Vector3 pos = ground + normal * (0.03f + decalLift);
        AddDecal(MakeDecal(pos, normal, size, Range(0f, 360f)));
    }

    static Decal MakeDecal(Vector3 pos, Vector3 normal, float size, float roll)
    {
        Quaternion rot = Quaternion.FromToRotation(Vector3.back, normal) * Quaternion.Euler(0f, 0f, roll);
        return new Decal { matrix = Matrix4x4.TRS(pos, rot, new Vector3(size, size, 1f)), position = pos, normal = normal, size = size, roll = roll };
    }

    // ---------- Saving (WorldMarks wraps the stream in gzip) ----------

    public static void WriteAll(BinaryWriter w)
    {
        var self = instance;
        w.Write(self != null ? self.decalTotal : 0);
        if (self == null) return;
        foreach (var cell in self.cells.Values)
            foreach (var d in cell.decals)
            {
                w.Write(d.position.x); w.Write(d.position.y); w.Write(d.position.z);
                w.Write((sbyte)Mathf.RoundToInt(d.normal.x * 127f));
                w.Write((sbyte)Mathf.RoundToInt(d.normal.z * 127f));
                w.Write((ushort)Mathf.Min(65535, Mathf.RoundToInt(d.size * 100f)));
                w.Write((ushort)Mathf.RoundToInt(Mathf.Repeat(d.roll, 360f) / 360f * 65535f));
            }
        // Pools follow the stains (older saves end before this block).
        w.Write(self.pools.Count);
        foreach (var pb in self.pools.Values)
        {
            w.Write(pb.position.x); w.Write(pb.position.y); w.Write(pb.position.z);
            w.Write((sbyte)Mathf.RoundToInt(pb.normal.x * 127f));
            w.Write((sbyte)Mathf.RoundToInt(pb.normal.z * 127f));
            w.Write(pb.cover);
            w.Write((ushort)Mathf.RoundToInt(Mathf.Repeat(pb.decal.roll, 360f) / 360f * 65535f));
        }
    }

    public static void ReadAll(BinaryReader r)
    {
        int count = r.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            var p = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            float nx = r.ReadSByte() / 127f, nz = r.ReadSByte() / 127f;
            float size = r.ReadUInt16() / 100f, roll = r.ReadUInt16() / 65535f * 360f;
            if (instance == null) continue;
            var normal = new Vector3(nx, Mathf.Sqrt(Mathf.Max(0.0001f, 1f - nx * nx - nz * nz)), nz).normalized;
            instance.AddDecal(MakeDecal(p, normal, size, roll));
        }
        if (instance == null) return;
        try
        {
            int pc = r.ReadInt32();
            for (int i = 0; i < pc; i++)
            {
                var p = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                float nx = r.ReadSByte() / 127f, nz = r.ReadSByte() / 127f, cover = r.ReadSingle(), roll = r.ReadUInt16() / 65535f * 360f;
                var normal = new Vector3(nx, Mathf.Sqrt(Mathf.Max(0.0001f, 1f - nx * nx - nz * nz)), nz).normalized;
                var pb = new PoolBlob { position = p, normal = normal, cover = cover };
                pb.decal = MakePoolDecal(pb, roll);
                instance.pools[PoolKey(p)] = pb;
            }
        }
        catch (EndOfStreamException) { }
    }

    static long PoolKey(Vector3 p) => ((long)Mathf.FloorToInt(p.x / PoolCell) << 32) ^ (uint)Mathf.FloorToInt(p.z / PoolCell);

    static float PoolSize(float cover) => Mathf.Min(MaxPool, Mathf.Sqrt(cover / PoolFill));

    static Decal MakePoolDecal(PoolBlob pb, float roll)
    {
        float size = PoolSize(pb.cover);
        Quaternion rot = Quaternion.FromToRotation(Vector3.back, pb.normal) * Quaternion.Euler(0f, 0f, roll);
        Vector3 at = pb.position + pb.normal * PoolLift;
        return new Decal { matrix = Matrix4x4.TRS(at, rot, new Vector3(size, size, 1f)), position = pb.position, normal = pb.normal, size = size, roll = roll };
    }

    // A capped stain flows into the pool of its 12 m cell (centre drifts toward the stain, weighted by area).
    void AbsorbIntoPool(Decal stain)
    {
        long key = PoolKey(stain.position);
        float add = stain.size * stain.size * PoolCover;
        if (!pools.TryGetValue(key, out var pb))
        {
            pb = new PoolBlob { position = stain.position, normal = stain.normal, cover = add };
            pb.decal = MakePoolDecal(pb, Range(0f, 360f));
            pools[key] = pb;
            return;
        }
        float k = add / (pb.cover + add);
        pb.position += Vector3.ProjectOnPlane(stain.position - pb.position, pb.normal) * k;
        var ants = AntManager.Instance;
        if (ants != null) pb.position.y = ants.GroundHeight(pb.position);
        pb.cover += add;
        pb.decal = MakePoolDecal(pb, pb.decal.roll);
    }

    static long Key(Vector3 p) => ((long)Mathf.FloorToInt(p.x / CellSize) << 32) ^ (uint)Mathf.FloorToInt(p.z / CellSize);

    void AddDecal(Decal d)
    {
        if (maxDecals <= 0) return;
        long key = Key(d.position);
        if (!cells.TryGetValue(key, out var cell))
        {
            while (decalTotal >= maxDecals && cells.Count > 0) EvictFarthest();
            cell = new Cell { center = d.position };
            cells[key] = cell;
        }
        // One big stain per cell: once small drops have merged into it (or a large splat opened the cell), every
        // further drop only makes that stain grow. Its position and rotation stay put, so nothing flickers.
        if (cell.merged && cell.decals.Count > 0)
        {
            if (cell.capped)
            {
                // The stain is full: it flows into the pool and the cell starts over with this drop.
                AbsorbIntoPool(cell.decals[0]);
                decalTotal -= cell.decals.Count;
                cell.decals.Clear();
                cell.merged = false;
                cell.capped = false;
            }
            else { Grow(cell, d); return; }
        }
        cell.decals.Add(d);
        decalTotal++;
        if (cell.decals.Count == 1 && d.size >= BigSplat) cell.merged = true;
        else if (cell.decals.Count >= MergeAt) Merge(cell);
    }

    // The stain of a merged cell takes in a drop: area adds up, the centre drifts a little toward the drop.
    void Grow(Cell cell, Decal d)
    {
        var s = cell.decals[0];
        if (s.size >= MaxStain - 0.01f) return;
        float area = s.size * s.size + d.size * d.size * GrowShare;
        float size = Mathf.Min(MaxStain, Mathf.Sqrt(area));
        float k = Mathf.Clamp01((size * size - s.size * s.size) / (size * size)) * 0.25f;
        Vector3 pos = s.position + Vector3.ProjectOnPlane(d.position - s.position, s.normal) * k;
        cell.decals[0] = MakeDecal(pos, s.normal, size, s.roll);
        cell.capped = size >= MaxStain - 0.01f;
    }

    // Many splats in one cell become one stain covering the same area (area-weighted centre).
    void Merge(Cell cell)
    {
        float area = 0f;
        Vector3 pos = Vector3.zero, normal = Vector3.zero;
        foreach (var d in cell.decals)
        {
            float a = d.size * d.size;
            area += a;
            pos += d.position * a;
            normal += d.normal * a;
        }
        pos /= area;
        normal = normal.sqrMagnitude > 1e-4f ? normal.normalized : Vector3.up;
        float size = Mathf.Min(MaxStain, Mathf.Sqrt(area) * 0.75f);
        pos += normal * 0.045f;
        decalTotal -= cell.decals.Count - 1;
        cell.decals.Clear();
        cell.decals.Add(MakeDecal(pos, normal, size, Range(0f, 360f)));
        cell.merged = true;
        cell.capped = size >= MaxStain - 0.01f;
    }

    void EvictFarthest()
    {
        var cam = Camera.main;
        Vector3 at = cam != null ? cam.transform.position : Vector3.zero;
        long worst = 0;
        float far = -1f;
        foreach (var pair in cells)
        {
            float d = (pair.Value.center - at).sqrMagnitude;
            if (d > far) { far = d; worst = pair.Key; }
        }
        if (far < 0f) return;
        decalTotal -= cells[worst].decals.Count;
        cells.Remove(worst);
    }

    void Trim()
    {
        while (decalTotal > maxDecals && cells.Count > 0) EvictFarthest();
    }

    // Player check: run the exe with -bloodtest; it sprays in front of the camera and saves blood_test.png (persistentDataPath).
    bool selfTest;
    float selfTestTime;
    void SelfTest(Camera cam)
    {
        selfTestTime += Time.unscaledDeltaTime;
        if (selfTestTime > 8f && selfTestTime % 1f < Time.unscaledDeltaTime)
            for (int k = 0; k < 4; k++)
                Hit(cam.transform.position + cam.transform.forward * Range(6f, 14f) + cam.transform.right * Range(-3f, 3f), cam.transform.forward, 20f, k == 3);
        if (selfTestTime > 12f && selfTest)
        {
            selfTest = false;
            ScreenCapture.CaptureScreenshot(Path.Combine(Application.persistentDataPath, "blood_test.png"));
            Debug.Log($"[Blood] selftest particles={particleCount} decals={decalTotal}");
        }
    }

    void Update()
    {
        float dt = Time.deltaTime;
        var ants = AntManager.Instance;
        var cam = Camera.main;

        if (dt > 0f && ants != null)
        {
            for (int i = particleCount - 1; i >= 0; i--)
            {
                ref Particle p = ref particles[i];
                p.age += dt;
                p.velocity.y -= 22f * dt;
                float drag = Mathf.Max(0f, 1f - 1.2f * dt);
                p.velocity.x *= drag;
                p.velocity.z *= drag;
                p.position += p.velocity * dt;
                float ground = ants.GroundHeight(p.position);
                bool landed = p.position.y <= ground + 0.05f;
                if (landed || p.age >= p.life)
                {
                    if (landed && p.queen)
                    {
                        if (Rand() < 0.75f) AddQueenSplat(new Vector3(p.position.x, ground, p.position.z), p.size * Range(2f, 3.6f));
                    }
                    else if (landed && Rand() < (p.trail ? 0.3f : 0.75f))
                        AddDecalAt(new Vector3(p.position.x, ground, p.position.z), ants.GroundNormal(p.position), p.size * Range(2f, 3.6f));
                    particles[i] = particles[--particleCount];
                }
            }
        }

        if (quad == null || cam == null) return;
        if (selfTest) SelfTest(cam);
        DrawCloud(cam, dt);
        // Flying sprites face the camera.
        Quaternion face = cam.transform.rotation;
        int n = 0;
        for (int pass = 0; pass < 2; pass++)
        {
            var mat = pass == 0 ? material : queenSprayMaterial;
            for (int i = 0; i < particleCount; i++)
            {
                if (particles[i].queen != (pass == 1)) continue;
                batch[n++] = Matrix4x4.TRS(particles[i].position, face, Vector3.one * particles[i].size);
                if (n == BatchSize)
                {
                    Graphics.DrawMeshInstanced(quad, 0, mat, batch, n, null, UnityEngine.Rendering.ShadowCastingMode.Off, false);
                    n = 0;
                }
            }
            if (n > 0) Graphics.DrawMeshInstanced(quad, 0, mat, batch, n, null, UnityEngine.Rendering.ShadowCastingMode.Off, false);
            n = 0;
        }

        // Splats on the ground: only the cells near the camera.
        Vector3 camPos = cam.transform.position;
        n = 0;
        foreach (var cell in cells.Values)
        {
            Vector3 off = cell.center - camPos;
            off.y = 0f;
            if (off.sqrMagnitude > DrawRadius * DrawRadius) continue;
            foreach (var d in cell.decals)
            {
                batch[n++] = d.matrix;
                if (n == BatchSize)
                {
                    Graphics.DrawMeshInstanced(quad, 0, decalMaterial, batch, n, null, UnityEngine.Rendering.ShadowCastingMode.Off, false);
                    n = 0;
                }
            }
        }
        if (n > 0) Graphics.DrawMeshInstanced(quad, 0, decalMaterial, batch, n, null, UnityEngine.Rendering.ShadowCastingMode.Off, false);

        if (pools.Count > 0 && poolMaterial != null)
        {
            n = 0;
            foreach (var pb in pools.Values)
            {
                Vector3 off = pb.position - camPos;
                off.y = 0f;
                float reach = DrawRadius + pb.decal.size;
                if (off.sqrMagnitude > reach * reach) continue;
                batch[n++] = pb.decal.matrix;
                if (n == BatchSize) { Graphics.DrawMeshInstanced(quad, 0, poolMaterial, batch, n, null, UnityEngine.Rendering.ShadowCastingMode.Off, false); n = 0; }
            }
            if (n > 0) Graphics.DrawMeshInstanced(quad, 0, poolMaterial, batch, n, null, UnityEngine.Rendering.ShadowCastingMode.Off, false);
        }

        if (queenCount > 0 && queenMaterial != null)
            Graphics.DrawMeshInstanced(quad, 0, queenMaterial, queenDrops, queenCount, null, UnityEngine.Rendering.ShadowCastingMode.Off, false);
    }
}
