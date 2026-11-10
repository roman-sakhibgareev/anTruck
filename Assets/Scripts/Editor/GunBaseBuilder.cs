using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// Strips every Blender gun (W01-W19) down to its rotating part. The FBX yaw mesh carries the same bulbous drum under every
// gun; this cuts it off (everything below `cut`), keeps the yoke / cradle above and drops it to y = 0, and moves the
// pitch node down with it. What stands under the cradle is the truck's fixed pedestal (WeaponStand), one solid column
// per weapon sized to the cradle. Saved as prefabs next to the rocket models (same root name as the FBX, so the
// _Yaw/_Pitch/_Muzzle lookup still works).
public static class GunBaseBuilder
{
    struct Base
    {
        public string fbx;      // W01_SPAS12 (the Twin variant shares the same cut)
        public string[] more;   // extra variants without the next-number _Twin name (x4 and the ship cannon twin)
        public float cut;       // everything of the old yaw mesh below this height is dropped: just under the yoke's turntable disc
                                // (or the pintle post for the small arms); measured from the FBX yaw profile
    }

    static readonly Base[] Bases =
    {
        new Base { fbx = "W01_SPAS12",         more = new[] { "W21_SPAS12_Quad" }, cut = 1.05f },
        new Base { fbx = "W03_HMG_12_7",       cut = 1.35f },
        new Base { fbx = "W05_Minigun",        cut = 1.23f },
        new Base { fbx = "W07_Cannon_20mm",    cut = 1.33f },
        new Base { fbx = "W09_Cannon_30mm",    cut = 1.33f },
        new Base { fbx = "W11_Gun_50mm",       cut = 1.23f },
        new Base { fbx = "W13_Naval_Canister", more = new[] { "W24_Naval_Canister_Twin", "W25_Naval_Canister_Quad" }, cut = 1.28f },
        new Base { fbx = "W14_Gun_80mm",       more = new[] { "W20_Gun_80mm_Quad" }, cut = 1.18f },
        new Base { fbx = "W16_Howitzer_122mm", more = new[] { "W22_Howitzer_122mm_Quad" }, cut = 1.08f },
        new Base { fbx = "W18_Howitzer_152mm", more = new[] { "W23_Howitzer_152mm_Quad" }, cut = 0.98f },
    };

    public static string PrefabPath(string model) => $"{RocketWeaponModels.Dir}/{model}.prefab";

    public static void BuildAll()
    {
        foreach (var b in Bases)
        {
            Build(b, b.fbx);
            string twinFbx = FindTwin(b.fbx);
            if (twinFbx != null) Build(b, twinFbx);
            if (b.more != null) foreach (var m in b.more) Build(b, m);
        }
        AssetDatabase.SaveAssets();
        RocketWeaponModels.ReimportPrefabs();
    }

    // W01_SPAS12 -> W02_SPAS12_Twin: the twin has the next number and the same name with a _Twin suffix.
    static string FindTwin(string single)
    {
        int n = int.Parse(single.Substring(1, 2)) + 1;
        string stem = single.Substring(4);
        foreach (var g in AssetDatabase.FindAssets("t:Model", new[] { "Assets/Models/Weapons" }))
        {
            string name = System.IO.Path.GetFileNameWithoutExtension(AssetDatabase.GUIDToAssetPath(g));
            if (name == $"W{n:00}_{stem}_Twin") return name;
        }
        return null;
    }

    static void Build(Base b, string fbxName)
    {
        var fbx = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Models/Weapons/{fbxName}.fbx");
        if (fbx == null) { Debug.LogWarning("GunBaseBuilder: missing " + fbxName); return; }
        var inst = (GameObject)Object.Instantiate(fbx);
        inst.name = fbxName;
        Transform yaw = null;
        foreach (var t in inst.GetComponentsInChildren<Transform>()) if (t.name.EndsWith("_Yaw")) yaw = t;
        var mf = yaw != null ? yaw.GetComponent<MeshFilter>() : null;
        if (mf == null) { Object.DestroyImmediate(inst); Debug.LogWarning("GunBaseBuilder: no yaw mesh in " + fbxName); return; }

        var mesh = Replace(mf.sharedMesh, b, fbxName + "_YawBase");
        mf.sharedMesh = mesh;
        // The cradle now starts at y = 0: everything that hangs under the yaw node (pitch, muzzles) goes down with it.
        foreach (Transform child in yaw) child.localPosition -= new Vector3(0f, b.cut, 0f);   // yaw-local = mesh space
        PrefabUtility.SaveAsPrefabAsset(inst, PrefabPath(fbxName));
        Object.DestroyImmediate(inst);
    }

    // Original mesh minus the triangles under the cut, dropped by `cut`, compacted to the vertices in use.
    static Mesh Replace(Mesh src, Base b, string meshName)
    {
        var sv = src.vertices; var sn = src.normals; var su = src.uv;
        var verts = new List<Vector3>(); var norms = new List<Vector3>(); var uvs = new List<Vector2>();
        var map = new Dictionary<int, int>();
        var subs = new List<List<int>>();
        for (int s = 0; s < src.subMeshCount; s++)
        {
            var list = new List<int>();
            var tri = src.GetTriangles(s);
            for (int i = 0; i < tri.Length; i += 3)
            {
                float cy = (sv[tri[i]].y + sv[tri[i + 1]].y + sv[tri[i + 2]].y) / 3f;
                if (cy < b.cut) continue;
                for (int k = 0; k < 3; k++)
                {
                    int o = tri[i + k];
                    if (!map.TryGetValue(o, out int n))
                    {
                        n = verts.Count; map[o] = n;
                        verts.Add(sv[o] - Vector3.up * b.cut); norms.Add(sn.Length > o ? sn[o] : Vector3.up); uvs.Add(su.Length > o ? su[o] : Vector2.zero);
                    }
                    list.Add(n);
                }
            }
            subs.Add(list);
        }

        var m = new Mesh { name = meshName };
        m.SetVertices(verts); m.SetNormals(norms); m.SetUVs(0, uvs);
        m.subMeshCount = subs.Count;
        for (int s = 0; s < subs.Count; s++) m.SetTriangles(subs[s], s);
        m.RecalculateBounds();
        return SaveMesh(m);
    }

    // A fresh asset each build (see RocketWeaponModels.SaveMesh): the prefab saved right after points at it.
    static Mesh SaveMesh(Mesh m)
    {
        string path = $"{RocketWeaponModels.Dir}/{m.name}.asset";
        if (AssetDatabase.LoadAssetAtPath<Mesh>(path) != null) AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(m, path);
        return m;
    }
}
