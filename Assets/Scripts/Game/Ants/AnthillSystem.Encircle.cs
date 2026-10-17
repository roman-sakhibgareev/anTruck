using System.Text;
using UnityEngine;

// The ants surround the base instead of marching on it in lines (Docs/Design/ANT_ENCIRCLEMENT.md).
// A ring around the base starts at the map's edge (ringStart) and tightens by ringStep every time
// enough of its compass sectors have a hill on it. Young queens found single hills on the ring, in
// the empty sector nearest to their own bearing. Hills outside the ring's inner edge hold their
// soldiers and do not raid; the hills the ring has moved past (and the scattered ones close to the
// middle) do. At the innermost ring (ringMin) everything raids: the siege.
public partial class AnthillSystem
{
    public float RingRadius { get; private set; }
    float ringPatienceTimer, ringHoldTimer;
    int ringCoveredMask;
    int ringCoveredCount;

    void ResetRing()
    {
        RingRadius = settings != null ? settings.ringStart : 3000f;
        ringPatienceTimer = ringHoldTimer = 0f;
        ringCoveredMask = ringCoveredCount = 0;
    }

    public bool RingFinal => settings == null || RingRadius <= settings.ringMin + 0.5f;

    int SectorOf(Vector3 pos)
    {
        Vector3 v = pos - BaseCenter;
        float bearing = Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg;
        if (bearing < 0f) bearing += 360f;
        return Mathf.Clamp((int)(bearing / 360f * settings.ringSectors), 0, settings.ringSectors - 1);
    }

    Vector3 SectorDir(int sector, float jitter01)
    {
        float width = 360f / settings.ringSectors;
        return AngleDir((sector + 0.5f + (jitter01 - 0.5f) * 0.8f) * width);
    }

    // Ring radius along a bearing: the map edge cuts it short.
    float RingRadiusAlong(Vector3 dir) => Mathf.Min(RingRadius, DistanceToMapEdge(dir) - 90f);

    // Counts the hills (not the hive) on the ring, per sector. 'pending' also counts young queens on their way.
    int RingMask(bool pending)
    {
        int mask = 0;
        for (int i = 0; i < anthills.Count; i++)
        {
            var h = anthills[i];
            if (h.IsRuins || h.abomination) continue;
            if (OnRing(h.position)) mask |= 1 << SectorOf(h.position);
        }
        if (pending)
            for (int i = 0; i < expeditions.Count; i++)
                if (!expeditions[i].abomination && OnRing(expeditions[i].target)) mask |= 1 << SectorOf(expeditions[i].target);
        return mask;
    }

    bool OnRing(Vector3 pos)
    {
        Vector3 v = pos - BaseCenter;
        v.y = 0f;
        float d = v.magnitude;
        if (d < 1f) return false;
        float r = RingRadiusAlong(v / d);
        return d <= r + settings.ringBand && d >= r - settings.ringBand * 2f;
    }

    void UpdateRing(float t)
    {
        if (BandsOn || !settings.ringEnabled || RingFinal) return;
        ringCoveredMask = RingMask(false);
        ringCoveredCount = Bits(ringCoveredMask);
        bool covered = ringCoveredCount >= Mathf.CeilToInt(settings.ringSectors * settings.ringCoverage);
        ringPatienceTimer += t;
        ringHoldTimer = covered ? ringHoldTimer + t : 0f;
        if (ringHoldTimer >= settings.ringHold || ringPatienceTimer >= settings.ringPatience) TightenRing();
    }

    void TightenRing()
    {
        RingRadius = Mathf.Max(settings.ringMin, RingRadius - settings.ringStep);
        ringPatienceTimer = ringHoldTimer = 0f;
    }

    public void DebugTightenRing() => TightenRing();

    // May this hill send raids? Outside the ring's inner edge the soldiers stay home.
    bool MayRaid(Anthill h)
    {
        if (BandsOn) return BandRaidAllowed(h);
        if (!settings.ringEnabled || RingFinal) return true;
        // (hills close to the base always may: the last rings must not be left without raiders)
        float gate = Mathf.Max(RingRadius - settings.ringBand, settings.ringMin + settings.ringBand * 2f);
        return FlatDistance(h.position, BaseCenter) <= gate + settings.raidReach;
    }

    // A spot on the ring in the empty sector nearest (by bearing) to 'from'; no spot within reach of the
    // queen / no room: false (the caller falls back to the old front step).
    bool FindRingSpot(Vector3 from, out Vector3 spot)
    {
        spot = default;
        if (BandsOn || !settings.ringEnabled) return false;
        int n = settings.ringSectors;
        int taken = RingMask(true);
        int fromSector = SectorOf(from);
        float radius = settings.MaxDiameter * 0.5f;
        float best = float.MaxValue;
        for (int step = 0; step <= n / 2; step++)
        {
            for (int side = 0; side < (step == 0 || step * 2 == n ? 1 : 2); side++)
            {
                int sector = ((fromSector + (side == 0 ? step : -step)) % n + n) % n;
                if ((taken & (1 << sector)) != 0) continue;
                for (int k = 0; k < 14; k++)
                {
                    Vector3 dir = SectorDir(sector, (float)rng.NextDouble());
                    float r = RingRadiusAlong(dir) + Range(-settings.ringBand, settings.ringBand * 0.5f);
                    if (r < settings.expeditionMinBaseDistance) continue;
                    Vector3 p = BaseCenter + dir * r;
                    p.y = 0f;
                    if (FlatDistance(p, from) > settings.ringMaxTravel) continue;
                    float room = float.MaxValue;
                    for (int c = 0; c < colonies.Count; c++) room = Mathf.Min(room, FlatDistance(p, colonies[c].center));
                    if (room < settings.colonySpacing * 0.6f) continue;
                    if (!IsFreeSite(p, radius, 0)) continue;
                    float cost = FlatDistance(p, from);
                    if (cost < best)
                    {
                        best = cost;
                        spot = p;
                    }
                }
                // The nearest sector that has room wins.
                if (best < float.MaxValue) return true;
            }
        }
        return false;
    }

    public string EncircleReport()
    {
        var sb = new StringBuilder();
        int solo = 0;
        foreach (var c in colonies) if (c.solo) solo++;
        int mask = RingMask(false);
        sb.Append($"ring {RingRadius:0} m{(RingFinal ? " (final)" : "")}, covered {Bits(mask)}/{settings.ringSectors} [");
        for (int i = 0; i < settings.ringSectors; i++) sb.Append((mask & (1 << i)) != 0 ? '#' : '.');
        sb.Append($"], hold {ringHoldTimer:0}/{settings.ringHold:0}s, patience {ringPatienceTimer:0}/{settings.ringPatience:0}s, solo hills {solo}, towns {colonies.Count - solo}");
        int blocked = 0, live = 0;
        foreach (var h in anthills)
        {
            if (h.IsRuins) continue;
            live++;
            if (!MayRaid(h)) blocked++;
        }
        sb.Append($", raid-blocked {blocked}/{live}");
        return sb.ToString();
    }
}
