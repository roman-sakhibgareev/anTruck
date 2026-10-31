using System.Collections.Generic;
using UnityEngine;

// Mini-nuke effect on the abstract ant world (Docs/Design/COMMAND_CENTER_NUKE.md). The materialized ants are killed by
// CommandCenter through the normal damage path first (so kills, XP and bio flow); this handles what is not on the map as
// bodies: hill health and population, raids, foragers and expeditions inside the blast radius.
public partial class AnthillSystem
{
    const float NukeCoreShare = 0.65f;      // inside this share of the radius a hill is destroyed outright

    readonly List<AntGroup> nukeScratch = new List<AntGroup>();

    public void NukeBlast(Vector3 point, float radius, int sourceId)
    {
        // Hills: destroyed in the core, badly hurt (60% of max) further out; giant hives only take 70% at most.
        for (int i = anthills.Count - 1; i >= 0; i--)
        {
            var h = anthills[i];
            if (h.IsRuins || h.removed) continue;
            float d = FlatDistance(point, h.position);
            if (d > radius + h.radius) continue;
            bool core = d <= radius * NukeCoreShare;
            if (h.abomination) { h.counts[0] = (int)(h.counts[0] * 0.4f); h.counts[1] = (int)(h.counts[1] * 0.4f); }
            else if (core) { h.counts[0] = h.counts[1] = 0; h.guardSoldiers = 0; }
            else { h.counts[0] = (int)(h.counts[0] * 0.4f); h.counts[1] = (int)(h.counts[1] * 0.4f); h.guardSoldiers = Mathf.Min(h.guardSoldiers, h.Soldiers); }
            float share = h.abomination ? 0.7f : core ? 1.6f : 0.6f;
            DamageAnthill(h, h.maxHealth * share, sourceId);
        }
        SplashMounds(point, radius, 1000000f);

        // Free-roaming groups (raids, foragers, expeditions, enraged leftovers of the hills above).
        nukeScratch.Clear();
        nukeScratch.AddRange(groups);
        foreach (var g in nukeScratch)
        {
            if (g == null || g.removed || g is Anthill) continue;
            if (FlatDistance(point, g.position) > radius) continue;
            float keep = g.giants ? 0.3f : 0f;
            for (int i = 0; i < g.counts.Length; i++) g.counts[i] = (int)(g.counts[i] * keep);
            if (!g.giants) { g.hasQueen = false; g.queenHealth = 0f; }
            if (g.Materialized == 0 && g.Population == 0 && !g.hasQueen) RemoveGroup(g);
        }
    }
}
