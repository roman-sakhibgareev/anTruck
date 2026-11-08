using System.Collections.Generic;
using UnityEngine;

// Body parts of a giant (Brute / Titan / Horror, Docs/Design/GIANT_BODY_PARTS.md) that fall off as its HP
// drops: PartCount chunks of the body (not the legs, mandibles and antennae, those are the AntLimbRig limbs).
// No Blender split is needed: the full-skeleton model (*_Rig) is cut at runtime. The triangles that
// are not on a limb bone are divided by a kd split of their rest-pose centroids into PartCount compact
// chunks (the tree is built once per model from its biggest mesh and applied to every LOD mesh).
// The chunks go off outermost first. To remove a chunk from the live body the skinned meshes swap
// to a cached copy of the mesh without those triangles; the thrown copy is cut from the CURRENT
// pose (SkinnedMeshRenderer.BakeMesh) and falls as a GibPool piece. The models must be readable
// (AntModelPostprocessor makes the giant rigs so).
[DisallowMultipleComponent]
public class GiantBodyParts : MonoBehaviour
{
    public const int PartCount = 14;   // chunks that can come off
    const int LeafCount = 28;          // small pieces the body is cut into; the inner half never comes off

    // ---------- Shared, per model ----------

    class Partition
    {
        public readonly List<int> axis = new List<int>(), left = new List<int>(), right = new List<int>();
        public readonly List<float> split = new List<float>();
        public int[] rank;
        public int root = -1;

        public int Classify(Vector3 p)
        {
            int i = root;
            while (i >= 0) i = p[axis[i]] < split[i] ? left[i] : right[i];
            return rank[-(i + 1)];
        }
    }

    class MeshInfo
    {
        public Mesh mesh;
        public int[][] tris;       // original triangle indices per submesh
        public int[][] part;       // per triangle of each submesh: chunk rank 0..PartCount-1, -1 = stays (limbs)
        public Mesh[] variants = new Mesh[PartCount + 1];
        public Vector2[] uv;
        public Color[] colors;
        public Vector3[] verts;    // rest-pose positions
        public int[] weld;         // per vertex: id shared by vertices at the same position (seams)
        public CapSet[] chunkCaps = new CapSet[PartCount];
    }

    // The boundary between a solid side and the rest of the mesh: edges (a -> b as wound in the solid
    // triangles) grouped into connected loops. Each loop is closed with a fan to its centroid (flesh cap).
    class CapSet
    {
        public int[] a, b, comp;
        public int comps;
    }

    static readonly Color FleshColor = new Color(0.5f, 0.07f, 0.05f, 1f);
    static readonly Dictionary<Material, Material> fleshMats = new Dictionary<Material, Material>();

    static Material FleshOf(Material src)
    {
        if (src == null) return null;
        if (fleshMats.TryGetValue(src, out var m) && m != null) return m;
        m = new Material(src) { name = src.name + "_flesh" };
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", FleshColor);
        if (m.HasProperty("_Color")) m.SetColor("_Color", FleshColor);
        if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", null);
        if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", null);
        fleshMats[src] = m;
        return m;
    }

    static Material[] WithFlesh(Material[] src)
    {
        var r = new Material[src.Length + 1];
        System.Array.Copy(src, r, src.Length);
        r[src.Length] = FleshOf(src.Length > 0 ? src[0] : null);
        return r;
    }

    static int Find(int[] uf, int x)
    {
        while (uf[x] != x) { uf[x] = uf[uf[x]]; x = uf[x]; }
        return x;
    }

    static long EdgeKey(int x, int y) => x < y ? ((long)x << 32) | (uint)y : ((long)y << 32) | (uint)x;

