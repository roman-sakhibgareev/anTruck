using UnityEditor;
using UnityEngine;

// Creates Resources/Fx/TyreTrack.mat once: URP Unlit, transparent, instanced. The tyre marks and the blood cloud draw
// with Graphics.DrawMeshInstanced on runtime materials; in a player build the Unlit shader's transparent + instancing
// variants are stripped unless a material ASSET using them is part of the build, and the marks then come out as black
// strips (opaque fallback). TyreTracks / Blood load this asset as the template for their runtime materials.
public static class FxMaterials
{
    const string Path = "Assets/Resources/Fx/TyreTrack.mat";

    [InitializeOnLoadMethod]
    static void Ensure()
    {
        EditorApplication.delayCall += () =>
        {
            if (AssetDatabase.LoadAssetAtPath<Material>(Path) != null) return;
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) return;
            if (!AssetDatabase.IsValidFolder("Assets/Resources")) AssetDatabase.CreateFolder("Assets", "Resources");
            if (!AssetDatabase.IsValidFolder("Assets/Resources/Fx")) AssetDatabase.CreateFolder("Assets/Resources", "Fx");
            var m = new Material(shader) { enableInstancing = true, name = "TyreTrack" };
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetFloat("_Cull", 0f);
            m.SetFloat("_ZWrite", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent - 10;
            AssetDatabase.CreateAsset(m, Path);
            AssetDatabase.SaveAssets();
        };
    }
}
