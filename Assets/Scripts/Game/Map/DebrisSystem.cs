using System.Collections.Generic;
using UnityEngine;

// Pooled debris for destroyed scenery (DEBRIS_AND_RUINS.md): per-kind recipes of low-poly chunks (planks, brick,
// stone, logs, twigs, leaves, scrap, wheels, glass) that fly along the impact direction, bounce on whatever is
// below (one downward raycast per flying piece, no Rigidbody), settle, then sink and vanish.
// Capped (MaxActive), the oldest piece is recycled first, nothing is allocated per frame.
// Optional Blender meshes: Resources/Debris/Debris_<Shape> (Box, Plank, Chunk, Shard, Log); procedural fallback.
public class DebrisSystem : MonoBehaviour
{
    public enum Shape { Plank, Slab, Chunk, Shard, Log, Twig, Leaf, Wheel }
    public enum Mat { Own, Wood, Brick, Concrete, Stone, Leaf, Bark, Metal, Rust, Glass, Rubber, Hay, Charcoal }

    struct Part
    {
        public Shape shape; public Mat mat; public int count; public float size;
        public Part(Shape s, Mat m, int c, float sz) { shape = s; mat = m; count = c; size = sz; }
    }

    public const int MaxActive = 150;
    const float Gravity = 9.81f;
    const float Life = 9f, SinkTime = 1.6f;

    // Recipes by DestructKind (append-only enum order).
    static readonly Part[][] recipes =
    {
        /* Fence    */ new[] { new Part(Shape.Plank, Mat.Own, 5, 0.9f), new Part(Shape.Shard, Mat.Wood, 4, 0.25f) },
        /* Tree     */ new[] { new Part(Shape.Log, Mat.Bark, 3, 0.9f), new Part(Shape.Twig, Mat.Bark, 5, 0.9f), new Part(Shape.Leaf, Mat.Leaf, 14, 0.18f) },
        /* Barrel   */ new[] { new Part(Shape.Slab, Mat.Metal, 3, 0.45f), new Part(Shape.Shard, Mat.Rust, 3, 0.2f), new Part(Shape.Wheel, Mat.Rust, 1, 0.55f) },
        /* Crate    */ new[] { new Part(Shape.Plank, Mat.Own, 4, 0.6f), new Part(Shape.Shard, Mat.Wood, 4, 0.2f) },
        /* Rock     */ new[] { new Part(Shape.Chunk, Mat.Stone, 8, 0.5f), new Part(Shape.Shard, Mat.Stone, 6, 0.22f) },
        /* Pole     */ new[] { new Part(Shape.Log, Mat.Wood, 2, 1.2f), new Part(Shape.Shard, Mat.Wood, 3, 0.25f) },
        /* Haystack */ new[] { new Part(Shape.Twig, Mat.Hay, 10, 0.5f), new Part(Shape.Leaf, Mat.Hay, 8, 0.14f) },
        /* House    */ new[] { new Part(Shape.Plank, Mat.Own, 6, 1.4f), new Part(Shape.Chunk, Mat.Brick, 8, 0.45f), new Part(Shape.Slab, Mat.Concrete, 4, 0.7f),
                               new Part(Shape.Shard, Mat.Wood, 4, 0.35f), new Part(Shape.Shard, Mat.Glass, 3, 0.2f) },
        /* Shed     */ new[] { new Part(Shape.Plank, Mat.Own, 6, 1.1f), new Part(Shape.Shard, Mat.Wood, 4, 0.3f), new Part(Shape.Slab, Mat.Rust, 2, 0.7f) },
        /* Vehicle  */ new[] { new Part(Shape.Slab, Mat.Own, 3, 0.8f), new Part(Shape.Wheel, Mat.Rubber, 2, 0.6f), new Part(Shape.Chunk, Mat.Metal, 3, 0.35f),
                               new Part(Shape.Shard, Mat.Glass, 4, 0.2f), new Part(Shape.Slab, Mat.Rust, 2, 0.5f) },
        /* Bush     */ new[] { new Part(Shape.Twig, Mat.Bark, 4, 0.6f), new Part(Shape.Leaf, Mat.Leaf, 8, 0.16f) },
        /* Gate     */ new[] { new Part(Shape.Plank, Mat.Own, 3, 0.9f), new Part(Shape.Shard, Mat.Wood, 2, 0.25f) },
        /* Junk     */ new[] { new Part(Shape.Chunk, Mat.Metal, 3, 0.3f), new Part(Shape.Slab, Mat.Rust, 2, 0.5f), new Part(Shape.Shard, Mat.Metal, 3, 0.2f) },
        /* Prop     */ new[] { new Part(Shape.Chunk, Mat.Concrete, 3, 0.3f), new Part(Shape.Shard, Mat.Wood, 3, 0.25f) },
        /* ConcreteWall */ new[] { new Part(Shape.Slab, Mat.Concrete, 4, 0.7f), new Part(Shape.Chunk, Mat.Concrete, 5, 0.35f), new Part(Shape.Shard, Mat.Stone, 4, 0.2f) },
        /* DirtMound    */ new[] { new Part(Shape.Chunk, Mat.Own, 8, 0.45f), new Part(Shape.Twig, Mat.Bark, 3, 0.5f) },
    };

