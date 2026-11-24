using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering.Universal;

// Runtime-created features used to leave null references in these renderer assets after reload.
// Store the feature with its renderer so scene reloads and builds use the same valid reference.
public class Ps1PostFeatureSetup : IPreprocessBuildWithReport
{
    public int callbackOrder => 0;

    [InitializeOnLoadMethod]
    static void ScheduleRepair() => EditorApplication.delayCall += RepairWhenReady;

    static void RepairWhenReady()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (EditorApplication.isCompiling || EditorApplication.isUpdating)
        {
            EditorApplication.delayCall += RepairWhenReady;
            return;
        }
        RepairAll();
    }

    public void OnPreprocessBuild(BuildReport report) => RepairAll();

    [MenuItem("Tools/PS1/Repair Post Features")]
    public static void RepairAll()
    {
        Repair("Assets/Settings/PC_Renderer.asset");
        Repair("Assets/Settings/Mobile_Renderer.asset");
    }

    static void Repair(string path)
    {
        var data = AssetDatabase.LoadAssetAtPath<ScriptableRendererData>(path);
        if (data == null) return;
        var serialized = new SerializedObject(data);
        var features = serialized.FindProperty("m_RendererFeatures");
        var map = serialized.FindProperty("m_RendererFeatureMap");
        if (features == null || map == null)
            throw new BuildFailedException($"Cannot repair {path}: URP renderer feature map is unavailable.");

        bool changed = false;
        for (int i = features.arraySize - 1; i >= 0; i--)
        {
            if (features.GetArrayElementAtIndex(i).objectReferenceValue != null) continue;
            // A nonzero id may belong to a real missing feature. Preserve it for diagnosis.
            if (i < map.arraySize && map.GetArrayElementAtIndex(i).longValue != 0) continue;
            features.DeleteArrayElementAtIndex(i);
            if (i < map.arraySize) map.DeleteArrayElementAtIndex(i);
            changed = true;
        }
        if (changed) serialized.ApplyModifiedPropertiesWithoutUndo();

        if (!data.rendererFeatures.Exists(feature => feature is Ps1PostFeature))
        {
            var feature = ScriptableObject.CreateInstance<Ps1PostFeature>();
            feature.name = "Ps1Post";
            feature.hideFlags = HideFlags.HideInHierarchy;
            AssetDatabase.AddObjectToAsset(feature, data);
            data.rendererFeatures.Add(feature);
            changed = true;
        }
        if (!changed) return;

        // Rebuild local ids together with the feature list, preserving all other renderer settings.
        serialized.Update();
        map = serialized.FindProperty("m_RendererFeatureMap");
        map.arraySize = data.rendererFeatures.Count;
        for (int i = 0; i < data.rendererFeatures.Count; i++)
        {
            long localId = map.GetArrayElementAtIndex(i).longValue;
            if (data.rendererFeatures[i] != null)
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(data.rendererFeatures[i], out string _, out localId);
            map.GetArrayElementAtIndex(i).longValue = localId;
        }
        serialized.ApplyModifiedPropertiesWithoutUndo();
        data.SetDirty();
        EditorUtility.SetDirty(data);
        AssetDatabase.SaveAssetIfDirty(data);
    }
}
