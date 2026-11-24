using UnityEngine;

public partial class PoiBuilding
{
    // One pressure-wave hit advances each standing section exactly one destruction stage.
    // Use HP thresholds so the result survives the existing save/restore path, including infestation.
    public void ShockwaveHit(Vector3 origin)
    {
        if (Ruined) return;
        Vector3 dir = Center - origin;
        if (!Sectioned)
        {
            Hp = ShockwaveHp(MaxHp, Stage);
            SetStage(Stage + 1, true, origin, dir);
            return;
        }

        var changed = new int[secCount];
        int count = 0;
        for (int k = 0; k < secCount; k++)
        {
            if (secStage[k] >= 4) continue;
            secHp[k] = ShockwaveHp(secMax[k], secStage[k]);
            changed[count++] = k;
        }
        ApplySectionStages(changed, count, origin, dir);
    }

    static float ShockwaveHp(float max, int stage)
        // Stay just below the threshold so floating-point division on restore cannot undo the stage.
        => Mathf.Max(0f, max * (StageAt[stage] - 0.000001f));
}
