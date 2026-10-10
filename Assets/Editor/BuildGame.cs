using UnityEditor;
using UnityEngine;

public static class BuildGame
{
    [MenuItem("Tools/Truck Prototype/Build Windows Player")]
    public static void Build()
    {
        var opts = new BuildPlayerOptions
        {
            scenes = new[] { "Assets/Scenes/SampleScene.unity" },
            locationPathName = "F:/unity/Builds/AntTruck/AntTruck.exe",
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None
        };
        var rep = BuildPipeline.BuildPlayer(opts);
        Debug.Log("[BuildGame] " + rep.summary.result + " errors=" + rep.summary.totalErrors + " size=" + rep.summary.totalSize);
    }
}
