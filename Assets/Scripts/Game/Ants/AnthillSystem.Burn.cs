using UnityEngine;

// Burning anthills: fire ammo, fire shells, the fire nova skill and burning ground set a hill alight. It takes
// damage over time and shows flames and smoke on its dome until the fire dies out. It burns exactly like an ant:
// every ignition adds a stack (max AmmoInfo.MaxStacks) and restarts AmmoInfo.FireSeconds; each stack deals
// AmmoInfo.FireDps. Not saved (a reload puts the fire out).
public partial class AnthillSystem
{
    float burnClock;

    public void IgniteHill(Anthill h, float seconds, int sourceId)
    {
        if (h == null || h.IsRuins || h.removed) return;
        bool wasOut = h.burnUntil <= Time.time;
        h.burnStacks = wasOut ? 1 : Mathf.Min(AmmoInfo.MaxStacks, h.burnStacks + 1);
        h.burnUntil = Time.time + seconds;
        h.burnSource = sourceId;
        if (wasOut) h.burnTick = 0f;
    }

    // Every living hill whose dome the burst / ring reaches catches fire.
    public void IgniteHills(Vector3 point, float radius, float seconds, int sourceId)
    {
        for (int i = anthills.Count - 1; i >= 0; i--)
        {
            var h = anthills[i];
            if (h.IsRuins) continue;
            if (FlatDistance(point, h.position) <= h.radius + radius && point.y - h.position.y <= h.view.Height + radius)
                IgniteHill(h, seconds, sourceId);
        }
    }

    // Burning ground of a warhead: every hill under it loses 'share' of its max HP per call and burns visibly.
    public void BurnHillsPercent(Vector3 point, float radius, float share, float seconds, int sourceId)
    {
        for (int i = anthills.Count - 1; i >= 0; i--)
        {
            var h = anthills[i];
            if (h.IsRuins || h.removed) continue;
            if (FlatDistance(point, h.position) <= h.radius + radius && point.y - h.position.y <= h.view.Height + radius)
            {
                IgniteHill(h, seconds, sourceId);
                float dealt = h.maxHealth * share;
                DamageNumbersFx.Show(h.id, h.position + Vector3.up * (h.view.Height + 1.5f), dealt, DamageNumbersFx.Kind.Fire, false);
                DamageAnthill(h, dealt, sourceId);
            }
        }
    }

    void UpdateBurning(float dt)
    {
        burnClock += dt;
        if (burnClock < 0.25f) return;
        float step = burnClock;
        burnClock = 0f;
        float now = Time.time;
        for (int i = anthills.Count - 1; i >= 0; i--)
        {
            var h = anthills[i];
            if (h.burnUntil <= now) continue;
            if (h.IsRuins || h.removed) { h.burnUntil = 0f; continue; }
            h.burnTick -= step;
            if (h.burnTick > 0f) continue;
            h.burnTick = 0.5f;
            float height = h.view != null ? h.view.Height : 3f;
            float dot = h.burnStacks * AmmoInfo.FireDps * AmmoInfo.DotTick;
            // Orange number like on burning ants (merged per hill by DamageNumbersFx).
            DamageNumbersFx.Show(h.id, h.position + Vector3.up * (height + 1.5f), dot * Difficulty.PlayerDamage(h.burnSource), DamageNumbersFx.Kind.Fire, false);
            DamageAnthill(h, dot, h.burnSource);
            if (h.IsRuins || h.removed) continue;
            // Flames over the dome and a column of dark smoke.
            for (int k = 0; k < 2; k++)
            {
                Vector2 c = Random.insideUnitCircle * h.radius * 0.6f;
                Vector3 p = h.position + new Vector3(c.x, height * Random.Range(0.35f, 0.8f), c.y);
                ImpactFx.Puff(p, Random.Range(0.7f, 1.4f), new Color(1f, Random.Range(0.35f, 0.6f), 0.08f, 0.85f), 2, 1.6f, 0.4f, 0.8f);
            }
            ImpactFx.Puff(h.position + Vector3.up * height, 1.8f, new Color(0.12f, 0.11f, 0.1f, 0.7f), 1, 2.2f, 1.5f, 3f);
        }
    }
}
