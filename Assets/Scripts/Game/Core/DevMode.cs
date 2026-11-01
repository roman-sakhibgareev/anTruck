using System;
using UnityEngine;

// Gate for the developer tools (F1 debug overlay, F2/F4 time speed, F3 driving tuning, F5 coords).
// On in the Editor and in Development builds; in a release build only when the game is started
// with the "-dev" command-line argument (tester builds keep the tools without a separate build).
public static class DevMode
{
    static bool? enabled;

    public static bool Enabled
    {
        get
        {
            if (enabled.HasValue) return enabled.Value;
            bool on = Application.isEditor || Debug.isDebugBuild;
            if (!on)
            {
                foreach (var arg in Environment.GetCommandLineArgs())
                    if (string.Equals(arg, "-dev", StringComparison.OrdinalIgnoreCase)) { on = true; break; }
            }
            enabled = on;
            return on;
        }
    }
}
