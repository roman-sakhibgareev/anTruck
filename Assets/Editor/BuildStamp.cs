using System;
using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

// Writes Assets/Resources/BuildInfo.txt ("2026-10-10 14:32 · 9ca42b2") before each player build.
public class BuildStamp : IPreprocessBuildWithReport
{
    public int callbackOrder => 0;

    public void OnPreprocessBuild(BuildReport report)
    {
        string hash = "nogit";
        try
        {
            var p = Process.Start(new ProcessStartInfo("git", "rev-parse --short HEAD")
            {
                RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true
            });
            string o = p.StandardOutput.ReadToEnd().Trim();
            p.WaitForExit(3000);
            if (!string.IsNullOrEmpty(o)) hash = o;
        }
        catch (Exception) { }

        Directory.CreateDirectory("Assets/Resources");
        File.WriteAllText("Assets/Resources/BuildInfo.txt", $"{DateTime.Now:yyyy-MM-dd HH:mm} · {hash}");
        AssetDatabase.ImportAsset("Assets/Resources/BuildInfo.txt");
    }
}
