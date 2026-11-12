using UnityEditor;
using UnityEngine;

// PS1 from the origin: materials embedded in model files (FBX / OBJ ...) are converted to Ps1/Lit while the model is
// imported, so a weapon, truck part, ant or prop is PS1 the first time it is ever drawn. No runtime swap exists any more.
// Changing Version reimports every model once (Unity re-runs the postprocessor when GetVersion changes).
public class Ps1ModelPostprocessor : AssetPostprocessor
{
    const uint Version = 1;
    public override uint GetVersion() => Version;

    void OnPostprocessMaterial(Material material)
    {
        if (!assetPath.StartsWith("Assets/")) return;
        Ps1Style.Convert(material);
    }
}

// One-time pass: every project .mat on a Lit shader becomes Ps1/Lit (what the old runtime sweep did to them each session).
// Runs once per project (EditorPrefs key), later new materials are converted by Tools/PS1/Convert ALL Project Materials.
[InitializeOnLoad]
static class Ps1BornOnce
{
    const string Key = "Ps1.BornMaterials.v1";

    static Ps1BornOnce()
    {
        if (EditorPrefs.GetBool(Key + Application.dataPath, false)) return;
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
            if (Ps1Style.Shader == null) return;
            int n = Ps1MaterialConverter.ConvertFolder("Assets");
            AssetDatabase.SaveAssets();
            EditorPrefs.SetBool(Key + Application.dataPath, true);
            Debug.Log($"[PS1] born-PS1 pass: converted {n} project materials");
        };
    }
}
