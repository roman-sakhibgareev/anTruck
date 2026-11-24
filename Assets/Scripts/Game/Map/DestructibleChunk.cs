using System.Collections.Generic;
using UnityEngine;

// Runtime half: removes destroyed objects from the chunk's render mesh and collider mesh. Meshes are
// copied on the first change (the assets stay untouched) and rebuilt at most once per frame.
// A shoved object (rock, barrel, crate, car) is cut out the same way and re-created as a small physics body.
public class DestructibleChunk : MonoBehaviour
{
    public ChunkDestructibleData data;

    MeshFilter filter;
    MeshRenderer meshRenderer;
    MeshCollider solid;
    Mesh renderMesh, solidMesh;
    int[][] origSub;
    int[] origSolid;
    Vector3[] verts, normals;
    Vector2[] uvs;
    bool[] destroyed;
    float[] hp;
    Material[][] matCache;
    readonly List<long> ranges = new List<long>();
    struct Pending { public int index; public Vector3 velocity; }
    readonly List<Pending> pendingLoose = new List<Pending>();
    bool dirty;

    public int Count => data != null ? data.Count : 0;
    public bool IsAlive(int i) => destroyed == null || !destroyed[i];

    // Kind used for damage/debris. Chunks baked before ConcreteWall existed stored concrete fence sections as Rock
    // (50 mm armour, unbreakable by small arms): a thin, long Rock footprint is read as a concrete wall instead.
    public DestructKind Kind(int i)
    {
        var k = (DestructKind)data.kind[i];
        if (k != DestructKind.Rock || data.halfX == null || data.halfX.Length <= i) return k;
        float thin = Mathf.Min(data.halfX[i], data.halfZ[i]) * 2f, len = Mathf.Max(data.halfX[i], data.halfZ[i]) * 2f;
        return thin < 1.2f && len >= 1.5f ? DestructKind.ConcreteWall : k;
    }

    void OnEnable()
    {
        filter = GetComponent<MeshFilter>();
        meshRenderer = GetComponent<MeshRenderer>();
        solid = GetComponentInChildren<MeshCollider>(true);
        MapDestructibles.Register(this);
    }

    void OnDisable() => MapDestructibles.Unregister(this);

    int[] soft;

    // Records with no collider in the Solid mesh (bushes, open gates, props under MinSolidHeight).
    public int[] Soft
    {
        get
        {
            if (soft != null) return soft;
            var l = new List<int>();
            if (data != null) for (int i = 0; i < data.Count; i++) if (data.solidCount[i] == 0) l.Add(i);
            return soft = l.ToArray();
        }
    }

    // Segment (unit dir, length) against object i's oriented footprint box; t = distance to the entry point.
    public bool RayBox(int i, Vector3 from, Vector3 dir, float length, out float t)
    {
        t = 0f;
        var r = data.posR[i];
        float a = data.yaw[i] * Mathf.Deg2Rad, c = Mathf.Cos(a), s = Mathf.Sin(a);
        float ox = from.x - r.x, oz = from.z - r.z;
        float lx = ox * c - oz * s, lz = ox * s + oz * c, ly = from.y - r.y;
        float dx = dir.x * c - dir.z * s, dz = dir.x * s + dir.z * c;
        float hx = data.halfX[i] + 0.1f, hz = data.halfZ[i] + 0.1f, hy = data.height[i];
        float t0 = 0f, t1 = length;
        if (!Slab(lx, dx, -hx, hx, ref t0, ref t1) || !Slab(lz, dz, -hz, hz, ref t0, ref t1) || !Slab(ly, dir.y, -0.1f, hy, ref t0, ref t1)) return false;
        t = t0;
        return true;
    }

    static bool Slab(float o, float d, float min, float max, ref float t0, ref float t1)
    {
        if (Mathf.Abs(d) < 1e-6f) return o >= min && o <= max;
        float a = (min - o) / d, b = (max - o) / d;
        if (a > b) { float x = a; a = b; b = x; }
        t0 = Mathf.Max(t0, a); t1 = Mathf.Min(t1, b);
        return t0 <= t1;
    }

    public Vector3 Center(int i) { var p = data.posR[i]; return new Vector3(p.x, p.y, p.z); }

