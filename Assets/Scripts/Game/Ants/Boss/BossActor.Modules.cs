using UnityEngine;

public partial class BossActor
{
    // A module attached to another module leaves with its parent (the horn on
    // Ironback's shield). It must stop providing armour/attacks and must not be
    // detached again as a second rigidbody when the boss dies.
    void ReleaseNestedModules(Transform parent)
    {
        foreach (var child in modules)
        {
            if (child.broken || child.node == null || child.node == parent || !child.node.IsChildOf(parent)) continue;
            child.hp = 0f;
            child.broken = true;
            BossSystem.Instance?.OnModuleBroken(this, child);
        }
    }
}
