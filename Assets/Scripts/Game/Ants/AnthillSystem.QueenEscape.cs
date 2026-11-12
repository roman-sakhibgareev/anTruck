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
        h.queenFleeTarget = PickFleeTarget(h, h.position, from, out h.queenFleeToAlly);
    }

    // She only counts as escaped this far from her old hill (a hidden, dematerialized queen is judged by the truck alone).
    bool RanFarEnough(Anthill h, Vector3 pos) => h.queenAnt == null || FlatDistance(pos, h.position) >= settings.queenEscapeMinRun;

    // The best living allied hill in reach (and far enough from the old hill): the nearest, but one that lies
    // toward the truck counts up to QueenTowardThreatCost m farther. Else a point queenFleeDistance straight away
    // from the threat.
    const float QueenTowardThreatCost = 600f;

    Vector3 PickFleeTarget(Anthill h, Vector3 queenPos, Vector3 threat, out bool ally)
    {
        Anthill best = null;
        float bestCost = float.MaxValue;
        Vector3 toThreat = threat - queenPos;
        toThreat.y = 0f;
        bool threatNear = toThreat.sqrMagnitude > 1f && toThreat.sqrMagnitude < settings.queenEscapeDistance * settings.queenEscapeDistance;
        if (threatNear) toThreat.Normalize();
        for (int i = 0; i < anthills.Count; i++)
        {
            var o = anthills[i];
            if (o == h || !o.IsAlive || FlatDistance(h.position, o.position) < settings.queenEscapeMinRun) continue;
            float d = FlatDistance(queenPos, o.position);
            if (d > settings.queenAllyRange) continue;
            float cost = d;
            if (threatNear && d > 1f)
            {
                Vector3 dir = o.position - queenPos;
                dir.y = 0f;
                cost += Mathf.Max(0f, Vector3.Dot(dir / d, toThreat)) * QueenTowardThreatCost;
            }
            if (cost < bestCost) { bestCost = cost; best = o; }
        }
        ally = best != null;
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
        Vector3 threat = nearest != null ? nearest.transform.position : h.position;
        if (FlatDistance(pos, h.queenFleeTarget) < 8f && !(atAlly && far))
            h.queenFleeTarget = PickFleeTarget(h, pos, threat, out h.queenFleeToAlly);
        // Running into open ground: turn to an allied hill as soon as one comes in reach.
        else if (!h.queenFleeToAlly)
        {
            Vector3 t = PickFleeTarget(h, pos, threat, out bool ally);
            if (ally) { h.queenFleeTarget = t; h.queenFleeToAlly = true; }
        }
    }

    // Saved: she walks to open ground with a few workers and builds a level-1 hill there.
    bool TryFoundFromFlight(Anthill h, Vector3 pos)
    {
        if (Extermination) return false;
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
        var e = CreateExpedition(pos, spot, h.id, 0, settings.queenEscapeRetinue, health, 0, 0, false, "queen-escape");
        // The live queen walks on as the expedition's queen (no vanishing in front of the player),
        // and the guards she laid that are still alive go with her as its soldiers.
        if (h.queenAnt != null)
        {
            var queen = h.queenAnt;
            h.queenAnt = null;
            ants.AssignGroup(queen, e, Vector3.zero);
            e.queenAnt = queen;
            int soldier = (int)AntRoleType.Soldier;
            for (int i = h.ants.Count - 1; i >= 0; i--)
            {
                var a = h.ants[i];
                if (!a.alive || !a.queenGuard || h.counts[soldier] <= 0) continue;
                h.counts[soldier]--;
                e.counts[soldier]++;
                ants.AssignGroup(a, e, a.position - pos);
            }
        }
        h.hasQueen = false;
        h.queenHealth = 0f;
        h.queenOut = h.queenReturning = h.queenFleeing = false;
        h.queenReady = false;
        h.queenProgress = 0f;
        return true;
    }
    // Every frame: a materialized queen on the move leaves dark-blue blood behind her (one drop per 3 / 4 / 5 m, picked at random).
    void UpdateQueenTrails()
    {
        for (int i = 0; i < anthills.Count; i++)
        {
            var q = anthills[i].queenAnt;
            if (q == null || !q.alive) continue;
            var h = anthills[i];
            Vector3 p = q.position;
            Vector3 d = p - h.queenTrailPos;
            d.y = 0f;
            float gap = Mathf.Max(1f, h.queenTrailGap);
            if (d.sqrMagnitude < gap * gap) continue;
            if (d.sqrMagnitude < 100f) Blood.QueenDrop(new Vector3(p.x, ants.GroundHeight(p), p.z), ants.GroundNormal(p), Range(0.8f, 1.4f));
            h.queenTrailGap = rng.Next(3) switch { 0 => 3f, 1 => 4f, _ => 5f };
            h.queenTrailPos = p;   // (a jump of 10 m+ is a teleport / first sighting: no drop)
        }
    }
}
