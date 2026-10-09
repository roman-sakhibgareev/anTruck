using UnityEngine;

// Version label shown on the main and pause menus so testers can say which build they run.
// The stamp (date + git hash) is written to Resources/BuildInfo.txt by Editor/BuildStamp.cs
// before every player build; in the Editor it falls back to "editor".
public static class BuildInfo
{
    static string label;

    public static string Label
    {
        get
        {
            if (label != null) return label;
            var stamp = Resources.Load<TextAsset>("BuildInfo");
            string tail = stamp != null && !string.IsNullOrWhiteSpace(stamp.text) ? stamp.text.Trim() : "editor";
            label = $"v{Application.version} · {tail}";
            return label;
        }
    }
}