    static CapSet BuildCapSet(MeshInfo info, System.Func<int, bool> solid)
    {
        var flags = new Dictionary<long, int>();
        int maxW = 0;
        foreach (var w in info.weld) if (w > maxW) maxW = w;
        for (int s = 0; s < info.tris.Length; s++)
        {
            var t = info.tris[s];
            for (int i = 0; i < t.Length / 3; i++)
            {
                int f = solid(info.part[s][i]) ? 1 : 2;
                for (int k = 0; k < 3; k++)
                {
                    int wa = info.weld[t[i * 3 + k]], wb = info.weld[t[i * 3 + (k + 1) % 3]];
                    if (wa == wb) continue;
                    long key = EdgeKey(wa, wb);
                    flags.TryGetValue(key, out int cur);
                    flags[key] = cur | f;
                }
            }
        }
        var ea = new List<int>(); var eb = new List<int>();
        var uf = new int[maxW + 1];
        for (int i = 0; i < uf.Length; i++) uf[i] = i;
        for (int s = 0; s < info.tris.Length; s++)
        {
            var t = info.tris[s];
            for (int i = 0; i < t.Length / 3; i++)
            {
                if (!solid(info.part[s][i])) continue;
                for (int k = 0; k < 3; k++)
                {
                    int a = t[i * 3 + k], b = t[i * 3 + (k + 1) % 3];
                    int wa = info.weld[a], wb = info.weld[b];
                    if (wa == wb || flags[EdgeKey(wa, wb)] != 3) continue;
                    ea.Add(a); eb.Add(b);
                    uf[Find(uf, wa)] = Find(uf, wb);
                }
            }
        }
        var cs = new CapSet { a = ea.ToArray(), b = eb.ToArray(), comp = new int[ea.Count] };
        var roots = new Dictionary<int, int>();
        for (int i = 0; i < cs.a.Length; i++)
        {
            int r = Find(uf, info.weld[cs.a[i]]);
            if (!roots.TryGetValue(r, out int c)) { c = roots.Count; roots[r] = c; }
            cs.comp[i] = c;
        }
        cs.comps = roots.Count;
        return cs;
    }

    // Cap triangles (3 corners each) in the given pose. src = source vertex of each corner (skin weights / uv).
    static void CapGeometry(CapSet cs, Vector3[] verts, out Vector3[] pos, out Vector3[] nor, out int[] src)
    {
        int n = cs.a.Length;
        var cen = new Vector3[cs.comps];
        var cnt = new int[cs.comps];
        for (int i = 0; i < n; i++)
        {
            cen[cs.comp[i]] += verts[cs.a[i]] + verts[cs.b[i]];
            cnt[cs.comp[i]] += 2;
        }
        for (int c = 0; c < cen.Length; c++) cen[c] /= Mathf.Max(1, cnt[c]);
        pos = new Vector3[n * 3]; nor = new Vector3[n * 3]; src = new int[n * 3];
        for (int i = 0; i < n; i++)
        {
            Vector3 v0 = verts[cs.b[i]], v1 = verts[cs.a[i]], v2 = cen[cs.comp[i]];
            Vector3 nn = Vector3.Cross(v1 - v0, v2 - v0);
            nn = nn.sqrMagnitude > 1e-14f ? nn.normalized : Vector3.up;
            pos[i * 3] = v0; pos[i * 3 + 1] = v1; pos[i * 3 + 2] = v2;
            nor[i * 3] = nor[i * 3 + 1] = nor[i * 3 + 2] = nn;
            src[i * 3] = cs.b[i]; src[i * 3 + 1] = cs.a[i]; src[i * 3 + 2] = cs.a[i];
        }
    }

    static readonly Dictionary<Mesh, Partition> partitions = new Dictionary<Mesh, Partition>();
    static readonly Dictionary<Mesh, MeshInfo> infos = new Dictionary<Mesh, MeshInfo>();
    static bool warned;

    class AxisComparer : IComparer<Vector3>
    {
        readonly int axis;
        public AxisComparer(int axis) { this.axis = axis; }
        public int Compare(Vector3 a, Vector3 b) => a[axis].CompareTo(b[axis]);
    }

    // ---------- Per visual ----------

    SkinnedMeshRenderer[] smrs;
    MeshInfo[] meshInfos;
    bool[] throwSet;
    Material[][] origMats, capMats;
    bool initialised, usable;
    int detached;