    // Dust / smoke per kind: colour, puffs, size multiplier; dark smoke for burning kinds.
    struct Puff { public Color dust; public int count; public float size; public bool smoke; }
    static readonly Puff[] puffs =
    {
        /* Fence    */ new Puff { dust = new Color(0.62f, 0.55f, 0.42f), count = 3, size = 0.8f },
        /* Tree     */ new Puff { dust = new Color(0.40f, 0.48f, 0.28f), count = 5, size = 1.1f },
        /* Barrel   */ new Puff { dust = new Color(0.30f, 0.30f, 0.30f), count = 4, size = 0.9f, smoke = true },
        /* Crate    */ new Puff { dust = new Color(0.62f, 0.55f, 0.42f), count = 3, size = 0.8f },
        /* Rock     */ new Puff { dust = new Color(0.58f, 0.56f, 0.52f), count = 7, size = 1.3f },
        /* Pole     */ new Puff { dust = new Color(0.55f, 0.50f, 0.42f), count = 3, size = 0.8f },
        /* Haystack */ new Puff { dust = new Color(0.78f, 0.68f, 0.40f), count = 5, size = 1.1f },
        /* House    */ new Puff { dust = new Color(0.64f, 0.60f, 0.55f), count = 14, size = 2.2f },
        /* Shed     */ new Puff { dust = new Color(0.60f, 0.55f, 0.46f), count = 8, size = 1.5f },
        /* Vehicle  */ new Puff { dust = new Color(0.25f, 0.25f, 0.25f), count = 6, size = 1.3f, smoke = true },
        /* Bush     */ new Puff { dust = new Color(0.40f, 0.50f, 0.28f), count = 2, size = 0.8f },
        /* Gate     */ new Puff { dust = new Color(0.62f, 0.55f, 0.42f), count = 2, size = 0.8f },
        /* Junk     */ new Puff { dust = new Color(0.45f, 0.42f, 0.40f), count = 3, size = 0.9f },
        /* Prop     */ new Puff { dust = new Color(0.58f, 0.56f, 0.52f), count = 3, size = 0.8f },
        /* ConcreteWall */ new Puff { dust = new Color(0.66f, 0.65f, 0.62f), count = 6, size = 1.2f },
        /* DirtMound    */ new Puff { dust = new Color(0.45f, 0.36f, 0.26f), count = 8, size = 1.4f },
    };

    // ---- public API ----

    // Total pieces a break of this kind throws (for the per-frame budget).
    public static int PieceCount(DestructKind kind)
    {
        int n = 0;
        foreach (var p in recipes[(int)kind]) n += p.count;
        return n;
    }

