// Automatic targeting mode of the truck weapons (keys Ctrl+1 / Ctrl+2 / Ctrl+3). Docs/Design/TARGET_MODES.md.
public enum TargetMode { Closest = 0, Fattest = 1, Weakest = 2 }

public static class TargetModes
{
    // Bumped on every change so weapons drop their current pick and choose again.
    public static int Version { get; private set; }

    public static TargetMode Current
    {
        get { return GameSettings.TargetMode; }
        set
        {
            if (GameSettings.TargetMode == value) return;
            GameSettings.TargetMode = value;
            Version++;
        }
    }

    public static string Name(TargetMode m) => m == TargetMode.Fattest ? "САМЫЙ ЖИРНЫЙ" : m == TargetMode.Weakest ? "СЛАБЫЙ" : "БЛИЖАЙШИЙ";
}