    public int Detached => detached;

    static bool LimbName(string n) => n.StartsWith("Leg_") || n.StartsWith("Antenna_") || n.StartsWith("Mandible_") || n.StartsWith("Carry_");

    static bool IsLimbBone(Transform t, Transform root)
    {
        for (; t != null && t != root; t = t.parent)
            if (LimbName(t.name)) return true;
        return false;
    }

    bool[] LimbVertices(SkinnedMeshRenderer smr)
    {
        var mesh = smr.sharedMesh;
        var result = new bool[mesh.vertexCount];
        var bones = smr.bones;
        var bw = mesh.boneWeights;
        if (bw.Length != result.Length || bones == null || bones.Length == 0) return result;
        var limbBone = new bool[bones.Length];
        for (int i = 0; i < bones.Length; i++) limbBone[i] = IsLimbBone(bones[i], transform);
        for (int i = 0; i < result.Length; i++)
        {
            int b = bw[i].boneIndex0;
            result[i] = bw[i].weight0 > 0f && b >= 0 && b < limbBone.Length && limbBone[b];
        }
        return result;
    }

    void Init()
    {
        if (initialised) return;
        initialised = true;
        smrs = GetComponentsInChildren<SkinnedMeshRenderer>(true);
        if (smrs.Length == 0) return;
        for (int i = 0; i < smrs.Length; i++)
            if (smrs[i].sharedMesh == null || !smrs[i].sharedMesh.isReadable)
            {
                if (!warned) Debug.LogWarning("GiantBodyParts: " + name + " has a mesh that is not readable (reimport the giant *_Rig models), no body parts.");
                warned = true;
                return;
            }
        // The throw set: LOD0 only (the other LODs only swap their meshes).
        throwSet = new bool[smrs.Length];
        var lodGroup = GetComponent<LODGroup>();
        HashSet<Renderer> lod0 = null;
        if (lodGroup != null)
        {
            var lods = lodGroup.GetLODs();
            if (lods.Length > 0)
            {
                lod0 = new HashSet<Renderer>();
                foreach (var r in lods[0].renderers) if (r != null) lod0.Add(r);
            }
        }
        int primary = 0;
        for (int i = 0; i < smrs.Length; i++)
        {
            throwSet[i] = lod0 == null || lod0.Contains(smrs[i]);
            if (smrs[i].sharedMesh.vertexCount > smrs[primary].sharedMesh.vertexCount) primary = i;
        }
        var key = smrs[primary].sharedMesh;
        if (!partitions.TryGetValue(key, out var partition))
        {
            partition = BuildPartition(smrs[primary]);
            partitions[key] = partition;
        }
        if (partition == null) return;
        meshInfos = new MeshInfo[smrs.Length];
        for (int i = 0; i < smrs.Length; i++)
        {
            var mesh = smrs[i].sharedMesh;
            if (!infos.TryGetValue(mesh, out var info) || info.mesh == null)
            {
                info = MakeInfo(smrs[i], partition);
                infos[mesh] = info;
            }
            meshInfos[i] = info;
        }
        origMats = new Material[smrs.Length][];
        capMats = new Material[smrs.Length][];
        for (int i = 0; i < smrs.Length; i++)
        {
            origMats[i] = smrs[i].sharedMaterials;
            capMats[i] = WithFlesh(origMats[i]);
        }
        usable = true;
    }

