using System.Collections.Generic;
using UnityEngine;

// Breakable body parts (TRUCK_PARTS.md): the truck FBX bodies are one mesh made of separate primitives, so at
// runtime the mesh is split into welded islands and the ones that look like a hood, grille, bumper, door, fender,
// mirror, lamp or window become parts. Hits near a part wear it down; windows crack first, then shatter; the rest
// are cut out of the body mesh (TruckDent.Hide) and thrown as debris. Hangar repair puts everything back.
public class TruckParts : MonoBehaviour
{
    public enum Role { None, Headlight, Taillight, Lamp, Grille, Bumper, Hood, Door, Fender, Mirror, Window }

    [Tooltip("Parts this close (m) to a hit take damage; falls off with distance.")]
    public float reach = 1.0f;
    [Tooltip("Hits below this damage never touch parts.")]
    public float minDamage = 1f;
    [Tooltip("Multiplies every part's hit points (tuning).")]
    public float toughness = 1f;

    class Part
    {
        public Role role;
        public MeshFilter mf;
        public List<int>[] tris;                 // per submesh, indices into the mesh
        public List<int> verts = new List<int>();
        public Bounds lb;                        // truck-local
        public Vector3 centre;                   // mesh space
        public float hp, maxHp;
        public int state;                        // 0 intact, 1 cracked, 2 gone, 3 hanging by its mount (a second hit knocks it off)
        public GameObject crack;
        public int mainSub;
        public int TriCount { get { int n = 0; foreach (var t in tris) n += t.Count / 3; return n; } }
    }

    // A part that hangs from its mount after the first lethal hit and swings with the truck's movement.
    class Hanging
    {
        public Part part;
        public Transform pivot, piece;
        public Vector3 axis;                     // mesh-local hinge axis
        public float sag, angle, vel;            // degrees; sag = resting angle
    }

    readonly List<Hanging> hanging = new List<Hanging>();
    Vector3 lastVelocity;

    TruckEntity truck;
    TruckDamage damage;
    TruckDent dent;
    TruckLights lights;
    readonly Dictionary<MeshFilter, List<Part>> built = new Dictionary<MeshFilter, List<Part>>();
    static Mesh cubeMesh;
    static Texture2D crackTex;
    static Material crackMat;

    public bool HasParts { get { foreach (var l in built.Values) if (l.Count > 0) return true; return false; } }

    void Start()
    {
        truck = GetComponent<TruckEntity>();
        damage = GetComponent<TruckDamage>();
        dent = GetComponent<TruckDent>();
        lights = GetComponent<TruckLights>();
        if (truck == null || damage == null || dent == null) { enabled = false; return; }
        damage.Hit += OnHit;
        damage.Repaired += OnRepaired;
    }

    void OnDestroy()
    {
        if (damage == null) return;
        damage.Hit -= OnHit;
        damage.Repaired -= OnRepaired;
    }

    void OnRepaired()
    {
        foreach (var h in hanging) if (h.pivot != null) Destroy(h.pivot.gameObject);
        hanging.Clear();
        foreach (var l in built.Values)
            foreach (var p in l)
            {
                p.state = 0;
                p.hp = p.maxHp;
                if (p.crack != null) Destroy(p.crack);
            }
        if (lights != null) lights.ResetLost();
    }

    // The chassis' own meshes (<Truck>_Body / <Truck>_Glass); weapons, tow gear and trailers are not parts.
    static bool IsCarBody(MeshFilter mf) => mf.name.EndsWith("_Body") || mf.name.EndsWith("_Glass");

    // ---------- Hits ----------

    void OnHit(TruckDamage.Zone zone, Vector3 point, float dmg)
    {
        if (dmg < minDamage) return;
        if (truck.Loadout != null && truck.Loadout.Previewing) return;
        dent.Collect();
        foreach (var mf in new List<MeshFilter>(dent.BodyFilters()))
        {
            if (!IsCarBody(mf)) continue;
            if (!built.TryGetValue(mf, out var list)) { list = Build(mf); built[mf] = list; }
            Vector3 lp = transform.InverseTransformPoint(point);
            foreach (var p in list)
            {
                if (p.state == 2) continue;
                float d = Mathf.Sqrt(p.lb.SqrDistance(lp));
                if (d > reach) continue;
                float share = Mathf.Lerp(1f, 0.25f, d / reach);
                p.hp -= dmg * share;
                if (p.hp <= 0f)
                {
                    if (p.state == 3) Drop(p, point);
                    else if (CanHang(p.role)) Hang(p);
                    else Break(p, point);
                }
                else if (p.state == 3) KickHanging(p, dmg);
                else if (p.role == Role.Window && p.state == 0 && p.hp < p.maxHp * 0.6f) Crack(p, point);
            }
        }
    }

