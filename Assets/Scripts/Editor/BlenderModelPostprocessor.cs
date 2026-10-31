using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// Fixes the blenderAgentDirectory truck / weapon / spacer FBX files on import. Their top-level objects
// arrive with the Blender→Unity axis conversion applied, but nested objects (mount points,
// Wxx_Pitch, Wxx_Muzzle_N) keep it unapplied: the whole nested subtree is rotated +90° about X
// around the model origin. Rotating those subtrees back by −90° puts every node where
// blenderAgentDirectory/weapons_mounts_spec.json says it is (e.g. GAZ_AA_WeaponMount at y=1.04, z=−1.32).
public class BlenderModelPostprocessor : AssetPostprocessor
{
    static readonly string[] Folders = { "Assets/Models/Trucks/", "Assets/Models/Weapons/", "Assets/Models/Spacers/" };

    public override uint GetVersion() { return 2; }

    void OnPostprocessModel(GameObject root)
    {
        bool match = false;
        foreach (var f in Folders) match |= assetPath.StartsWith(f);
        if (!match) return;

        // Some deliveries (W05, W06, W11-W19, SP_L/XL) keep their showroom-row position on the root node:
        // weapons would sit off the mount. The model origin must be the mount point.
        if (assetPath.StartsWith("Assets/Models/Weapons/") || assetPath.StartsWith("Assets/Models/Spacers/"))
            root.transform.localPosition = Vector3.zero;

        BakeNodeScale(root);

        var fix = Matrix4x4.Rotate(Quaternion.Euler(-90f, 0f, 0f));
        Matrix4x4 rootInverse = root.transform.worldToLocalMatrix;

        // Collect corrected poses (relative to the model root) first, then apply top-down.
        var nodes = new List<Transform>();
        var poses = new List<Matrix4x4>();
        foreach (Transform top in root.transform)
            foreach (Transform child in top)
                Collect(child, rootInverse, fix, nodes, poses);

        Matrix4x4 rootMatrix = root.transform.localToWorldMatrix;
        for (int i = 0; i < nodes.Count; i++)
        {
            Matrix4x4 world = rootMatrix * poses[i];
            Transform t = nodes[i];
            t.SetPositionAndRotation(world.GetColumn(3), world.rotation);
        }
    }

    // Some deliveries (rocket pods R01/R03-R06/R09) export every node at scale 100 with 0.01-size meshes. The model looks
    // right but muzzles, stubs and anything parented to them (flashes) end up 100x too big. Bake the scale into the vertices.
    static void BakeNodeScale(GameObject root)
    {
        var done = new HashSet<Mesh>();
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
        {
            if (t == root.transform) continue;
            Vector3 s = t.localScale;
            if (Mathf.Abs(s.x - 100f) > 0.5f || Mathf.Abs(s.y - 100f) > 0.5f || Mathf.Abs(s.z - 100f) > 0.5f) continue;
            var mf = t.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null && done.Add(mf.sharedMesh))
            {
                var m = mf.sharedMesh;
                var v = m.vertices;
                for (int i = 0; i < v.Length; i++) v[i] *= 100f;
                m.vertices = v;
                m.RecalculateBounds();
            }
            t.localScale = Vector3.one;
        }
    }

    static void Collect(Transform t, Matrix4x4 rootInverse, Matrix4x4 fix, List<Transform> nodes, List<Matrix4x4> poses)
    {
        nodes.Add(t);
        poses.Add(fix * (rootInverse * t.localToWorldMatrix));
        foreach (Transform child in t) Collect(child, rootInverse, fix, nodes, poses);
    }
}
