using System.Collections.Generic;
using UnityEngine;

// Street furniture and ground detail of a point of interest (Docs/Design/MAP_POI_DETAILS.md): kerbs, pavements, crosswalks,
// road markings, manholes, parking bays, yard paths, lamp posts, benches, bus stops, bins, sandboxes, rubbish and small wrecks.
// Built once per site at load from the deterministic PoiPlanner plan into ONE mesh (a submesh per material, no colliders),
// so it costs a few draw calls and survives when the buildings are destroyed. Flat parts follow the terrain per vertex.
public static class PoiGroundDetail
{
    const int Walk = 0, Curb = 1, White = 2, Yellow = 3, Dark = 4, Wood = 5, Rust = 6, Grey = 7, Junk = 8, Green = 9, Count = 10;
    const float LiftWalk = 0.14f, LiftCurb = 0.19f, LiftPaint = 0.10f;

    static Material[] mats;

    static Material[] Mats() => mats != null && mats[0] != null ? mats : mats = new[]
    {
        PoiMaterials.Get("Mat_PoiGd_Walk", new Color(0.50f, 0.50f, 0.48f), 0.05f),
        PoiMaterials.Get("Mat_PoiGd_Curb", new Color(0.68f, 0.67f, 0.64f), 0.05f),
        PoiMaterials.Get("Mat_PoiGd_White", new Color(0.82f, 0.82f, 0.78f), 0.05f),
        PoiMaterials.Get("Mat_PoiGd_Yellow", new Color(0.78f, 0.62f, 0.14f), 0.05f),
        PoiMaterials.Get("Mat_PoiGd_Dark", new Color(0.15f, 0.15f, 0.16f), 0.2f),
        PoiMaterials.Get("Mat_PoiGd_Wood", new Color(0.38f, 0.27f, 0.16f), 0.05f),
        PoiMaterials.Get("Mat_PoiGd_Rust", new Color(0.42f, 0.24f, 0.15f), 0.1f),
        PoiMaterials.Get("Mat_PoiGd_Grey", new Color(0.36f, 0.40f, 0.42f), 0.1f),
        PoiMaterials.Get("Mat_PoiGd_Junk", new Color(0.30f, 0.28f, 0.22f), 0.05f),
        PoiMaterials.Get("Mat_PoiGd_Green", new Color(0.22f, 0.34f, 0.22f), 0.1f),
    };

    class Mb
    {
        public readonly List<Vector3> v = new List<Vector3>();
        public readonly List<Vector3> n = new List<Vector3>();
        public readonly List<int>[] t = new List<int>[Count];
        public Mb() { for (int i = 0; i < Count; i++) t[i] = new List<int>(); }

        public void Quad(int m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward)
        {
            Vector3 nn = Vector3.Cross(b - a, c - a);
            if (nn.sqrMagnitude < 1e-10f) nn = Vector3.Cross(c - a, d - a);
            if (Vector3.Dot(nn, outward) < 0f) { var s = b; b = d; d = s; nn = -nn; }
            nn.Normalize();
            int i = v.Count;
            v.Add(a); v.Add(b); v.Add(c); v.Add(d);
            n.Add(nn); n.Add(nn); n.Add(nn); n.Add(nn);
            var l = t[m];
            l.Add(i); l.Add(i + 1); l.Add(i + 2); l.Add(i); l.Add(i + 2); l.Add(i + 3);
        }

        // Axis-aligned-in-yaw box: centre (world), half sizes, yaw degrees, optional pitch/roll.
        public void Box(int m, Vector3 c, Vector3 half, float yaw, float roll = 0f)
        {
            var q = Quaternion.Euler(0f, yaw, roll);
            Vector3 X = q * Vector3.right, Y = q * Vector3.up, Z = q * Vector3.forward;
            F(m, c + X * half.x, X, Y, Z, half.z, half.y);
            F(m, c - X * half.x, -X, Y, Z, half.z, half.y);
            F(m, c + Y * half.y, Y, Z, X, half.x, half.z);
            F(m, c + Z * half.z, Z, Y, X, half.x, half.y);
            F(m, c - Z * half.z, -Z, Y, X, half.x, half.y);
        }