    Partition BuildPartition(SkinnedMeshRenderer smr)
    {
        var mesh = smr.sharedMesh;
        var verts = mesh.vertices;
        var limbV = LimbVertices(smr);
        var pts = new List<Vector3>();
        for (int s = 0; s < mesh.subMeshCount; s++)
        {
            var t = mesh.GetTriangles(s);
            for (int i = 0; i + 2 < t.Length; i += 3)
            {
                int limbs = (limbV[t[i]] ? 1 : 0) + (limbV[t[i + 1]] ? 1 : 0) + (limbV[t[i + 2]] ? 1 : 0);
                if (limbs >= 2) continue;
                pts.Add((verts[t[i]] + verts[t[i + 1]] + verts[t[i + 2]]) / 3f);
            }
        }
        if (pts.Count < LeafCount * 4) return null;
        var p = new Partition();
        var arr = pts.ToArray();
        var leafSum = new Vector3[LeafCount];
        var leafCount = new int[LeafCount];
        int leaves = 0;
        p.root = Build(p, arr, 0, arr.Length, LeafCount, leafSum, leafCount, ref leaves);
        Vector3 center = Vector3.zero;
        foreach (var v in arr) center += v;
        center /= arr.Length;
        var cen = new Vector3[LeafCount];
        for (int i = 0; i < leaves; i++) cen[i] = leafSum[i] / Mathf.Max(1, leafCount[i]);
        // Only the outer shell can come off: the PartCount small leaves farthest from the body's
        // axis (or from its centre without Gaster/Head bones). The core stays, so a giant is chipped
        // away piece by piece instead of losing whole sections.
        bool hasAxis = BodyAxis(smr, out Vector3 axis);
        var outer = new float[LeafCount];
        for (int i = 0; i < leaves; i++)
        {
            Vector3 d = cen[i] - center;
            if (hasAxis) d -= axis * Vector3.Dot(d, axis);
            outer[i] = d.sqrMagnitude;
        }
        var byOuter = new List<int>();
        for (int i = 0; i < leaves; i++) byOuter.Add(i);
        byOuter.Sort((x, y) => outer[y].CompareTo(outer[x]));
        if (byOuter.Count > PartCount) byOuter.RemoveRange(PartCount, byOuter.Count - PartCount);
        // Order: rear first (the "ass"), then alternately from the front and the rear, middle last.
        var order = new List<int>(byOuter);
        if (hasAxis)
        {
            var proj = new float[LeafCount];
            for (int i = 0; i < leaves; i++) proj[i] = Vector3.Dot(cen[i], axis);
            order.Sort((x, y) => proj[x].CompareTo(proj[y]));   // rear .. front
            var alt = new List<int>();
            int lo = 0, hi = order.Count - 1;
            bool rear = true;
            while (lo <= hi) { alt.Add(order[rear ? lo++ : hi--]); rear = !rear; }
            order = alt;
        }
        p.rank = new int[LeafCount];
        for (int i = 0; i < LeafCount; i++) p.rank[i] = -1;   // core leaves stay
        for (int r = 0; r < order.Count; r++) p.rank[order[r]] = r;
        return p;
    }

    // Unit vector from the Gaster bone to the Head bone in mesh space (rest pose, from the bind poses).
    static bool BodyAxis(SkinnedMeshRenderer smr, out Vector3 axis)
    {
        axis = Vector3.forward;
        var bones = smr.bones;
        var bind = smr.sharedMesh.bindposes;
        if (bones == null || bind == null || bones.Length != bind.Length) return false;
        int head = -1, gaster = -1;
        for (int i = 0; i < bones.Length; i++)
        {
            if (bones[i] == null) continue;
            if (head < 0 && bones[i].name == "Head") head = i;
            else if (gaster < 0 && bones[i].name == "Gaster") gaster = i;
        }
        if (head < 0 || gaster < 0) return false;
        Vector3 h = bind[head].inverse.GetColumn(3), g = bind[gaster].inverse.GetColumn(3);
        Vector3 d = h - g;
        if (d.sqrMagnitude < 1e-8f) return false;
        axis = d.normalized;
        return true;
    }

