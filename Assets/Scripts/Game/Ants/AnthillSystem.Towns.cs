using UnityEngine;

// Hooks for the POI gameplay (Docs/Design/TOWNS.md, TownSystem): ambushes from buildings, rousing the groups
// around a POI, and raids sent at an outpost instead of the base.
public partial class AnthillSystem
{
    // Spare soldiers of the hills within 'radius' of 'center' come out at 'door' and go for the truck.
    // Returns how many ants came out (0 = no hill had any to spare).
    public int SpawnAmbush(Vector3 door, int soldiers, Vector3 center, float radius, TruckEntity truck)
    {
        if (truck == null || soldiers <= 0) return 0;
        int left = soldiers;
        for (int i = 0; i < anthills.Count && left > 0; i++)
        {
            var h = anthills[i];
            if (h == null || !h.IsAlive || h.abomination || FlatDistance(h.position, center) > radius) continue;
            int n = Mathf.Min(left, SpareSoldiers(h));
            if (n <= 0) continue;
            var r = CreateRaid(door, n, 0, h.id);
            h.counts[(int)AntRoleType.Soldier] -= n;
            MoveExcess(h, r);
            r.aggro = true;
            r.targetTruckId = truck.Id;
            r.state = RaidState.Chase;
            Engage(r, door);
            left -= n;
        }
        return soldiers - left;
    }

    // Every idle group within 'radius' of 'point' that would fight there joins the fight on the truck.
    public int RouseNear(Vector3 point, float radius, TruckEntity truck)
    {
        if (truck == null) return 0;
        Vector3 tp = truck.transform.position;
        int n = 0;
        for (int i = 0; i < groups.Count; i++)
        {
            var h = groups[i];
            if (h.aggro || h.removed || h.tactic == AntTactic.Retreat || h.Population <= 0) continue;
            if (FlatDistance(h.position, point) > radius) continue;
            Vector3 leashPoint = h.position;
            switch (h)
            {
                case Anthill hill:
                    if (!InLeash(hill, tp)) continue;
                    break;
                case Raid r:
                    if (r.Storming || r.destination != null) continue;
                    leashPoint = point;
                    break;
                case Forager f:
                    if (f.Soldiers == 0) continue;
                    break;
                default:
                    continue;
            }
            h.aggro = true;
            h.targetTruckId = truck.Id;
            Engage(h, leashPoint);
            n++;
        }
        return n;
    }

    // A raid from the nearest hill with soldiers to spare, marching at 'target' (an outpost). The Director's
    // budget applies on the directed difficulties. Null = no hill could send one.
    // Two small, scripted opening-quest attacks bypass normal director/muster gates.
    // The remembered hill position remains usable if the player destroys it before the second launch.
    public Raid LaunchOpeningRaid(int sourceId, Vector3 sourcePosition)
    {
        var home = FindAnthill(sourceId);
        Vector3 origin = home != null && home.IsAlive ? home.position : sourcePosition;
        var r = CreateRaid(origin + RandomOffset((home != null ? home.radius : 12f) + 10f), 4, 0, sourceId);
        r.openingQuestRaid = true;
        r.state = RaidState.Siege;
        r.waypoint = BaseCenter;
        RaidsLaunched++;
        return r;
    }

    public Raid LaunchRaidAt(Vector3 target, float maxDistance)
    {
        Anthill best = null;
        float bd = maxDistance;
        foreach (var h in anthills)
        {
            if (h == null || !h.IsAlive || h.abomination || SpareSoldiers(h) < 4) continue;
            float d = FlatDistance(h.position, target);
            if (d < bd) { bd = d; best = h; }
        }
        if (best == null) return null;
        int size = Mathf.Min(SpareSoldiers(best), 4 + best.level * 2);
        if (Difficulty.Directed && !DirectorAllowsRaid(size)) return null;
        var r = CreateRaid(best.position + RandomOffset(best.radius + 10f), size, 0, best.id);
        best.counts[(int)AntRoleType.Soldier] -= size;
        MoveExcess(best, r);
        r.waypoint = target;
        RaidsLaunched++;
        return r;
    }
}
