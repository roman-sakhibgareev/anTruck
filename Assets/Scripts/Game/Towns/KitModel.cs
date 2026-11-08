using UnityEngine;

// Loader for the small Blender kit models in Assets/Resources/Kit (REQUESTS.md rows 38-43 and others). Every caller keeps its
// procedural placeholder as the fallback: Spawn returns null when the model file is missing.
// Materials are rebuilt through PoiMaterials from the FBX material colour so the PS1 look (shader swap, fog) stays the same.
public static class KitModel
{
    public static GameObject Spawn(string name, Transform parent, Vector3 localPos, Quaternion localRot, float scale = 1f)
    {
        var prefab = Resources.Load<GameObject>("Kit/" + name);
        if (prefab == null) return null;
        var go = Object.Instantiate(prefab, parent, false);
        go.name = name;
        go.transform.localPosition = localPos;
        go.transform.localRotation = localRot * prefab.transform.localRotation;   // keep the FBX axis conversion on the root
        go.transform.localScale = Vector3.one * scale;
        Recolor(go);
        return go;
    }

    // Same as Spawn with a per-axis scale (parts stretched to a chassis width).
    public static GameObject Spawn(string name, Transform parent, Vector3 localPos, Quaternion localRot, Vector3 scale)
    {
        var go = Spawn(name, parent, localPos, localRot, 1f);
        // The root is turned -90 deg about X by the importer, so its local axes are (x, depth, up): swap y and z.
        if (go != null) go.transform.localScale = new Vector3(scale.x, scale.z, scale.y);
        return go;
    }

    // Same, but every renderer gets the one given material (effects with their own transparent / flat material).
    public static GameObject SpawnWith(string name, Transform parent, Vector3 localPos, Quaternion localRot, Vector3 scale, Material mat)
    {
        var prefab = Resources.Load<GameObject>("Kit/" + name);
        if (prefab == null) return null;
        var go = Object.Instantiate(prefab, parent, false);
        go.name = name;
        go.transform.localPosition = localPos;
        go.transform.localRotation = localRot * prefab.transform.localRotation;
        go.transform.localScale = new Vector3(scale.x, scale.z, scale.y);   // see the Vector3 Spawn
        foreach (var r in go.GetComponentsInChildren<Renderer>(true)) { r.sharedMaterial = mat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false; }
        return go;
    }

    // One mesh baked from a kit model (node transforms applied, materials ignored), for code that stretches shared meshes.
    // Null when the model is missing.
    public static Mesh BakedMesh(string name) => BakedMeshAt("Kit/" + name, name);

    public static Mesh BakedMeshAt(string path, string name)
    {
        var prefab = Resources.Load<GameObject>(path);
        if (prefab == null) return null;
        var tmp = Object.Instantiate(prefab);
        var combine = new System.Collections.Generic.List<CombineInstance>();
        foreach (var mf in tmp.GetComponentsInChildren<MeshFilter>())
        {
            if (mf.sharedMesh == null) continue;
            combine.Add(new CombineInstance { mesh = mf.sharedMesh, transform = mf.transform.localToWorldMatrix });   // tmp sits at the origin: keeps the root's axis rotation
        }
        Object.Destroy(tmp);
        if (combine.Count == 0) return null;
        var mesh = new Mesh { name = name + "_baked" };
        mesh.CombineMeshes(combine.ToArray(), true, true);   // submeshes merged: one material
        return mesh;
    }

    public static void Recolor(GameObject go)
    {
        foreach (var r in go.GetComponentsInChildren<Renderer>(true))
        {
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] == null) continue;
                Color c = (mats[i].HasProperty("_BaseColor") ? mats[i].GetColor("_BaseColor") : mats[i].color).linear;   // FBX stores the Blender linear value as sRGB
                string n = mats[i].name;
                bool glow = n.Contains("Glow") || n.Contains("Beacon") || n.Contains("Bulb");
                mats[i] = PoiMaterials.Get("Mat_" + n, c, glow ? 0.9f : 0.15f);
            }
            r.sharedMaterials = mats;
        }
    }
}
