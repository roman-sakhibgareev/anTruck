using UnityEngine;

public partial class AntManager
{
    // ---------- Corpses ----------

    void UpdateCorpses(float dt)
    {
        for (int i = corpses.Count - 1; i >= 0; i--)
        {
            Ant c = corpses[i];
            c.corpseAge += dt;
            float rest = c.role.DeathRestHeight;
            // Lower the body onto the ground while the Death clip ends (README: legs up)…
            c.yOffset = -rest * Mathf.Clamp01(c.corpseAge / 1.5f);
            // …then sink it.
            float sink = (c.corpseAge - corpseLifetime) / corpseSinkTime;
            if (sink > 0f) c.yOffset -= c.role.Height * Mathf.Clamp01(sink);
            c.transform.position = c.position + Vector3.up * c.yOffset;
            if (sink >= 1f) ReleaseCorpse(i);
        }
    }

    void ReleaseCorpse(int i)
    {
        Ant c = corpses[i];
        corpses[i] = corpses[corpses.Count - 1];
        corpses.RemoveAt(corpses.Count - 1);
        ReleaseVisual(c);
        pool.Push(c);
    }

    void AddCorpse(Ant a)
    {
        if (a.carrying) DropLootNow(a);
        if (a.flashTimer > 0f) SetFlash(a, false);
        a.corpseAge = 0f;
        a.yOffset = 0f;
        a.animState = -1;
        if (a.animator != null && a.animFar)
        {
            a.animFar = false;
            a.animator.cullingMode = AnimatorCullingMode.CullCompletely;
            a.animator.enabled = true;
        }
        SetState(a, StateDeath);
        corpses.Add(a);
        // Over the limit: the oldest corpses start sinking now.
        int excess = corpses.Count - maxCorpses;
        for (int i = 0; i < corpses.Count && excess > 0; i++)
        {
            if (corpses[i].corpseAge >= corpseLifetime) continue;
            corpses[i].corpseAge = corpseLifetime;
            excess--;
        }
    }

}
