using UnityEngine;

// "Kill them" quest support (StartQuest stage 5): while Extermination is on, the colony cannot renew itself - no new
// ring/band/mega growth, no elite hunters, no young-queen expeditions - so that
// destroying the last hill and then the last ants is actually possible. Not saved: StartQuest switches it on again
// from its own saved flags once a second.
// Existing hills can still send their soldiers on raids; the director stays active to budget those attacks.
public partial class AnthillSystem
{
    public bool Extermination;

    // Living hills plus construction sites (a site becomes a hill if left alone).
    public int LiveHillCount
    {
        get
        {
            int n = expeditions.Count;
            for (int i = 0; i < anthills.Count; i++) if (!anthills[i].IsRuins) n++;
            return n;
        }
    }

    // Nearest living hill / site to 'from' (flat distance); false when none is left.
    public bool NearestLiveHill(Vector3 from, out Vector3 pos)
    {
        pos = default;
        float best = float.MaxValue;
        bool any = false;
        for (int i = 0; i < anthills.Count; i++)
        {
            if (anthills[i].IsRuins) continue;
            float d = FlatDistance(anthills[i].position, from);
            if (d < best) { best = d; pos = anthills[i].position; any = true; }
        }
        for (int i = 0; i < expeditions.Count; i++)
        {
            float d = FlatDistance(expeditions[i].position, from);
            if (d < best) { best = d; pos = expeditions[i].position; any = true; }
        }
        return any;
    }

    // Ants still alive anywhere: the numbers of every group (queens included) plus ants on the map (feral ones belong to no group).
    public int AntsLeft => TotalPopulation + (ants != null ? ants.AliveCount : 0);

    // Nearest group that still has ants (or the nearest living ant on the map).
    public bool NearestAnts(Vector3 from, out Vector3 pos)
    {
        pos = default;
        float best = float.MaxValue;
        bool any = false;
        for (int i = 0; i < groups.Count; i++)
        {
            var g = groups[i];
            if (g.removed || g.Population + (g.hasQueen ? 1 : 0) <= 0) continue;
            float d = FlatDistance(g.position, from);
            if (d < best) { best = d; pos = g.position; any = true; }
        }
        if (ants != null)
            for (int i = 0; i < ants.Alive.Count; i++)
            {
                var a = ants.Alive[i];
                if (a == null) continue;
                float d = FlatDistance(a.position, from);
                if (d < best) { best = d; pos = a.position; any = true; }
            }
        return any;
    }
}
