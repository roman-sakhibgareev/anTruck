using UnityEngine;

// Bullet impact effects on terrain and anthill domes: a dust puff, flying dirt chips and
// (for hard hits) a few sparks. Two shared particle systems, self-installing like Blood.
public class ImpactFx : MonoBehaviour
{
    public static bool Enabled = true;

    // Wall: base structures (stone dust, a few chips). Metal: truck hull (sparks, no dirt).
    public enum Surface { Ground, Hill, Wall, Metal }

    static ImpactFx instance;
    ParticleSystem dust, chips, sparks, casings;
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

    // Spent brass flung out of a gun's ejection side: a few tiny gold flecks with gravity (pooled, 64 max, culled by distance).
    public static void Casing(Vector3 point, Vector3 side, float caliberMm)
    {
        if (instance == null || !Enabled) return;
        var cam = Camera.main;
        if (cam != null && (cam.transform.position - point).sqrMagnitude > 90f * 90f) return;
        var p = new ParticleSystem.EmitParams();
        p.position = point;
        p.velocity = side * Random.Range(2.5f, 4.5f) + Vector3.up * Random.Range(1.5f, 3f) + Random.insideUnitSphere * 0.6f;
        p.startLifetime = Random.Range(0.45f, 0.8f);
        p.startSize = Mathf.Clamp(caliberMm * 0.012f, 0.05f, 0.2f);
        p.startColor = new Color(0.95f, 0.78f, 0.3f);
        p.rotation = Random.Range(0f, 360f);
        instance.casings.Emit(p, 1);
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
        casings = Build("Casings", shader, null, 2.4f, 64);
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
        float far = cam != null ? Mathf.Clamp(Vector3.Distance(cam.transform.position, point) / 20f, 1f, 30f) : 1f;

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
