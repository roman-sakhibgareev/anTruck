using System.IO;
using UnityEditor;
using UnityEngine;

// Saves the MapGrass plant meshes, palette texture and material as assets, wraps each mesh in a prefab and puts
// them on the terrain as its detail prototypes. A player build can only draw mesh details whose prototype is a
// project asset (it bakes them at build time; runtime-made GameObjects log "only implemented in editor" and draw
// nothing), so MapGrass only fills the density layers at runtime. Called at the end of Build Scene; the menu item
// re-applies it without a full rebuild. Docs/Design/FOLIAGE.md.
public static class FoliageBaker
{
    const string Dir = "Assets/Prototype/Terrain/Foliage";

    [MenuItem("Tools/Truck Prototype/Bake Foliage Prototypes")]
    static void BakeMenu()
    {
        var data = AssetDatabase.LoadAssetAtPath<TerrainData>("Assets/Prototype/Terrain/MapTerrain.asset");
        if (data == null) { Debug.LogError("[FoliageBaker] MapTerrain.asset not found: run Build Scene."); return; }
        Bake(data);
        AssetDatabase.SaveAssets();
    }

    public static void Bake(TerrainData data)
    {
        Directory.CreateDirectory(Dir);
        var meshes = MapGrass.BuildMeshes();
        var mat = MapGrass.BuildMaterial();
        var tex = (Texture2D)mat.GetTexture("_BaseMap");

        tex = Replace(tex, Dir + "/FoliagePalette.asset");
        mat.SetTexture("_BaseMap", tex);
        mat = Replace(mat, Dir + "/Foliage.mat");

        var protos = new DetailPrototype[MapGrass.ProtoCount];
        for (int k = 0; k < protos.Length; k++)
        {
            var mesh = Replace(meshes[k], Dir + "/Plant_" + k + ".asset");
            var go = new GameObject("Plant_" + k);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = true;
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, Dir + "/Plant_" + k + ".prefab");
            Object.DestroyImmediate(go);
            protos[k] = MapGrass.Prototype(prefab, k);
        }
        int res = data.alphamapResolution;
        data.SetDetailScatterMode(DetailScatterMode.InstanceCountMode);
        data.SetDetailResolution(res, 16);   // also clears the density layers: MapGrass fills them at runtime
        data.detailPrototypes = protos;
        data.RefreshPrototypes();
        EditorUtility.SetDirty(data);
        Debug.Log("[FoliageBaker] " + protos.Length + " detail prototypes baked into " + data.name);
    }

    // Overwrites the asset at 'path' in place (keeps its GUID, so prefabs/terrain references stay valid).
    static T Replace<T>(T obj, string path) where T : Object
    {
        var old = AssetDatabase.LoadAssetAtPath<T>(path);
        if (old == null) { AssetDatabase.CreateAsset(obj, path); return obj; }
        EditorUtility.CopySerialized(obj, old);
        Object.DestroyImmediate(obj);
        EditorUtility.SetDirty(old);
        return old;
    }
}
