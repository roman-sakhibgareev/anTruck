using UnityEditor;
using UnityEngine;

// PS1 from the origin: materials embedded in model files (FBX / OBJ ...) are converted to Ps1/Lit while the model is
// imported, so a weapon, truck part, ant or prop is PS1 the first time it is ever drawn. No runtime swap exists any more.
// Changing Version reimports every model once (Unity re-runs the postprocessor when GetVersion changes).
public class Ps1ModelPostprocessor : AssetPostprocessor
{
    const uint Version = 4;   // 3: ants are baked (no shader)
    public override uint GetVersion() => Version;

    // ---- Ants: the look is in the model files, no shader. Hard (flat-lit) normals, the 64 px chitin tile projected into the
    // UVs by the dominant axis of each face (what Ps1/Lit did at runtime), a plain Lit material with no gloss. ----
    const float AntTiling = 0.8f;
    bool IsAntFile
    {
        get
        {
            if (!assetPath.StartsWith("Assets/Models/Ants/")) return false;
            string f = System.IO.Path.GetFileName(assetPath);
            return f.StartsWith("A0") || f.StartsWith("A1");
        }
    }

    void OnPreprocessModel()
    {
        if (!IsAntFile) return;
        var mi = (ModelImporter)assetImporter;
        mi.importNormals = ModelImporterNormals.Calculate;
        mi.normalSmoothingAngle = 0f;
    }

    void OnPostprocessModel(GameObject root)
    {
        if (!IsAntFile) return;
        foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true)) ProjectUvs(smr.sharedMesh);
        foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true)) ProjectUvs(mf.sharedMesh);
    }

    static void ProjectUvs(Mesh m)
    {
        if (m == null) return;
        var v = m.vertices; var n = m.normals;
        if (n == null || n.Length != v.Length) { m.RecalculateNormals(); n = m.normals; }
        var uv = new Vector2[v.Length];
        for (int i = 0; i < v.Length; i++)
        {
            float ax = Mathf.Abs(n[i].x), ay = Mathf.Abs(n[i].y), az = Mathf.Abs(n[i].z);
            Vector3 p = v[i] * AntTiling;
            uv[i] = ax >= ay && ax >= az ? new Vector2(p.z, p.y) : ay >= az ? new Vector2(p.x, p.z) : new Vector2(p.x, p.y);
        }
        m.uv = uv;
    }

    void OnPostprocessMaterial(Material material)
    {
        if (!assetPath.StartsWith("Assets/")) return;
        if (IsAntFile) return;   // ants use baked .mat files (AntBake), mapped by material remaps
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

// Ants carry their look in the model files: one plain Lit .mat per ant material (chitin tile, no gloss), mapped onto every
// ant FBX through the importer's material remap. Run by Tools/PS1/Bake Ant Materials (and once automatically).
static class AntBake
{
    const string Folder = "Assets/Models/Ants/", MatFolder = "Assets/Models/Ants/Materials/", Key = "Ps1.AntBake.v1";

    [InitializeOnLoadMethod]
    static void Auto()
    {
        if (EditorPrefs.GetBool(Key + Application.dataPath, false)) return;
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
            Run();
            EditorPrefs.SetBool(Key + Application.dataPath, true);
        };
    }

    [MenuItem("Tools/PS1/Bake Ant Materials")]
    public static void Run()
    {
        var lit = Shader.Find("Universal Render Pipeline/Lit");
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Resources/Style/chitin.png");
        if (lit == null || tex == null) { Debug.LogError("[PS1] AntBake: Lit shader or chitin.png missing"); return; }
        if (!AssetDatabase.IsValidFolder(MatFolder.TrimEnd('/'))) AssetDatabase.CreateFolder("Assets/Models/Ants", "Materials");
        int mats = 0, models = 0;
        var made = new System.Collections.Generic.Dictionary<string, Material>();
        foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { Folder.TrimEnd('/') }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            string f = System.IO.Path.GetFileName(path);
            if (!(f.StartsWith("A0") || f.StartsWith("A1"))) continue;
            var imp = AssetImporter.GetAtPath(path) as ModelImporter;
            if (imp == null) continue;
            bool changed = false;
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                var src = o as Material;
                if (src == null) continue;
                string name = src.name;
                if (!made.TryGetValue(name, out var mat))
                {
                    string mp = MatFolder + name + ".mat";
                    mat = AssetDatabase.LoadAssetAtPath<Material>(mp);
                    if (mat == null) { mat = new Material(lit) { name = name }; AssetDatabase.CreateAsset(mat, mp); }
                    Ps1Style.PickTile(name, out var tile, out _, out _);
                    mat.shader = lit;
                    Color col = src.HasProperty("_BaseColor") ? src.GetColor("_BaseColor") : src.HasProperty("_Color") ? src.GetColor("_Color") : Color.white;
                    mat.SetColor("_BaseColor", col);
                    mat.SetTexture("_BaseMap", tile == "chitin" ? tex : null);
                    mat.SetFloat("_Smoothness", 0f); mat.SetFloat("_Metallic", 0f);
                    mat.SetFloat("_SpecularHighlights", 0f); mat.SetFloat("_EnvironmentReflections", 0f);
                    mat.EnableKeyword("_SPECULARHIGHLIGHTS_OFF"); mat.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
                    if (src.HasProperty("_EmissionColor") && src.IsKeywordEnabled("_EMISSION")) { mat.EnableKeyword("_EMISSION"); mat.SetColor("_EmissionColor", src.GetColor("_EmissionColor")); }
                    EditorUtility.SetDirty(mat);
                    made[name] = mat; mats++;
                }
                imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), name), mat);
                changed = true;
            }
            if (changed) { imp.SaveAndReimport(); models++; }
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"[PS1] AntBake: {mats} ant materials, {models} models remapped");
    }
}
