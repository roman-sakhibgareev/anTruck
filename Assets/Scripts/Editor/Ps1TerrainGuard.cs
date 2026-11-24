using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;

// Terrain textures and sampling are authored assets. Gameplay never clones or replaces their layers.
public static class Ps1TerrainGuard
{
    static readonly string[] LayerNames = { "Ground", "Dirt", "Road", "Wheat", "Sunflower" };
    const string Folder = "Assets/Prototype/Terrain/";

    [MenuItem("Tools/PS1/Bake Terrain Materials")]
    public static void BakeProject()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new System.InvalidOperationException("Stop Play Mode before baking terrain materials.");
        foreach (string name in LayerNames)
            PrepareLayer(AssetDatabase.LoadAssetAtPath<TerrainLayer>(Folder + name + ".terrainlayer"));
        foreach (string guid in AssetDatabase.FindAssets("t:TerrainData", new[] { Folder.TrimEnd('/') }))
            Prepare(AssetDatabase.LoadAssetAtPath<TerrainData>(AssetDatabase.GUIDToAssetPath(guid)));
        foreach (var terrain in Object.FindObjectsByType<Terrain>(FindObjectsInactive.Include))
            Prepare(terrain);
        AssetDatabase.SaveAssets();
    }

    public static void Prepare(Terrain terrain)
    {
        if (terrain == null) return;
        Prepare(terrain.terrainData);
        if (terrain.heightmapPixelError < 8f)
        {
            terrain.heightmapPixelError = 8f;
            EditorUtility.SetDirty(terrain);
        }
    }

    public static void Prepare(TerrainData data)
    {
        if (data == null) return;
        var layers = data.terrainLayers;
        bool broken = layers == null || layers.Length == 0;
        if (!broken) foreach (var layer in layers) if (layer == null) { broken = true; break; }
        if (broken)
        {
            layers = new TerrainLayer[LayerNames.Length];
            for (int i = 0; i < layers.Length; i++)
                layers[i] = AssetDatabase.LoadAssetAtPath<TerrainLayer>(Folder + LayerNames[i] + ".terrainlayer");
            foreach (var layer in layers) if (layer == null) return;
            data.terrainLayers = layers;
        }
        foreach (var layer in layers) PrepareLayer(layer);
        foreach (var map in data.alphamapTextures)
        {
            if (map == null) continue;
            map.filterMode = FilterMode.Point;
            map.anisoLevel = 0;
            EditorUtility.SetDirty(map);
        }
        EditorUtility.SetDirty(data);
    }

    public static void PrepareLayer(TerrainLayer layer)
    {
        if (layer == null) return;
        string tile;
        switch (layer.name)
        {
            case "Dirt": case "Wheat": tile = "g_dry_hill"; break;
            case "Road": tile = "g_gravel"; break;
            case "Sunflower": tile = "g_grass_dark"; break;
            case "Ground": tile = "g_grass_mid"; break;
            default: return; // Unrelated terrain layers keep their authored materials.
        }
        var texture = Ps1Style.Tile(tile);
        if (texture == null) throw new System.InvalidOperationException("Missing terrain style tile: " + tile);
        layer.diffuseTexture = texture;
        layer.tileSize = new Vector2(6.25f, 6.25f);
        layer.tileOffset = Vector2.zero;
        layer.diffuseRemapMax = layer.name == "Wheat" ? new Vector4(1.35f, 1.18f, 0.6f, 1f)
            : layer.name == "Road" ? new Vector4(1.7f, 1.6f, 1.25f, 1f) : Vector4.one;
        layer.diffuseRemapMin = Vector4.zero;
        layer.normalMapTexture = null;
        layer.maskMapTexture = null;
        EditorUtility.SetDirty(layer);
    }
}

// Regeneration and builds use the same authoring path as the explicit migration above.
class Ps1TerrainBuildPreparation : IPreprocessBuildWithReport, IProcessSceneWithReport
{
    public int callbackOrder => 0;
    public void OnPreprocessBuild(BuildReport report) => Ps1TerrainGuard.BakeProject();
    public void OnProcessScene(Scene scene, BuildReport report)
    {
        if (report == null) return; // No scene processing when entering Play Mode.
        foreach (var root in scene.GetRootGameObjects())
            foreach (var terrain in root.GetComponentsInChildren<Terrain>(true))
                Ps1TerrainGuard.Prepare(terrain);
    }
}
