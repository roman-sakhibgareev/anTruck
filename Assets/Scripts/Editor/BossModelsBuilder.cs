using System.IO;
using UnityEditor;
using UnityEngine;

// Builds Assets/Resources/BossModels.asset from Assets/Models/Bosses/*.fbx (BOSSES.md). Menu: Tools/Bosses/Build Boss Models.
public static class BossModelsBuilder
{
    [MenuItem("Tools/Bosses/Build Boss Models")]
    public static void Build()
    {
        const string path = "Assets/Resources/BossModels.asset";
        var asset = AssetDatabase.LoadAssetAtPath<BossModels>(path);
        if (asset == null)
        {
            Directory.CreateDirectory("Assets/Resources");
            asset = ScriptableObject.CreateInstance<BossModels>();
            AssetDatabase.CreateAsset(asset, path);
        }
        asset.prefabs = new GameObject[BossDefs.Count];
        int found = 0;
        for (int i = 0; i < BossDefs.Count; i++)
        {
            string fbx = "Assets/Models/Bosses/" + BossDefs.All[i].model + ".fbx";
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
            asset.prefabs[i] = go;
            if (go != null) found++; else Debug.LogWarning("Boss model missing: " + fbx);
        }
        EditorUtility.SetDirty(asset);
        AssetDatabase.SaveAssets();
        Debug.Log("BossModels.asset: " + found + "/" + BossDefs.Count + " models");
    }
}
