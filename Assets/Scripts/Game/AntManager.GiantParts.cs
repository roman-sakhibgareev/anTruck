using UnityEngine;

// Giants shed body chunks as their HP drops (GiantBodyParts.cs, Docs/Design/GIANT_BODY_PARTS.md):
// the n-th of PartCount chunks falls off when HP reaches 1 - n / (PartCount + 1) of the maximum.
public partial class AntManager
{
    void UpdateGiantParts(Ant a, int sourceId)
    {
        if (a.cube || a.visual == null || a.maxHealth <= 0f || a.role.rigPrefab == null) return;
        int due = Mathf.Min(GiantBodyParts.PartCount, Mathf.FloorToInt((1f - a.health / a.maxHealth) * (GiantBodyParts.PartCount + 1)));
        if (due <= 0) return;
        if (!a.rigged) EnsureRigged(a);
        if (a.limbs == null) return;
        var parts = a.limbs.BodyParts;
        if (parts.Detached >= due) return;
        parts.DetachUpTo(due, HitDirection(a, sourceId));
    }
}
