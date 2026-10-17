using System;
using System.IO;
using UnityEngine;

// The product name changed from "My project" to "anTruck", which moves both the data folder
// (%USERPROFILE%/AppData/LocalLow/<company>/<product>) and the PlayerPrefs registry key
// (HKCU/Software/<company>/<product>). On the first start under the new name the saves and
// settings are copied over from the old location. Nothing is deleted from the old location,
// and nothing is overwritten in the new one. See Docs/Design/BUILD.md.
public static class LegacyDataMigration
{
    const string OldProduct = "My project";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Run()
    {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        try { CopyFiles(); } catch (Exception e) { Debug.LogWarning($"Legacy data copy failed: {e.Message}"); }
        try { CopyPrefs(); } catch (Exception e) { Debug.LogWarning($"Legacy PlayerPrefs copy failed: {e.Message}"); }
#endif
    }

    static void CopyFiles()
    {
        string dir = Application.persistentDataPath;
        string oldDir = Path.Combine(Path.GetDirectoryName(dir), OldProduct);
        if (Application.productName == OldProduct || !Directory.Exists(oldDir)) return;
        if (Directory.Exists(dir) && Directory.GetFiles(dir, "save*").Length > 0) return;
        Directory.CreateDirectory(dir);
        foreach (string f in Directory.GetFiles(oldDir))
        {
            string name = Path.GetFileName(f);
            if (name == "Player.log" || name == "Player-prev.log") continue;
            string dst = Path.Combine(dir, name);
            if (!File.Exists(dst)) File.Copy(f, dst);
        }
        Debug.Log($"Copied saves from '{oldDir}'.");
    }

    // Registry is not in the compile-time API profile, so it is reached by reflection (Mono player/editor have it).
    static void CopyPrefs()
    {
        if (Application.productName == OldProduct) return;
        var regType = Type.GetType("Microsoft.Win32.Registry, mscorlib") ?? Type.GetType("Microsoft.Win32.Registry, Microsoft.Win32.Registry");
        if (regType == null) return;
        object root = regType.GetField("CurrentUser").GetValue(null);
        var rk = root.GetType();
        string sub = $@"Software\{Application.companyName}\";
        var src = rk.GetMethod("OpenSubKey", new[] { typeof(string) }).Invoke(root, new object[] { sub + OldProduct });
        if (src == null) return;
        var dst = rk.GetMethod("CreateSubKey", new[] { typeof(string) }).Invoke(root, new object[] { sub + Application.productName });
        try
        {
            if ((int)rk.GetProperty("ValueCount").GetValue(dst) > 0) return;
            var names = (string[])rk.GetMethod("GetValueNames").Invoke(src, null);
            var get = rk.GetMethod("GetValue", new[] { typeof(string) });
            var kind = rk.GetMethod("GetValueKind", new[] { typeof(string) });
            var kindType = kind.ReturnType;
            var set = rk.GetMethod("SetValue", new[] { typeof(string), typeof(object), kindType });
            foreach (string n in names)
                set.Invoke(dst, new[] { n, get.Invoke(src, new object[] { n }), kind.Invoke(src, new object[] { n }) });
        }
        finally
        {
            rk.GetMethod("Close").Invoke(src, null);
            rk.GetMethod("Close").Invoke(dst, null);
        }
    }
}