    // ---------- Hanging parts ----------

    static bool CanHang(Role r) => r == Role.Hood || r == Role.Door || r == Role.Fender || r == Role.Bumper;

    // First lethal hit: the part comes off the body mesh but stays on its hinge edge, swinging, until hit again.
    void Hang(Part p)
    {
        p.state = 3;
        p.hp = p.maxHp * 0.5f;
        var tf = p.mf.transform;
        Bounds b = p.lb;
        float side = b.center.x >= 0f ? 1f : -1f;
        Vector3 hinge, axis, want;
        float deg;
        switch (p.role)
        {
            case Role.Hood:   hinge = new Vector3(b.center.x, b.max.y, b.min.z); axis = Vector3.right; want = Vector3.up; deg = 40f; break;
            case Role.Door:   hinge = new Vector3(b.center.x, b.center.y, b.max.z); axis = Vector3.up; want = new Vector3(side, 0f, 0f); deg = 50f; break;
            case Role.Fender: hinge = new Vector3(b.center.x - side * b.extents.x, b.max.y, b.center.z); axis = Vector3.forward; want = new Vector3(side, -0.3f, 0f); deg = 35f; break;
            default:          hinge = new Vector3(b.center.x + side * b.extents.x, b.center.y, b.center.z); axis = Vector3.forward; want = Vector3.down; deg = 30f; break;
        }
        Vector3 r = b.center - hinge;
        Vector3 moved = Quaternion.AngleAxis(10f, axis) * r - r;
        if (Vector3.Dot(moved, want) < 0f) deg = -deg;

        Vector3 hingeMesh = tf.InverseTransformPoint(transform.TransformPoint(hinge));
        Vector3 axisMesh = tf.InverseTransformDirection(transform.TransformDirection(axis)).normalized;
        var pivot = new GameObject("Hinge_" + p.role).transform;
        pivot.SetParent(tf, false);
        pivot.localPosition = hingeMesh;
        var go = new GameObject("Hanging" + p.role);
        go.layer = tf.gameObject.layer;
        go.transform.SetParent(pivot, false);
        go.transform.localPosition = p.centre - hingeMesh;
        go.AddComponent<MeshFilter>().sharedMesh = BuildMesh(p, out _);
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterials = p.mf.GetComponent<MeshRenderer>().sharedMaterials;
        hanging.Add(new Hanging { part = p, pivot = pivot, piece = go.transform, axis = axisMesh, sag = deg, vel = deg * 3f });   // snaps open

        dent.Hide(p.mf, p.verts, p.centre);
        Vector3 wc = tf.TransformPoint(p.centre);
        Sfx.Play(Sfx.Id.TruckHit, wc, 1f, 0.8f);
        ImpactFx.Hit(wc, Vector3.up, Vector3.up, ImpactFx.Surface.Metal, 0.8f);
        if (p.role == Role.Hood) DetachFront(p);
    }

    // The hood covers the nose: the grille and lamps in front of it come loose with it instead of floating.
    void DetachFront(Part hood)
    {
        Bounds zone = hood.lb;
        zone.Expand(0.5f);
        foreach (var l in built.Values)
            foreach (var q in l)
            {
                if (q.state == 2 || q == hood) continue;
                if (q.role != Role.Grille && q.role != Role.Headlight && q.role != Role.Lamp) continue;
                if (!zone.Intersects(q.lb)) continue;
                Vector3 from = q.mf.transform.TransformPoint(q.centre) - transform.forward * 0.5f;
                Break(q, from);
            }
    }

    void KickHanging(Part p, float dmg)
    {
        foreach (var h in hanging) if (h.part == p) h.vel += (Random.value < 0.5f ? -1f : 1f) * Mathf.Clamp(dmg * 3f, 20f, 120f);
    }

