using UnityEditor;
using UnityEngine;

// Creates Resources/Blood/{BloodSpray,BloodDecal}.mat once. Blood.cs draws with Graphics.DrawMeshInstanced
// on runtime materials; in a player build the Unlit shader's alpha-clip + instancing variants are
// stripped unless a material ASSET using them is part of the build, and the splashes then draw nothing.
// Blood.cs loads these assets (and only sets textures/colours at runtime).
public static class BloodMaterials
{
    const string Folder = "Assets/Resources/Blood";

    [InitializeOnLoadMethod]
    static void Ensure()
    {
        EditorApplication.delayCall += () =>
        {
            Make("BloodSpray", new Color(0.6f, 0.78f, 0.1f));
            Make("BloodDecal", new Color(0.4f, 0.54f, 0.07f));
        };
    }

    static void Make(string name, Color color)
    {
        string path = $"{Folder}/{name}.mat";
        if (AssetDatabase.LoadAssetAtPath<Material>(path) != null) return;
        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) return;
        if (!AssetDatabase.IsValidFolder("Assets/Resources")) AssetDatabase.CreateFolder("Assets", "Resources");
        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/Resources", "Blood");
        var m = new Material(shader) { enableInstancing = true };
        m.SetColor("_BaseColor", color);
        m.SetFloat("_Cull", 0f);
        m.SetFloat("_AlphaClip", 1f);
        m.SetFloat("_Cutoff", 0.5f);
        m.EnableKeyword("_ALPHATEST_ON");
        m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
        AssetDatabase.CreateAsset(m, path);
        AssetDatabase.SaveAssets();
    }
}