    // ---- Ants walk around standing tall objects (trees, houses, rocks ...): a coarse grid of the solid records ----
    const float GridCell = 8f, MinBlockHeight = 1.4f;
    Dictionary<int, List<int>> grid;
    static readonly List<int> noCell = new List<int>();

    static int CellKey(int gx, int gz) => gx * 8192 + gz;

    void BuildGrid()
    {
        grid = new Dictionary<int, List<int>>();
        if (data == null || data.halfX == null || data.halfX.Length < data.Count) return;
        for (int i = 0; i < data.Count; i++)
        {
            if (data.solidCount[i] == 0 || data.height[i] < MinBlockHeight) continue;
            var r = data.posR[i];
            float reach = Mathf.Max(data.halfX[i], data.halfZ[i]) * 1.42f + 1.5f;
            int x0 = Mathf.FloorToInt((r.x - reach) / GridCell), x1 = Mathf.FloorToInt((r.x + reach) / GridCell);
            int z0 = Mathf.FloorToInt((r.z - reach) / GridCell), z1 = Mathf.FloorToInt((r.z + reach) / GridCell);
            for (int gx = x0; gx <= x1; gx++)
                for (int gz = z0; gz <= z1; gz++)
                {
                    int key = CellKey(gx, gz);
                    if (!grid.TryGetValue(key, out var l)) grid[key] = l = new List<int>(4);
                    l.Add(i);
                }
        }
    }

    // Only trees stop an ant (it also slips round the trunk by 'side' metres, the way it was heading); every other solid object
    // (fences, walls, houses, rocks, cars ...) is walked over: 'top' is raised to its upper surface under the ant.
    public bool PushOut(ref Vector3 pos, float radius, ref float top, Vector3 move, float side)
    {
        if (grid == null) BuildGrid();
        if (grid.Count == 0 || !grid.TryGetValue(CellKey(Mathf.FloorToInt(pos.x / GridCell), Mathf.FloorToInt(pos.z / GridCell)), out var cell)) return false;
        bool moved = false;
        for (int k = 0; k < cell.Count; k++)
        {
            int i = cell[k];
            if (destroyed != null && destroyed[i]) continue;
            var r = data.posR[i];
            float a = data.yaw[i] * Mathf.Deg2Rad, c = Mathf.Cos(a), s = Mathf.Sin(a);
            float dx = pos.x - r.x, dz = pos.z - r.z;
            float lx = dx * c - dz * s, lz = dx * s + dz * c;
            if (Kind(i) != DestructKind.Tree)
            {
                if (Mathf.Abs(lx) <= data.halfX[i] + 0.2f && Mathf.Abs(lz) <= data.halfZ[i] + 0.2f && pos.y >= r.y - 1.5f)
                    top = Mathf.Max(top, SurfaceTop(i, lx, lz));
                continue;
            }
            if (pos.y > r.y + data.height[i] || pos.y < r.y - 1.5f) continue;
            float ox = data.halfX[i] + radius - Mathf.Abs(lx), oz = data.halfZ[i] + radius - Mathf.Abs(lz);
            if (ox <= 0f || oz <= 0f) continue;
            float bx = pos.x, bz = pos.z;
            if (ox < oz) lx += lx >= 0f ? ox : -ox; else lz += lz >= 0f ? oz : -oz;
            pos.x = r.x + lx * c + lz * s;
            pos.z = r.z - lx * s + lz * c;
            moved = true;
            if (side > 0f)
            {
                // Head-on into a trunk the push alone pins the ant: slide it along the trunk, the way it was already heading.
                float nx = pos.x - bx, nz = pos.z - bz, nl = Mathf.Sqrt(nx * nx + nz * nz);
                if (nl > 1e-4f)
                {
                    nx /= nl; nz /= nl;
                    float tx = -nz, tz = nx;
                    float along = tx * move.x + tz * move.z;
                    if (Mathf.Abs(along) < 1e-3f) along = (i & 1) == 0 ? 1f : -1f;
                    float sg = along >= 0f ? side : -side;
                    pos.x += tx * sg; pos.z += tz * sg;
                }
            }
        }
        return moved;
    }

