using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// Procedural low-poly weapon models for the rocket / launcher / rotary guns (Docs/Design/HEAVY_ROCKET_WEAPONS.md),
// used when no Blender FBX exists (Assets/Models/Weapons/<name>.fbx wins, see BuildFromFbx). Written as prefabs + mesh assets in
// Assets/Prototype/WeaponModels; PrototypeSceneBuilder.BuildWeapons calls BuildAll() first.
// Hierarchy (Unity space, barrel along +Z): <p> / <p>_Yaw (pedestal mesh) / <p>_Pitch (at the barrel axis) with
// <p>_Muzzle_N, <p>_Rocket_N (stub in tube N, hidden when fired) and optionally <p>_Spin (rotating barrels).
public static class RocketWeaponModels
{
    public const string Dir = "Assets/Prototype/WeaponModels";
    const float AxisHeight = 1.65f;   // WeaponDefinition.barrelAxisHeight used for every gun

    // ---------- Tiny mesh builder (flat shaded, faces oriented by an outward hint) ----------

    class MB
    {
        public readonly List<Vector3> v = new List<Vector3>();
        public readonly List<int>[] t = { new List<int>(), new List<int>(), new List<int>() };   // 0 body, 1 dark, 2 accent

        public void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 outward, int sub)
        {
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), outward) < 0f) { var tmp = b; b = c; c = tmp; }
            int i = v.Count;
            v.Add(a); v.Add(b); v.Add(c);
            t[sub].Add(i); t[sub].Add(i + 1); t[sub].Add(i + 2);
        }

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward, int sub)
        {
            Tri(a, b, c, outward, sub);
            Tri(a, c, d, outward, sub);
        }

        public void Box(Vector3 c, Vector3 size, int sub)
        {
            Vector3 h = size * 0.5f;
            var p = new Vector3[8];
            for (int i = 0; i < 8; i++)
                p[i] = c + new Vector3((i & 1) == 0 ? -h.x : h.x, (i & 2) == 0 ? -h.y : h.y, (i & 4) == 0 ? -h.z : h.z);
            Quad(p[0], p[2], p[6], p[4], Vector3.left, sub);
            Quad(p[1], p[3], p[7], p[5], Vector3.right, sub);
            Quad(p[0], p[1], p[5], p[4], Vector3.down, sub);
            Quad(p[2], p[3], p[7], p[6], Vector3.up, sub);
            Quad(p[0], p[1], p[3], p[2], Vector3.back, sub);
            Quad(p[4], p[5], p[7], p[6], Vector3.forward, sub);
        }

        // Prism / cone / frustum along +Z from z0 (radius r0) to z1 (radius r1), axis through (cx, cy).
        public void Prism(float cx, float cy, float z0, float z1, float r0, float r1, int sides, int sub, bool capBack, bool capFront)
        {
            var a = new Vector3[sides];
            var b = new Vector3[sides];
            for (int i = 0; i < sides; i++)
            {
                float ang = i * Mathf.PI * 2f / sides;
                float cs = Mathf.Cos(ang), sn = Mathf.Sin(ang);
                a[i] = new Vector3(cx + cs * r0, cy + sn * r0, z0);
                b[i] = new Vector3(cx + cs * r1, cy + sn * r1, z1);
            }
            for (int i = 0; i < sides; i++)
            {
                int j = (i + 1) % sides;
                float mid = (i + 0.5f) * Mathf.PI * 2f / sides;
                Vector3 outward = new Vector3(Mathf.Cos(mid), Mathf.Sin(mid), 0f);
                if (r1 <= 1e-4f) Tri(a[i], a[j], b[i], outward + Vector3.forward * 0.5f, sub);
                else Quad(a[i], a[j], b[j], b[i], outward, sub);
            }
            var cb = new Vector3(cx, cy, z0);
            var cf = new Vector3(cx, cy, z1);
            if (capBack && r0 > 1e-4f) for (int i = 0; i < sides; i++) Tri(cb, a[i], a[(i + 1) % sides], Vector3.back, sub);
            if (capFront && r1 > 1e-4f) for (int i = 0; i < sides; i++) Tri(cf, b[i], b[(i + 1) % sides], Vector3.forward, sub);
        }

        public void Disc(float cx, float cy, float z, float r, int sides, int sub, float facing)
        {
            var c = new Vector3(cx, cy, z);
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2f / sides, a1 = (i + 1) * Mathf.PI * 2f / sides;
                Tri(c, c + new Vector3(Mathf.Cos(a0), Mathf.Sin(a0), 0f) * r, c + new Vector3(Mathf.Cos(a1), Mathf.Sin(a1), 0f) * r, Vector3.forward * facing, sub);
            }
        }

        public void Rotate(int from, Quaternion q)
        {
            for (int i = from; i < v.Count; i++) v[i] = q * v[i];
        }

        public void Append(MB o)
        {
            int off = v.Count;
            v.AddRange(o.v);
            for (int s = 0; s < 3; s++) foreach (int k in o.t[s]) t[s].Add(k + off);
        }

        public Mesh ToMesh(string name)
        {
            var m = new Mesh { name = name };
            m.SetVertices(v);
            m.subMeshCount = 3;
            for (int s = 0; s < 3; s++) m.SetTriangles(t[s], s);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }
    }

    // ---------- Specs ----------

    enum Kind { Pod, Launcher, Rails, Rotary, Rack }

    class Spec
    {
        public string name;
        public Kind kind;
        public Vector2[] tubes;     // tube centres (x, y) in the pitch frame
        public float r, len;        // tube radius, tube length
        public float baseR;         // pedestal flange radius (spacer class)
        public bool extras;         // launcher: sight and seeker head box (Javelin-like)
        public bool procedural;     // ignore Assets/Models/Weapons/<name>.fbx and build the box model in code (square ATGM launchers, MLRS)
        public bool square;         // launcher: square box tube instead of a round one
        public float rocketLen;     // > 0: whole rockets are modelled (nose out of the tube / on the rail), this long; 0 = short stub in the tube
        public float protrude = 0.25f;   // pods with rocketLen: how far the nose sticks out of the front
    }

    static Vector2[] Grid(int cols, int rows, float r)
    {
        float pitch = r * 2.25f;
        var list = new List<Vector2>();
        for (int y = 0; y < rows; y++)
            for (int x = 0; x < cols; x++)
                list.Add(new Vector2((x - (cols - 1) * 0.5f) * pitch, (y - (rows - 1) * 0.5f) * pitch));
        return list.ToArray();
    }

    // cols x rows with explicit pitches (open racks).
    static Vector2[] Wide(int cols, int rows, float px, float py)
    {
        var list = new List<Vector2>();
        for (int y = 0; y < rows; y++)
            for (int x = 0; x < cols; x++)
                list.Add(new Vector2((x - (cols - 1) * 0.5f) * px, (y - (rows - 1) * 0.5f) * py));
        return list.ToArray();
    }

    static Vector2[] Hex(int[] rowCounts, float r)
    {
        float pitch = r * 2.2f;
        var list = new List<Vector2>();
        for (int y = 0; y < rowCounts.Length; y++)
            for (int x = 0; x < rowCounts[y]; x++)
                list.Add(new Vector2((x - (rowCounts[y] - 1) * 0.5f) * pitch, (y - (rowCounts.Length - 1) * 0.5f) * pitch * 0.87f));
        return list.ToArray();
    }

    // Model names (= WeaponDefinition.ModelPrefix) are referenced by PrototypeSceneBuilder.WeaponSpec.
    static readonly Spec[] Specs =
    {
        new Spec { name = "R01_Pod_RK5", kind = Kind.Pod, r = 0.055f, len = 1.0f, baseR = 0.3f, tubes = Grid(5, 4, 0.055f) },
        new Spec { name = "R02_Launcher_Bur", kind = Kind.Launcher, r = 0.075f, len = 1.5f, baseR = 0.3f, tubes = new[] { Vector2.zero } },
        new Spec { name = "R03_Pod_RK8", kind = Kind.Pod, r = 0.085f, len = 1.4f, baseR = 0.5f, tubes = Grid(4, 3, 0.085f) },
        new Spec { name = "R04_Pod_Roy19", kind = Kind.Pod, r = 0.05f, len = 0.95f, baseR = 0.5f, tubes = Hex(new[] { 3, 4, 5, 4, 3 }, 0.05f) },
        new Spec { name = "R05_Pod_RK13", kind = Kind.Pod, r = 0.12f, len = 1.9f, baseR = 0.5f, tubes = Hex(new[] { 2, 3 }, 0.12f) },
        new Spec { name = "R06_Block_UR16", kind = Kind.Pod, r = 0.07f, len = 1.5f, baseR = 0.72f, tubes = Grid(4, 4, 0.07f) },
        new Spec { name = "R07_Launcher_Garpiya", square = true, kind = Kind.Launcher, r = 0.11f, len = 1.3f, baseR = 0.5f, extras = true, tubes = new[] { Vector2.zero } },
        new Spec { name = "R08_Rails_Yastreb", square = true, kind = Kind.Launcher, r = 0.11f, len = 1.3f, baseR = 0.72f, extras = true, tubes = new[] { new Vector2(-0.3f, 0f), new Vector2(0.3f, 0f) } },
        new Spec { name = "R09_Block_Smerch12", kind = Kind.Pod, r = 0.085f, len = 1.9f, baseR = 0.72f, tubes = Grid(4, 3, 0.085f) },
        new Spec { name = "R10_Pod_RK24", kind = Kind.Pod, r = 0.2f, len = 2.6f, baseR = 1.0f, tubes = Grid(2, 1, 0.2f) },
        // MLRS and the light 32-tube pod: box models built in code until Blender versions exist (REQUESTS.md row 28b).
        new Spec { name = "R12_Pod_UB32", kind = Kind.Pod, r = 0.04f, len = 0.45f, baseR = 0.3f, rocketLen = 0.55f, protrude = 0.15f, tubes = Grid(8, 4, 0.04f) },
        new Spec { name = "R13_Rails_BM13", kind = Kind.Rack, r = 0.05f, len = 1.25f, baseR = 0.72f, rocketLen = 1.1f, tubes = Wide(8, 2, 0.14f, 0.2f) },
        new Spec { name = "R14_Pod_BM21", kind = Kind.Pod, r = 0.046f, len = 1.65f, baseR = 0.72f, rocketLen = 1.8f, tubes = Grid(10, 4, 0.046f) },
        new Spec { name = "R15_Block_TOS1A", kind = Kind.Pod, r = 0.09f, len = 1.7f, baseR = 1.0f, rocketLen = 1.9f, tubes = Grid(8, 3, 0.09f) },
        new Spec { name = "R16_Pod_Uragan", kind = Kind.Pod, r = 0.09f, len = 2.4f, baseR = 1.0f, rocketLen = 2.6f, tubes = Grid(8, 2, 0.09f) },
        new Spec { name = "R11_Rotary_Burya6", kind = Kind.Rotary, r = 0.035f, len = 1.6f, baseR = 1.0f, tubes = new[] { Vector2.zero } },
    };

    // Rocket / missile projectile models (flight along local +Y like the P01-P10 set).
    class Proj { public string name; public float len, r, fin; public Color body, nose; public int sides; }
    static readonly Proj[] Projectiles =
    {
        new Proj { name = "PR_Rocket_S", len = 0.55f, r = 0.028f, fin = 0.03f, body = new Color(0.55f, 0.58f, 0.5f), nose = new Color(0.8f, 0.35f, 0.1f), sides = 6 },
        new Proj { name = "PR_Rocket_M", len = 0.9f, r = 0.045f, fin = 0.05f, body = new Color(0.55f, 0.58f, 0.5f), nose = new Color(0.8f, 0.35f, 0.1f), sides = 8 },
        new Proj { name = "PR_Rocket_L", len = 1.4f, r = 0.07f, fin = 0.08f, body = new Color(0.5f, 0.55f, 0.45f), nose = new Color(0.85f, 0.3f, 0.1f), sides = 8 },
        new Proj { name = "PR_Rocket_XL", len = 2.2f, r = 0.12f, fin = 0.14f, body = new Color(0.45f, 0.5f, 0.4f), nose = new Color(0.85f, 0.25f, 0.1f), sides = 8 },
        new Proj { name = "PR_Rocket_Kat", len = 1.1f, r = 0.05f, fin = 0.06f, body = new Color(0.45f, 0.5f, 0.38f), nose = new Color(0.7f, 0.3f, 0.1f), sides = 8 },
        new Proj { name = "PR_Rocket_Grad", len = 1.8f, r = 0.038f, fin = 0.07f, body = new Color(0.5f, 0.52f, 0.45f), nose = new Color(0.8f, 0.35f, 0.1f), sides = 8 },
        new Proj { name = "PR_Rocket_TOS", len = 1.9f, r = 0.072f, fin = 0.04f, body = new Color(0.4f, 0.42f, 0.33f), nose = new Color(0.75f, 0.2f, 0.1f), sides = 8 },
        new Proj { name = "PR_Rocket_Uragan", len = 2.6f, r = 0.072f, fin = 0.12f, body = new Color(0.45f, 0.5f, 0.4f), nose = new Color(0.85f, 0.25f, 0.1f), sides = 8 },
        new Proj { name = "PR_Missile", len = 1.5f, r = 0.055f, fin = 0.12f, body = new Color(0.8f, 0.8f, 0.78f), nose = new Color(0.2f, 0.25f, 0.3f), sides = 8 },
        new Proj { name = "PR_Grenade", len = 0.95f, r = 0.04f, fin = 0.06f, body = new Color(0.35f, 0.4f, 0.3f), nose = new Color(0.75f, 0.6f, 0.2f), sides = 8 },
    };

    // A complete rocket centred on the origin along +Z: body, nose cone, nozzle, four tail fins (rocketLen differs per system).
    static void WholeRocket(MB stub, float L, float r)
    {
        float noseLen = Mathf.Min(L * 0.22f, r * 5f);
        stub.Prism(0f, 0f, -L * 0.5f, L * 0.5f - noseLen, r, r, 8, 2, true, false);
        stub.Prism(0f, 0f, L * 0.5f - noseLen, L * 0.5f, r, 0f, 8, 0, false, false);
        stub.Prism(0f, 0f, -L * 0.5f - 0.05f, -L * 0.5f, r * 0.7f, r * 0.7f, 8, 1, true, false);
        float fl = Mathf.Min(0.3f, L * 0.18f);
        stub.Box(new Vector3(0f, 0f, -L * 0.5f + fl * 0.5f), new Vector3(r * 3.2f, 0.01f, fl), 1);
        stub.Box(new Vector3(0f, 0f, -L * 0.5f + fl * 0.5f), new Vector3(0.01f, r * 3.2f, fl), 1);
    }

    // ---------- Build ----------

    public static void BuildAll()
    {
        if (!AssetDatabase.IsValidFolder(Dir)) AssetDatabase.CreateFolder("Assets/Prototype", "WeaponModels");
        var body = Mat("RocketBody", new Color(0.3f, 0.34f, 0.23f));
        var dark = Mat("RocketDark", new Color(0.07f, 0.07f, 0.08f));
        var accent = Mat("RocketAccent", new Color(0.72f, 0.7f, 0.55f));
        var materials = new[] { body, dark, accent };
        foreach (var s in Specs) BuildWeapon(s, materials);
        foreach (var p in Projectiles) BuildProjectile(p);
        AssetDatabase.SaveAssets();
    }

    static Material Mat(string name, Color color)
    {
        string path = $"{Dir}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(m, path);
        }
        m.SetColor("_BaseColor", color);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.1f);
        EditorUtility.SetDirty(m);
        return m;
    }

    static Mesh SaveMesh(Mesh mesh)
    {
        string path = $"{Dir}/{mesh.name}.asset";
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(mesh, path);
        return mesh;
    }

    static void Attach(GameObject go, MB mb, string meshName, Material[] materials)
    {
        var mesh = SaveMesh(mb.ToMesh(meshName));
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterials = materials;
    }

    static GameObject Child(Transform parent, string name, Vector3 pos)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        return go;
    }

    // Order in which the tubes fire: spread over the block instead of row by row.
    static int[] FireOrder(int n)
    {
        int step = Mathf.Max(1, Mathf.RoundToInt(n * 0.38f));
        while (Gcd(step, n) != 1) step++;
        var order = new int[n];
        for (int k = 0; k < n; k++) order[k] = (k * step) % n;
        return order;
    }

    static int Gcd(int a, int b) { while (b != 0) { int t = a % b; a = b; b = t; } return a; }

    static void BuildWeapon(Spec s, Material[] materials)
    {
        if (!s.procedural && BuildFromFbx(s, materials)) return;   // real Blender model present: use it, else procedural fallback below
        var root = new GameObject(s.name);
        var yaw = Child(root.transform, s.name + "_Yaw", Vector3.zero);
        var pitch = Child(yaw.transform, s.name + "_Pitch", new Vector3(0f, AxisHeight, 0f));

        float zF = s.len * 0.6f, zB = -s.len * 0.4f;
        var mb = new MB();
        var stub = new MB();
        var muzzles = new List<Vector3>();
        var stubPos = new List<Vector3>();
        float halfH;     // half height of the cradled body: the pedestal ends below it
        float width;

        switch (s.kind)
        {
            case Kind.Pod:
            {
                float minX = 1e9f, maxX = -1e9f, minY = 1e9f, maxY = -1e9f;
                foreach (var c in s.tubes) { minX = Mathf.Min(minX, c.x); maxX = Mathf.Max(maxX, c.x); minY = Mathf.Min(minY, c.y); maxY = Mathf.Max(maxY, c.y); }
                float margin = s.r * 1.2f;
                float w = maxX - minX + 2f * margin, h = maxY - minY + 2f * margin;
                mb.Box(new Vector3((minX + maxX) * 0.5f, (minY + maxY) * 0.5f, (zF + zB) * 0.5f), new Vector3(w, h, s.len), 0);
                // end plates: a slightly bigger front frame and rear cap
                mb.Box(new Vector3((minX + maxX) * 0.5f, (minY + maxY) * 0.5f, zF - 0.03f), new Vector3(w + 0.04f, h + 0.04f, 0.06f), 1);
                mb.Box(new Vector3((minX + maxX) * 0.5f, (minY + maxY) * 0.5f, zB + 0.04f), new Vector3(w + 0.03f, h + 0.03f, 0.08f), 1);
                foreach (var c in s.tubes) mb.Disc(c.x, c.y, zF + 0.004f, s.r * 0.9f, 8, 1, 1f);
                if (s.rocketLen > 0f) WholeRocket(stub, s.rocketLen, s.r * 0.8f);
                else
                {
                    stub.Prism(0f, 0f, -0.12f, 0.04f, s.r * 0.7f, s.r * 0.7f, 8, 2, true, false);
                    stub.Prism(0f, 0f, 0.04f, 0.2f + s.r, s.r * 0.7f, 0f, 8, 0, false, false);
                }
                var order = FireOrder(s.tubes.Length);
                foreach (int idx in order)
                {
                    var c = s.tubes[idx];
                    muzzles.Add(new Vector3(c.x, c.y, zF + 0.3f));
                    stubPos.Add(new Vector3(c.x, c.y, s.rocketLen > 0f ? zF + s.protrude - s.rocketLen * 0.5f : zF - 0.04f));
                }
                halfH = h * 0.5f - (minY + maxY) * 0.5f;
                width = w;
                break;
            }
            case Kind.Launcher:
            {
                float ro = s.r + 0.025f;
                if (s.square)
                {
                    // Ataka / Vikhr style: a square transport-launch container with a dark front cover.
                    foreach (var c in s.tubes)   // several tubes = a twin: the same box launcher doubled side by side
                    {
                        mb.Box(new Vector3(c.x, c.y, (zF + zB) * 0.5f), new Vector3(ro * 2f, ro * 2f, zF - zB), 0);
                        mb.Box(new Vector3(c.x, c.y, zB - 0.12f), new Vector3(ro * 2.5f, ro * 2.5f, 0.24f), 1);       // rear block
                        mb.Box(new Vector3(c.x, c.y, zF), new Vector3(ro * 2.25f, ro * 2.25f, 0.05f), 1);              // front frame
                        mb.Box(new Vector3(c.x, c.y, zF + 0.026f), new Vector3(ro * 1.7f, ro * 1.7f, 0.01f), 2);        // cover
                    }
                    if (s.tubes.Length > 1) mb.Box(new Vector3(0f, 0f, 0.1f), new Vector3(Mathf.Abs(s.tubes[0].x - s.tubes[s.tubes.Length - 1].x), 0.08f, 0.12f), 1);   // cross bar
                }
                else
                {
                    mb.Prism(0f, 0f, zB, zF, ro, ro, 12, 0, false, false);
                    mb.Prism(0f, 0f, zB - 0.3f, zB, ro * 1.7f, ro, 12, 0, true, false);      // rear flare
                    mb.Prism(0f, 0f, zF - 0.02f, zF + 0.02f, ro * 1.12f, ro * 1.12f, 12, 1, false, true);   // front lip
                    mb.Disc(0f, 0f, zF + 0.025f, s.r, 12, 1, 1f);
                }
                mb.Box(new Vector3(0f, -ro - 0.1f, 0.1f), new Vector3(0.07f, 0.2f, 0.09f), 1);   // grip
                mb.Box(new Vector3(0f, ro + 0.06f, 0.15f), new Vector3(0.09f, 0.09f, 0.3f), 1);  // sight
                if (s.extras)
                {
                    mb.Box(new Vector3(-ro - 0.09f, 0.02f, 0.05f), new Vector3(0.16f, 0.24f, 0.4f), 1);   // seeker / command unit
                    mb.Box(new Vector3(-ro - 0.09f, 0.16f, 0.2f), new Vector3(0.08f, 0.06f, 0.1f), 2);
                }
                stub.Prism(0f, 0f, -0.15f, 0.08f, s.r * 0.75f, s.r * 0.75f, 10, 2, true, false);
                stub.Prism(0f, 0f, 0.08f, 0.45f, s.r * 0.75f, 0f, 10, 0, false, false);
                foreach (var c in s.tubes)
                {
                    muzzles.Add(new Vector3(c.x, c.y, zF + 0.5f));
                    stubPos.Add(new Vector3(c.x, c.y, zF - 0.08f));
                }
                halfH = ro;
                width = ro * 2f + (s.tubes.Length > 1 ? Mathf.Abs(s.tubes[0].x - s.tubes[s.tubes.Length - 1].x) : 0f);
                break;
            }
            case Kind.Rack:
            {
                // Katyusha: an open frame of long rails, one whole rocket resting on each.
                float xMin = 1e9f, xMax = -1e9f, yMin = 1e9f, yMax = -1e9f;
                foreach (var c in s.tubes) { xMin = Mathf.Min(xMin, c.x); xMax = Mathf.Max(xMax, c.x); yMin = Mathf.Min(yMin, c.y); yMax = Mathf.Max(yMax, c.y); }
                float zMid = (zF + zB) * 0.5f;
                float w = xMax - xMin + 0.3f;
                mb.Box(new Vector3((xMin + xMax) * 0.5f, yMin - s.r * 1.6f, zMid), new Vector3(w, 0.05f, s.len), 0);            // base plate
                foreach (var c in s.tubes) mb.Box(new Vector3(c.x, c.y - s.r * 1.25f, zMid), new Vector3(0.035f, 0.05f, s.len), 1);   // rail under each rocket
                foreach (float z in new[] { zF - 0.04f, zB + 0.04f })
                    mb.Box(new Vector3((xMin + xMax) * 0.5f, (yMin + yMax) * 0.5f - s.r * 0.3f, z), new Vector3(w, yMax - yMin + s.r * 2.8f, 0.05f), 1);   // front and rear frames
                WholeRocket(stub, s.rocketLen, s.r);
                var rackOrder = FireOrder(s.tubes.Length);
                foreach (int idx in rackOrder)
                {
                    var c = s.tubes[idx];
                    muzzles.Add(new Vector3(c.x, c.y, zMid + s.rocketLen * 0.5f + 0.2f));
                    stubPos.Add(new Vector3(c.x, c.y, zMid + 0.05f));
                }
                halfH = (yMax - yMin) * 0.5f + s.r * 1.6f;
                width = w;
                break;
            }
            case Kind.Rails:
            {
                float xMax = 0f;
                foreach (var c in s.tubes) xMax = Mathf.Max(xMax, Mathf.Abs(c.x));
                mb.Box(new Vector3(0f, -s.r - 0.05f, 0.1f), new Vector3(xMax * 2f + 0.3f, 0.07f, 1.1f), 0);
                foreach (var c in s.tubes)
                {
                    mb.Box(new Vector3(c.x, -s.r * 0.5f, 0.4f), new Vector3(0.05f, s.r, 0.12f), 1);
                    mb.Box(new Vector3(c.x, -s.r * 0.5f, -0.2f), new Vector3(0.05f, s.r, 0.12f), 1);
                    muzzles.Add(new Vector3(c.x, c.y, s.len * 0.5f + 0.1f));
                    stubPos.Add(new Vector3(c.x, c.y, 0.0f));
                }
                // The stub is the whole missile: body, nose and tail fins.
                float L = s.len;
                stub.Prism(0f, 0f, -L * 0.5f, L * 0.5f - 0.35f, s.r, s.r, 8, 2, true, false);
                stub.Prism(0f, 0f, L * 0.5f - 0.35f, L * 0.5f, s.r, 0f, 8, 0, false, false);
                stub.Box(new Vector3(0f, 0f, -L * 0.5f + 0.12f), new Vector3(s.r * 2f + 0.22f, 0.012f, 0.24f), 1);
                stub.Box(new Vector3(0f, 0f, -L * 0.5f + 0.12f), new Vector3(0.012f, s.r * 2f + 0.22f, 0.24f), 1);
                halfH = s.r + 0.08f;
                width = xMax * 2f + 0.3f;
                break;
            }
            default:   // Rotary: housing and ammo drum fixed, barrels in the _Spin node
            {
                mb.Box(new Vector3(0f, 0f, -0.3f), new Vector3(0.42f, 0.42f, 0.8f), 0);
                mb.Prism(0f, -0.3f, -0.55f, 0.05f, 0.2f, 0.2f, 10, 1, true, true);     // ammo drum under the housing
                mb.Prism(0f, 0f, 0.1f, 0.38f, 0.2f, 0.17f, 10, 1, false, true);       // gearbox / clamp
                muzzles.Add(new Vector3(0f, 0f, s.len * 0.6f + 0.15f));
                halfH = 0.5f;
                width = 0.45f;
                break;
            }
        }

        // Pedestal: flange disc, column, saddle under the body.
        float saddleTop = AxisHeight - halfH - 0.03f;
        var ped = new MB();
        ped.Prism(0f, 0f, 0f, 0.14f, s.baseR, s.baseR * 0.95f, 12, 0, true, true);
        int colStart = ped.v.Count;
        ped.Prism(0f, 0f, 0.14f, saddleTop - 0.06f, s.baseR * 0.38f, s.baseR * 0.3f, 8, 0, false, true);
        ped.Rotate(colStart, Quaternion.Euler(-90f, 0f, 0f));       // built along Z, wanted along Y
        ped.Box(new Vector3(0f, saddleTop - 0.03f, 0f), new Vector3(Mathf.Min(width, s.baseR * 1.6f), 0.06f, Mathf.Min(s.len * 0.5f, s.baseR * 1.4f)), 1);
        Attach(yaw, ped, s.name + "_YawMesh", materials);

        Attach(pitch, mb, s.name + "_PitchMesh", materials);

        if (s.kind == Kind.Rotary)
        {
            var spin = Child(pitch.transform, s.name + "_Spin", Vector3.zero);
            var barrels = new MB();
            for (int i = 0; i < 6; i++)
            {
                float a = i * Mathf.PI / 3f;
                barrels.Prism(Mathf.Cos(a) * 0.1f, Mathf.Sin(a) * 0.1f, 0.1f, s.len * 0.6f, s.r, s.r, 6, 0, false, false);
                barrels.Disc(Mathf.Cos(a) * 0.1f, Mathf.Sin(a) * 0.1f, s.len * 0.6f + 0.003f, s.r * 0.7f, 6, 1, 1f);
            }
            barrels.Prism(0f, 0f, 0.2f, 0.26f, 0.15f, 0.15f, 10, 1, true, true);
            barrels.Prism(0f, 0f, 0.8f, 0.86f, 0.15f, 0.15f, 10, 1, true, true);
            Attach(spin, barrels, s.name + "_SpinMesh", materials);
        }

        Mesh stubMesh = stub.v.Count > 0 ? SaveMesh(stub.ToMesh(s.name + "_StubMesh")) : null;
        for (int i = 0; i < muzzles.Count; i++)
        {
            Child(pitch.transform, $"{s.name}_Muzzle_{i + 1}", muzzles[i]);
            if (stubMesh == null) continue;
            var st = Child(pitch.transform, $"{s.name}_Rocket_{i + 1}", stubPos[i]);
            st.AddComponent<MeshFilter>().sharedMesh = stubMesh;
            st.AddComponent<MeshRenderer>().sharedMaterials = materials;
        }

        string path = $"{Dir}/{s.name}.prefab";
        PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
    }

    // Real Blender model (Assets/Models/Weapons/<name>.fbx, exported flat: every node is a top-level object so the
    // BlenderModelPostprocessor nested-axis fix does nothing). Nodes <p>_Yaw, <p>_Pitch (origin on the barrel axis),
    // <p>_Muzzle_N, <p>_Rocket_N, <p>_Spin are re-parented into the Yaw > Pitch > children hierarchy the code expects.
    static bool BuildFromFbx(Spec s, Material[] materials)
    {
        var src = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Models/Weapons/{s.name}.fbx");
        if (src == null) return false;
        var inst = (GameObject)Object.Instantiate(src);
        inst.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        Transform yaw = FindNode(inst.transform, s.name + "_Yaw");
        Transform pitch = FindNode(inst.transform, s.name + "_Pitch");
        if (yaw == null || pitch == null) { Object.DestroyImmediate(inst); return false; }
        var rest = new List<Transform>();
        foreach (var t in inst.GetComponentsInChildren<Transform>(true))
            if (t != inst.transform && t != yaw && t != pitch) rest.Add(t);
        var root = new GameObject(s.name);
        yaw.SetParent(root.transform, true);
        pitch.SetParent(yaw, true);
        foreach (var t in rest) t.SetParent(pitch, true);
        var m1 = pitch.Find(s.name + "_Muzzle_1");
        if (m1 != null && m1.position.z - pitch.position.z < 0f)
            Debug.LogWarning($"{s.name}.fbx: muzzle is behind the pitch node (-Z): the FBX axis conversion is flipped, re-export with the muzzles toward Blender -Y.");
        foreach (var r in root.GetComponentsInChildren<Renderer>(true))
        {
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                string n = mats[i] != null ? mats[i].name : "";
                mats[i] = n.Contains("Dark") ? materials[1] : n.Contains("Accent") ? materials[2] : materials[0];
            }
            r.sharedMaterials = mats;
        }
        Object.DestroyImmediate(inst);
        PrefabUtility.SaveAsPrefabAsset(root, $"{Dir}/{s.name}.prefab");
        Object.DestroyImmediate(root);
        return true;
    }

    static Transform FindNode(Transform t, string name)
    {
        if (t.name == name) return t;
        foreach (Transform c in t)
        {
            var f = FindNode(c, name);
            if (f != null) return f;
        }
        return null;
    }

    static void BuildProjectile(Proj p)
    {
        var mb = new MB();
        float h = p.len * 0.5f, noseLen = p.len * 0.25f;
        mb.Prism(0f, 0f, -h, h - noseLen, p.r, p.r, p.sides, 0, true, false);
        mb.Prism(0f, 0f, h - noseLen, h, p.r, 0f, p.sides, 2, false, false);
        mb.Box(new Vector3(0f, 0f, -h + 0.08f * p.len), new Vector3(p.r * 2f + p.fin * 2f, 0.01f, p.len * 0.18f), 1);
        mb.Box(new Vector3(0f, 0f, -h + 0.08f * p.len), new Vector3(0.01f, p.r * 2f + p.fin * 2f, p.len * 0.18f), 1);
        mb.Rotate(0, Quaternion.Euler(-90f, 0f, 0f));      // +Z -> +Y (projectile models fly along local +Y)
        var go = new GameObject(p.name);
        Attach(go, mb, p.name + "_Mesh", new[] { Mat(p.name + "_Body", p.body), Mat("RocketFin", new Color(0.15f, 0.15f, 0.17f)), Mat(p.name + "_Nose", p.nose) });
        PrefabUtility.SaveAsPrefabAsset(go, $"{Dir}/{p.name}.prefab");
        Object.DestroyImmediate(go);
    }
}
