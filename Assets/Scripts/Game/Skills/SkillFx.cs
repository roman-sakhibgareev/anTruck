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
    }

    static SkillFx instance;
    static Material spriteMat;
    static Texture2D discTex;
    static Mesh patchMesh, unitDisc;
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
            if (f.go == null || f.age >= f.life)
            {
                if (f.go != null) Destroy(f.go);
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
        if (KitModel.SpawnWith("SKILL_Caltrop_Patch", go.transform, Vector3.zero, Quaternion.identity, Vector3.one, Mat(new Color(0.18f, 0.18f, 0.2f))) != null) return go.transform;
        go.AddComponent<MeshFilter>().sharedMesh = patchMesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = Mat(new Color(0.18f, 0.18f, 0.2f));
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

    // ---------- Nova (frost / thunder) ----------

    // Flat disc that grows to 'radius' and fades, with a bright ring on its rim.
    public static void Nova(Vector3 center, float radius, Color color, float life)
    {
        if (discTex == null) discTex = MakeDisc();
        var go = new GameObject("SkillNova");
        go.transform.position = center + Vector3.up * 0.15f;
        go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        go.AddComponent<MeshFilter>().sharedMesh = UnitQuad();
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = Mat(color, discTex);
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        var mat = r.sharedMaterial;
        Instance.Add(go, life, (fx, t) =>
        {
            float grow = 1f - (1f - Mathf.Min(1f, t * 3f)) * (1f - Mathf.Min(1f, t * 3f));
            fx.go.transform.localScale = Vector3.one * (radius * 2f * Mathf.Max(0.05f, grow));
            var c = color;
            c.a = color.a * (1f - t);
            mat.color = c;
        });
    }

    static Mesh UnitQuad()
    {
        if (unitDisc != null) return unitDisc;
        unitDisc = new Mesh { name = "SkillQuad" };
        unitDisc.SetVertices(new List<Vector3> { new Vector3(-.5f, -.5f, 0), new Vector3(.5f, -.5f, 0), new Vector3(.5f, .5f, 0), new Vector3(-.5f, .5f, 0) });
        unitDisc.SetUVs(0, new List<Vector2> { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) });
        unitDisc.SetTriangles(new[] { 0, 2, 1, 0, 3, 2, 0, 1, 2, 0, 2, 3 }, 0);
        unitDisc.RecalculateBounds();
        return unitDisc;
    }

    static Texture2D MakeDisc()
    {
        const int n = 64;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n / 2f, n / 2f)) / (n / 2f);
            float a = d >= 1f ? 0f : 0.35f + 0.65f * Mathf.SmoothStep(0.7f, 1f, d);    // translucent centre, bright rim
            tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
        }
        tex.Apply();
        return tex;
    }

    // A slab of ice around a frozen ant's feet.
    public static void IceChunk(Vector3 feet, float antHeight)
    {
        var inst = Instance;
        if (inst.iceCount >= MaxIce) return;
        inst.iceCount++;
        var iceMat = Mat(new Color(0.65f, 0.9f, 1f, 0.55f));
        var go = new GameObject("IceChunk");
        go.transform.position = feet + Vector3.up * (antHeight * 0.35f);
        go.transform.rotation = Quaternion.Euler(UnityEngine.Random.Range(-8f, 8f), UnityEngine.Random.Range(0f, 90f), UnityEngine.Random.Range(-8f, 8f));
        go.transform.localScale = new Vector3(antHeight * 1.2f, antHeight * 0.8f, antHeight * 1.6f);
        if (KitModel.SpawnWith("SKILL_Ice_Slab", go.transform, Vector3.zero, Quaternion.identity, Vector3.one, iceMat) == null)
        {
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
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

    // Jagged bright line from the sky to 'target', gone in a quarter of a second.
    public static void Bolt(Vector3 target)
    {
        var go = new GameObject("Bolt");
        var lr = go.AddComponent<LineRenderer>();
        const int steps = 9;
        lr.positionCount = steps + 1;
        // Slanted, so a camera looking steeply down sees a line and not a dot; a flash marks the strike.
        Vector2 side = UnityEngine.Random.insideUnitCircle.normalized * 14f;
        Vector3 top = target + new Vector3(side.x, 36f, side.y);
        Nova(new Vector3(target.x, target.y - 0.8f, target.z), 1.8f, new Color(0.9f, 0.95f, 1f, 0.9f), 0.3f);
        for (int i = 0; i <= steps; i++)
        {
            float k = i / (float)steps;
            Vector3 p = Vector3.Lerp(top, target, k);
            if (i > 0 && i < steps) p += new Vector3(UnityEngine.Random.Range(-1.5f, 1.5f), 0f, UnityEngine.Random.Range(-1.5f, 1.5f));
            lr.SetPosition(i, p);
        }
        lr.widthMultiplier = 0.35f;
        lr.numCapVertices = 2;
        lr.sharedMaterial = Mat(new Color(0.85f, 0.9f, 1f));
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        Instance.Add(go, 0.25f, (fx, t) => lr.widthMultiplier = 0.35f * (1f - t));
    }

    // ---------- Nitro ----------

    // Glowing trail + light at the rear of the truck. Created inactive-able; the caller toggles it.
    public static GameObject NitroTrail(Transform truck, TruckEntity entity)
    {
        var go = new GameObject("NitroTrail");
        go.transform.SetParent(truck, false);
        go.transform.localPosition = entity.hullCenter + new Vector3(0f, -0.2f, -entity.hullSize.z * 0.5f - 0.1f);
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
        go.SetActive(false);
        return go;
    }

    static Gradient Gradient(Color a, Color b)
    {
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(a, 0f), new GradientColorKey(b, 1f) }, new[] { new GradientAlphaKey(a.a, 0f), new GradientAlphaKey(b.a, 1f) });
        return g;
    }
}
