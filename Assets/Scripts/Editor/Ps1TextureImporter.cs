using UnityEditor;
using UnityEngine;

// PS1 look: chunky world textures. Only textures under the listed folders are touched (world models and
// props); UI, sprites, lightmaps and normal maps are never changed. Plan: Docs/Design/PS1_STYLE.md
public class Ps1TextureImporter : AssetPostprocessor
{
    public const int MaxSize = 128;
    static readonly string[] Folders =
    {
        "Assets/Models/", "Assets/Prototype/Ants/", "Assets/Prototype/Scenery/", "Assets/Prototype/Materials/",
        "Assets/Resources/Debris/", "Assets/Resources/Orbs/",
    };

    // Run once after adding folders (the postprocessor itself handles new imports).
    [MenuItem("Tools/PS1/Reimport World Textures")]
    public static void ReimportAll()
    {
        int n = 0;
        foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets" }))
        {
            string p = AssetDatabase.GUIDToAssetPath(guid);
            if (Applies(p)) { AssetDatabase.ImportAsset(p, ImportAssetOptions.ForceUpdate); n++; }
        }
        Debug.Log($"[PS1] reimported {n} textures");
    }

    static bool Applies(string path)
    {
        foreach (var f in Folders) if (path.StartsWith(f)) return true;
        return false;
    }

    void OnPreprocessTexture()
    {
        if (!Applies(assetPath)) return;
        var ti = (TextureImporter)assetImporter;
        if (ti.textureType != TextureImporterType.Default) return;           // normal maps, sprites, lightmaps, cursors
        if (ti.textureShape != TextureImporterShape.Texture2D) return;
        string lower = assetPath.ToLowerInvariant();
        if (lower.Contains("normal") || lower.Contains("/ui/") || lower.Contains("lightmap")) return;
        ti.maxTextureSize = MaxSize;
        ti.filterMode = FilterMode.Point;
        ti.mipmapEnabled = false;
        ti.anisoLevel = 0;
    }
}
