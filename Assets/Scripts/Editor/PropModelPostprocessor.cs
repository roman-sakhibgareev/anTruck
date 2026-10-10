using UnityEditor;
using UnityEngine;

// Import settings for the static blenderAgentDirectory models: Assets/Models/Props (village, nature,
// vehicles, road kit), Assets/Models/Base (hangar, walls, gate; flat FBX files) and
// Assets/Models/Loot (small items the workers carry). No animation,
// no cameras / lights; Loot stays readable so the carry meshes can be combined.
public class PropModelPostprocessor : AssetPostprocessor
{
    bool Match => assetPath.StartsWith("Assets/Models/Props/") || assetPath.StartsWith("Assets/Models/Loot/") || assetPath.StartsWith("Assets/Models/Base/") || assetPath.StartsWith("Assets/Models/Projectiles/") || assetPath.StartsWith("Assets/Models/Trucks/FuelTanks/");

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

    // Projectiles/P_TracerGlow is an emissive orange; the FBX only carries the base colour.
    void OnPostprocessMaterial(Material material)
    {
        if (!assetPath.StartsWith("Assets/Models/Projectiles/") || !material.name.Contains("TracerGlow")) return;
        Color c = material.HasProperty("_BaseColor") ? material.GetColor("_BaseColor") : material.color;
        material.EnableKeyword("_EMISSION");
        material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        material.SetColor("_EmissionColor", new Color(c.r, c.g, c.b) * 3f);
    }
}