    // Second lethal hit on a hanging part: it flies off from where it swings.
    void Drop(Part p, Vector3 hitPoint)
    {
        p.state = 2;
        for (int i = hanging.Count - 1; i >= 0; i--)
        {
            var h = hanging[i];
            if (h.part != p) continue;
            hanging.RemoveAt(i);
            Vector3 pos = h.piece.position;
            Vector3 away = pos - hitPoint; away.y = 0f;
            away = away.sqrMagnitude > 0.01f ? away.normalized : transform.forward;
            Vector3 truckV = truck.Body != null ? truck.Body.linearVelocity : Vector3.zero;
            float mass = Mass(p.role);
            Mesh m = h.piece.GetComponent<MeshFilter>().sharedMesh;
            Vector3 vel = truckV * 0.7f + away * 3.5f + Vector3.up * 3f + Random.insideUnitSphere * 0.8f;
            GibPool.ThrowPiece(m, h.piece.GetComponent<MeshRenderer>().sharedMaterials, pos, h.piece.rotation, p.mf.transform.lossyScale,
                vel, vel.magnitude * mass, mass * 0.6f, mass);
            Destroy(m, 90f);
            Destroy(h.pivot.gameObject);
            ImpactFx.Hit(hitPoint, -away, away, ImpactFx.Surface.Metal, 0.8f);
            Sfx.Play(Sfx.Id.TruckHit, pos, 1f, 1f);
            return;
        }
    }

    void LateUpdate()
    {
        Vector3 v = truck != null && truck.Body != null ? truck.Body.linearVelocity : Vector3.zero;
        float dt = Time.deltaTime;
        Vector3 acc = dt > 0f ? (v - lastVelocity) / dt : Vector3.zero;
        lastVelocity = v;
        if (hanging.Count == 0 || dt <= 0f) return;
        float shake = Mathf.Clamp(acc.magnitude, 0f, 40f) + v.magnitude * 0.4f;
        float t = Time.time;
        for (int i = 0; i < hanging.Count; i++)
        {
            var h = hanging[i];
            if (h.pivot == null) continue;
            // Damped spring around the resting sag, shaken by the ride (speed, bumps, braking).
            float noise = Mathf.PerlinNoise(t * 4f + i * 7.3f, 0.5f) - 0.5f;
            float force = -90f * (h.angle - h.sag) - 7f * h.vel + noise * shake * 18f;
            h.vel += force * dt;
            h.angle += h.vel * dt;
            h.pivot.localRotation = Quaternion.AngleAxis(h.angle, h.axis);
        }
    }

    // ---------- Breaking ----------

    void Break(Part p, Vector3 hitPoint)
    {
        p.state = 2;
        if (p.crack != null) Destroy(p.crack);
        var tf = p.mf.transform;
        Vector3 worldCentre = tf.TransformPoint(p.centre);
        Vector3 away = worldCentre - hitPoint; away.y = 0f;
        away = away.sqrMagnitude > 0.01f ? away.normalized : transform.forward;
        Vector3 truckV = truck.Body != null ? truck.Body.linearVelocity : Vector3.zero;

        if (p.role == Role.Window)
        {
            Shards(worldCentre, p.mf, p.mainSub, 10, away, truckV, Mathf.Max(0.25f, p.lb.size.magnitude * 0.25f));
        }
        else
        {
            float mass = Mass(p.role);
            Mesh m = BuildMesh(p, out _);
            Vector3 vel = truckV * 0.7f + away * (p.role == Role.Hood ? 4f : 3f) + Vector3.up * 3.5f + Random.insideUnitSphere * 0.8f;
            GibPool.ThrowPiece(m, p.mf.GetComponent<MeshRenderer>().sharedMaterials, worldCentre, tf.rotation, tf.lossyScale,
                vel, vel.magnitude * mass, mass * 0.6f, mass);
            Destroy(m, 90f);
            if (p.role == Role.Headlight) Shards(worldCentre, p.mf, p.mainSub, 4, away, truckV, 0.1f);
            if (p.role == Role.Hood) DetachFront(p);
            ImpactFx.Hit(hitPoint, -away, away, ImpactFx.Surface.Metal, 0.8f);
        }
        dent.Hide(p.mf, p.verts, p.centre);
        if (lights != null && (p.role == Role.Headlight || p.role == Role.Taillight))
            lights.LampLost(transform.InverseTransformPoint(worldCentre), p.role == Role.Headlight);
        Sfx.Play(Sfx.Id.TruckHit, worldCentre, p.role == Role.Window ? 0.6f : 1f, p.role == Role.Window ? 1.6f : 1f);
    }

