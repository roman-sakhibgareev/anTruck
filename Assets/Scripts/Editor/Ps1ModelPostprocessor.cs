using UnityEditor;
using UnityEngine;

// PS1 look baked into the models (no shader at runtime): every FBX under Assets/Models and Assets/Resources gets hard
// (flat-lit) normals, the 64 px style tile projected into its UVs by the dominant axis of each face (submeshes whose
// material has no texture of its own), and plain Lit materials without gloss (ModelBake, mapped by material remaps).
// Changing Version reimports every model once.
public class Ps1ModelPostprocessor : AssetPostprocessor
{
    const uint Version = 8;   // 8: project UVs also when the remapped baked material already carries the style tile
    public override uint GetVersion() => Version;

    public static bool IsBakedPath(string path)
    {
        if (!path.EndsWith(".fbx", System.StringComparison.OrdinalIgnoreCase)) return false;
        return path.StartsWith("Assets/Models/") || path.StartsWith("Assets/Resources/");
    }
    bool IsBaked => IsBakedPath(assetPath);

    // The style tiles and baked stripe tiles are pixel art: point filtered, no mips, uncompressed.
    void OnPreprocessTexture()
    {
        if (!assetPath.StartsWith("Assets/Resources/Style/")) return;
        var ti = (TextureImporter)assetImporter;
        ti.filterMode = FilterMode.Point; ti.mipmapEnabled = false; ti.npotScale = TextureImporterNPOTScale.None;
        ti.textureCompression = TextureImporterCompression.Uncompressed; ti.wrapMode = TextureWrapMode.Repeat;
    }

    void OnPreprocessModel()
    {
        if (!IsBaked) return;
        var mi = (ModelImporter)assetImporter;
        mi.importNormals = ModelImporterNormals.Calculate;
        mi.normalSmoothingAngle = 0f;
    }

