using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// Fills Assets/Resources/MenuScenery.asset with the Blender props the main menu backdrop shows
// (happy village and fields, then the infested village).
public static class MenuSceneryBuilder
{
    const string AssetPath = "Assets/Resources/MenuScenery.asset";
    const string PropFolder = "Assets/Models/Props";

    [MenuItem("Tools/Truck Prototype/Build Menu Scenery")]
    public static void Build()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Resources")) AssetDatabase.CreateFolder("Assets", "Resources");
        var scenery = AssetDatabase.LoadAssetAtPath<MenuScenery>(AssetPath);
        if (scenery == null)
        {
            scenery = ScriptableObject.CreateInstance<MenuScenery>();
            AssetDatabase.CreateAsset(scenery, AssetPath);
        }
        scenery.happyHouses = Load("House_Wooden_Izba", "House_Khata_Thatch", "House_Khata_Slate", "House_Brick_Soviet");
        scenery.happyTrees = Load("Tree_Apple", "Tree_Birch_A", "Tree_Oak", "Tree_Cherry", "Tree_Poplar", "Tree_Willow");
        scenery.happyFields = Load("Wheat_Patch", "Sunflowers", "Corn_Patch", "Flowers_Bed");
        scenery.happyExtras = Load("Fence_Picket_Section", "Pump_Kolonka", "Clothesline_Laundry", "Rain_Barrel", "Beehives_Row", "Banya_Bathhouse", "Swing_Set");
        scenery.infestedHouses = Load("House_Brick_Infested", "House_Khata_Infested", "House_Ruined_Infested", "Barn_Infested");
        scenery.infestedTrees = Load("Tree_Dead_Infested", "Tree_Birch_Infested", "Tree_Dead");
        scenery.infestedExtras = Load("Infest_Mound_Medium", "Infest_Mound_Small", "Infest_Hole_Entrance", "Infest_Ground_Patch", "Car_VAZ_Infested", "Tractor_Infested", "Well_Infested", "Fence_Picket_Infested", "Rock_Large_Infested", "Infest_Wall_Crust", "Van_UAZ_Infested");
        EditorUtility.SetDirty(scenery);
        AssetDatabase.SaveAssets();
        Debug.Log("Menu scenery built: " + AssetPath);
    }

    static GameObject[] Load(params string[] names)
    {
        var list = new List<GameObject>();
        foreach (var n in names)
        {
            GameObject found = null;
            foreach (var guid in AssetDatabase.FindAssets(n + " t:Model", new[] { PropFolder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (System.IO.Path.GetFileNameWithoutExtension(path) != n) continue;
                found = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                break;
            }
            if (found != null) list.Add(found);
            else Debug.LogWarning("Menu scenery: model not found: " + n);
        }
        return list.ToArray();
    }
}