    static int Build(Partition p, Vector3[] pts, int lo, int hi, int leavesWanted, Vector3[] leafSum, int[] leafCount, ref int leaves)
    {
        if (leavesWanted <= 1 || hi - lo < 2)
        {
            int id = leaves++;
            for (int i = lo; i < hi; i++) { leafSum[id] += pts[i]; leafCount[id]++; }
            return -(id + 1);
        }
        Vector3 min = pts[lo], max = pts[lo];
        for (int i = lo + 1; i < hi; i++) { min = Vector3.Min(min, pts[i]); max = Vector3.Max(max, pts[i]); }
        Vector3 ext = max - min;
        int axis = ext.x >= ext.y && ext.x >= ext.z ? 0 : ext.y >= ext.z ? 1 : 2;
        System.Array.Sort(pts, lo, hi - lo, new AxisComparer(axis));
        int leftLeaves = leavesWanted / 2;
        int mid = lo + (hi - lo) * leftLeaves / leavesWanted;
        mid = Mathf.Clamp(mid, lo + 1, hi - 1);
        int node = p.axis.Count;
        p.axis.Add(axis);
        p.split.Add((pts[mid - 1][axis] + pts[mid][axis]) * 0.5f);
        p.left.Add(0);
        p.right.Add(0);
        int l = Build(p, pts, lo, mid, leftLeaves, leafSum, leafCount, ref leaves);
        int r = Build(p, pts, mid, hi, leavesWanted - leftLeaves, leafSum, leafCount, ref leaves);
        p.left[node] = l;
        p.right[node] = r;
        return node;
    }

    MeshInfo MakeInfo(SkinnedMeshRenderer smr, Partition partition)
    {
        var mesh = smr.sharedMesh;
        var info = new MeshInfo { mesh = mesh, uv = mesh.uv };
        info.colors = mesh.colors;
        var verts = mesh.vertices;
        info.verts = verts;
        info.weld = new int[verts.Length];
        var weldMap = new Dictionary<Vector3Int, int>();
        for (int i = 0; i < verts.Length; i++)
        {
            var q = new Vector3Int(Mathf.RoundToInt(verts[i].x * 2000f), Mathf.RoundToInt(verts[i].y * 2000f), Mathf.RoundToInt(verts[i].z * 2000f));
            if (!weldMap.TryGetValue(q, out int id)) { id = weldMap.Count; weldMap[q] = id; }
            info.weld[i] = id;
        }
        var limbV = LimbVertices(smr);
        info.tris = new int[mesh.subMeshCount][];
        info.part = new int[mesh.subMeshCount][];
        for (int s = 0; s < mesh.subMeshCount; s++)
        {
            var t = mesh.GetTriangles(s);
            info.tris[s] = t;
            var parts = new int[t.Length / 3];
            for (int i = 0; i < parts.Length; i++)
            {
                int a = t[i * 3], b = t[i * 3 + 1], c = t[i * 3 + 2];
                int limbs = (limbV[a] ? 1 : 0) + (limbV[b] ? 1 : 0) + (limbV[c] ? 1 : 0);
                parts[i] = limbs >= 2 ? -1 : partition.Classify((verts[a] + verts[b] + verts[c]) / 3f);
            }
            info.part[s] = parts;
        }
        info.variants[0] = mesh;
        return info;
    }