    static float Mass(Role r)
    {
        switch (r)
        {
            case Role.Hood: return 14f;
            case Role.Door: return 16f;
            case Role.Fender: return 14f;
            case Role.Bumper: return 14f;
            case Role.Grille: return 5f;
            case Role.Mirror: return 1.5f;
            default: return 1f;
        }
    }

    void Shards(Vector3 pos, MeshFilter mf, int sub, int count, Vector3 away, Vector3 truckV, float spread)
    {
        if (cubeMesh == null)
        {
            var tmp = Ps1Style.Primitive(PrimitiveType.Cube);
            cubeMesh = tmp.GetComponent<MeshFilter>().sharedMesh;
            Destroy(tmp);
        }
        var mats = mf.GetComponent<MeshRenderer>().sharedMaterials;
        var mat = new[] { mats[Mathf.Clamp(sub, 0, mats.Length - 1)] };
        for (int i = 0; i < count; i++)
        {
            Vector3 vel = truckV * 0.6f + away * Random.Range(0.5f, 2.5f) + Vector3.up * Random.Range(1f, 3f) + Random.insideUnitSphere * 1.2f;
            Vector3 size = new Vector3(Random.Range(0.05f, 0.14f), Random.Range(0.01f, 0.02f), Random.Range(0.05f, 0.14f));
            GibPool.ThrowPiece(cubeMesh, mat, pos + Random.insideUnitSphere * spread, Random.rotation, size, vel, vel.magnitude * 0.2f, 0.2f, 0.2f);
        }
    }

    // ---------- Cracked glass ----------

    void Crack(Part p, Vector3 hitPoint)
    {
        p.state = 1;
        if (crackMat == null)
        {
            crackTex = MakeCrackTexture();
            crackMat = new Material(Shader.Find("Sprites/Default")) { mainTexture = crackTex };
        }
        Mesh m = BuildMesh(p, out _, true);
        var go = new GameObject("GlassCracks");
        go.transform.SetParent(p.mf.transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = m;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = crackMat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        p.crack = go;
        Sfx.Play(Sfx.Id.Hit, p.mf.transform.TransformPoint(p.centre), 0.5f, 2f);
    }

    static Texture2D MakeCrackTexture()
    {
        const int n = 128;
        var px = new Color32[n * n];
        var clear = new Color32(255, 255, 255, 0);
        for (int i = 0; i < px.Length; i++) px[i] = clear;
        var rng = new System.Random(7);
        void Dot(int x, int y) { if (x >= 0 && y >= 0 && x < n && y < n) px[y * n + x] = new Color32(235, 240, 245, 230); }
        float cx = n * 0.5f + (float)(rng.NextDouble() - 0.5) * 30f, cy = n * 0.5f + (float)(rng.NextDouble() - 0.5) * 30f;
        int rays = 9;
        for (int r = 0; r < rays; r++)
        {
            float a = (r + (float)rng.NextDouble() * 0.6f) / rays * Mathf.PI * 2f;
            float x = cx, y = cy;
            for (int s = 0; s < 90; s++)
            {
                a += ((float)rng.NextDouble() - 0.5f) * 0.35f;
                x += Mathf.Cos(a); y += Mathf.Sin(a);
                Dot((int)x, (int)y);
                if (s % 3 == 0) Dot((int)x + 1, (int)y);
            }
        }
        for (int ring = 1; ring <= 3; ring++)
        {
            float rad = ring * 15f;
            for (int k = 0; k < 360; k += 2)
            {
                if (rng.NextDouble() < 0.35) continue;
                float a = k * Mathf.Deg2Rad;
                Dot((int)(cx + Mathf.Cos(a) * rad * (0.9f + (float)rng.NextDouble() * 0.2f)), (int)(cy + Mathf.Sin(a) * rad));
            }
        }
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point };
        tex.SetPixels32(px);
        tex.Apply();
        return tex;
    }

    // ---------- Mesh cutting ----------