    // ---- Walkable surface: an ant stands on the object's real top (roof slope, car cabin, rock), not on its bounding box ----
    // A coarse height grid per object, rasterised once from its render triangles when the first ant steps on it. Cells are in the
    // object's own axes (same lx/lz as the footprint box); a cell no triangle covers stays -infinity (the ant drops off there).
    class HeightGrid { public int nx, nz; public float cell, hx, hz; public float[] h; }
    Dictionary<int, HeightGrid> heightGrids;
    Vector3[] heightVerts;      // chunk mesh vertices in world space
    int[][] heightSub;          // original (uncut) triangle lists per submesh
    const int MaxGridCells = 32;

    float SurfaceTop(int i, float lx, float lz)
    {
        var r = data.posR[i];
        float box = r.y + data.height[i];
        if (heightGrids == null) heightGrids = new Dictionary<int, HeightGrid>();
        if (!heightGrids.TryGetValue(i, out var g)) heightGrids[i] = g = BuildHeightGrid(i);
        if (g == null) return box;   // no readable triangles: the old flat top
        int gx = Mathf.Clamp(Mathf.FloorToInt((lx + g.hx) / g.cell), 0, g.nx - 1);
        int gz = Mathf.Clamp(Mathf.FloorToInt((lz + g.hz) / g.cell), 0, g.nz - 1);
        return Mathf.Min(g.h[gz * g.nx + gx], box);
    }

    HeightGrid BuildHeightGrid(int i)
    {
        if (filter == null || data.segStart == null || data.segStart[i + 1] <= data.segStart[i]) return null;
        var mesh = filter.sharedMesh;
        if (mesh == null || !mesh.isReadable) return null;
        if (heightVerts == null)
        {
            var local = mesh.vertices;
            heightVerts = new Vector3[local.Length];
            var tf = filter.transform;
            for (int v = 0; v < local.Length; v++) heightVerts[v] = tf.TransformPoint(local[v]);
        }
        if (heightSub == null)
        {
            if (origSub != null) heightSub = origSub;   // the cut copy keeps the original lists
            else
            {
                heightSub = new int[mesh.subMeshCount][];
                for (int si = 0; si < heightSub.Length; si++) heightSub[si] = mesh.GetTriangles(si);
            }
        }
        var r = data.posR[i];
        float hx = data.halfX[i] + 0.2f, hz = data.halfZ[i] + 0.2f;
        float cell = Mathf.Max(0.3f, 2f * Mathf.Max(hx, hz) / MaxGridCells);
        var grid = new HeightGrid { hx = hx, hz = hz, cell = cell, nx = Mathf.Max(1, Mathf.CeilToInt(2f * hx / cell)), nz = Mathf.Max(1, Mathf.CeilToInt(2f * hz / cell)) };
        grid.h = new float[grid.nx * grid.nz];
        for (int k = 0; k < grid.h.Length; k++) grid.h[k] = float.NegativeInfinity;

        float a = data.yaw[i] * Mathf.Deg2Rad, c = Mathf.Cos(a), s = Mathf.Sin(a);
        bool any = false;
        for (int sg = data.segStart[i]; sg < data.segStart[i + 1]; sg++)
        {
            int sub = data.segSub[sg];
            if (sub >= heightSub.Length) continue;
            var tris = heightSub[sub];
            int end = Mathf.Min(tris.Length, data.segFrom[sg] + data.segCount[sg]);
            for (int t = data.segFrom[sg]; t + 2 < end; t += 3)
            {
                if ((uint)tris[t] >= (uint)heightVerts.Length || (uint)tris[t + 1] >= (uint)heightVerts.Length
                    || (uint)tris[t + 2] >= (uint)heightVerts.Length) return null;
                Vector3 p0 = heightVerts[tris[t]], p1 = heightVerts[tris[t + 1]], p2 = heightVerts[tris[t + 2]];
                if (RasterTri(grid, r, c, s, p0, p1, p2)) any = true;
            }
        }
        return any ? grid : null;
    }