    void OnPostprocessModel(GameObject root)
    {
        if (!IsBaked) return;
        foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true)) ProjectUvs(smr.sharedMesh, smr.sharedMaterials);
        foreach (var mr in root.GetComponentsInChildren<MeshRenderer>(true))
        {
            var mf = mr.GetComponent<MeshFilter>();
            if (mf != null) ProjectUvs(mf.sharedMesh, mr.sharedMaterials);
        }
    }

    // Per submesh: the tile of its material name (Ps1Style.PickTile), projected by the dominant axis of the vertex normal.
    // Top faces map u = z (the body axis), so baked stripes run across the body. Textured / glow materials keep their UVs.
    static void ProjectUvs(Mesh m, Material[] mats)
    {
        if (m == null || mats == null) return;
        var v = m.vertices; var n = m.normals;
        if (n == null || n.Length != v.Length) { m.RecalculateNormals(); n = m.normals; }
        var uv = m.uv;
        if (uv == null || uv.Length != v.Length) uv = new Vector2[v.Length];
        bool any = false;
        for (int s = 0; s < m.subMeshCount; s++)
        {
            var mat = s < mats.Length ? mats[s] : null;
            if (mat == null) continue;
            // A texture of its own keeps its UVs; the baked style tile (remapped material) does not count as one.
            var own = mat.HasProperty("_BaseMap") ? mat.GetTexture("_BaseMap") : null;
            if (own != null && !AssetDatabase.GetAssetPath(own).StartsWith("Assets/Resources/Style/")) continue;
            Ps1Style.PickTile(mat.name, out var tile, out float tiling, out _);
            if (tile == null) continue;
            foreach (int i in m.GetIndices(s))
            {
                float ax = Mathf.Abs(n[i].x), ay = Mathf.Abs(n[i].y), az = Mathf.Abs(n[i].z);
                Vector3 p = v[i] * (tiling * 0.5f);   // the baked tile texture covers 2x2 tile periods
                uv[i] = ax >= ay && ax >= az ? new Vector2(p.z, p.y) : ay >= az ? new Vector2(p.z, p.x) : new Vector2(p.x, p.y);
            }
            any = true;
        }
        if (any) m.uv = uv;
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

// Every model carries its look: one plain Lit .mat per distinct source material (same colour / texture / surface settings,
// style tile when it has no texture, Smoothness 0, no specular), mapped onto the FBX through the importer's material remap.
// Run by Tools/PS1/Bake Model Materials (and once automatically).
static class ModelBake
{
    const string MatFolder = "Assets/Models/Baked/", Key = "Ps1.ModelBake.v1";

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

    static string Safe(string s)
    {
        foreach (char c in System.IO.Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
        return s;
    }

    [MenuItem("Tools/PS1/Bake Model Materials")]
    public static void Run()
    {
        var lit = Shader.Find("Universal Render Pipeline/Lit");
        if (lit == null) { Debug.LogError("[PS1] ModelBake: URP Lit shader not found"); return; }
        GenGrunge();
        GenStripes();
        if (!AssetDatabase.IsValidFolder("Assets/Models/Baked")) AssetDatabase.CreateFolder("Assets/Models", "Baked");
        int mats = 0, models = 0;
        var made = new System.Collections.Generic.Dictionary<string, Material>();
        var paths = new System.Collections.Generic.List<string>();
        foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { "Assets/Models", "Assets/Resources" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (Ps1ModelPostprocessor.IsBakedPath(path)) paths.Add(path);
        }
        try
        {
            AssetDatabase.StartAssetEditing();
            for (int pi = 0; pi < paths.Count; pi++)
            {
                string path = paths[pi];
                if (EditorUtility.DisplayCancelableProgressBar("PS1 bake", path, (float)pi / paths.Count)) break;
                var imp = AssetImporter.GetAtPath(path) as ModelImporter;
                if (imp == null) continue;
                bool changed = false;
                foreach (var o in AssetDatabase.LoadAllAssetsAtPath(path))
                {
                    var src = o as Material;
                    if (src == null) continue;
                    var bm = Bake(src, lit, made, ref mats);
                    if (bm == null) continue;
                    imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), src.name), bm);
                    changed = true;
                }
                if (changed) { imp.SaveAndReimport(); models++; }
            }
        }
        finally { AssetDatabase.StopAssetEditing(); EditorUtility.ClearProgressBar(); }
        AssetDatabase.SaveAssets();
        Debug.Log($"[PS1] ModelBake: {mats} baked materials, {models} models remapped");
    }

    static Material Bake(Material src, Shader lit, System.Collections.Generic.Dictionary<string, Material> made, ref int count)
    {
        // a project .mat (already external or baked) is left alone
        if (AssetDatabase.GetAssetPath(src).EndsWith(".mat")) return null;
        Texture own = src.HasProperty("_BaseMap") ? src.GetTexture("_BaseMap") : src.HasProperty("_MainTex") ? src.GetTexture("_MainTex") : null;
        Color col = src.HasProperty("_BaseColor") ? src.GetColor("_BaseColor") : src.HasProperty("_Color") ? src.GetColor("_Color") : Color.white;
        Ps1Style.PickTile(src.name, out var tile, out _, out _);
        var tileTex = own == null && tile != null ? AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Resources/Style/" + tile + "_g.png") : null;
        bool emis = src.HasProperty("_EmissionColor") && src.IsKeywordEnabled("_EMISSION");
        Color ec = emis ? src.GetColor("_EmissionColor") : Color.black;
        float surf = src.HasProperty("_Surface") ? src.GetFloat("_Surface") : 0f;
        string key = Safe(src.name) + "_" + ColorUtility.ToHtmlStringRGBA(col) + (own != null ? "_T" + Safe(own.name) : "") + (emis ? "_E" + ColorUtility.ToHtmlStringRGB(ec) : "") + (surf > 0.5f ? "_A" : "");
        if (made.TryGetValue(key, out var m)) return m;
        string mp = MatFolder + key + ".mat";
        m = AssetDatabase.LoadAssetAtPath<Material>(mp);
        if (m == null) { m = new Material(src); m.name = key; AssetDatabase.CreateAsset(m, mp); }
        m.CopyPropertiesFromMaterial(src);
        m.shader = lit;
        m.SetColor("_BaseColor", Grade(col));
        m.SetTexture("_BaseMap", own != null ? own : tileTex);
        m.SetTextureScale("_BaseMap", Vector2.one);
        m.SetTextureOffset("_BaseMap", Vector2.zero);
        m.SetFloat("_Smoothness", 0f);
        m.SetFloat("_Metallic", 0f);
        m.SetFloat("_SpecularHighlights", 0f);
        m.SetFloat("_EnvironmentReflections", 0f);
        m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
        m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
        EditorUtility.SetDirty(m);
        made[key] = m;
        count++;
        return m;
    }



    // The old runtime shader graded its light (saturation 1.4, crushed darks, flat lambert); the baked look carries
    // the same grade in the material colour: more saturated, slightly darker.
    public static Color Grade(Color c)
    {
        float l = c.r * 0.299f + c.g * 0.587f + c.b * 0.114f;
        const float sat = 1.3f, dark = 1.12f;
        float R(float v) => Mathf.Pow(Mathf.Clamp01(l + (v - l) * sat), dark);
        return new Color(R(c.r), R(c.g), R(c.b), c.a);
    }

    // Baked materials keep their source colour in the file name (..._RRGGBBAA[_T..][_E..][_A]): regrade them from it.
    [MenuItem("Tools/PS1/Regrade Baked Materials")]
    public static void Regrade()
    {
        int n = 0;
        var rx = new System.Text.RegularExpressions.Regex(@"_([0-9A-F]{8})(?:_[TEA].*)?$");
        foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { MatFolder.TrimEnd('/') }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var mt = rx.Match(System.IO.Path.GetFileNameWithoutExtension(path));
            if (!mt.Success) continue;
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null || !ColorUtility.TryParseHtmlString("#" + mt.Groups[1].Value, out var col)) continue;
            m.SetColor("_BaseColor", Grade(col));
            EditorUtility.SetDirty(m); n++;
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"[PS1] Regrade: {n} baked materials");
    }

    // 64 px version of each 32 px tile: 2x2 tile periods with the chunky per-cell brightness grunge baked in
    // (what Ps1/Lit did at runtime: +-35 % per 4 px cell, 4 px = 0.6 m at 0.2 tiles/m).
    public static void GenGrunge()
    {
        foreach (var name in new[] { "chitin", "dirt", "ground", "paint", "siding" })
        {
            string sp = $"Assets/Resources/Style/{name}.png";
            if (!System.IO.File.Exists(sp)) continue;
            var src = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            ImageConversion.LoadImage(src, System.IO.File.ReadAllBytes(sp));
            int w = src.width, h = src.height;
            var px = src.GetPixels();
            var o = new Texture2D(w * 2, h * 2, TextureFormat.RGBA32, false);
            var rng = new System.Random(name.GetHashCode() & 0x7fffffff);
            var cell = new float[(w * 2 / 4) * (h * 2 / 4)];
            for (int i = 0; i < cell.Length; i++) cell[i] = 1f + ((float)rng.NextDouble() - 0.5f) * 2f * 0.35f;
            for (int y = 0; y < h * 2; y++)
                for (int x = 0; x < w * 2; x++)
                {
                    Color c = px[(y % h) * w + (x % w)];
                    float g = cell[(y / 4) * (w * 2 / 4) + (x / 4)];
                    o.SetPixel(x, y, new Color(Mathf.Clamp01(c.r * g), Mathf.Clamp01(c.g * g), Mathf.Clamp01(c.b * g), 1f));
                }
            o.Apply();
            System.IO.File.WriteAllBytes($"Assets/Resources/Style/{name}_g.png", o.EncodeToPNG());
            Object.DestroyImmediate(o); Object.DestroyImmediate(src);
        }
        AssetDatabase.Refresh();
    }

    // Baked materials made before grunge existed still point at the plain 32 px tiles: switch them to the _g versions.
    [MenuItem("Tools/PS1/Apply Baked Grunge Tiles")]
    public static void ApplyGrunge()
    {
        GenGrunge();
        int n = 0;
        foreach (var name in new[] { "chitin", "dirt", "ground", "paint", "siding" })
        {
            var plain = AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/Resources/Style/{name}.png");
            var g = AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/Resources/Style/{name}_g.png");
            if (plain == null || g == null) continue;
            foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { MatFolder.TrimEnd('/') }))
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
                if (m != null && m.HasProperty("_BaseMap") && m.GetTexture("_BaseMap") == plain) { m.SetTexture("_BaseMap", g); EditorUtility.SetDirty(m); n++; }
            }
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"[PS1] ApplyGrunge: {n} baked materials switched to grunge tiles");
    }

    // Striped copies of the chitin tile: one per evolution tier and phase variant (what the shader painted at runtime).
    static void GenStripes()
    {
        const string Dir = "Assets/Resources/Style/Stripes";
        if (!AssetDatabase.IsValidFolder(Dir)) AssetDatabase.CreateFolder("Assets/Resources/Style", "Stripes");
        var src = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        ImageConversion.LoadImage(src, System.IO.File.ReadAllBytes("Assets/Resources/Style/chitin_g.png"));
        int w = src.width, h = src.height;
        var px = src.GetPixels();
        for (int tier = 1; tier <= Evolution.MaxTier; tier++)
            for (int v = 0; v < AntStripes.Variants; v++)
            {
                Color sc = Evolution.StripeColor(tier);
                float cov = Evolution.StripeCoverage(tier), phase = (v * 0.37f) % 1f;
                var o = new Texture2D(w, h, TextureFormat.RGBA32, false);
                var op = new Color[px.Length];
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        Color c = px[y * w + x];
                        float u = (float)x / w + phase;
                        if (u - Mathf.Floor(u) < cov)
                        {
                            c = Color.Lerp(c, new Color(sc.r, sc.g, sc.b) * (0.3f + c.grayscale * 1.2f), 0.85f);
                            c.a = 1f;
                        }
                        op[y * w + x] = c;
                    }
                o.SetPixels(op);
                System.IO.File.WriteAllBytes($"{Dir}/chitin_t{tier}_v{v}.png", o.EncodeToPNG());
                Object.DestroyImmediate(o);
            }
        Object.DestroyImmediate(src);
        AssetDatabase.Refresh();
    }
}