    // A new mesh of the part's triangles, centred on its middle (so a thrown piece spins around itself).
    // overlay: planar UVs and a 3 mm lift along the normal (crack overlay on glass).
    Mesh BuildMesh(Part p, out Vector3 centre, bool overlay = false)
    {
        var src = p.mf.sharedMesh;
        var rest = dent.RestVertices(p.mf) ?? src.vertices;
        var nrm = src.normals;
        var sourceUv = src.uv;
        var sourceColors = src.colors;
        var map = new Dictionary<int, int>();
        var vs = new List<Vector3>(); var ns = new List<Vector3>();
        var partUv = new List<Vector2>();
        var partColors = new List<Color>();
        var idx = new List<int>[p.tris.Length];
        centre = p.centre;
        float lift = 0.004f / Mathf.Max(1e-4f, p.mf.transform.lossyScale.x);
        for (int s = 0; s < p.tris.Length; s++)
        {
            idx[s] = new List<int>();
            foreach (int i in p.tris[s])
            {
                if (!map.TryGetValue(i, out int j))
                {
                    j = vs.Count; map[i] = j;
                    Vector3 n = i < nrm.Length ? nrm[i] : Vector3.up;
                    vs.Add(overlay ? rest[i] + n * lift : rest[i] - centre);
                    ns.Add(n);
                    if (!overlay && sourceUv.Length == rest.Length) partUv.Add(sourceUv[i]);
                    if (!overlay && sourceColors.Length == rest.Length) partColors.Add(sourceColors[i]);
                }
                idx[s].Add(j);
            }
        }
        var m = new Mesh { name = "TruckPart" };
        m.SetVertices(vs);
        m.SetNormals(ns);
        if (overlay)
        {
            // Planar UVs over the two longest axes of the island.
            Bounds b = new Bounds(vs[0], Vector3.zero);
            foreach (var v in vs) b.Encapsulate(v);
            Vector3 sz = b.size;
            int a0 = 0, a1 = 1;
            float lo = Mathf.Min(sz.x, Mathf.Min(sz.y, sz.z));
            if (sz.x == lo) { a0 = 1; a1 = 2; } else if (sz.y == lo) { a0 = 0; a1 = 2; }
            var uv = new List<Vector2>(vs.Count);
            foreach (var v in vs)
                uv.Add(new Vector2((v[a0] - b.min[a0]) / Mathf.Max(0.01f, sz[a0]), (v[a1] - b.min[a1]) / Mathf.Max(0.01f, sz[a1])));
            m.SetUVs(0, uv);
            var all = new List<int>();
            foreach (var l in idx) all.AddRange(l);
            m.subMeshCount = 1;
            m.SetTriangles(all, 0);
        }
        else
        {
            // Hanging and detached panels keep the body's paint coordinates and vertex tint.
            if (partUv.Count > 0) m.SetUVs(0, partUv);
            if (partColors.Count > 0) m.SetColors(partColors);
            m.subMeshCount = idx.Length;
            for (int s = 0; s < idx.Length; s++) m.SetTriangles(idx[s], s);
        }
        m.RecalculateBounds();
        return m;
    }

    // ---------- Finding the parts in a body mesh ----------

    class Island
    {
        public List<int>[] tris;
        public List<int> verts = new List<int>();
        public Bounds lb;
        public Role role;
        public int mainSub;
        public int TriCount { get { int n = 0; foreach (var t in tris) n += t.Count / 3; return n; } }
        public bool absorbed;
    }

