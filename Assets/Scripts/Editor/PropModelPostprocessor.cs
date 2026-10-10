using UnityEditor;
using UnityEngine;

// Import settings for the static blenderAgentDirectory models: Assets/Models/Props (village, nature,
// vehicles, road kit), Assets/Models/Base (hangar, walls, gate; flat FBX files) and
// Assets/Models/Loot (small items the workers carry). No animation,
// no cameras / lights; Loot stays readable so the carry meshes can be combined.
public class PropModelPostprocessor : AssetPostprocessor
{
    bool Match => assetPath.StartsWith("Assets/Models/Props/") || assetPath.StartsWith("Assets/Resources/Debris/") || assetPath.StartsWith("Assets/Resources/Orbs/") || assetPath.StartsWith("Assets/Models/Loot/") || assetPath.StartsWith("Assets/Models/Base/") || assetPath.StartsWith("Assets/Models/Projectiles/") || assetPath.StartsWith("Assets/Models/Trucks/FuelTanks/") || assetPath.StartsWith("Assets/Models/Trucks/AmmoPacks/");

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
        bool tracer = assetPath.StartsWith("Assets/Models/Projectiles/") && material.name.Contains("TracerGlow");
        bool orb = assetPath.StartsWith("Assets/Resources/Orbs/") && material.name.Contains("Glow");
        if (!tracer && !orb) return;
        Color c = material.HasProperty("_BaseColor") ? material.GetColor("_BaseColor") : material.color;
        material.EnableKeyword("_EMISSION");
        material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        material.SetColor("_EmissionColor", new Color(c.r, c.g, c.b) * (orb ? 2f : 3f));
    }

    // Ammo pack textures are a grid of flat 32 px cells: Point filter, no mips, so the cells stay crisp.
    void OnPreprocessTexture()
    {
        if (assetPath.StartsWith("Assets/Models/Trucks/AmmoPacks/") && assetPath.EndsWith("_Tex.png"))
        {
            var t = (TextureImporter)assetImporter;
            t.filterMode = FilterMode.Point;
            t.mipmapEnabled = false;
        }
        else if (assetPath.StartsWith("Assets/Resources/UI/AntSprites/"))
        {
            var t = (TextureImporter)assetImporter;
            t.textureType = TextureImporterType.Sprite;
            t.filterMode = FilterMode.Point;
            t.mipmapEnabled = false;
        }
    }
}