    // Writes the max height of one triangle into the cells it covers (and the cells of its corners, for slivers smaller than a cell).
    static bool RasterTri(HeightGrid g, Vector4 r, float c, float s, Vector3 p0, Vector3 p1, Vector3 p2)
    {
        Vector2 a = Loc(r, c, s, p0), b = Loc(r, c, s, p1), d = Loc(r, c, s, p2);
        bool wrote = false;
        wrote |= Put(g, a.x, a.y, p0.y); wrote |= Put(g, b.x, b.y, p1.y); wrote |= Put(g, d.x, d.y, p2.y);
        float minX = Mathf.Min(a.x, Mathf.Min(b.x, d.x)), maxX = Mathf.Max(a.x, Mathf.Max(b.x, d.x));
        float minZ = Mathf.Min(a.y, Mathf.Min(b.y, d.y)), maxZ = Mathf.Max(a.y, Mathf.Max(b.y, d.y));
        int x0 = Mathf.Max(0, Mathf.FloorToInt((minX + g.hx) / g.cell)), x1 = Mathf.Min(g.nx - 1, Mathf.FloorToInt((maxX + g.hx) / g.cell));
        int z0 = Mathf.Max(0, Mathf.FloorToInt((minZ + g.hz) / g.cell)), z1 = Mathf.Min(g.nz - 1, Mathf.FloorToInt((maxZ + g.hz) / g.cell));
        float den = (b.y - d.y) * (a.x - d.x) + (d.x - b.x) * (a.y - d.y);
        if (Mathf.Abs(den) < 1e-8f) return wrote;   // vertical wall seen from above
        for (int gz = z0; gz <= z1; gz++)
            for (int gx = x0; gx <= x1; gx++)
            {
                float px = -g.hx + (gx + 0.5f) * g.cell, pz = -g.hz + (gz + 0.5f) * g.cell;
                float w0 = ((b.y - d.y) * (px - d.x) + (d.x - b.x) * (pz - d.y)) / den;
                float w1 = ((d.y - a.y) * (px - d.x) + (a.x - d.x) * (pz - d.y)) / den;
                float w2 = 1f - w0 - w1;
                if (w0 < 0f || w1 < 0f || w2 < 0f) continue;
                float y = w0 * p0.y + w1 * p1.y + w2 * p2.y;
                int idx = gz * g.nx + gx;
                if (y > g.h[idx]) g.h[idx] = y;
                wrote = true;
            }
        return wrote;
    }

    static Vector2 Loc(Vector4 r, float c, float s, Vector3 p)
    {
        float dx = p.x - r.x, dz = p.z - r.z;
        return new Vector2(dx * c - dz * s, dx * s + dz * c);
    }

    static bool Put(HeightGrid g, float lx, float lz, float y)
    {
        int gx = Mathf.FloorToInt((lx + g.hx) / g.cell), gz = Mathf.FloorToInt((lz + g.hz) / g.cell);
        if (gx < 0 || gz < 0 || gx >= g.nx || gz >= g.nz) return false;
        int idx = gz * g.nx + gx;
        if (y > g.h[idx]) g.h[idx] = y;
        return true;
    }

    // Distance of a world point from object i's footprint box (negative = inside); infinity when far above / below it.
    public float GapTo(int i, Vector3 p, float reachY)
    {
        var r = data.posR[i];
        if (p.y > r.y + data.height[i] + reachY || p.y < r.y - reachY) return float.PositiveInfinity;
        float dx = p.x - r.x, dz = p.z - r.z;
        if (data.halfX == null || data.halfX.Length == 0) return Mathf.Sqrt(dx * dx + dz * dz) - r.w;
        float a = data.yaw[i] * Mathf.Deg2Rad, c = Mathf.Cos(a), s = Mathf.Sin(a);
        float lx = dx * c - dz * s, lz = dx * s + dz * c;      // into the object's own axes
        float ex = Mathf.Abs(lx) - data.halfX[i], ez = Mathf.Abs(lz) - data.halfZ[i];
        if (ex > 0f && ez > 0f) return Mathf.Sqrt(ex * ex + ez * ez);
        return Mathf.Max(ex, ez);
    }

    // Applies damage; returns true when the object broke (and was removed).
    public bool Hurt(int i, float damage, Vector3 dir)
    {
        if (!IsAlive(i)) return false;
        if (hp == null) { hp = new float[data.Count]; for (int k = 0; k < hp.Length; k++) hp[k] = -1f; }
        if (hp[i] < 0f) hp[i] = MapDestructibles.Params(Kind(i)).hp;
        hp[i] -= damage;
        if (hp[i] > 0f) return false;
        Break(i, dir);
        return true;
    }