    // Throws the kind's debris from a box (centre of the footprint, half sizes, yaw) along 'dir'.
    // 'own' = the broken object's own materials (houses keep their colours), may be empty.
    public static void Burst(DestructKind kind, Vector3 basePos, float halfX, float halfZ, float yaw, float height, Vector3 dir, Material[] own, Material template)
    {
        if (template == null) return;
        var ds = Instance;
        float a = yaw * Mathf.Deg2Rad, ca = Mathf.Cos(a), sa = Mathf.Sin(a);
        dir.y = 0f;
        dir = dir.sqrMagnitude < 1e-4f ? Vector3.zero : dir.normalized;
        float speed = kind == DestructKind.House || kind == DestructKind.Rock || kind == DestructKind.ConcreteWall || kind == DestructKind.DirtMound ? 4f : kind == DestructKind.Vehicle ? 5f : 6f;
        foreach (var part in recipes[(int)kind])
        for (int k = 0; k < part.count; k++)
        {
            float ox = Random.Range(-1f, 1f) * halfX * 0.8f, oz = Random.Range(-1f, 1f) * halfZ * 0.8f;
            Vector3 pos = new Vector3(basePos.x + ox * ca + oz * sa, basePos.y + Random.Range(0.15f, 1f) * height, basePos.z - ox * sa + oz * ca);
            Vector3 outward = new Vector3(ox * ca + oz * sa, 0f, -ox * sa + oz * ca);
            outward = outward.sqrMagnitude > 1e-4f ? outward.normalized : Random.insideUnitSphere;
            Vector3 vel = (dir * 0.8f + outward * 0.5f + Vector3.up * Random.Range(0.4f, 1.1f) + Random.insideUnitSphere * 0.3f) * speed * Random.Range(0.6f, 1.3f);
            if (part.shape == Shape.Leaf) vel *= 0.6f;
            Material m = part.mat == Mat.Own && own != null && own.Length > 0 ? own[Random.Range(0, own.Length)] : ColorMat(template, part.mat == Mat.Own ? Mat.Wood : part.mat);
            ds.Spawn(part.shape, m, pos, vel, part.size * Random.Range(0.7f, 1.3f));
        }
        // Dust (and smoke) at the footprint.
        var pf = puffs[(int)kind];
        float big = Mathf.Clamp(Mathf.Max(halfX, halfZ) * 0.8f, 0.7f, 5f);
        Vector3 c = basePos + Vector3.up * height * 0.4f;
        ImpactFx.Puff(c, pf.size * big * 0.6f, pf.dust, pf.count, 1.2f, 1.2f, 2.2f);
        if (pf.smoke) ImpactFx.Puff(c, pf.size * big * 0.5f, new Color(0.12f, 0.12f, 0.12f), 3, 2f, 2.5f, 4.5f);
    }

    public static void Clear()
    {
        if (instance == null) return;
        while (instance.active.Count > 0) instance.Recycle(instance.active.Count - 1);
    }

    public static int ActiveCount => instance != null ? instance.active.Count : 0;

    // ---- materials ----

    static readonly Dictionary<(EntityId, int), Material> matCache = new Dictionary<(EntityId, int), Material>();

    static Color ColorOf(Mat m)
    {
        switch (m)
        {
            case Mat.Wood: return new Color(0.50f, 0.36f, 0.22f);
            case Mat.Brick: return new Color(0.55f, 0.28f, 0.22f);
            case Mat.Concrete: return new Color(0.58f, 0.57f, 0.54f);
            case Mat.Stone: return new Color(0.46f, 0.45f, 0.43f);
            case Mat.Leaf: return new Color(0.28f, 0.45f, 0.18f);
            case Mat.Bark: return new Color(0.30f, 0.22f, 0.15f);
            case Mat.Metal: return new Color(0.50f, 0.52f, 0.54f);
            case Mat.Rust: return new Color(0.45f, 0.24f, 0.14f);
            case Mat.Glass: return new Color(0.60f, 0.78f, 0.80f);
            case Mat.Rubber: return new Color(0.08f, 0.08f, 0.08f);
            case Mat.Hay: return new Color(0.80f, 0.68f, 0.35f);
            case Mat.Charcoal: return new Color(0.07f, 0.06f, 0.06f);
        }
        return Color.white;
    }

