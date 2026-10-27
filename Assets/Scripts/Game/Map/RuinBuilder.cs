using System.Collections.Generic;
using UnityEngine;

// Procedural rubble for a broken house or shed: a heap of planks and chunks over the footprint, a few wall
// stubs along its edge (with colliders on the scenery layer) and a flat foundation. Uses the object's own materials.
public static class RuinBuilder
{
    public static GameObject Build(Vector3 pos, float halfX, float halfZ, float yaw, float height, float size, Material[] mats)
    {
        var rot = Quaternion.Euler(0f, yaw, 0f);
        var v = new List<Vector3>(); var n = new List<Vector3>();
        var sub = new List<int>[mats.Length];
        for (int k = 0; k < sub.Length; k++) sub[k] = new List<int>();

        // Foundation slab, a hand above the ground.
        AddBox(v, n, sub[0], pos + rot * new Vector3(0f, 0.06f, 0f), rot, new Vector3(halfX * 2f, 0.12f, halfZ * 2f));

        // Heap: taller towards the middle.
        int pieces = Mathf.Clamp(Mathf.RoundToInt(halfX * halfZ * 1.2f * size), 12, 44);
        float maxH = Mathf.Min(height * 0.3f, 1.4f) * Mathf.Max(0.6f, size);
        for (int p = 0; p < pieces; p++)
        {
            float fx = Random.Range(-1f, 1f), fz = Random.Range(-1f, 1f);
            float centre = 1f - Mathf.Max(Mathf.Abs(fx), Mathf.Abs(fz));
            Vector3 local = new Vector3(fx * halfX * 0.9f, 0.12f + Random.value * maxH * centre, fz * halfZ * 0.9f);
            bool plank = Random.value < 0.6f;
            Vector3 sz = plank ? new Vector3(Random.Range(0.8f, 2.2f), Random.Range(0.08f, 0.15f), Random.Range(0.12f, 0.25f))
                               : new Vector3(Random.Range(0.35f, 0.8f), Random.Range(0.25f, 0.5f), Random.Range(0.35f, 0.8f));
            var q = rot * Quaternion.Euler(Random.Range(-18f, 18f), Random.Range(0f, 360f), Random.Range(-18f, 18f));
            AddBox(v, n, sub[Random.Range(0, mats.Length)], pos + rot * local, q, sz);
        }

        var go = new GameObject("Ruin");

        // Wall stubs along the edges, solid so the truck cannot drive straight through.
        int stubs = Mathf.Clamp(Mathf.RoundToInt(2f + size * 2f), 2, 4);
        for (int s = 0; s < stubs; s++)
        {
            bool alongX = s % 2 == 0;
            float side = (s / 2 == 0) ? 1f : -1f;
            float len = Mathf.Min(alongX ? halfX : halfZ, 3.5f) * Random.Range(0.5f, 1.2f);
            float hgt = Random.Range(0.5f, 1.1f);
            Vector3 local = alongX ? new Vector3(Random.Range(-0.6f, 0.6f) * halfX, hgt * 0.5f, side * (halfZ - 0.1f))
                                   : new Vector3(side * (halfX - 0.1f), hgt * 0.5f, Random.Range(-0.6f, 0.6f) * halfZ);
            Vector3 sz = alongX ? new Vector3(len * 2f, hgt, 0.25f) : new Vector3(0.25f, hgt, len * 2f);
            AddBox(v, n, sub[0], pos + rot * local, rot, sz);
            var child = new GameObject("Stub") { layer = MapLayers.Scenery };
            child.transform.SetParent(go.transform, false);
            child.transform.SetPositionAndRotation(pos + rot * local, rot);
            child.AddComponent<BoxCollider>().size = sz;
        }

        var mesh = new Mesh { name = "Ruin" };
        if (v.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(v); mesh.SetNormals(n);
        mesh.subMeshCount = mats.Length;
        for (int k = 0; k < mats.Length; k++) mesh.SetTriangles(sub[k], k, false);
        mesh.RecalculateBounds();
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterials = mats;
        go.AddComponent<LooseProp>().mesh = mesh;
        return go;
    }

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
}
