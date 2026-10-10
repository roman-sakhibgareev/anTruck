using System.Collections.Generic;
using UnityEngine;

// First launch: borderless fullscreen at the monitor's native resolution. After that Unity remembers
// whatever the player picks in Settings. Also provides the resolution list for the Settings row.
public static class ScreenSetup
{
    const string InitKey = "screen.init";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Init()
    {
        if (Application.isEditor || PlayerPrefs.GetInt(InitKey, 0) != 0) return;
        PlayerPrefs.SetInt(InitKey, 1);
        var d = Screen.currentResolution;
        Screen.SetResolution(d.width, d.height, FullScreenMode.FullScreenWindow);
    }

    public static List<Vector2Int> Resolutions()
    {
        var list = new List<Vector2Int>();
        // Only modes with the monitor's own aspect ratio (no stretched/odd modes).
        float native = (float)Display.main.systemWidth / Display.main.systemHeight;
        foreach (var r in Screen.resolutions)
        {
            if (r.width < 1024 || r.height < 576) continue;
            if (Mathf.Abs((float)r.width / r.height - native) > 0.02f) continue;
            var v = new Vector2Int(r.width, r.height);
            if (!list.Contains(v)) list.Add(v);
        }
        // Windows reports only a few modes; add the usual heights at the same aspect, up to native.
        int nativeH = Display.main.systemHeight;
        foreach (int h in new[] { 576, 720, 810, 900, 1080, 1200, 1440, 1600, 1800, 2160 })
        {
            int w = Mathf.RoundToInt(h * native / 2f) * 2;
            if (h > nativeH || w < 1024) continue;
            var v = new Vector2Int(w, h);
            if (!list.Contains(v)) list.Add(v);
        }
        var cur = new Vector2Int(Screen.width, Screen.height);
        if (!list.Contains(cur)) list.Add(cur);
        list.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
        return list;
    }

    public static void NextResolution()
    {
        var list = Resolutions();
        int i = list.IndexOf(new Vector2Int(Screen.width, Screen.height));
        var n = list[(i + 1) % list.Count];
        Screen.SetResolution(n.x, n.y, Screen.fullScreenMode);
    }

    public static void ToggleFullscreen()
    {
        bool full = Screen.fullScreenMode != FullScreenMode.Windowed;
        if (full)
            Screen.SetResolution(Mathf.Min(Screen.width, 1920), Mathf.Min(Screen.height, 1080), FullScreenMode.Windowed);
        else
        {
            var d = Screen.currentResolution;
            Screen.SetResolution(d.width, d.height, FullScreenMode.FullScreenWindow);
        }
    }
}