    // A flat-coloured copy of a scenery material (same shader, so the PS1 look and fog carry over). Cached per template.
    public static Material ColorMat(Material template, Mat kind)
    {
        var key = (template.GetEntityId(), (int)kind);
        if (matCache.TryGetValue(key, out var m) && m != null) return m;
        m = new Material(template) { name = "Debris_" + kind };
        var col = ColorOf(kind);
        if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", null);
        if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", null);
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", col);
        if (m.HasProperty("_Color")) m.SetColor("_Color", col);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0f);
        matCache[key] = m;
        return m;
    }

    // ---- meshes ----

    static readonly Dictionary<Shape, Mesh> meshes = new Dictionary<Shape, Mesh>();
    static readonly Vector3[] shapeScale =
    {
        /* Plank */ new Vector3(1f, 0.1f, 0.2f),
        /* Slab  */ new Vector3(1f, 0.08f, 0.7f),
        /* Chunk */ Vector3.one,
        /* Shard */ new Vector3(0.6f, 0.25f, 1f),
        /* Log   */ new Vector3(0.22f, 0.22f, 1f),
        /* Twig  */ new Vector3(0.05f, 0.05f, 1f),
        /* Leaf  */ new Vector3(1f, 0.04f, 0.7f),
        /* Wheel */ new Vector3(1f, 1f, 0.35f),
    };

    static Mesh MeshOf(Shape s)
    {
        if (meshes.TryGetValue(s, out var m) && m != null) return m;
        m = null;
        string res = s == Shape.Plank || s == Shape.Slab || s == Shape.Leaf ? "Box" : s == Shape.Twig || s == Shape.Wheel ? "Log" : s.ToString();
        var go = Resources.Load<GameObject>("Debris/Debris_" + res);
        var mf = go != null ? go.GetComponentInChildren<MeshFilter>() : null;
        if (mf != null && mf.sharedMesh != null) m = mf.sharedMesh;
        if (m == null) m = s == Shape.Chunk ? MakeChunk() : s == Shape.Shard ? MakeShard() : s == Shape.Log || s == Shape.Twig || s == Shape.Wheel ? MakeCylinder() : MakeBox();
        meshes[s] = m;
        return m;
    }

    static Mesh Flat(List<Vector3> verts, List<int> tris, string name)
    {
        // Unwelded flat-shaded mesh from a triangle list of positions.
        var v = new Vector3[tris.Count]; var n = new Vector3[tris.Count]; var t = new int[tris.Count];
        for (int i = 0; i < tris.Count; i += 3)
        {
            Vector3 a = verts[tris[i]], b = verts[tris[i + 1]], c = verts[tris[i + 2]];
            Vector3 nn = Vector3.Cross(b - a, c - a).normalized;
            for (int k = 0; k < 3; k++) { v[i + k] = verts[tris[i + k]]; n[i + k] = nn; t[i + k] = i + k; }
        }
        var m = new Mesh { name = name, vertices = v, normals = n, triangles = t };
        var uv = new Vector2[v.Length];
        for (int i = 0; i < uv.Length; i++) uv[i] = new Vector2(v[i].x + 0.5f, v[i].z + 0.5f);
        m.uv = uv;
        m.RecalculateBounds();
        return m;
    }

    static Mesh MakeBox()
    {
        var tmp = GameObject.CreatePrimitive(PrimitiveType.Cube);
        var m = tmp.GetComponent<MeshFilter>().sharedMesh;
        Destroy(tmp);
        return m;
    }

    static Mesh MakeChunk()
    {
        // Squashed octahedron with jittered corners: reads as a broken lump at PS1 resolution.
        var rng = new System.Random(7);
        float J() => 0.35f + 0.15f * (float)rng.NextDouble();
        var p = new List<Vector3> { new Vector3(J(), 0, 0), new Vector3(-J(), 0, 0), new Vector3(0, J() * 0.8f, 0), new Vector3(0, -J() * 0.8f, 0), new Vector3(0, 0, J()), new Vector3(0, 0, -J()) };
        var t = new List<int>();
        for (int i = 0; i < 8; i++)
        {
            int a = (i & 1) == 0 ? 0 : 1, b = (i & 2) == 0 ? 2 : 3, d = (i & 4) == 0 ? 4 : 5;
            Vector3 nn = Vector3.Cross(p[b] - p[a], p[d] - p[a]);
            if (Vector3.Dot(nn, p[a] + p[b] + p[d]) < 0f) { int x = b; b = d; d = x; }
            t.Add(a); t.Add(b); t.Add(d);
        }
        return Flat(p, t, "DebrisChunk");
    }

    static Mesh MakeShard()
    {
        // Flat wedge, pointed along +Z (a splinter / glass shard).
        var p = new List<Vector3> { new Vector3(-0.3f, 0, -0.5f), new Vector3(0.3f, 0, -0.5f), new Vector3(0, 0.25f, -0.5f), new Vector3(0.05f, 0.05f, 0.5f) };
        var t = new List<int> { 0, 2, 1, 0, 1, 3, 1, 2, 3, 2, 0, 3 };
        // Make sure faces point outward.
        Vector3 cen = (p[0] + p[1] + p[2] + p[3]) * 0.25f;
        for (int i = 0; i < t.Count; i += 3)
        {
            Vector3 nn = Vector3.Cross(p[t[i + 1]] - p[t[i]], p[t[i + 2]] - p[t[i]]);
            if (Vector3.Dot(nn, p[t[i]] - cen) < 0f) { int x = t[i + 1]; t[i + 1] = t[i + 2]; t[i + 2] = x; }
        }
        return Flat(p, t, "DebrisShard");
    }

    static Mesh MakeCylinder()
    {
        // 8-sided, axis Z, unit length, diameter 1.
        const int N = 8;
        var p = new List<Vector3>(); var t = new List<int>();
        for (int i = 0; i < N; i++)
        {
            float a = i * Mathf.PI * 2f / N;
            p.Add(new Vector3(Mathf.Cos(a) * 0.5f, Mathf.Sin(a) * 0.5f, -0.5f));
            p.Add(new Vector3(Mathf.Cos(a) * 0.5f, Mathf.Sin(a) * 0.5f, 0.5f));
        }
        p.Add(new Vector3(0, 0, -0.5f)); p.Add(new Vector3(0, 0, 0.5f));
        for (int i = 0; i < N; i++)
        {
            int j = (i + 1) % N;
            int a0 = i * 2, a1 = i * 2 + 1, b0 = j * 2, b1 = j * 2 + 1;
            t.Add(a0); t.Add(a1); t.Add(b1); t.Add(a0); t.Add(b1); t.Add(b0);
            t.Add(N * 2); t.Add(b0); t.Add(a0);
            t.Add(N * 2 + 1); t.Add(a1); t.Add(b1);
        }
        // Outward-facing check per triangle against the axis.
        for (int i = 0; i < t.Count; i += 3)
        {
            Vector3 a = p[t[i]], b = p[t[i + 1]], c = p[t[i + 2]];
            Vector3 nn = Vector3.Cross(b - a, c - a);
            Vector3 mid = (a + b + c) / 3f;
            if (Vector3.Dot(nn, mid) < 0f) { int x = t[i + 1]; t[i + 1] = t[i + 2]; t[i + 2] = x; }
        }
        return Flat(p, t, "DebrisCylinder");
    }

    // ---- pool ----

    static DebrisSystem instance;

    static DebrisSystem Instance
    {
        get
        {
            if (instance == null)
            {
                var go = new GameObject("DebrisPool");
                DontDestroyOnLoad(go);
                instance = go.AddComponent<DebrisSystem>();
            }
            return instance;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { instance = null; meshes.Clear(); matCache.Clear(); }

    class Piece
    {
        public Transform tf;
        public MeshFilter filter;
        public MeshRenderer renderer;
        public Vector3 vel, axis, scale;
        public float angSpeed, age, life, radius, restY;
        public bool resting;
        public Quaternion tilt;
    }

    readonly List<Piece> active = new List<Piece>(MaxActive);
    readonly Stack<Piece> free = new Stack<Piece>();
    int mask;

    void Awake() { mask = Physics.DefaultRaycastLayers & ~(1 << GibPool.Layer); }

    Piece Create()
    {
        var go = new GameObject("Debris");
        go.transform.SetParent(transform, false);
        var p = new Piece { tf = go.transform, filter = go.AddComponent<MeshFilter>(), renderer = go.AddComponent<MeshRenderer>() };
        p.renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        p.renderer.receiveShadows = false;
        return p;
    }

    void Recycle(int index)
    {
        var p = active[index];
        active.RemoveAt(index);
        p.tf.gameObject.SetActive(false);
        free.Push(p);
    }

    void Spawn(Shape shape, Material mat, Vector3 pos, Vector3 vel, float size)
    {
        if (active.Count >= MaxActive) Recycle(0);
        var p = free.Count > 0 ? free.Pop() : Create();
        p.scale = shapeScale[(int)shape] * size;
        if (shape == Shape.Chunk) p.scale = Vector3.one * size * Random.Range(0.8f, 1.2f);
        p.tf.SetPositionAndRotation(pos, Random.rotation);
        p.tf.localScale = p.scale;
        p.filter.sharedMesh = MeshOf(shape);
        p.renderer.sharedMaterial = mat;
        p.vel = vel;
        p.axis = Random.onUnitSphere;
        p.angSpeed = Random.Range(120f, 520f) * (shape == Shape.Leaf ? 0.4f : 1f);
        p.age = 0f;
        float load = active.Count / (float)MaxActive;
        p.life = Life * Random.Range(0.8f, 1.2f) * Mathf.Lerp(1f, 0.5f, load);
        p.radius = Mathf.Max(0.04f, Mathf.Min(p.scale.x, Mathf.Min(p.scale.y, p.scale.z)) * 0.5f);
        p.restY = p.radius;
        p.resting = false;
        p.tilt = shape == Shape.Wheel ? Quaternion.Euler(90f, 0f, 0f) : Quaternion.identity;
        p.tf.gameObject.SetActive(true);
        active.Add(p);
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        for (int i = active.Count - 1; i >= 0; i--)
        {
            var p = active[i];
            p.age += dt;
            if (p.age >= p.life) { Recycle(i); continue; }
            float left = p.life - p.age;
            if (left < SinkTime)
            {
                float k = left / SinkTime;
                p.tf.localScale = p.scale * Mathf.Lerp(0.15f, 1f, k);
                if (p.resting) p.tf.position += Vector3.down * (0.12f * dt);
            }
            if (p.resting) continue;

            p.vel.y -= Gravity * dt;
            var pos = p.tf.position + p.vel * dt;
            p.tf.rotation = Quaternion.AngleAxis(p.angSpeed * dt, p.axis) * p.tf.rotation;
            float reach = p.radius * 2f + Mathf.Max(0f, -p.vel.y * dt);
            if (p.age > 0.12f && Physics.Raycast(pos + Vector3.up * p.radius, Vector3.down, out var hit, reach, mask, QueryTriggerInteraction.Ignore)
                && hit.rigidbody == null)
            {
                pos.y = hit.point.y + p.restY;
                Vector3 n = hit.normal;
                Vector3 v = Vector3.Reflect(p.vel, n);
                float normalPart = Vector3.Dot(v, n);
                v = (v - n * normalPart) * 0.65f + n * normalPart * 0.32f;
                p.angSpeed *= 0.6f;
                if (v.sqrMagnitude < 1.8f * 1.8f)
                {
                    // Settle: lie flat on the surface at a random heading.
                    p.resting = true;
                    p.tf.SetPositionAndRotation(pos, Quaternion.FromToRotation(Vector3.up, n) * Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * p.tilt);
                    continue;
                }
                p.vel = v;
            }
            p.tf.position = pos;
            if (pos.y < -200f) Recycle(i);
        }
    }
}
