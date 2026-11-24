using System;
using System.Collections.Generic;
using UnityEngine;

// Weapon targeting, capsule queries, and spatial-grid maintenance.
public partial class AntManager
{
    // ---------- Queries used by weapons ----------

    public Ant FindNearest(Vector3 from, float range) => FindNearest(from, range, null);

    // Nearest ant within 'range' (flat distance) that passes 'filter'.
    public Ant FindNearest(Vector3 from, float range, Func<Ant, bool> filter)
    {
        Ant best = null;
        float bestEdge = range;
        for (int i = 0; i < alive.Count; i++)
        {
            // Giants count to the body edge (their centre can be far off while the body is already in range).
            float edge = Flat(alive[i].position - from).magnitude - (alive[i].role.IsGiant ? alive[i].Radius : 0f);
            if (edge < bestEdge && !alive[i].Hidden && (filter == null || filter(alive[i])))
            {
                bestEdge = edge;
                best = alive[i];
            }
        }
        return best;
    }

    // Ant with the highest (or lowest) current health within 'range' that passes 'filter'; ties go to the nearer one.
    public Ant FindByHealth(Vector3 from, float range, Func<Ant, bool> filter, bool highest)
    {
        Ant best = null;
        float bestSq = 0f;
        float rangeSq = range * range;
        for (int i = 0; i < alive.Count; i++)
        {
            var a = alive[i];
            float sq = Flat(a.position - from).sqrMagnitude;
            float reachR = range + (a.role.IsGiant ? a.Radius : 0f);
            if (sq >= reachR * reachR || a.Hidden || (filter != null && !filter(a))) continue;
            bool better = best == null
                || (highest ? a.health > best.health : a.health < best.health)
                || (a.health == best.health && sq < bestSq);
            if (better) { best = a; bestSq = sq; }
        }
        return best;
    }

    // Visible live ants within 'range' (flat distance) that pass 'filter', nearest first (target switch).
    public void CollectNearest(Vector3 from, float range, Func<Ant, bool> filter, List<Ant> results)
    {
        results.Clear();
        float rangeSq = range * range;
        for (int i = 0; i < alive.Count; i++)
        {
            var a = alive[i];
            float reachR = range + (a.role.IsGiant ? a.Radius : 0f);
            if (a.Hidden || Flat(a.position - from).sqrMagnitude > reachR * reachR || (filter != null && !filter(a))) continue;
            results.Add(a);
        }
        results.Sort((p, q) => Flat(p.position - from).sqrMagnitude.CompareTo(Flat(q.position - from).sqrMagnitude));
    }

    // Ants whose body capsule is within 'radius' of 'center' (splash damage).
    public void QueryRadius(Vector3 center, float radius, List<Ant> results)
    {
        float reach = radius + maxHitReach;
        int x0 = Cell(center.x - reach), x1 = Cell(center.x + reach);
        int z0 = Cell(center.z - reach), z1 = Cell(center.z + reach);
        for (int x = x0; x <= x1; x++)
        for (int z = z0; z <= z1; z++)
        {
            if (!grid.TryGetValue(Key(x, z), out var list)) continue;
            for (int i = 0; i < list.Count; i++)
            {
                Ant o = list[i];
                if (!o.alive) continue;
                o.HitCapsule(out Vector3 a, out Vector3 b, out float r);
                float d = Vector3.Distance(center, ClosestOnSegment(a, b, center));
                if (d <= radius + r) results.Add(o);
            }
        }
    }

    // First ant whose body is touched by a sphere of the given radius moving from 'from' to 'to'.
    public Ant SweepTest(Vector3 from, Vector3 to, float radius)
    {
        float reach = radius + maxHitReach;
        int x0 = Cell(Mathf.Min(from.x, to.x) - reach), x1 = Cell(Mathf.Max(from.x, to.x) + reach);
        int z0 = Cell(Mathf.Min(from.z, to.z) - reach), z1 = Cell(Mathf.Max(from.z, to.z) + reach);

        Ant best = null;
        float bestT = float.MaxValue;
        for (int x = x0; x <= x1; x++)
        for (int z = z0; z <= z1; z++)
        {
            if (!grid.TryGetValue(Key(x, z), out var list)) continue;
            for (int i = 0; i < list.Count; i++)
            {
                Ant o = list[i];
                if (!o.alive) continue;
                o.HitCapsule(out Vector3 a, out Vector3 b, out float r);
                float dist = SegmentDistance(from, to, a, b, out float t);
                if (dist <= radius + r && t < bestT)
                {
                    best = o;
                    bestT = t;
                }
            }
        }
        return best;
    }

    // Closest distance between segments p0-p1 and q0-q1; t = parameter on the first one.
    static float SegmentDistance(Vector3 p0, Vector3 p1, Vector3 q0, Vector3 q1, out float t)
    {
        Vector3 d1 = p1 - p0, d2 = q1 - q0, r = p0 - q0;
        float a = Vector3.Dot(d1, d1), e = Vector3.Dot(d2, d2), f = Vector3.Dot(d2, r);
        float s;
        if (a <= 1e-8f && e <= 1e-8f) { t = 0f; return r.magnitude; }
        if (a <= 1e-8f)
        {
            t = 0f;
            s = Mathf.Clamp01(f / e);
        }
        else
        {
            float c = Vector3.Dot(d1, r);
            if (e <= 1e-8f)
            {
                s = 0f;
                t = Mathf.Clamp01(-c / a);
            }
            else
            {
                float b = Vector3.Dot(d1, d2);
                float denom = a * e - b * b;
                t = denom > 1e-8f ? Mathf.Clamp01((b * f - c * e) / denom) : 0f;
                s = (b * t + f) / e;
                if (s < 0f) { s = 0f; t = Mathf.Clamp01(-c / a); }
                else if (s > 1f) { s = 1f; t = Mathf.Clamp01((b - c) / a); }
            }
        }
        return Vector3.Distance(p0 + d1 * t, q0 + d2 * s);
    }

    static Vector3 ClosestOnSegment(Vector3 a, Vector3 b, Vector3 p)
    {
        Vector3 ab = b - a;
        float len = ab.sqrMagnitude;
        float t = len > 0f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / len) : 0f;
        return a + ab * t;
    }

    // ---------- Spatial grid ----------

    void RebuildGrid()
    {
        for (int i = 0; i < usedCells.Count; i++) grid[usedCells[i]].Clear();
        usedCells.Clear();
        bigAnts.Clear();

        for (int i = 0; i < alive.Count; i++)
        {
            Ant a = alive[i];
            if (a.Hidden) continue;
            if (a.Radius > CellSize) bigAnts.Add(a);
            long key = Key(Cell(a.position.x), Cell(a.position.z));
            if (!grid.TryGetValue(key, out var list))
            {
                list = new List<Ant>(4);
                grid.Add(key, list);
            }
            if (list.Count == 0) usedCells.Add(key);
            list.Add(a);
        }
    }

    static int Cell(float v) => Mathf.FloorToInt(v / CellSize);
    static long Key(int x, int z) => ((long)x << 32) | (uint)z;
}
