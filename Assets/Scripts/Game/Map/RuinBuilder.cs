using System.Collections.Generic;
using UnityEngine;

// Procedural ruin for a broken house or shed (DEBRIS_AND_RUINS.md): a foundation slab, a heap of rubble chunks and
// planks, burnt beams leaning on it and low wall stubs with jagged tops. ONE combined low-poly mesh, no colliders
// (the truck drives over a ruin; solid stubs only caused cheap ram damage and stuck trucks). The shape is seeded by
// the position, so a ruin restored from a save looks the same as the one that was destroyed.
public static class RuinBuilder
{
    public static GameObject Build(Vector3 pos, float halfX, float halfZ, float yaw, float height, float size, Material[] own, bool burnt = true)
    {
        var rng = new System.Random(Mathf.RoundToInt(pos.x * 31.7f) * 73856093 ^ Mathf.RoundToInt(pos.z * 17.3f) * 19349663);
        var rot = Quaternion.Euler(0f, yaw, 0f);
        var v = new List<Vector3>(); var n = new List<Vector3>();
        int ownCount = own.Length;
        var mats = new Material[ownCount + 2];
        for (int k = 0; k < ownCount; k++) mats[k] = own[k];
        mats[ownCount] = DebrisSystem.ColorMat(own[0], DebrisSystem.Mat.Charcoal);
        mats[ownCount + 1] = DebrisSystem.ColorMat(own[0], size >= 0.8f ? DebrisSystem.Mat.Brick : DebrisSystem.Mat.Wood);
        int charcoal = ownCount, rubble = ownCount + 1;
        var sub = new List<int>[mats.Length];
        for (int k = 0; k < sub.Length; k++) sub[k] = new List<int>();

        // Foundation slab, a hand above the ground.
        AddBox(v, n, sub[0], pos + rot * new Vector3(0f, 0.05f, 0f), rot, new Vector3(halfX * 2f, 0.1f, halfZ * 2f));

        // Rubble heap: irregular chunks, taller towards the middle.
        int pieces = Mathf.Clamp(Mathf.RoundToInt(halfX * halfZ * 1.0f * size), 10, 34);
        float maxH = Mathf.Min(height * 0.3f, 1.3f) * Mathf.Max(0.6f, size);
        for (int p = 0; p < pieces; p++)
        {
            float fx = F(rng, -1f, 1f), fz = F(rng, -1f, 1f);
            float centre = 1f - Mathf.Max(Mathf.Abs(fx), Mathf.Abs(fz));
            Vector3 local = new Vector3(fx * halfX * 0.9f, 0.12f + (float)rng.NextDouble() * maxH * centre, fz * halfZ * 0.9f);
            var q = rot * Quaternion.Euler(F(rng, -25f, 25f), F(rng, 0f, 360f), F(rng, -25f, 25f));
            if (rng.NextDouble() < 0.3)
                AddBox(v, n, sub[rng.Next(0, ownCount)], pos + rot * local, q, new Vector3(F(rng, 0.8f, 2.0f), F(rng, 0.07f, 0.14f), F(rng, 0.12f, 0.22f)));   // plank
            else
            {
                float s = F(rng, 0.4f, 1.0f);
                AddChunk(v, n, sub[rng.NextDouble() < 0.7 ? rubble : rng.Next(0, ownCount)], pos + rot * local, q, new Vector3(s, s * F(rng, 0.5f, 0.9f), s * F(rng, 0.7f, 1.1f)), rng);
            }
        }

        // Burnt beams: dark rafters leaning on the heap.
        int beams = burnt ? Mathf.Clamp(Mathf.RoundToInt(2f + size * 3f), 2, 6) : 0;
        for (int b = 0; b < beams; b++)
        {
            float len = F(rng, 1.4f, Mathf.Min(3.6f, Mathf.Max(halfX, halfZ) * 1.6f + 1f));
            Vector3 local = new Vector3(F(rng, -0.7f, 0.7f) * halfX, 0.25f + (float)rng.NextDouble() * maxH * 0.5f, F(rng, -0.7f, 0.7f) * halfZ);
            var q = rot * Quaternion.Euler(F(rng, 8f, 32f) * (rng.Next(0, 2) * 2 - 1), F(rng, 0f, 360f), F(rng, -10f, 10f));
            AddBox(v, n, sub[charcoal], pos + rot * local, q * Quaternion.Euler(0f, 90f, 0f), new Vector3(0.14f, 0.16f, len));
        }

        // Wall stubs along the edges with stepped, broken tops.
        int stubs = Mathf.Clamp(Mathf.RoundToInt(2f + size * 2f), 2, 4);
        for (int s = 0; s < stubs; s++)
        {
            bool alongX = s % 2 == 0;
            float side = (s / 2 == 0) ? 1f : -1f;
            float len = Mathf.Min(alongX ? halfX : halfZ, 3.5f) * F(rng, 0.5f, 1.2f);
            float hgt = F(rng, 0.5f, 1.1f);
            Vector3 local = alongX ? new Vector3(F(rng, -0.6f, 0.6f) * halfX, hgt * 0.5f, side * (halfZ - 0.1f))
                                   : new Vector3(side * (halfX - 0.1f), hgt * 0.5f, F(rng, -0.6f, 0.6f) * halfZ);
            Vector3 sz = alongX ? new Vector3(len * 2f, hgt, 0.25f) : new Vector3(0.25f, hgt, len * 2f);
            AddBox(v, n, sub[0], pos + rot * local, rot, sz);
            // Jagged top: 2-3 short columns of different heights.
            int steps = rng.Next(2, 4);
            for (int j = 0; j < steps; j++)
            {
                float t = (j + 0.5f) / steps - 0.5f, w = len * 2f / steps * F(rng, 0.5f, 0.9f), up = F(rng, 0.15f, 0.55f);
                Vector3 off = alongX ? new Vector3(t * len * 2f, hgt * 0.5f + up * 0.5f, 0f) : new Vector3(0f, hgt * 0.5f + up * 0.5f, t * len * 2f);
                Vector3 csz = alongX ? new Vector3(w, up, 0.23f) : new Vector3(0.23f, up, w);
                AddBox(v, n, sub[0], pos + rot * (local + off), rot, csz);
            }
        }

        var go = new GameObject("Ruin");
        var mesh = new Mesh { name = "Ruin" };
        if (v.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(v); mesh.SetNormals(n);
        mesh.subMeshCount = mats.Length;
        for (int k = 0; k < mats.Length; k++) mesh.SetTriangles(sub[k], k, false);
        mesh.RecalculateBounds();
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterials = mats;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        go.AddComponent<LooseProp>().mesh = mesh;
        return go;
    }

    static float F(System.Random r, float a, float b) => a + (float)r.NextDouble() * (b - a);

    // Flat-shaded box (24 vertices) with the given centre, rotation and full size.
    static void AddBox(List<Vector3> v, List<Vector3> n, List<int> t, Vector3 c, Quaternion q, Vector3 size)
    {
        Vector3 h = size * 0.5f;
        for (int f = 0; f < 6; f++)
        {
            Vector3 axis = f % 3 == 0 ? Vector3.right : f % 3 == 1 ? Vector3.up : Vector3.forward;
            if (f >= 3) axis = -axis;
            Vector3 u = Mathf.Abs(axis.y) > 0.5f ? Vector3.right : Vector3.up;
            Vector3 w = Vector3.Cross(axis, u);
            Vector3 fc = Vector3.Scale(axis, h);
            Vector3 du = Vector3.Scale(u, h), dw = Vector3.Scale(w, h);
            int b = v.Count;
            v.Add(c + q * (fc - du - dw)); v.Add(c + q * (fc + du - dw)); v.Add(c + q * (fc + du + dw)); v.Add(c + q * (fc - du + dw));
            Vector3 nn = q * axis;
            for (int k = 0; k < 4; k++) n.Add(nn);
            // Wind so the face points along 'axis' whatever the handedness of (u, w).
            if (Vector3.Dot(Vector3.Cross(u, w), axis) < 0f) { t.Add(b); t.Add(b + 2); t.Add(b + 1); t.Add(b); t.Add(b + 3); t.Add(b + 2); }
            else { t.Add(b); t.Add(b + 1); t.Add(b + 2); t.Add(b); t.Add(b + 2); t.Add(b + 3); }
        }
    }

    // Flat-shaded jittered octahedron (24 vertices, 8 triangles): a broken-brick chunk.
    static void AddChunk(List<Vector3> v, List<Vector3> n, List<int> t, Vector3 c, Quaternion q, Vector3 size, System.Random rng)
    {
        Vector3 h = size * 0.5f;
        var p = new Vector3[6];
        p[0] = new Vector3(h.x * F(rng, 0.7f, 1.2f), 0f, 0f); p[1] = new Vector3(-h.x * F(rng, 0.7f, 1.2f), 0f, 0f);
        p[2] = new Vector3(0f, h.y * F(rng, 0.7f, 1.2f), 0f); p[3] = new Vector3(0f, -h.y * F(rng, 0.7f, 1.2f), 0f);
        p[4] = new Vector3(0f, 0f, h.z * F(rng, 0.7f, 1.2f)); p[5] = new Vector3(0f, 0f, -h.z * F(rng, 0.7f, 1.2f));
        for (int i = 0; i < 8; i++)
        {
            Vector3 a = p[(i & 1) == 0 ? 0 : 1], b = p[(i & 2) == 0 ? 2 : 3], d = p[(i & 4) == 0 ? 4 : 5];
            Vector3 nn = Vector3.Cross(b - a, d - a);
            if (Vector3.Dot(nn, a + b + d) < 0f) { var tmp = b; b = d; d = tmp; nn = -nn; }
            nn = (q * nn).normalized;
            int k = v.Count;
            v.Add(c + q * a); v.Add(c + q * b); v.Add(c + q * d);
            n.Add(nn); n.Add(nn); n.Add(nn);
            t.Add(k); t.Add(k + 1); t.Add(k + 2);
        }
    }
}