        void F(int m, Vector3 c, Vector3 nrm, Vector3 up, Vector3 right, float hr, float hu)
        {
            Quad(m, c + up * hu - right * hr, c + up * hu + right * hr, c - up * hu + right * hr, c - up * hu - right * hr, nrm);
        }
    }

    // ---- terrain-following helpers ----

    static float Gy(Vector2 w) => PoiSystem.Height(w);
    static Vector3 P(Vector2 w, float lift) => new Vector3(w.x, Gy(w) + lift, w.y);

    // Flat strip between two centreline points, lateral range lat0..lat1 (m, +perp).
    static void Strip(Mb mb, int m, Vector2 a, Vector2 b, float lat0, float lat1, float lift)
    {
        Vector2 d = (b - a);
        float len = d.magnitude;
        if (len < 0.01f) return;
        d /= len;
        Vector2 pr = new Vector2(d.y, -d.x);
        mb.Quad(m, P(a + pr * lat0, lift), P(a + pr * lat1, lift), P(b + pr * lat1, lift), P(b + pr * lat0, lift), Vector3.up);
    }

    // Quad in road frame: along u0..u1 from 'o' direction d, lateral l0..l1.
    static void Patch(Mb mb, int m, Vector2 o, Vector2 d, float u0, float u1, float l0, float l1, float lift)
    {
        Vector2 pr = new Vector2(d.y, -d.x);
        mb.Quad(m, P(o + d * u0 + pr * l0, lift), P(o + d * u0 + pr * l1, lift), P(o + d * u1 + pr * l1, lift), P(o + d * u1 + pr * l0, lift), Vector3.up);
    }

    static void Disc(Mb mb, int m, Vector2 c, float r, float lift)
    {
        for (int i = 0; i < 8; i++)
        {
            float a0 = i * Mathf.PI / 4f, a1 = (i + 1) * Mathf.PI / 4f;
            Vector2 p0 = c + new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * r, p1 = c + new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * r;
            mb.Quad(m, P(c, lift), P(p0, lift), P(p1, lift), P(p1, lift), Vector3.up);
        }
    }

    static void Cube(Mb mb, int m, Vector2 w, float y0, Vector3 size, float yaw, float roll = 0f)
    {
        mb.Box(m, new Vector3(w.x, Gy(w) + y0 + size.y * 0.5f, w.y), size * 0.5f, yaw, roll);
    }

    // ---- plan queries ----

    static bool NearRoad(PoiPlan plan, Vector2 q, int skip, float extra)
    {
        for (int i = 0; i < plan.roads.Count; i++)
        {
            if (i == skip) continue;
            var r = plan.roads[i];
            Vector2 ab = r.b - r.a;
            float t = Mathf.Clamp01(Vector2.Dot(q - r.a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-4f));
            if (Vector2.Distance(q, r.a + ab * t) < r.halfWidth + extra) return true;
        }
        return false;
    }

    static bool InPlaza(PoiPlan plan, Vector2 q, float margin)
    {
        foreach (var pl in plan.plazas)
            if (Mathf.Abs(q.x - pl.center.x) < pl.half.x + margin && Mathf.Abs(q.y - pl.center.y) < pl.half.y + margin) return true;
        return false;
    }

    static Vector2 Closest(PoiPlan plan, Vector2 q, out float hw)
    {
        float best = float.MaxValue; Vector2 bp = q; hw = 3f;
        foreach (var r in plan.roads)
        {
            Vector2 ab = r.b - r.a;
            float t = Mathf.Clamp01(Vector2.Dot(q - r.a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-4f));
            Vector2 c = r.a + ab * t;
            float d = (q - c).sqrMagnitude;
            if (d < best) { best = d; bp = c; hw = r.halfWidth; }
        }
        return bp;
    }