    public void Break(int i, Vector3 dir)
    {
        if (!IsAlive(i)) return;
        MarkGone(i);
        MapDestructibles.NoteBroken(data.cx, data.cz, i);
        TruckSupaCards.CollectScrap(Center(i), Kind(i));
        SpawnDebris(i, dir);
        SpawnRuin(i);
    }

    // Houses and sheds leave a ruin (rubble, burnt beams, wall stubs) where they stood; it persists (and is
    // rebuilt from the saved destroyed list after a load).
    void SpawnRuin(int i)
    {
        var kp = MapDestructibles.Params(Kind(i));
        if (kp.ruin <= 0f || !MapDestructibles.ClaimRuin(data.cx, data.cz, i)) return;
        var use = OwnMaterials(i, 3);
        if (use.Length == 0) return;
        var r = data.posR[i];
        MapDestructibles.RegisterRuin(RuinBuilder.Build(new Vector3(r.x, r.y, r.z), data.halfX[i], data.halfZ[i], data.yaw[i], data.height[i], kp.ruin, use));
    }

    // Save restore: marks the listed objects destroyed without debris (ruins are rebuilt).
    internal void ApplyDestroyed(List<int> indices)
    {
        foreach (int i in indices)
        {
            if (i < 0 || i >= Count || !IsAlive(i)) continue;
            MarkGone(i);
            SpawnRuin(i);
        }
    }

    // New game: every object back, meshes and colliders restored from the originals.
    internal void Revive()
    {
        pendingLoose.Clear();
        hp = null;
        if (destroyed == null) return;
        destroyed = null;
        if (renderMesh != null && origSub != null)
            for (int s = 0; s < origSub.Length; s++) renderMesh.SetTriangles(origSub[s], s, false);
        if (solid != null && solidMesh != null && origSolid != null)
        {
            solidMesh.SetTriangles(origSolid, 0, false);
            solid.sharedMesh = null;
            solid.sharedMesh = solidMesh;
        }
        dirty = false;
    }

    void MarkGone(int i)
    {
        if (destroyed == null) destroyed = new bool[data.Count];
        destroyed[i] = true;
        if (!dirty) { dirty = true; MapDestructibles.MarkDirty(this); }
    }

    // Mass of the object as a loose body: footprint box x height x density (half full).
    public float LooseMass(int i)
    {
        float vol = 4f * Mathf.Max(0.1f, data.halfX[i]) * Mathf.Max(0.1f, data.halfZ[i]) * data.height[i] * 0.5f;
        return Mathf.Clamp(vol * MapDestructibles.Params(Kind(i)).density, 30f, 6000f);
    }

    // Cuts the object out of the chunk and re-creates it as a pushable physics body (built in Rebuild).
    public void Detach(int i, Vector3 velocity, Vector3 dir)
    {
        if (!IsAlive(i)) return;
        MarkGone(i);
        pendingLoose.Add(new Pending { index = i, velocity = velocity });
        var kp = MapDestructibles.Params(Kind(i));
        var r = data.posR[i];
        ImpactFx.Hit(new Vector3(r.x, r.y + data.height[i] * 0.3f, r.z), Vector3.up, dir, kp.metal ? ImpactFx.Surface.Metal : ImpactFx.Surface.Wall, kp.fxStrength * 0.5f);
    }

