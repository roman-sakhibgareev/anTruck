using System.Collections.Generic;
using UnityEngine;

// Mini-nuke effect on the abstract ant world (Docs/Design/COMMAND_CENTER_NUKE.md). The materialized ants are killed by
// CommandCenter through the normal damage path first (so kills, XP and bio flow); this handles what is not on the map as
// bodies: hill health and population, raids, foragers and expeditions inside the blast radius.
public partial class AnthillSystem
{
    const float NukeCoreShare = 0.65f;      // inside this share of the radius a hill is destroyed outright

    readonly List<AntGroup> nukeScratch = new List<AntGroup>();

    // power 1 = the mini-nuke; smaller blasts (Iskander 0.8, cluster bomblets 0.14) scale damage and population losses.
    public void NukeBlast(Vector3 point, float radius, int sourceId, float power = 1f)
    {
        // Hills: destroyed in the core, badly hurt (60% of max) further out; giant hives only take 70% at most.
        for (int i = anthills.Count - 1; i >= 0; i--)
        {
            var h = anthills[i];
            if (h.IsRuins || h.removed) continue;
            float d = FlatDistance(point, h.position);
            if (d > radius + h.radius) continue;
            bool core = d <= radius * NukeCoreShare;
            float keepOuter = Mathf.Max(0f, 1f - 0.6f * power), keepCore = 1f - Mathf.Min(1f, power * 1.25f);
            if (h.abomination) { h.counts[0] = (int)(h.counts[0] * keepOuter); h.counts[1] = (int)(h.counts[1] * keepOuter); }
            else if (core) { h.counts[0] = (int)(h.counts[0] * keepCore); h.counts[1] = (int)(h.counts[1] * keepCore); if (keepCore <= 0f) h.guardSoldiers = 0; h.guardSoldiers = Mathf.Min(h.guardSoldiers, h.Soldiers); }
            else { h.counts[0] = (int)(h.counts[0] * keepOuter); h.counts[1] = (int)(h.counts[1] * keepOuter); h.guardSoldiers = Mathf.Min(h.guardSoldiers, h.Soldiers); }
            float share = (h.abomination ? 0.7f : core ? 1.6f : 0.6f) * power;
            DamageAnthill(h, h.maxHealth * share, sourceId);
        }
        SplashMounds(point, radius, 1000000f * power);

        // Free-roaming groups (raids, foragers, expeditions, enraged leftovers of the hills above).
        nukeScratch.Clear();
        nukeScratch.AddRange(groups);
        foreach (var g in nukeScratch)
        {
            if (g == null || g.removed || g is Anthill) continue;
            if (FlatDistance(point, g.position) > radius) continue;
            float keep = g.giants ? Mathf.Max(0f, 1f - 0.7f * power) : Mathf.Max(0f, 1f - power * 1.4f);
            for (int i = 0; i < g.counts.Length; i++) g.counts[i] = (int)(g.counts[i] * keep);
            if (!g.giants && power >= 0.5f) { g.hasQueen = false; g.queenHealth = 0f; }
            if (g.Materialized == 0 && g.Population == 0 && !g.hasQueen) RemoveGroup(g);
        }
    }
}