    // The mesh without the chunks of rank < k.
    static Mesh Variant(MeshInfo info, int k)
    {
        k = Mathf.Clamp(k, 0, PartCount);
        var v = info.variants[k];
        if (v != null) return v;
        v = Object.Instantiate(info.mesh);
        v.name = info.mesh.name + "_cut" + k;
        int baseSubs = info.tris.Length;
        // Flesh caps over the holes: extra vertices (skin weights of the boundary vertex) and one extra submesh.
        var cs = BuildCapSet(info, p => !(p >= 0 && p < k));
        CapGeometry(cs, info.verts, out var cpos, out var cnor, out var csrc);
        var oldBw = info.mesh.boneWeights;
        int oldN = info.verts.Length;
        var pos = new List<Vector3>(info.verts); pos.AddRange(cpos);
        var nor = new List<Vector3>(info.mesh.normals);
        bool hasN = nor.Count == oldN;
        var uvs = new List<Vector2>(info.uv ?? new Vector2[0]);
        bool hasUv = uvs.Count == oldN;
        var cols = new List<Color>(info.colors ?? new Color[0]);
        bool hasCol = cols.Count == oldN;
        var tans = new List<Vector4>(info.mesh.tangents);
        bool hasTan = tans.Count == oldN;
        bool hasBw = oldBw.Length == oldN;
        var bwl = new List<BoneWeight>(oldBw);
        for (int i = 0; i < cpos.Length; i++)
        {
            if (hasN) nor.Add(cnor[i]);
            if (hasUv) uvs.Add(info.uv[csrc[i]]);
            if (hasCol) cols.Add(FleshColor);
            if (hasTan) tans.Add(new Vector4(1f, 0f, 0f, 1f));
            if (hasBw) bwl.Add(oldBw[csrc[i]]);
        }
        v.SetVertices(pos);
        if (hasN) v.SetNormals(nor);
        if (hasUv) v.SetUVs(0, uvs);
        if (hasCol) v.SetColors(cols);
        if (hasTan) v.SetTangents(tans);
        if (hasBw) v.boneWeights = bwl.ToArray();
        v.subMeshCount = baseSubs + 1;
        var capList = new List<int>(cpos.Length);
        for (int i = 0; i < cpos.Length; i++) capList.Add(oldN + i);
        v.SetTriangles(capList, baseSubs, false);
        var list = new List<int>();
        for (int s = 0; s < info.tris.Length; s++)
        {
            list.Clear();
            var t = info.tris[s];
            var part = info.part[s];
            for (int i = 0; i < part.Length; i++)
            {
                if (part[i] >= 0 && part[i] < k) continue;
                list.Add(t[i * 3]);
                list.Add(t[i * 3 + 1]);
                list.Add(t[i * 3 + 2]);
            }
            v.SetTriangles(list, s, false);
        }
        info.variants[k] = v;
        return v;
    }

    // ---------- Use ----------

    // Detaches chunks until 'count' are gone (at most PartCount). Returns how many came off now.
    public int DetachUpTo(int count, Vector3 hitDir)
    {
        Init();
        if (!usable) return 0;
        count = Mathf.Min(count, PartCount);
        int n = 0;
        while (detached < count)
        {
            ThrowChunk(detached, hitDir);
            detached++;
            n++;
        }
        if (n > 0)
            for (int i = 0; i < smrs.Length; i++)
                if (smrs[i] != null)
                {
                    smrs[i].sharedMesh = Variant(meshInfos[i], detached);
                    smrs[i].sharedMaterials = capMats[i];
                }
        return n;
    }

    // A pooled visual starts whole again.
    public void Restore()
    {
        if (!usable || detached == 0)
        {
            detached = 0;
            return;
        }
        for (int i = 0; i < smrs.Length; i++)
            if (smrs[i] != null)
            {
                smrs[i].sharedMesh = meshInfos[i].mesh;
                smrs[i].sharedMaterials = origMats[i];
            }
        detached = 0;
    }

    void ThrowChunk(int rank, Vector3 hitDir)
    {
        for (int i = 0; i < smrs.Length; i++)
        {
            if (!throwSet[i] || smrs[i] == null) continue;
            var smr = smrs[i];
            var info = meshInfos[i];
            var baked = new Mesh();
            smr.BakeMesh(baked, true);
            var chunk = CutChunk(info, baked, rank, out Vector3 center, out Vector3 size);
            Object.Destroy(baked);
            if (chunk == null) continue;
            var tf = smr.transform;
            Vector3 world = tf.position + tf.rotation * center;
            Vector3 outward = world - transform.position;
            outward.y = 0f;
            Vector3 dir = outward.normalized * 0.7f + (hitDir.sqrMagnitude > 1e-4f ? hitDir.normalized * 0.5f : Vector3.zero) + Vector3.up * 0.6f;
            float mass = Mathf.Clamp(size.x * size.y * size.z * 0.3f, 60f, 800f);
            GibPool.ThrowPiece(chunk, capMats[i], world, tf.rotation, Vector3.one, dir, mass * 4f, mass * 4f, mass, true);
            Object.Destroy(chunk, GibPool.Lifetime + GibPool.ShrinkTime + 2f);
            if (throwSet[i]) Splash(world, dir, size.magnitude);
        }
    }

