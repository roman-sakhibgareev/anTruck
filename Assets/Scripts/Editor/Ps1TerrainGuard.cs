using UnityEditor;
using UnityEngine;

// Play Mode runs without a domain reload, so state left by a play session that ended badly stays in the Editor.
// Repair the shared terrain layers whenever play is entered or left (see Ps1WorldApplier.RepairLayers).
[InitializeOnLoad]
static class Ps1TerrainGuard
{
    static Ps1TerrainGuard()
    {
        EditorApplication.playModeStateChanged += s =>
        {
            if (s != PlayModeStateChange.EnteredEditMode && s != PlayModeStateChange.ExitingEditMode) return;
            foreach (var t in Object.FindObjectsByType<Terrain>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                Ps1WorldApplier.RepairLayers(t.terrainData);
        };
    }
}
