using UnityEngine;

// Bullet impact effects on terrain and anthill domes: a dust puff, flying dirt chips and
// (for hard hits) a few sparks. Two shared particle systems, self-installing like Blood.
public class ImpactFx : MonoBehaviour
{
    public static bool Enabled = true;

    // Wall: base structures (stone dust, a few chips). Metal: truck hull (sparks, no dirt).
    public enum Surface { Ground, Hill, Wall, Metal }

    static ImpactFx instance;
    ParticleSystem dust, chips, sparks;
    // Blender debris chunks (Resources/Debris/Debris_<Kind>_A..C); null when the models are missing.
    ParticleSystem dirtMesh, stoneMesh;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if (instance != null) return;
        var go = new GameObject("ImpactFx");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<ImpactFx>();
    }

    // 'direction' is the bullet's flight direction, 'strength' roughly 0..1 (shells use more).
    public static void Hit(Vector3 point, Vector3 normal, Vector3 direction, Surface surface, float strength = 0.5f)
    {
        if (instance != null && Enabled) instance.Emit(point, normal, direction, surface, strength);
    }

    // Big slow puff of dust or smoke (destroyed props, DEBRIS_AND_RUINS.md): 'count' soft billboards of ~'size' metres.
    public static void Puff(Vector3 center, float size, Color color, int count, float rise, float lifeMin, float lifeMax)
    {
        if (instance == null || !Enabled) return;
        for (int i = 0; i < count; i++)
        {
            var p = new ParticleSystem.EmitParams();
            p.position = center + Random.insideUnitSphere * size * 0.4f;
            p.velocity = Vector3.up * Random.Range(0.3f, 1f) * rise + Random.insideUnitSphere * size * 0.5f;
            p.startLifetime = Random.Range(lifeMin, lifeMax);
            p.startSize = size * Random.Range(0.8f, 1.5f);
            p.startColor = color * new Color(1f, 1f, 1f, 0.6f);
            p.rotation = Random.Range(0f, 360f);
            instance.dust.Emit(p, 1);
        }
    }

    // Spent cartridge cases flung out of a gun's ejection side: little lathe-turned meshes that tumble and fall (pooled,
    // culled by distance). Shape by caliber: rifle (bottleneck) / heavy machine gun (big bottleneck) / autocannon
    // (long straight case) / shotgun hull (red plastic, brass base). A Blender model can replace a class by dropping
    // Resources/Casings/Casing_<Rifle|Heavy|Cannon|Shell>.fbx.
    public enum CasingKind { Rifle, Heavy, Cannon, Shell, Tank }

    public static CasingKind CasingFor(float caliberMm, bool shotgun) =>
        shotgun ? CasingKind.Shell : caliberMm < 10f ? CasingKind.Rifle : caliberMm < 19f ? CasingKind.Heavy : caliberMm < 60f ? CasingKind.Cannon : CasingKind.Tank;

    public static void Casing(Vector3 point, Vector3 side, float caliberMm, bool shotgun = false)
    {
        if (instance == null || !Enabled) return;
        var cam = Camera.main;
        if (cam != null && (cam.transform.position - point).sqrMagnitude > 90f * 90f) return;
        var kind = CasingFor(caliberMm, shotgun);
        var ps = instance.casingSystems[(int)kind];
        if (ps == null) return;
        var p = new ParticleSystem.EmitParams();
        p.position = point;
        float heavy = kind == CasingKind.Tank ? 0.5f : kind == CasingKind.Cannon ? 0.7f : kind == CasingKind.Heavy ? 0.85f : 1f;   // big cases are flung less far
        p.velocity = side * Random.Range(2.5f, 4.5f) * heavy + Vector3.up * Random.Range(1.5f, 3f) * heavy + Random.insideUnitSphere * 0.6f;
        p.startLifetime = Random.Range(0.55f, 0.9f);
        p.startSize = kind == CasingKind.Tank ? Mathf.Clamp(caliberMm / 76f, 1f, 2f) : 1f;   // tank cases grow with the bore
        p.startColor = kind == CasingKind.Shell ? Color.white : new Color(0.95f, 0.78f, 0.3f);
        p.rotation3D = new Vector3(Random.Range(0f, 360f), Random.Range(0f, 360f), Random.Range(0f, 360f));
        ps.Emit(p, 1);
    }

    // Case profiles as (radius, height) pairs from the base up, in metres (a touch bigger than life so they read at truck-cam distance).
    static readonly float[][] casingProfiles =
    {
        new[] { 0.000f,0f, 0.014f,0f, 0.014f,0.003f, 0.011f,0.003f, 0.011f,0.075f, 0.008f,0.090f, 0.0045f,0.105f, 0.0045f,0.115f, 0f,0.115f },   // rifle
        new[] { 0.000f,0f, 0.026f,0f, 0.026f,0.005f, 0.020f,0.005f, 0.020f,0.110f, 0.014f,0.140f, 0.0085f,0.165f, 0.0085f,0.180f, 0f,0.180f }, // heavy
        new[] { 0.000f,0f, 0.034f,0f, 0.034f,0.006f, 0.028f,0.006f, 0.026f,0.220f, 0.019f,0.250f, 0.019f,0.260f, 0f,0.260f },                  // cannon
        new[] { 0.000f,0f, 0.020f,0f, 0.020f,0.015f, 0.018f,0.015f, 0.018f,0.115f, 0.0175f,0.125f, 0f,0.125f },                                // shotgun hull
        new[] { 0.000f,0f, 0.055f,0f, 0.055f,0.01f, 0.047f,0.01f, 0.044f,0.330f, 0.032f,0.380f, 0.032f,0.400f, 0f,0.400f },                    // tank round case
    };

    static Mesh LatheMesh(float[] profile, int sides)
    {
        int rings = profile.Length / 2;
        var verts = new System.Collections.Generic.List<Vector3>();
        var tris = new System.Collections.Generic.List<int>();
        for (int r = 0; r < rings; r++)
            for (int i = 0; i < sides; i++)
            {
                float ang = i * Mathf.PI * 2f / sides;
                float rad = profile[r * 2], h = profile[r * 2 + 1];
                verts.Add(new Vector3(Mathf.Cos(ang) * rad, h - 0.05f, Mathf.Sin(ang) * rad));   // centred a little: tumbles around its middle
            }
        for (int r = 0; r < rings - 1; r++)
            for (int i = 0; i < sides; i++)
            {
                int a = r * sides + i, b = r * sides + (i + 1) % sides, c = a + sides, d = b + sides;
                tris.Add(a); tris.Add(c); tris.Add(b);
                tris.Add(b); tris.Add(c); tris.Add(d);
            }
        var m = new Mesh { name = "Casing" };
        m.SetVertices(verts);
        m.SetTriangles(tris, 0);
        m.RecalculateNormals();
        return m;
    }

    ParticleSystem[] casingSystems;

    void BuildCasings()
    {
        casingSystems = new ParticleSystem[5];
        string[] names = { "Rifle", "Heavy", "Cannon", "Shell", "Tank" };
        for (int k = 0; k < 5; k++)
        {
            Mesh mesh = null;
            Material mat = null;
            var go = Resources.Load<GameObject>("Casings/Casing_" + names[k]);
            var mf = go != null ? go.GetComponentInChildren<MeshFilter>() : null;
            if (mf != null && mf.sharedMesh != null) mesh = mf.sharedMesh;
            if (mesh == null) mesh = LatheMesh(casingProfiles[k], 8);
            var ps = Build("Casing" + names[k], Shader.Find("Sprites/Default"), null, 2.4f, k == 0 ? 160 : k == 4 ? 30 : 100);
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Mesh;
            r.mesh = mesh;
            if (k == 3) { mat = new Material(Shader.Find("Sprites/Default")) { color = new Color(0.8f, 0.12f, 0.1f) }; r.sharedMaterial = mat; }
            var col = ps.colorOverLifetime; col.enabled = false;
            var rot = ps.rotationOverLifetime; rot.enabled = true; rot.separateAxes = true;
            var spin = new ParticleSystem.MinMaxCurve(-900f * Mathf.Deg2Rad, 900f * Mathf.Deg2Rad);
            rot.x = spin; rot.y = spin; rot.z = spin;
            var main = ps.main; main.startRotation3D = true;
            casingSystems[k] = ps;
        }
    }

    // Small coloured bits thrown from a point (wheelspin: grass clippings, mud, gravel): flat chips with gravity.
    public static void Spray(Vector3 point, Vector3 velocity, float spread, Color color, int count, float size)
    {
        if (instance == null || !Enabled) return;
        for (int i = 0; i < count; i++)
        {
            var p = new ParticleSystem.EmitParams();
            p.position = point + Random.insideUnitSphere * 0.15f;
            p.velocity = velocity * Random.Range(0.6f, 1.2f) + Random.insideUnitSphere * spread;
            p.startLifetime = Random.Range(0.4f, 0.8f);
            p.startSize = size * Random.Range(0.6f, 1.4f);
            p.startColor = Color.Lerp(color, Color.black, Random.Range(0f, 0.35f));
            p.rotation = Random.Range(0f, 360f);
            instance.chips.Emit(p, 1);
        }
    }

    void Awake()
    {
        var shader = Shader.Find("Sprites/Default");
        var soft = MakeSoftTexture();
        dust = Build("ImpactDust", shader, soft, 0f, 260);
        chips = Build("ImpactChips", shader, null, 1.8f, 160);
        sparks = Build("ImpactSparks", shader, null, 1.2f, 100);
        BuildCasings();
        dirtMesh = BuildMesh("Dirt", 120);
        stoneMesh = BuildMesh("Stone", 80);
    }

    // Mesh particles from the three variants of one debris material; the FBX's own material is used.
    ParticleSystem BuildMesh(string kind, int max)
    {
        var meshes = new System.Collections.Generic.List<Mesh>();
        Material mat = null;
        foreach (var v in new[] { "A", "B", "C" })
        {
            var go = Resources.Load<GameObject>($"Debris/Debris_{kind}_{v}");
            var mf = go != null ? go.GetComponentInChildren<MeshFilter>() : null;
            if (mf == null || mf.sharedMesh == null) continue;
            meshes.Add(mf.sharedMesh);
            if (mat == null) mat = go.GetComponentInChildren<MeshRenderer>().sharedMaterial;
        }
        if (meshes.Count == 0 || mat == null) return null;
        var ps = Build("ImpactMesh" + kind, Shader.Find("Sprites/Default"), null, 2.6f, max);
        var r = ps.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Mesh;
        r.SetMeshes(meshes.ToArray());
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var col = ps.colorOverLifetime; col.enabled = false;
        var rot = ps.rotationOverLifetime; rot.enabled = true; rot.separateAxes = false; rot.z = new ParticleSystem.MinMaxCurve(-540f * Mathf.Deg2Rad, 540f * Mathf.Deg2Rad);
        return ps;
    }

    ParticleSystem Build(string name, Shader shader, Texture2D tex, float gravity, int max)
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
        main.gravityModifier = gravity;
        main.startLifetime = 1f;
        var em = ps.emission; em.enabled = false;
        var shape = ps.shape; shape.enabled = false;

        var col = ps.colorOverLifetime;
        col.enabled = true;
        var grad = new Gradient();
        grad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                     new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.7f, 0.5f), new GradientAlphaKey(0f, 1f) });
        col.color = grad;

        var r = go.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        var mat = new Material(shader);
        if (tex != null) mat.mainTexture = tex;
        r.sharedMaterial = mat;
        return ps;
    }

    void Emit(Vector3 point, Vector3 normal, Vector3 dir, Surface surface, float strength)
    {
        strength = Mathf.Clamp01(strength);
        Color earth = surface == Surface.Hill ? new Color(0.36f, 0.24f, 0.14f)
            : surface == Surface.Wall ? new Color(0.58f, 0.56f, 0.52f)
            : surface == Surface.Metal ? new Color(0.45f, 0.45f, 0.47f)
            : new Color(0.62f, 0.52f, 0.36f);
        bool metal = surface == Surface.Metal;
        Vector3 lift = point + normal * 0.05f;
        // Grow with camera distance so far impacts still read on screen.
        var cam = Camera.main;
        float dist = cam != null ? Vector3.Distance(cam.transform.position, point) : 0f;
        float far = Mathf.Clamp(dist / 20f, 1f, 30f);
        // Distant hits cost almost nothing: past 400 m nothing, past 120 m one tiny puff (a few pixels), no chips or sparks.
        if (dist > 400f) return;
        if (dist > 120f)
        {
            var q = new ParticleSystem.EmitParams();
            q.position = lift;
            q.velocity = normal * 0.6f;
            q.startLifetime = 0.4f;
            q.startSize = Mathf.Max(0.5f, dist * 0.008f);
            q.startColor = Color.Lerp(earth, Color.white, 0.25f) * new Color(1f, 1f, 1f, 0.45f);
            dust.Emit(q, 1);
            return;
        }
        far = Mathf.Min(far, 6f);

        // Dust puff: slow soft billboards drifting up.
        int dustCount = (metal ? 1 : 3) + Mathf.RoundToInt(strength * (metal ? 2f : 5f));
        for (int i = 0; i < dustCount; i++)
        {
            var p = new ParticleSystem.EmitParams();
            p.position = lift + Random.insideUnitSphere * 0.1f;
            p.velocity = normal * Random.Range(0.6f, 1.6f) + Random.insideUnitSphere * 0.6f;
            p.startLifetime = Random.Range(0.5f, 0.9f);
            p.startSize = Random.Range(0.35f, 0.6f) * (0.8f + strength) * far;
            p.startColor = Color.Lerp(earth, Color.white, 0.25f) * new Color(1f, 1f, 1f, 0.55f);
            p.rotation = Random.Range(0f, 360f);
            dust.Emit(p, 1);
        }

        // Dirt chips thrown back along the surface normal, biased against the bullet.
        int chipCount = metal ? 0 : 4 + Mathf.RoundToInt(strength * 8f);
        Vector3 back = Vector3.Reflect(dir, normal);
        for (int i = 0; i < chipCount; i++)
        {
            var p = new ParticleSystem.EmitParams();
            p.position = lift;
            Vector3 v = (normal * 0.8f + back * 0.4f + Random.insideUnitSphere * 0.7f).normalized;
            p.velocity = v * Random.Range(2.5f, 6f) * (0.7f + strength);
            p.startLifetime = Random.Range(0.35f, 0.7f);
            p.startSize = Random.Range(0.04f, 0.09f) * far;
            p.startColor = Color.Lerp(earth, Color.black, Random.Range(0f, 0.4f));
            // Real chunks when the models are there (stone for hard hits on the ground), else the flat chips.
            var mesh = strength > 0.6f && surface == Surface.Ground && Random.value < 0.5f ? stoneMesh : dirtMesh;
            if (mesh != null)
            {
                p.startSize = Random.Range(0.8f, 1.5f) * Mathf.Sqrt(far);
                p.startColor = Color.white;
                p.rotation3D = Random.insideUnitSphere * 360f;
                mesh.Emit(p, 1);
            }
            else chips.Emit(p, 1);
        }

        // A few bright sparks.
        int sparkCount = (metal ? 4 : 2) + Mathf.RoundToInt(strength * (metal ? 6f : 4f));
        for (int i = 0; i < sparkCount; i++)
        {
            var p = new ParticleSystem.EmitParams();
            p.position = lift;
            Vector3 v = (normal + back * 0.6f + Random.insideUnitSphere * 0.5f).normalized;
            p.velocity = v * Random.Range(4f, 9f);
            p.startLifetime = Random.Range(0.12f, 0.25f);
            p.startSize = Random.Range(0.03f, 0.05f) * far;
            p.startColor = new Color(1f, 0.85f, 0.45f, 1f);
            sparks.Emit(p, 1);
        }
    }

    static Texture2D MakeSoftTexture()
    {
        const int n = 12;   // PS1: chunky point-filtered puff
        var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point };
        var px = new Color[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), new Vector2(n * 0.5f - 0.5f, n * 0.5f - 0.5f)) / (n * 0.5f);
                float a = Mathf.Clamp01(1f - d);
                px[y * n + x] = new Color(1f, 1f, 1f, Mathf.Round(a * a * 4f) / 4f);
            }
        t.SetPixels(px);
        t.Apply();
        return t;
    }
}
