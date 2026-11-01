using UnityEngine;

// Queen escape (Docs/Design/BROOD_WAVES.md). When a hill is beaten below queenEmergeThreshold the
// queen comes out and runs: to the nearest allied hill within queenAllyRange, else straight away
// from the truck. She squirts soldiers behind her from her own brood (AntManager.QueenIntent). Once
// no truck is within queenEscapeDistance, or she reaches the ally, she is saved: she leaves the old
// hill (which is queenless from then on) and walks with a small retinue of workers to open ground,
// where she founds a new level-1 hill (an ordinary Expedition). Kill her before that.
public partial class AnthillSystem
{
    void StartQueenFlight(Anthill h, TruckEntity attacker)
    {
        h.queenFleeing = settings.queenFlees && !h.abomination;
        if (!h.queenFleeing) return;
        Vector3 from = attacker != null ? attacker.transform.position : h.position;
        h.queenFleePos = h.position;
        h.queenFleeTarget = PickFleeTarget(h, h.position, from);
    }

    // She only counts as escaped this far from her old hill (a hidden, dematerialized queen is judged by the truck alone).
    bool RanFarEnough(Anthill h, Vector3 pos) => h.queenAnt == null || FlatDistance(pos, h.position) >= settings.queenEscapeMinRun;

    // The nearest living allied hill in reach (and far enough from the old hill), else a point queenFleeDistance
    // straight away from the threat.
    Vector3 PickFleeTarget(Anthill h, Vector3 queenPos, Vector3 threat)
    {
        Anthill best = null;
        float bestDist = settings.queenAllyRange;
        for (int i = 0; i < anthills.Count; i++)
        {
            var o = anthills[i];
            if (o == h || !o.IsAlive || FlatDistance(h.position, o.position) < settings.queenEscapeMinRun) continue;
            float d = FlatDistance(queenPos, o.position);
            if (d < bestDist) { bestDist = d; best = o; }
        }
        if (best != null) return best.position;
        Vector3 away = queenPos - threat;
        away.y = 0f;
        if (away.sqrMagnitude < 1f) away = new Vector3(Range(-1f, 1f), 0f, Range(-1f, 1f));
        Vector3 p = queenPos + away.normalized * settings.queenFleeDistance;
        p.x = Mathf.Clamp(p.x, mapMin.x + 20f, mapMax.x - 20f);
        p.z = Mathf.Clamp(p.z, mapMin.y + 20f, mapMax.y - 20f);
        return p;
    }

    // Sim tick while she runs (also for the ruins of her hill). Checks whether she is saved yet.
    void UpdateQueenFlight(Anthill h)
    {
        if (!h.hasQueen || !h.queenFleeing) return;
        // Off the map (the truck drove away and she was dematerialized): judged where she was last seen.
        if (h.queenAnt != null) h.queenFleePos = h.queenAnt.position;
        Vector3 pos = h.queenFleePos;

        var nearest = TruckEntity.Nearest(pos, tr => !tr.IgnoredByAnts, out float truckDist);
        bool atAlly = false;
        for (int i = 0; i < anthills.Count && !atAlly; i++)
        {
            var o = anthills[i];
            if (o != h && o.IsAlive && FlatDistance(pos, o.position) < o.radius + settings.queenAllyReach) atAlly = true;
        }
        bool far = RanFarEnough(h, pos);
        bool safe = nearest == null || truckDist > settings.queenEscapeDistance;
        if (far && (safe || atAlly))
        {
            if (TryFoundFromFlight(h, pos)) return;
        }
        // Reached the point she ran to but still chased (or not far enough yet): run on, away from the truck.
        if (FlatDistance(pos, h.queenFleeTarget) < 8f && !(atAlly && far))
            h.queenFleeTarget = PickFleeTarget(h, pos, nearest != null ? nearest.transform.position : h.position);
    }

    // Saved: she walks to open ground with a few workers and builds a level-1 hill there.
    bool TryFoundFromFlight(Anthill h, Vector3 pos)
    {
        float r = settings.GetLevel(1).Diameter * 0.5f;
        Vector3 spot = default;
        bool found = false;
        for (int i = 0; i < 16 && !found; i++)
        {
            float a = Range(0f, Mathf.PI * 2f), d = Range(settings.queenSiteMin, settings.queenSiteMax);
            spot = pos + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * d;
            found = IsFreeSite(spot, r, 0);
        }
        if (!found) return false;

        float health = Mathf.Min(h.queenHealth, settings.GetLevel(1).health);
        CreateExpedition(pos, spot, h.id, 0, settings.queenEscapeRetinue, health);
        if (h.queenAnt != null)
        {
            ants.Despawn(h.queenAnt);
            h.queenAnt = null;
        }
        h.hasQueen = false;
        h.queenHealth = 0f;
        h.queenOut = h.queenReturning = h.queenFleeing = false;
        h.queenReady = false;
        h.queenProgress = 0f;
        return true;
    }
}
