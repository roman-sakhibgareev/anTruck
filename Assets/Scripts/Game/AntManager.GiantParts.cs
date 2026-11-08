using UnityEngine;

// Giants shed body chunks as their HP drops (GiantBodyParts.cs, Docs/Design/GIANT_BODY_PARTS.md):
// nothing above ShedStartHealth (50%); then the n-th of PartCount chunks falls off at ShedStartHealth - (n-1) x
// ShedStartHealth / PartCount (10 parts: 50%, 45%, ... 5%). At most one chunk per hit, so a burst never strips a giant at once.
public partial class AntManager
{
    void UpdateGiantParts(Ant a, int sourceId)
    {
        if (a.cube || a.visual == null || a.maxHealth <= 0f || a.role.rigPrefab == null) return;
        int due = ShedDue(a.health / a.maxHealth, GiantBodyParts.PartCount);
        if (due <= 0) return;
        if (!a.rigged) EnsureRigged(a);
        if (a.limbs == null) return;
        var parts = a.limbs.BodyParts;
        if (parts.Detached >= due) return;
        parts.DetachUpTo(parts.Detached + 1, HitDirection(a, sourceId));
    }

    // Pieces (of 'count') that should be gone at this HP share: the first at ShedStartHealth, then one per equal step.
    const float ShedStartHealth = 0.5f;
    static int ShedDue(float hpShare, int count)
    {
        if (hpShare > ShedStartHealth) return 0;
        return Mathf.Min(count, Mathf.FloorToInt((ShedStartHealth - hpShare) / (ShedStartHealth / count)) + 1);
    }
}
