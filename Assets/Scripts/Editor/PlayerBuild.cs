using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Windows standalone release build: Tools > Truck Prototype > Build Windows Player.
// Output: Builds/anTruck/anTruck.exe. See Docs/Design/BUILD.md.
public static class PlayerBuild
{
    // Shaders that code creates via Shader.Find: they are not referenced by any asset, so a player
    // build would drop them and the runtime materials would turn pink/invisible.
    static readonly string[] RuntimeShaders =
    {
        "Ps1/Lit", "Ps1/Post", "Ps1/Nvg", "Ps1/Sky",
        "Universal Render Pipeline/Lit", "Universal Render Pipeline/Unlit",
        "Universal Render Pipeline/Particles/Unlit", "Sprites/Default", "Unlit/Transparent Cutout",
    };

    [MenuItem("Tools/Truck Prototype/Build Windows Player")]
    public static void Build() => Run();

    // Development build for measuring (profiler-capable, runs RocketStressAuto with -rocketstress): Builds/perf/anTruck.exe, never zipped.
    // Same with the IL2CPP scripting backend (project setting is restored afterwards): Builds/perf_il2cpp/anTruck.exe.
    public static string RunPerfIl2cpp()
    {
        var target = UnityEditor.Build.NamedBuildTarget.Standalone;
        var old = PlayerSettings.GetScriptingBackend(target);
        try
        {
            PlayerSettings.SetScriptingBackend(target, ScriptingImplementation.IL2CPP);
            return Run("Builds/perf_il2cpp/anTruck.exe", BuildOptions.Development);
        }
        finally { PlayerSettings.SetScriptingBackend(target, old); }
    }

    public static string RunPerf() => Run("Builds/perf/anTruck.exe", BuildOptions.Development);

    public static string Run(string path = "Builds/anTruck/anTruck.exe", BuildOptions buildOptions = BuildOptions.None)
    {
        EnsureAlwaysIncludedShaders();
        // Grass needs prefab-asset detail prototypes on the terrain (runtime ones draw nothing in a player).
        var terrainData = AssetDatabase.LoadAssetAtPath<TerrainData>("Assets/Prototype/Terrain/MapTerrain.asset");
        if (terrainData != null)
        {
            FoliageBaker.Bake(terrainData);
            AssetDatabase.SaveAssets();
        }
        string stamp = DateTime.Now.ToString("yyyy-MM-dd") + " " + GitHash();
        File.WriteAllText("Assets/Resources/BuildInfo.txt", stamp);
        AssetDatabase.ImportAsset("Assets/Resources/BuildInfo.txt");

        var scenes = new System.Collections.Generic.List<string>();
        foreach (var s in EditorBuildSettings.scenes) if (s.enabled) scenes.Add(s.path);
        var opts = new BuildPlayerOptions
        {
            scenes = scenes.ToArray(),
            locationPathName = path,
            target = BuildTarget.StandaloneWindows64,
            options = buildOptions,
        };
        var report = BuildPipeline.BuildPlayer(opts);
        string res = report.summary.result + " size=" + (report.summary.totalSize / (1024 * 1024)) + "MB errors=" + report.summary.totalErrors + " time=" + report.summary.totalTime;
        Debug.Log("[PlayerBuild] " + res);
        return res;
    }

    public static void EnsureAlwaysIncludedShaders()
    {
        var gs = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>("ProjectSettings/GraphicsSettings.asset");
        var so = new SerializedObject(gs);
        var arr = so.FindProperty("m_AlwaysIncludedShaders");
        foreach (var name in RuntimeShaders)
        {
            var sh = Shader.Find(name);
            if (sh == null) { Debug.LogWarning("[PlayerBuild] shader not found: " + name); continue; }
            bool have = false;
            for (int i = 0; i < arr.arraySize; i++)
                if (arr.GetArrayElementAtIndex(i).objectReferenceValue == sh) { have = true; break; }
            if (have) continue;
            arr.InsertArrayElementAtIndex(arr.arraySize);
            arr.GetArrayElementAtIndex(arr.arraySize - 1).objectReferenceValue = sh;
        }
        so.ApplyModifiedPropertiesWithoutUndo();
        AssetDatabase.SaveAssets();
    }

    static string GitHash()
    {
        try
        {
            var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("git", "rev-parse --short HEAD")
                { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true });
            string o = p.StandardOutput.ReadToEnd().Trim(); p.WaitForExit(); return o;
        }
        catch { return "nogit"; }
    }
}
