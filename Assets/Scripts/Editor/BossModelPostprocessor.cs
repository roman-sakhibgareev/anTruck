using UnityEditor;

// Boss models are rewritten at runtime (BossModelFix), so their meshes must be readable.
public class BossModelPostprocessor : AssetPostprocessor
{
    void OnPreprocessModel()
    {
        if (!assetPath.StartsWith("Assets/Models/Bosses/")) return;
        var mi = (ModelImporter)assetImporter;
        mi.isReadable = true;
    }
}
