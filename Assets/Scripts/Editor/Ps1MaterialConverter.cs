using System.IO;
using UnityEditor;
using UnityEngine;

// Converts project materials (URP Lit / SimpleLit / Unlit) to the Ps1/Lit shader in place.
// Materials embedded in FBX files are skipped (they are read-only); stage 2 handles those at runtime
// through Ps1Style.ConvertRenderer. Nothing runs automatically.
public static class Ps1MaterialConverter
{
    [MenuItem("Tools/PS1/Convert Selected Materials")]
    static void ConvertSelected()
    {
        int n = 0;
        foreach (var o in Selection.GetFiltered<Material>(SelectionMode.Assets)) if (ConvertAsset(o)) n++;
        // folders in selection
        foreach (var guid in Selection.assetGUIDs)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (AssetDatabase.IsValidFolder(path)) n += ConvertFolder(path);
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"[PS1] converted {n} materials");
    }

    [MenuItem("Tools/PS1/Convert ALL Project Materials")]
    static void ConvertAll()
    {
        if (!EditorUtility.DisplayDialog("PS1", "Convert every Lit/SimpleLit/Unlit .mat under Assets to Ps1/Lit?", "Convert", "Cancel")) return;
        int n = ConvertFolder("Assets");
        AssetDatabase.SaveAssets();
        Debug.Log($"[PS1] converted {n} materials");
    }

    // Callable from the Unity CLI: Ps1MaterialConverter.ConvertFolder("Assets/Prototype")
    public static int ConvertFolder(string folder)
    {
        int n = 0;
        foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { folder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (!path.EndsWith(".mat")) continue;   // skip FBX-embedded
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (ConvertAsset(m)) n++;
        }
        return n;
    }

    static bool ConvertAsset(Material m)
    {
        if (m == null) return false;
        string path = AssetDatabase.GetAssetPath(m);
        if (!path.EndsWith(".mat") || path.StartsWith("Packages/")) return false;
        if (!Ps1Style.Convert(m)) return false;
        EditorUtility.SetDirty(m);
        return true;
    }
}
