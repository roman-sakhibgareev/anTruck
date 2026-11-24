using UnityEngine;

public partial class AntManager
{
    // Override intent, not the group's shared target: the other ants continue fighting normally.
    bool SupaDecoyIntent(Ant ant, ref Intent intent)
    {
        if (intent.attack != null && intent.attack.IgnoredByAnts)
        {
            intent = default;
            ant.cachedIntent = default;
            ant.cachedIntentFrame = -1;
        }
        if (!TruckSupaCards.DecoyTarget(ant, out Vector3 point)) return false;
        Vector3 d = point - ant.position; d.y = 0f;
        intent = new Intent { move = d.sqrMagnitude > 1.2f * 1.2f ? d.normalized * ant.role.RunSpeed : Vector3.zero };
        return true;
    }
}