    List<Part> Build(MeshFilter mf)
    {
        var result = new List<Part>();
        var mesh = mf.sharedMesh;
        var mr = mf.GetComponent<MeshRenderer>();
        var rest = dent.RestVertices(mf);
        if (mesh == null || mr == null || rest == null) return result;
        var mats = mr.sharedMaterials;
        int subs = mesh.subMeshCount;
        Transform tf = mf.transform;
        int n = rest.Length;

        // Truck-local vertices.
        var lv = new Vector3[n];
        Bounds all = new Bounds(transform.InverseTransformPoint(tf.TransformPoint(rest[0])), Vector3.zero);
        for (int i = 0; i < n; i++) { lv[i] = transform.InverseTransformPoint(tf.TransformPoint(rest[i])); all.Encapsulate(lv[i]); }

        // Weld by position and union the triangles.
        var keyId = new Dictionary<Vector3Int, int>();
        var vid = new int[n];
        for (int i = 0; i < n; i++)
        {
            var k = new Vector3Int(Mathf.RoundToInt(rest[i].x * 1000f), Mathf.RoundToInt(rest[i].y * 1000f), Mathf.RoundToInt(rest[i].z * 1000f));
            if (!keyId.TryGetValue(k, out int id)) { id = keyId.Count; keyId[k] = id; }
            vid[i] = id;
        }
        var parent = new int[keyId.Count];
        for (int i = 0; i < parent.Length; i++) parent[i] = i;
        int Find(int a) { while (parent[a] != a) { parent[a] = parent[parent[a]]; a = parent[a]; } return a; }
        var subTris = new int[subs][];
        for (int s = 0; s < subs; s++)
        {
            subTris[s] = mesh.GetTriangles(s);
            var t = subTris[s];
            for (int i = 0; i + 2 < t.Length; i += 3)
            {
                int a = Find(vid[t[i]]);
                parent[Find(vid[t[i + 1]])] = a;
                parent[Find(vid[t[i + 2]])] = a;
            }
        }
        var islands = new Dictionary<int, Island>();
        for (int s = 0; s < subs; s++)
        {
            var t = subTris[s];
            for (int i = 0; i + 2 < t.Length; i += 3)
            {
                int root = Find(vid[t[i]]);
                if (!islands.TryGetValue(root, out var isl))
                {
                    isl = new Island { tris = new List<int>[subs], lb = new Bounds(lv[t[i]], Vector3.zero) };
                    for (int q = 0; q < subs; q++) isl.tris[q] = new List<int>();
                    islands[root] = isl;
                }
                isl.tris[s].Add(t[i]); isl.tris[s].Add(t[i + 1]); isl.tris[s].Add(t[i + 2]);
                for (int q = 0; q < 3; q++) isl.lb.Encapsulate(lv[t[i + q]]);
            }
        }
        var list = new List<Island>(islands.Values);
        foreach (var isl in list)
        {
            int best = 0, bestN = -1;
            for (int s = 0; s < subs; s++) if (isl.tris[s].Count > bestN) { bestN = isl.tris[s].Count; best = s; }
            isl.mainSub = best;
        }

        string MatName(Island i) => i.mainSub < mats.Length && mats[i.mainSub] != null ? mats[i.mainSub].name : "";
        bool glass = mf.name.EndsWith("_Glass") || (mats.Length > 0 && mats[0] != null && mats[0].name.Contains("Glass"));

        float minZ = all.min.z, maxZ = all.max.z, len = all.size.z, halfW = Mathf.Max(0.3f, Mathf.Max(Mathf.Abs(all.min.x), all.max.x));
        float minY = all.min.y, H = Mathf.Max(0.5f, all.size.y), midZ = all.center.z;

        // Roles.
        foreach (var isl in list)
        {
            Vector3 c = isl.lb.center, s = isl.lb.size;
            float big = Mathf.Max(s.x, Mathf.Max(s.y, s.z));
            if (isl.TriCount < 2) continue;
            string m = MatName(isl);
            if (glass) { if (big > 0.12f && s.y > 0.04f) isl.role = Role.Window; continue; }
            if (m.StartsWith("T_Tire") || m.StartsWith("T_Dark")) continue;
            bool front = c.z > midZ + 0.28f * len, rear = c.z < midZ - 0.28f * len;
            float ax = Mathf.Abs(c.x);
            // Lens / red glass welded to its housing makes one island: any such triangles decide.
            if (HasSub(isl, mats, "T_Lens")) { isl.role = c.z > midZ ? Role.Headlight : Role.Taillight; continue; }
            if (HasSub(isl, mats, "T_Red")) { isl.role = Role.Taillight; continue; }
            if (m.StartsWith("T_Lamp")) continue; // marker lamps glow through TruckLights overlays
            if (big > len * 0.7f) continue; // frame rails, running boards
            if (m.StartsWith("T_Chrome"))
            {
                if ((front || rear) && s.x > 0.6f * halfW * 2f && s.y < 0.5f) isl.role = Role.Bumper;
                else if (c.z > maxZ - 0.6f && ax < 0.5f * halfW && big > 0.1f) isl.role = Role.Grille;
                else if (ax > 0.7f * halfW && c.y > minY + 0.5f * H && big < 0.5f) isl.role = Role.Mirror;
                continue;
            }
            if (ax > 0.7f * halfW && c.y > minY + 0.5f * H && big < 0.5f) { isl.role = Role.Mirror; continue; }
            if (isl.TriCount < 6) continue;
            if (c.z > maxZ - 0.6f && ax < 0.3f * halfW && s.y > 0.1f && s.z < 0.4f) isl.role = Role.Grille;
            else if (c.z > midZ && ax < 0.35f * halfW && s.x > 0.3f * halfW * 2f && s.z > 0.4f && s.y < 0.45f * H && c.y > minY + 0.4f * H) isl.role = Role.Hood;
            else if (ax > 0.6f * halfW && s.x < 0.3f * halfW && s.y > 0.35f && s.z > 0.3f && s.y < 0.6f * H) isl.role = Role.Door;
            else if (ax > 0.4f * halfW && s.z > 0.5f && s.x < 0.8f * halfW && s.y < 0.6f * H && isl.TriCount >= 30) isl.role = Role.Fender;
        }

        // Grille bars and shell become one part.
        for (bool merged = true; merged;)
        {
            merged = false;
            foreach (var a in list)
            {
                if (a.absorbed || a.role != Role.Grille) continue;
                Bounds za = a.lb; za.Expand(0.12f);
                foreach (var b in list)
                {
                    if (b == a || b.absorbed || b.role != Role.Grille || !za.Intersects(b.lb)) continue;
                    for (int s = 0; s < subs; s++) a.tris[s].AddRange(b.tris[s]);
                    a.lb.Encapsulate(b.lb);
                    b.absorbed = true;
                    merged = true;
                    za = a.lb; za.Expand(0.12f);
                }
            }
        }

        // Housings round lamps and arms of mirrors go with them.
        foreach (var lamp in list)
        {
            if (lamp.role != Role.Headlight && lamp.role != Role.Taillight && lamp.role != Role.Mirror) continue;
            Bounds zone = lamp.lb; zone.Expand(lamp.role == Role.Mirror ? 0.12f : 0.14f);
            foreach (var other in list)
            {
                if (other == lamp || other.absorbed || other.role == Role.Window) continue;
                if (other.role != Role.None && !(lamp.role == Role.Mirror && other.role == Role.Mirror)) continue;
                string om = MatName(other);
                if (om.StartsWith("T_Tire") || om.StartsWith("T_Dark")) continue;
                if (!zone.Contains(other.lb.center)) continue;
                if (Mathf.Max(other.lb.size.x, Mathf.Max(other.lb.size.y, other.lb.size.z)) > 0.8f) continue;
                for (int s = 0; s < subs; s++) lamp.tris[s].AddRange(other.tris[s]);
                lamp.lb.Encapsulate(other.lb);
                other.absorbed = true;
            }
        }

        foreach (var isl in list)
        {
            if (isl.absorbed || isl.role == Role.None) continue;
            var p = new Part { role = isl.role, mf = mf, tris = isl.tris, lb = isl.lb, mainSub = isl.mainSub };
            var seen = new HashSet<int>();
            Vector3 sum = Vector3.zero;
            for (int s = 0; s < subs; s++)
                foreach (int i in p.tris[s]) if (seen.Add(i)) { p.verts.Add(i); sum += rest[i]; }
            p.centre = sum / Mathf.Max(1, seen.Count);
            p.maxHp = p.hp = HitPoints(p.role) * toughness;
            result.Add(p);
        }
        return result;
    }

