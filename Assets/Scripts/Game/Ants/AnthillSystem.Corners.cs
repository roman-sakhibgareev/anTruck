using UnityEngine;

// Corners first (Docs/Design/ANT_RINGS.md, "Corners first"): before the band timeline fills the middle of the map,
// the ants dig in at the four corners of the map, far from the base, as the solid rear their attacks grow from.
// Start: the outermost band's starting towns stand one in each corner. Timeline: while a corner holds fewer than
// cornerHills hills (built + queens on the way), every spawn tick grows the emptiest corner and the other non-red
// bands wait. Outer-band queens settle the emptiest corner they can reach. The red (raid) band is never held back.
public partial class AnthillSystem
{
    bool CornersOn => BandsOn && settings.cornersFirst && settings.cornerHills > 0;

    // Corner point i (0..3), inset from the map edges.
    Vector3 CornerPoint(int i)
    {
        float inset = settings.cornerInset;
        float x = (i & 1) == 0 ? mapMin.x + inset : mapMax.x - inset;
        float z = (i & 2) == 0 ? mapMin.y + inset : mapMax.y - inset;
        return new Vector3(x, 0f, z);
    }

    // Live hills (no hives, no ruins) plus queens on their way within cornerRadius of corner i.
    int CornerHills(int i)
    {
        Vector3 c = CornerPoint(i);
        float r = settings.cornerRadius;
        int n = 0;
        for (int k = 0; k < anthills.Count; k++)
        {
            var h = anthills[k];
            if (h.IsRuins || h.abomination) continue;
            if (FlatDistance(h.position, c) <= r) n++;
        }
        for (int k = 0; k < expeditions.Count; k++)
            if (!expeditions[k].abomination && FlatDistance(expeditions[k].target, c) <= r) n++;
        return n;
    }

    // The corner with the fewest hills that is still below cornerHills (-1 = all corners held). 'from' breaks ties by distance.
    int NeediestCorner(Vector3 from, float maxTravel = float.MaxValue)
    {
        int best = -1, bestHills = int.MaxValue;
        float bestDist = float.MaxValue;
        for (int i = 0; i < 4; i++)
        {
            int n = CornerHills(i);
            if (n >= settings.cornerHills) continue;
            float d = FlatDistance(from, CornerPoint(i));
            if (d > maxTravel) continue;
            if (n < bestHills || (n == bestHills && d < bestDist)) { best = i; bestHills = n; bestDist = d; }
        }
        return best;
    }

    public bool CornersHeld => !CornersOn || NeediestCorner(BaseCenter) < 0;

    // Colony whose centre lies in corner i (null = none yet).
    AntColony CornerColony(int i)
    {
        Vector3 c = CornerPoint(i);
        AntColony best = null;
        float bd = settings.cornerRadius;
        for (int k = 0; k < colonies.Count; k++)
        {
            float d = FlatDistance(colonies[k].center, c);
            if (d <= bd) { bd = d; best = colonies[k]; }
        }
        return best;
    }

    // A free spot in corner i: in its town while that has room, else a new solo hill inside the corner circle.
    bool FindCornerSpot(int i, out Vector3 spot, out int colonyId)
    {
        spot = default;
        colonyId = 0;
        var town = CornerColony(i);
        if (town != null && town.hills + town.sites < settings.townMaxHills && FindTownSpot(town, out spot))
        {
            colonyId = town.id;
            return true;
        }
        Vector3 c = CornerPoint(i);
        float radius = settings.MaxDiameter * 0.5f;
        for (int k = 0; k < 40; k++)
        {
            Vector2 o = Random.insideUnitCircle * settings.cornerRadius;
            Vector3 p = new Vector3(c.x + o.x, 0f, c.z + o.y);
            if (FlatDistance(p, BaseCenter) < settings.expeditionMinBaseDistance) continue;
            float room = float.MaxValue;
            for (int n = 0; n < colonies.Count; n++) room = Mathf.Min(room, FlatDistance(p, colonies[n].center));
            if (room < settings.colonySpacing * 0.6f) continue;
            if (!IsFreeSite(p, radius, 0)) continue;
            spot = p;
            colonyId = CreateSoloColony(p).id;
            return true;
        }
        return false;
    }

    // Timeline tick: one new hill in the neediest corner. true = the corners are not held yet (other bands wait).
    bool CornerSpawnTick()
    {
        if (!CornersOn) return false;
        int i = NeediestCorner(BaseCenter);
        if (i < 0) return false;
        if (FindCornerSpot(i, out Vector3 spot, out int colonyId) && AntManager.DistanceToPlayers(spot) >= settings.hunterMinPlayerDistance)
        {
            var nh = CreateAnthill(spot, 1);
            nh.colonyId = colonyId;
            SeedStartingHill(nh, rng);
        }
        return true;
    }

    // Outer-band queen: settle the neediest corner within reach. false = corners held or none reachable.
    bool PlanCornerSpot(Anthill h, out Vector3 spot)
    {
        spot = default;
        if (!CornersOn) return false;
        int i = NeediestCorner(h.position, settings.ringMaxTravel * 2f);
        return i >= 0 && FindCornerSpot(i, out spot, out _);
    }

    // Start of a game: one town in each corner (replaces the outermost band's random starting towns).
    void GenerateCornerStart(System.Random r)
    {
        for (int i = 0; i < 4; i++)
        {
            Vector3 c = CornerPoint(i);
            for (int k = 0; k < 60; k++)
            {
                float a = (float)r.NextDouble() * Mathf.PI * 2f, d = (float)r.NextDouble() * settings.cornerRadius * 0.6f;
                var pos = new Vector3(c.x + Mathf.Cos(a) * d, 0f, c.z + Mathf.Sin(a) * d);
                if (!IsFreeSite(pos, settings.MaxDiameter * 0.5f, 0)) continue;
                float room = float.MaxValue;
                for (int n = 0; n < colonies.Count; n++) room = Mathf.Min(room, FlatDistance(pos, colonies[n].center));
                if (room < settings.colonySpacing) continue;
                int hills = r.Next(settings.startTownHills.x, settings.startTownHills.y + 1);
                var colony = CreateColony(pos);
                colony.solo = hills <= 1;
                for (int n = 0; n < hills; n++)
                {
                    Vector3 spot = pos;
                    if (n > 0 && !FindTownSpot(colony, out spot)) break;
                    var h = CreateAnthill(spot, 1);
                    h.colonyId = colony.id;
                    SeedStartingHill(h, r);
                }
                break;
            }
        }
    }

    string CornerReport()
    {
        if (!CornersOn) return "corners first: off";
        var sb = new System.Text.StringBuilder("corners first (target " + settings.cornerHills + "):");
        for (int i = 0; i < 4; i++) sb.Append($" [{CornerPoint(i).x:0},{CornerPoint(i).z:0}] {CornerHills(i)}");
        return sb.ToString();
    }
}
