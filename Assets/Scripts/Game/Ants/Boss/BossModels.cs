using UnityEngine;

// Registry of the boss model prefabs (Resources/BossModels.asset, built by Editor/BossModelsBuilder). Index = (int)BossKind.
// A missing entry falls back to BossPlaceholder.
public class BossModels : ScriptableObject
{
    public GameObject[] prefabs = new GameObject[BossDefs.Count];

    static BossModels cached;
    public static GameObject Get(BossKind kind)
    {
        if (cached == null) cached = Resources.Load<BossModels>("BossModels");
        int i = (int)kind;
        return cached != null && cached.prefabs != null && i < cached.prefabs.Length ? cached.prefabs[i] : null;
    }
}