    // ---- build ----

    // Returns the ground-detail object of a site (parented to siteRoot). Does nothing for sites without roads and buildings.
    public static GameObject Build(Transform siteRoot, PoiPlan plan, PoiSite site)
    {
        if (plan.roads.Count == 0 && plan.buildings.Count == 0) return null;
        var rng = new System.Random(site.seed ^ 0x2f6b1d);
        float R() => (float)rng.NextDouble();
        float Rr(float a, float b) => a + (b - a) * R();
        var mb = new Mb();
        // Budget by size: a village gets lamp posts and the odd bench; cities get everything.
        float scale = Mathf.Clamp01(Mathf.Min(plan.half.x, plan.half.y) / 140f);
        int lampBudget = 10 + (int)(110 * scale), benchBudget = 4 + (int)(30 * scale), wreckBudget = 2 + (int)(12 * scale), junkBudget = 8 + (int)(60 * scale);
        int busStops = site.kind == PoiKind.Village ? 0 : 1 + (int)(2 * scale);
        float lampStep = 26f;

        // ---- roads ----
        for (int ri = 0; ri < plan.roads.Count; ri++)
        {
            var r = plan.roads[ri];
            Vector2 wa = plan.World(r.a), wb = plan.World(r.b);
            float L = Vector2.Distance(wa, wb);
            if (L < 6f) continue;
            Vector2 d = (wb - wa) / L;
            Vector2 pr = new Vector2(d.y, -d.x);
            float hw = r.halfWidth;
            bool street = hw >= 3f;
            bool marked = hw >= 3.5f;
            float lampNext = Rr(8f, 18f);
            float manholeNext = Rr(15f, 40f);
            for (float t = 0f; t < L - 0.01f; t += 3f)
            {
                float t1 = Mathf.Min(t + 3f, L);
                Vector2 a = wa + d * t, b = wa + d * t1, mid = (a + b) * 0.5f;
                Vector2 ml = plan.Local(mid);
                bool junction = NearRoad(plan, ml, ri, 4.5f);
                bool plaza = InPlaza(plan, ml, 1.5f);
                if (junction || plaza) continue;
                for (int s = -1; s <= 1; s += 2)
                {
                    Vector2 side = plan.Local(mid + pr * (s * (hw + 1.5f)));
                    bool blocked = plan.InBuilding(side, 1.2f);
                    if (blocked) continue;
                    if (street)
                    {
                        Strip(mb, Curb, a, b, s * hw, s * (hw + 0.3f), LiftCurb);
                        Strip(mb, Walk, a, b, s * (hw + 0.3f), s * (hw + 2.5f), LiftWalk);
                    }
                    else if (s > 0) Strip(mb, Curb, a, b, hw, hw + 0.25f, LiftPaint + 0.02f);
                }
                if (marked && ((int)(t / 3f) % 3) != 2)
                    Patch(mb, hw >= 4.4f ? Yellow : White, a, d, 0f, Vector2.Distance(a, b), -0.08f, 0.08f, LiftPaint);
                // Edge lines on wide roads.
                if (hw >= 4f)
                    for (int s = -1; s <= 1; s += 2) Strip(mb, White, a, b, s * (hw - 0.45f), s * (hw - 0.3f), LiftPaint);

                if (street && t >= lampNext && lampBudget > 0)
                {
                    lampNext = t + lampStep * Rr(0.8f, 1.2f);
                    int s = ((int)(t / lampStep) & 1) == 0 ? 1 : -1;
                    Vector2 lp = mid + pr * (s * (hw + 2.0f));
                    if (!plan.InBuilding(plan.Local(lp), 1.5f)) { Lamp(mb, lp, -s * pr); lampBudget--; }
                }
                if (marked && t >= manholeNext)
                {
                    manholeNext = t + Rr(45f, 80f);
                    Disc(mb, Dark, mid + pr * Rr(-1.4f, 1.4f), 0.45f, LiftPaint + 0.01f);
                }
                // Benches and bins on the pavement.
                if (street && benchBudget > 0 && R() < 0.035f)
                {
                    int s = R() < 0.5f ? 1 : -1;
                    Vector2 bp = mid + pr * (s * (hw + 2.0f));
                    if (!plan.InBuilding(plan.Local(bp), 1.5f)) { Bench(mb, bp, Mathf.Atan2(-pr.x * s, -pr.y * s) * Mathf.Rad2Deg); benchBudget--; }
                }
                else if (street && junkBudget > 0 && R() < 0.03f)
                {
                    Vector2 jp = mid + pr * ((R() < 0.5f ? 1 : -1) * (hw + Rr(0.8f, 2.2f)));
                    Rubbish(mb, jp, R, 2 + (int)(R() * 3)); junkBudget--;
                }
                // Wrecks beside the road.
                if (wreckBudget > 0 && R() < 0.012f)
                {
                    int s = R() < 0.5f ? 1 : -1;
                    Vector2 wp = mid + pr * (s * (hw + Rr(0.4f, 1.6f)));
                    if (!plan.InBuilding(plan.Local(wp), 3f))
                    {
                        float yaw = Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg + Rr(-14f, 14f) + (R() < 0.15f ? 90f : 0f);
                        Wreck(mb, wp, yaw, R, rng.Next(2) == 0 ? Rust : Grey); wreckBudget--;
                    }
                }
            }
            // Crosswalks: near both ends and mid-way on long streets.
            if (street)
            {
                var spots = new List<float> { 9f };
                if (L > 40f) spots.Add(L - 9f);
                if (L > 110f) spots.Add(L * 0.5f);
                foreach (float u in spots)
                {
                    Vector2 c = wa + d * u;
                    Vector2 cl = plan.Local(c);
                    if (NearRoad(plan, cl, ri, 7f) || InPlaza(plan, cl, 3f)) continue;
                    for (int k = -3; k <= 3; k++)
                        Patch(mb, White, c + d * 0f, d, k * 1.0f - 0.25f, k * 1.0f + 0.25f, -(hw - 0.5f), hw - 0.5f, LiftPaint + 0.01f);
                    // stop line
                    Patch(mb, White, c, d, 3.6f, 3.9f, 0f, hw - 0.3f, LiftPaint + 0.01f);
                    Patch(mb, White, c, d, -3.9f, -3.6f, -(hw - 0.3f), 0f, LiftPaint + 0.01f);
                    // bus stop next to a crosswalk of a main street
                    if (busStops > 0 && marked && R() < 0.5f)
                    {
                        int s = R() < 0.5f ? 1 : -1;
                        Vector2 bp = c + d * 8f + pr * (s * (hw + 1.9f));
                        if (!plan.InBuilding(plan.Local(bp), 2f) && !NearRoad(plan, plan.Local(bp), ri, 3f))
                        {
                            BusStop(mb, bp, Mathf.Atan2(-pr.x * s, -pr.y * s) * Mathf.Rad2Deg, Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg);
                            busStops--;
                        }
                    }
                }
            }
        }

        // ---- plazas: parking bays, a few cars ----
        foreach (var pl in plan.plazas)
        {
            if (pl.half.x < 14f) continue;
            for (int row = -1; row <= 1; row += 2)
            {
                float z = pl.center.y + row * (pl.half.y - 2.6f);
                if (pl.half.y < 6f) z = pl.center.y;
                for (float x = pl.center.x - pl.half.x + 2f; x <= pl.center.x + pl.half.x - 2f; x += 2.7f)
                {
                    Vector2 a = plan.World(new Vector2(x, z - 2.4f)), b = plan.World(new Vector2(x, z + 2.4f));
                    Strip(mb, White, a, b, -0.06f, 0.06f, LiftPaint);
                    if (wreckBudget > 0 && R() < 0.05f)
                    {
                        Vector2 cp = plan.World(new Vector2(x + 1.35f, z));
                        Wreck(mb, cp, plan.Yaw + 90f + Rr(-6f, 6f), R, rng.Next(2) == 0 ? Rust : Grey); wreckBudget--;
                    }
                }
                if (pl.half.y < 6f) break;
            }
        }

        // ---- buildings: yard paths, benches, bins, sandboxes ----
        foreach (var bld in plan.buildings)
        {
            bool resi = bld.role == PoiRole.Khrushchevka || bld.role == PoiRole.Block || bld.role == PoiRole.Dormitory;
            bool pub = resi || bld.role == PoiRole.School || bld.role == PoiRole.Shop || bld.role == PoiRole.Canteen || bld.role == PoiRole.Club
                || bld.role == PoiRole.Admin || bld.role == PoiRole.Council || bld.role == PoiRole.CultureHouse || bld.role == PoiRole.Lab || bld.role == PoiRole.MainBlock;
            if (!pub) continue;
            var q = Quaternion.Euler(0f, bld.yaw, 0f);
            Vector3 fo = q * Vector3.forward, ro = q * Vector3.right;
            Vector2 fwd = new Vector2(fo.x, fo.z), rgt = new Vector2(ro.x, ro.z);
            Vector2 door = bld.pos + fwd * (bld.depth * 0.5f + 0.5f);
            Vector2 rr = Closest(plan, door, out float rhw);
            Vector2 dir = rr - door;
            float dist = dir.magnitude;
            bool pathOk = dist > 4f && dist < 55f && plan.roads.Count > 0;
            if (pathOk)
            {
                Vector2 end = door + dir / dist * (dist - rhw - 2.6f);
                float plen = (end - door).magnitude;
                for (float k = 0.5f; k < plen; k += 3f)
                    if (plan.InBuilding(door + dir / dist * k, 0.3f)) { pathOk = false; break; }
                if (pathOk && plen > 1.5f)
                {
                    Vector2 wd = plan.World(door), we = plan.World(end);
                    float seg = 2.5f;
                    Vector2 step = (we - wd).normalized;
                    for (float u = 0f; u < plen; u += seg)
                        Strip(mb, Walk, wd + step * u, wd + step * Mathf.Min(u + seg, plen), -0.8f, 0.8f, LiftWalk - 0.02f);
                    // apron in front of the entrance
                    Vector2 ad = plan.World(door + fwd * 1.5f - rgt * 2f), ae = plan.World(door + fwd * 1.5f + rgt * 2f);
                    Strip(mb, Walk, ad, ae, -1.5f, 1.5f, LiftWalk - 0.02f);
                }
            }
            if (!resi) continue;
            // Benches by the entrance, a bin, sandbox + swing for the family blocks.
            if (benchBudget > 0 && R() < 0.7f)
            {
                Vector2 bp = plan.World(door + fwd * 1.8f + rgt * (R() < 0.5f ? -4.5f : 4.5f));
                if (!plan.InBuilding(plan.Local(bp), 0.5f)) { Bench(mb, bp, plan.WorldYaw(bld.yaw) + 180f); benchBudget--; }
            }
            if (junkBudget > 0 && R() < 0.8f)
            {
                Vector2 jp = plan.World(bld.pos - fwd * (bld.depth * 0.5f + 3.5f) + rgt * Rr(-bld.width * 0.35f, bld.width * 0.35f));
                if (!plan.InBuilding(plan.Local(jp), 0.5f)) { Dumpster(mb, jp, plan.WorldYaw(bld.yaw)); Rubbish(mb, jp + new Vector2(1.8f, 0.8f), R, 3); junkBudget -= 2; }
            }
            if (bld.role == PoiRole.Khrushchevka && R() < 0.5f)
            {
                Vector2 sp = plan.World(bld.pos + fwd * (bld.depth * 0.5f + 8f) + rgt * Rr(-bld.width * 0.3f, bld.width * 0.3f));
                if (!plan.InBuilding(plan.Local(sp), 3f) && !NearRoad(plan, plan.Local(sp), -1, 4f)) Sandbox(mb, sp, plan.WorldYaw(bld.yaw), R() < 0.5f);
            }
        }

        // ---- build the mesh ----
        if (mb.v.Count == 0) return null;
        var mesh = new Mesh { name = "PoiGroundDetail" };
        if (mb.v.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(mb.v);
        mesh.SetNormals(mb.n);
        // Only the used submeshes get a slot, so empty materials cost no draw call.
        var used = new List<int>();
        for (int i = 0; i < Count; i++) if (mb.t[i].Count > 0) used.Add(i);
        mesh.subMeshCount = used.Count;
        var all = Mats();
        var sm = new Material[used.Count];
        for (int k = 0; k < used.Count; k++) { mesh.SetTriangles(mb.t[used[k]], k, false); sm[k] = all[used[k]]; }
        mesh.RecalculateBounds();
        var go = new GameObject("GroundDetail") { layer = 0 };
        go.transform.SetParent(siteRoot, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterials = sm;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        return go;
    }

    // ---- props (all world-space boxes) ----

    static void Lamp(Mb mb, Vector2 w, Vector2 toRoad)
    {
        float yaw = Mathf.Atan2(toRoad.x, toRoad.y) * Mathf.Rad2Deg;
        Cube(mb, Dark, w, -0.05f, new Vector3(0.14f, 5.2f, 0.14f), yaw);
        Vector2 arm = w + toRoad * 0.6f;
        Cube(mb, Dark, arm, 5.0f, new Vector3(0.1f, 0.1f, 1.3f), yaw);
        Cube(mb, White, w + toRoad * 1.2f, 4.88f, new Vector3(0.35f, 0.12f, 0.6f), yaw);
    }

    static void Bench(Mb mb, Vector2 w, float yaw)
    {
        Cube(mb, Wood, w, 0.42f, new Vector3(1.6f, 0.07f, 0.45f), yaw);
        Cube(mb, Wood, w - Dir(yaw) * 0.2f, 0.7f, new Vector3(1.6f, 0.35f, 0.06f), yaw);
        Cube(mb, Dark, w + Side(yaw) * 0.7f, 0f, new Vector3(0.08f, 0.42f, 0.4f), yaw);
        Cube(mb, Dark, w - Side(yaw) * 0.7f, 0f, new Vector3(0.08f, 0.42f, 0.4f), yaw);
    }

    static Vector2 Dir(float yaw) => new Vector2(Mathf.Sin(yaw * Mathf.Deg2Rad), Mathf.Cos(yaw * Mathf.Deg2Rad));
    static Vector2 Side(float yaw) => new Vector2(Mathf.Cos(yaw * Mathf.Deg2Rad), -Mathf.Sin(yaw * Mathf.Deg2Rad));

    // Shelter: two posts, flat roof, back panel and a bench. 'yaw' faces the road; 'along' is the road direction.
    static void BusStop(Mb mb, Vector2 w, float yaw, float along)
    {
        Vector2 sd = Side(yaw);
        Cube(mb, Dark, w + sd * 1.5f, 0f, new Vector3(0.1f, 2.5f, 0.1f), yaw);
        Cube(mb, Dark, w - sd * 1.5f, 0f, new Vector3(0.1f, 2.5f, 0.1f), yaw);
        Cube(mb, Grey, w, 2.5f, new Vector3(3.3f, 0.1f, 1.5f), yaw);
        Cube(mb, Wood, w - Dir(yaw) * 0.65f, 0.5f, new Vector3(3f, 1.9f, 0.05f), yaw);
        Cube(mb, Wood, w - Dir(yaw) * 0.35f, 0.4f, new Vector3(2.6f, 0.07f, 0.4f), yaw);
        Cube(mb, Dark, w + Dir(yaw) * 2.2f + sd * 1.8f, 0f, new Vector3(0.08f, 2.4f, 0.08f), yaw);
        Cube(mb, Yellow, w + Dir(yaw) * 2.2f + sd * 1.8f, 2.4f, new Vector3(0.5f, 0.5f, 0.05f), yaw);
    }

    static void Dumpster(Mb mb, Vector2 w, float yaw)
    {
        Cube(mb, Green, w, 0.1f, new Vector3(1.8f, 1.1f, 1.1f), yaw);
        Cube(mb, Dark, w, 1.2f, new Vector3(1.9f, 0.08f, 1.2f), yaw, 6f);
    }

    static void Rubbish(Mb mb, Vector2 w, System.Func<float> R, int n)
    {
        for (int i = 0; i < n; i++)
        {
            Vector2 p = w + new Vector2((R() - 0.5f) * 2.4f, (R() - 0.5f) * 2.4f);
            float s = 0.25f + R() * 0.45f;
            Cube(mb, R() < 0.5f ? Junk : Dark, p, -0.02f, new Vector3(s, s * (0.3f + R() * 0.6f), s * (0.6f + R() * 0.8f)), R() * 360f, (R() - 0.5f) * 30f);
        }
    }

    static void Sandbox(Mb mb, Vector2 w, float yaw, bool swing)
    {
        Vector2 f = Dir(yaw), sd = Side(yaw);
        Cube(mb, Wood, w + f * 1.2f, 0f, new Vector3(2.6f, 0.25f, 0.1f), yaw);
        Cube(mb, Wood, w - f * 1.2f, 0f, new Vector3(2.6f, 0.25f, 0.1f), yaw);
        Cube(mb, Wood, w + sd * 1.3f, 0f, new Vector3(0.1f, 0.25f, 2.4f), yaw);
        Cube(mb, Wood, w - sd * 1.3f, 0f, new Vector3(0.1f, 0.25f, 2.4f), yaw);
        Cube(mb, Yellow, w, 0f, new Vector3(2.5f, 0.12f, 2.3f), yaw);
        if (!swing) return;
        Vector2 o = w + sd * 5f;
        Cube(mb, Dark, o + f * 1.2f, 0f, new Vector3(0.1f, 2.2f, 0.1f), yaw);
        Cube(mb, Dark, o - f * 1.2f, 0f, new Vector3(0.1f, 2.2f, 0.1f), yaw);
        Cube(mb, Dark, o, 2.1f, new Vector3(0.1f, 0.1f, 2.6f), yaw);
        Cube(mb, Wood, o, 0.6f, new Vector3(0.35f, 0.05f, 0.35f), yaw);
    }

    // Burnt-out car: body, cabin, one wheel off. Not solid (no collider): it is scenery only.
    static void Wreck(Mb mb, Vector2 w, float yaw, System.Func<float> R, int mat)
    {
        float roll = (R() - 0.5f) * 8f;
        Cube(mb, mat, w, 0.25f, new Vector3(1.8f, 0.7f, 4.2f), yaw, roll);
        Vector2 f = Dir(yaw);
        Cube(mb, mat, w - f * 0.2f, 0.95f, new Vector3(1.6f, 0.65f, 2.0f), yaw, roll);
        Cube(mb, Dark, w - f * 0.2f, 1.05f, new Vector3(1.64f, 0.35f, 1.6f), yaw, roll);
        Cube(mb, Dark, w + Side(yaw) * 1.0f + f * 1.3f, 0f, new Vector3(0.25f, 0.6f, 0.6f), yaw);
        Cube(mb, Dark, w - Side(yaw) * 1.0f - f * 1.3f, 0f, new Vector3(0.25f, 0.6f, 0.6f), yaw);
    }
}
