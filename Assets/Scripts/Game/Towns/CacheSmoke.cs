using UnityEngine;

// A thin, very light blue wisp of smoke that rises from a weapon cache (the wooden crate and the olive crate inside it),
// so the cache can be spotted from afar. World-space particles, a few per second, nearly transparent.
public static class CacheSmoke
{
    static Material mat;
    const float SizeMul = 0.2f;     // x5 smaller than the first version
    const float ShowRange = 30f;    // emits only when the camera is this close

    // `top` is where the smoke starts, in the parent's local space; `size` is the world-size scale of the puffs (1 = small crate).
    public static ParticleSystem Attach(Transform parent, Vector3 top, float size)
    {
        if (mat == null)
        {
            const int n = 32;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = Mathf.Clamp01(1f - Vector2.Distance(new Vector2(x, y), new Vector2(n * 0.5f, n * 0.5f)) / (n * 0.5f));
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, d * d));
                }
            tex.Apply();
            mat = new Material(Shader.Find("Sprites/Default")) { mainTexture = tex };
        }
        size *= SizeMul;
        var go = new GameObject("CacheSmoke");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = top;
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = true;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(5f, 7f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.5f * size, 0.9f * size);
        main.startSize = new ParticleSystem.MinMaxCurve(0.5f * size, 0.8f * size);
        main.maxParticles = 40;
        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 8f;
        shape.radius = 0.25f * size;
        shape.rotation = new Vector3(-90f, 0f, 0f);   // up
        var em = ps.emission;
        em.enabled = true;
        em.rateOverTime = 3f;
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(new Color(0.6f, 0.78f, 1f), 0f), new GradientColorKey(new Color(0.75f, 0.88f, 1f), 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.16f, 0.2f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        var sz = ps.sizeOverLifetime;
        sz.enabled = true;
        sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 2.2f));
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        go.AddComponent<CacheSmokeRange>();
        ps.Play();
        return ps;
    }
}

// Switches the smoke emission by distance to the camera, so it is seen only from very close.
public class CacheSmokeRange : MonoBehaviour
{
    const float ShowRangeSq = 30f * 30f;
    ParticleSystem ps;
    float next;

    void Update()
    {
        if (Time.unscaledTime < next) return;
        next = Time.unscaledTime + 0.4f;
        if (ps == null) ps = GetComponent<ParticleSystem>();
        var cam = Camera.main;
        if (ps == null || cam == null) return;
        var em = ps.emission;
        em.enabled = (cam.transform.position - transform.position).sqrMagnitude < ShowRangeSq;
    }
}