    static bool HasSub(Island isl, Material[] mats, string prefix)
    {
        for (int s = 0; s < isl.tris.Length && s < mats.Length; s++)
            if (isl.tris[s].Count >= 6 && mats[s] != null && mats[s].name.StartsWith(prefix)) return true;
        return false;
    }

    static float HitPoints(Role r)
    {
        switch (r)
        {
            case Role.Headlight: return 3f;
            case Role.Taillight: return 3f;
            case Role.Lamp: return 2f;
            case Role.Window: return 6f;
            case Role.Mirror: return 4f;
            case Role.Grille: return 8f;
            case Role.Bumper: return 16f;
            case Role.Hood: return 16f;
            case Role.Door: return 18f;
            case Role.Fender: return 20f;
            default: return 10f;
        }
    }

    // Debug: one line per part of the active body (F1 tools / eval).
    public string Describe()
    {
        dent.Collect();
        var sb = new System.Text.StringBuilder();
        foreach (var mf in new List<MeshFilter>(dent.BodyFilters()))
        {
            if (!IsCarBody(mf)) continue;
            if (!built.TryGetValue(mf, out var list)) { list = Build(mf); built[mf] = list; }
            foreach (var p in list) sb.AppendLine($"{mf.name}: {p.role} tris {p.TriCount} hp {p.hp:0.#} centre {p.lb.center:F2} size {p.lb.size:F2}");
        }
        return sb.ToString();
    }
}