    void SpawnDebris(int i, Vector3 dir)
    {
        var kind = Kind(i);
        var kp = MapDestructibles.Params(kind);
        var r = data.posR[i];
        float h = data.height[i];
        Vector3 center = new Vector3(r.x, r.y + h * 0.5f, r.z);
        if (dir.sqrMagnitude < 1e-4f) dir = Random.insideUnitSphere;
        dir.y = Mathf.Max(dir.y, 0.2f);
        var surface = kp.metal ? ImpactFx.Surface.Metal : ImpactFx.Surface.Wall;
        float spreadX = data.halfX != null && data.halfX.Length > 0 ? data.halfX[i] : r.w, spreadZ = data.halfX != null && data.halfX.Length > 0 ? data.halfZ[i] : r.w;
        float a = (data.yaw != null && data.yaw.Length > 0 ? data.yaw[i] : 0f) * Mathf.Deg2Rad, ca = Mathf.Cos(a), sa = Mathf.Sin(a);
        for (int b = 0; b < kp.bursts; b++)
        {
            float ox = Random.Range(-1f, 1f) * spreadX * 0.8f, oz = Random.Range(-1f, 1f) * spreadZ * 0.8f;
            Vector3 at = new Vector3(r.x + ox * ca + oz * sa, r.y + Random.Range(0.2f, 0.9f) * h, r.z - ox * sa + oz * ca);
            ImpactFx.Hit(kp.bursts > 1 ? at : center, Vector3.up, dir, surface, kp.fxStrength);
        }
        Sfx.Play(Sfx.Id.Hit, center, Mathf.Clamp(0.6f + h * 0.05f, 0.6f, 1f), Mathf.Clamp(0.8f - h * 0.04f, 0.4f, 0.8f));
        if (!MapDestructibles.DebrisBudget(center, DebrisSystem.PieceCount(kind)))
        {
            MapDestructibles.FarDust(kind, center, Mathf.Max(spreadX, spreadZ), h);   // far away: a dust cloud instead of pieces
            return;
        }
        var own = OwnMaterials(i, 3);
        var template = own.Length > 0 ? own[0] : meshRenderer.sharedMaterial;
        DebrisSystem.Burst(kind, new Vector3(r.x, r.y, r.z), spreadX, spreadZ, data.yaw != null && data.yaw.Length > 0 ? data.yaw[i] : 0f, h, dir, own, template);
    }

    // The object's most-used materials (by triangle count), at most 'max'.
    Material[] OwnMaterials(int i, int max)
    {
        var mats = meshRenderer.sharedMaterials;
        var tris = new Dictionary<int, int>();
        for (int g = data.segStart[i]; g < data.segStart[i + 1]; g++)
        {
            tris.TryGetValue(data.segSub[g], out int n);
            tris[data.segSub[g]] = n + data.segCount[g];
        }
        var order = new List<KeyValuePair<int, int>>(tris);
        order.Sort((x, y) => y.Value.CompareTo(x.Value));
        var use = new List<Material>();
        for (int k = 0; k < order.Count && use.Count < max; k++) if (order[k].Key < mats.Length) use.Add(mats[order[k].Key]);
        return use.ToArray();
    }

    void EnsureRender()
    {
        if (renderMesh != null) return;
        renderMesh = Instantiate(filter.sharedMesh);
        filter.sharedMesh = renderMesh;
        origSub = new int[renderMesh.subMeshCount][];
        for (int s = 0; s < origSub.Length; s++) origSub[s] = renderMesh.GetTriangles(s);
    }

    // Called by MapDestructibles once per frame for dirty chunks.
    internal void Rebuild()
    {
        dirty = false;
        if (filter == null || data == null || destroyed == null) return;

        EnsureRender();
        for (int s = 0; s < origSub.Length; s++)
        {
            CollectRanges(s, false);
            if (ranges.Count == 0) continue;
            renderMesh.SetTriangles(Without(origSub[s]), s, false);
        }

        if (solid != null && solid.sharedMesh != null)
        {
            if (solidMesh == null)
            {
                solidMesh = Instantiate(solid.sharedMesh);
                origSolid = solidMesh.GetTriangles(0);
            }
            CollectRanges(0, true);
            int[] kept = Without(origSolid);
            solidMesh.SetTriangles(kept, 0, false);
            solid.sharedMesh = null;
            if (kept.Length > 0) solid.sharedMesh = solidMesh;
        }

        // The old collider is gone now: the loose bodies may appear without being pushed out of it.
        foreach (var p in pendingLoose) SpawnLoose(p.index, p.velocity);
        pendingLoose.Clear();
    }

