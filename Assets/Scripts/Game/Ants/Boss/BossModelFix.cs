using System.Collections.Generic;
using UnityEngine;

// Boss FBX files come out of Blender with node rotations/scales left over from the axis conversion. The boss rig expects a
// clean hierarchy (identity rotation, scale 1, origin = joint pivot, local axes = model axes). This bakes every node's
// rotation/scale into its mesh and rewrites the local positions, so the world shape is unchanged. Docs/Design/BOSSES.md
public static class BossModelFix
{
    // The model must be freshly instantiated at identity (no parent), so world space == model space.
    public static void Normalize(GameObject model)
    {
        var root = model.transform;
        var all = new List<Transform>(root.GetComponentsInChildren<Transform>(true));
        var worldPos = new Dictionary<Transform, Vector3>();
        var meshes = new Dictionary<Transform, Mesh>();
        foreach (var t in all)
        {
            worldPos[t] = t.position;
            var mf = t.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null && t.GetComponent<SkinnedMeshRenderer>() == null) meshes[t] = Bake(mf.sharedMesh, t);
        }
        foreach (var t in all)
        {
            t.localRotation = Quaternion.identity;
            t.localScale = Vector3.one;
        }
        foreach (var t in all)
        {
            if (t == root) { t.localPosition = Vector3.zero; continue; }
            t.localPosition = worldPos[t] - worldPos[t.parent];
        }
        foreach (var kv in meshes) kv.Key.GetComponent<MeshFilter>().sharedMesh = kv.Value;
    }

    // Mesh in the node's own frame -> model-space orientation/scale, still relative to the node's pivot.
    static Mesh Bake(Mesh src, Transform t)
    {
        Matrix4x4 m = t.localToWorldMatrix;
        m.SetColumn(3, new Vector4(0f, 0f, 0f, 1f));          // keep the pivot at the origin
        Matrix4x4 n = m.inverse.transpose;
        bool flip = m.determinant < 0f;
        var mesh = new Mesh { name = src.name + "_n", indexFormat = src.indexFormat };
        var v = src.vertices; var nr = src.normals;
        for (int i = 0; i < v.Length; i++) v[i] = m.MultiplyPoint3x4(v[i]);
        for (int i = 0; i < nr.Length; i++) nr[i] = n.MultiplyVector(nr[i]).normalized;
        mesh.vertices = v;
        if (nr.Length == v.Length) mesh.normals = nr;
        mesh.uv = src.uv;
        mesh.colors = src.colors;
        mesh.subMeshCount = src.subMeshCount;
        for (int s = 0; s < src.subMeshCount; s++)
        {
            var idx = src.GetTriangles(s);
            if (flip) for (int i = 0; i + 2 < idx.Length; i += 3) { int tmp = idx[i]; idx[i] = idx[i + 1]; idx[i + 1] = tmp; }
            mesh.SetTriangles(idx, s);
        }
        mesh.RecalculateBounds();
        return mesh;
    }
}
