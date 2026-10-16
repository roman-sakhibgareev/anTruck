using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

public static class BuildGame
{
    // Menu + batchmode entry: Unity.exe -batchmode -quit -executeMethod BuildGame.Build -logFile build.log
    [MenuItem("Tools/Truck Prototype/Build Windows Player")]
    public static void Build()
    {
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
        var opts = new BuildPlayerOptions
        {
            scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
            locationPathName = "Builds/TruckAnts/TruckAnts.exe",
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None
        };
        var rep = BuildPipeline.BuildPlayer(opts);
        Debug.Log("[BuildGame] " + rep.summary.result + " errors=" + rep.summary.totalErrors + " size=" + rep.summary.totalSize);
        if (Application.isBatchMode) EditorApplication.Exit(rep.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded ? 0 : 1);
    }
}
