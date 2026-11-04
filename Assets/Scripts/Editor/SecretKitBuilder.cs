using UnityEditor;
using UnityEngine;

// Builds Resources/Secret/SecretKit.asset: references to the FBX models the secret sites use (SECRET_SITES.md).
public static class SecretKitBuilder
{
    [MenuItem("Tools/Build Secret Kit")]
    public static void Build()
    {
        string[] dirs = { "Assets/Models/Props/Trees", "Assets/Models/Props/Fences", "Assets/Models/Props/Military", "Assets/Models/Props/Road", "Assets/Models/Ants", "Assets/Models/Props/Industrial", "Assets/Models/Props/Camp", "Assets/Models/Props/Cars", "Assets/Models/Props/Vehicles", "Assets/Models/Props/Junk", "Assets/Models/Base/SecretSites", "Assets/Models/Vehicles" };
        var list = new System.Collections.Generic.List<SecretKit.Entry>();
        foreach (var n in SecretKit.Names)
        {
            GameObject g = null;
            foreach (var d in dirs)
            {
                g = AssetDatabase.LoadAssetAtPath<GameObject>(d + "/" + n + ".fbx");
                if (g != null) break;
            }
            if (g == null) { Debug.LogWarning("SecretKit: missing " + n); continue; }
            list.Add(new SecretKit.Entry { name = n, prefab = g });
        }
        System.IO.Directory.CreateDirectory("Assets/Resources/Secret");
        var kit = AssetDatabase.LoadAssetAtPath<SecretKit>("Assets/Resources/Secret/SecretKit.asset");
        if (kit == null) { kit = ScriptableObject.CreateInstance<SecretKit>(); AssetDatabase.CreateAsset(kit, "Assets/Resources/Secret/SecretKit.asset"); }
        kit.entries = list.ToArray();
        EditorUtility.SetDirty(kit);
        AssetDatabase.SaveAssets();
        Debug.Log("SecretKit: " + list.Count + " models");
    }
}