    // Destroyed index ranges of one submesh (or of the Solid mesh), sorted by start.
    void CollectRanges(int sub, bool forSolid)
    {
        ranges.Clear();
        for (int i = 0; i < data.Count; i++)
        {
            if (!destroyed[i]) continue;
            if (forSolid)
            {
                if (data.solidCount[i] > 0) ranges.Add(((long)data.solidFrom[i] << 32) | (uint)data.solidCount[i]);
                continue;
            }
            for (int g = data.segStart[i]; g < data.segStart[i + 1]; g++)
                if (data.segSub[g] == sub) ranges.Add(((long)data.segFrom[g] << 32) | (uint)data.segCount[g]);
        }
        ranges.Sort();
    }

    int[] Without(int[] orig)
    {
        int removed = 0;
        foreach (long r in ranges) removed += (int)(r & 0xffffffffL);
        var res = new int[Mathf.Max(0, orig.Length - removed)];
        int src = 0, dst = 0;
        foreach (long r in ranges)
        {
            int from = (int)(r >> 32), count = (int)(r & 0xffffffffL);
            int n = Mathf.Min(from, orig.Length) - src;
            if (n > 0) { System.Array.Copy(orig, src, res, dst, n); dst += n; }
            src = Mathf.Max(src, from + count);
        }
        if (src < orig.Length) System.Array.Copy(orig, src, res, dst, orig.Length - src);
        return res;
    }

    // Builds the shoved object: its own triangles (in the object's frame), an oriented box collider, a rigidbody.
    void SpawnLoose(int i, Vector3 velocity)
    {
        if (verts == null) { verts = renderMesh.vertices; normals = renderMesh.normals; uvs = renderMesh.uv; }
        var r = data.posR[i];
        Vector3 pivot = new Vector3(r.x, r.y, r.z);
        Quaternion rot = Quaternion.Euler(0f, data.yaw[i], 0f), inv = Quaternion.Inverse(rot);

        var remap = new Dictionary<int, int>();
        var lv = new List<Vector3>(); var ln = new List<Vector3>(); var lu = new List<Vector2>();
        var groups = new List<List<int>>(); var groupSub = new List<int>();
        for (int g = data.segStart[i]; g < data.segStart[i + 1]; g++)
        {
            int sub = data.segSub[g];
            int gi = groupSub.IndexOf(sub);
            if (gi < 0) { gi = groupSub.Count; groupSub.Add(sub); groups.Add(new List<int>()); }
            int[] src = origSub[sub];
            for (int t = data.segFrom[g]; t < data.segFrom[g] + data.segCount[g]; t++)
            {
                int v = src[t];
                if (!remap.TryGetValue(v, out int nv))
                {
                    nv = lv.Count; remap[v] = nv;
                    lv.Add(inv * (verts[v] - pivot)); ln.Add(inv * normals[v]); lu.Add(uvs.Length > v ? uvs[v] : Vector2.zero);
                }
                groups[gi].Add(nv);
            }
        }
        if (lv.Count == 0) return;

        var mesh = new Mesh { name = "LooseProp" };
        mesh.SetVertices(lv); mesh.SetNormals(ln); mesh.SetUVs(0, lu);
        mesh.subMeshCount = groups.Count;
        var sharedMats = meshRenderer.sharedMaterials;
        var mats = new Material[groups.Count];
        for (int g = 0; g < groups.Count; g++) { mesh.SetTriangles(groups[g], g, false); mats[g] = sharedMats[groupSub[g]]; }
        mesh.RecalculateBounds();

        var go = new GameObject("LooseProp");
        go.transform.SetPositionAndRotation(pivot, rot);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterials = mats;
        var box = go.AddComponent<BoxCollider>();
        box.center = mesh.bounds.center;
        box.size = new Vector3(Mathf.Max(0.2f, mesh.bounds.size.x * 0.92f), Mathf.Max(0.2f, mesh.bounds.size.y * 0.92f), Mathf.Max(0.2f, mesh.bounds.size.z * 0.92f));
        var rb = go.AddComponent<Rigidbody>();
        rb.mass = LooseMass(i);
        rb.linearDamping = 0.2f; rb.angularDamping = 0.6f;
        rb.maxDepenetrationVelocity = 2f;
        rb.linearVelocity = velocity;
        go.AddComponent<LooseProp>().mesh = mesh;
        MapDestructibles.RegisterLoose(go);
    }

    void OnDestroy()
    {
        if (renderMesh != null) Destroy(renderMesh);
        if (solidMesh != null) Destroy(solidMesh);
    }
}
