using UnityEditor;
using UnityEngine;

// Import settings for the static fromBlender models: Assets/Models/Props (village, nature,
// vehicles, road kit), Assets/Models/Base (hangar, walls, gate; flat FBX files) and
// Assets/Models/Loot (small items the workers carry). No animation,
// no cameras / lights; Loot stays readable so the carry meshes can be combined.
public class PropModelPostprocessor : AssetPostprocessor
{
    bool Match => assetPath.StartsWith("Assets/Models/Props/") || assetPath.StartsWith("Assets/Models/Loot/") || assetPath.StartsWith("Assets/Models/Base/");

    void OnPreprocessModel()
    {
        if (!Match) return;
        var importer = (ModelImporter)assetImporter;
        importer.animationType = ModelImporterAnimationType.None;
        importer.importAnimation = false;
        importer.importCameras = false;
        importer.importLights = false;
        importer.isReadable = true;
    }
}