    static void Splash(Vector3 at, Vector3 dir, float size)
    {
        Blood.Hit(at, dir, 40f, true);
        Blood.Hit(at, Vector3.up, 40f, true);
        ImpactFx.Hit(at, Vector3.up, dir, ImpactFx.Surface.Ground, Mathf.Clamp01(size * 0.1f));
    }

    // The triangles of one chunk, from the current pose (baked), centred on their bounds.
    static Mesh CutChunk(MeshInfo info, Mesh baked, int rank, out Vector3 center, out Vector3 size)
    {
        center = Vector3.zero;
        size = Vector3.one;
        var verts = baked.vertices;
        if (verts.Length != info.mesh.vertexCount) return null;
        var normals = baked.normals;
        var map = new int[verts.Length];
        for (int i = 0; i < map.Length; i++) map[i] = -1;
        var outVerts = new List<Vector3>();
        var outSource = new List<int>();
        var subs = new List<int>[info.tris.Length];
        bool any = false;
        Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
        for (int s = 0; s < info.tris.Length; s++)
        {
            subs[s] = new List<int>();
            var t = info.tris[s];
            var part = info.part[s];
            for (int i = 0; i < part.Length; i++)
            {
                if (part[i] != rank) continue;
                for (int k = 0; k < 3; k++)
                {
                    int v = t[i * 3 + k];
                    if (map[v] < 0)
                    {
                        map[v] = outVerts.Count;
                        outVerts.Add(verts[v]);
                        outSource.Add(v);
                        min = Vector3.Min(min, verts[v]);
                        max = Vector3.Max(max, verts[v]);
                    }
                    subs[s].Add(map[v]);
                }
                any = true;
            }
        }
        if (!any) return null;
        center = (min + max) * 0.5f;
        size = max - min;
        var mesh = new Mesh { name = info.mesh.name + "_chunk" };
        var pos = new Vector3[outVerts.Count];
        var nor = new Vector3[outVerts.Count];
        var uv = new Vector2[outVerts.Count];
        bool hasUv = info.uv != null && info.uv.Length == verts.Length;
        bool hasCol = info.colors != null && info.colors.Length == verts.Length;
        var col = hasCol ? new Color[outVerts.Count] : null;
        for (int i = 0; i < pos.Length; i++)
        {
            int src = outSource[i];
            pos[i] = outVerts[i] - center;
            nor[i] = normals != null && normals.Length == verts.Length ? normals[src] : Vector3.up;
            if (hasUv) uv[i] = info.uv[src];
            if (hasCol) col[i] = info.colors[src];
        }
        // Flesh cap over the cut boundary (own vertices, flat normals), last submesh.
        var cs = info.chunkCaps[rank] ?? (info.chunkCaps[rank] = BuildCapSet(info, p => p == rank));
        CapGeometry(cs, verts, out var cpos, out var cnor, out var csrc);
        int baseN = pos.Length;
        var allPos = new List<Vector3>(pos); var allNor = new List<Vector3>(nor);
        var allUv = new List<Vector2>(uv); var allCol = hasCol ? new List<Color>(col) : null;
        var capTris = new List<int>(cpos.Length);
        for (int i = 0; i < cpos.Length; i++)
        {
            allPos.Add(cpos[i] - center);
            allNor.Add(cnor[i]);
            allUv.Add(hasUv ? info.uv[csrc[i]] : Vector2.zero);
            if (hasCol) allCol.Add(FleshColor);
            capTris.Add(baseN + i);
        }
        mesh.SetVertices(allPos);
        mesh.SetNormals(allNor);
        if (hasUv) mesh.SetUVs(0, allUv);
        if (hasCol) mesh.SetColors(allCol);
        mesh.subMeshCount = subs.Length + 1;
        for (int s = 0; s < subs.Length; s++) mesh.SetTriangles(subs[s], s, false);
        mesh.SetTriangles(capTris, subs.Length, false);
        mesh.RecalculateBounds();
        return mesh;
    }
}
