using UnityEngine;

// Elite hunters: lone elites (a Raid of one soldier with hunter = true) that appear anywhere on
// the map, out of the trucks' sight, and roam freely (no drift to the base). They attack a truck
// they meet, never retreat and never merge with raids. When one dies the next appears after
// hunterRespawn seconds, up to hunterMax for the current evolution tier. Their soldier is always
// elite with at least two affixes (AntManager.ApplyElite). Not during the grace period.
public partial class AnthillSystem
{
    float hunterTimer;

    public int HunterCount
    {
        get
        {
            int n = 0;
            for (int i = 0; i < raids.Count; i++) if (raids[i].hunter) n++;
            return n;
        }
    }

    void UpdateHunters(float t)
    {
        if (GraceActive) return;
        hunterTimer -= t;
        if (hunterTimer > 0f) return;
        if (HunterCount >= NightMods.HunterMax(settings, Evolution.Tier))
        {
            hunterTimer = 10f;
            return;
        }
        if (!FindHunterSpot(out Vector3 spot))
        {
            hunterTimer = 10f;
            return;
        }
        SpawnHunter(spot);
        hunterTimer = NightMods.HunterRespawn(settings, Range(settings.hunterRespawn.x, settings.hunterRespawn.y));
    }

    // Anywhere on the map that is free ground, away from the base and out of every truck's sight.
    bool FindHunterSpot(out Vector3 spot)
    {
        spot = default;
        for (int k = 0; k < 40; k++)
        {
            var p = new Vector3(Range(mapMin.x, mapMax.x), 0f, Range(mapMin.y, mapMax.y));
            if (FlatDistance(p, BaseCenter) < settings.hunterBaseKeepOut) continue;
            if (AntManager.DistanceToPlayers(p) < settings.hunterMinPlayerDistance) continue;
            if (!MapLayers.IsFreeGround(terrain, p, 6f)) continue;
            p.y = ants.GroundHeight(p);
            spot = p;
            return true;
        }
        return false;
    }

    Raid SpawnHunter(Vector3 pos)
    {
        var r = CreateRaid(pos, 1, 0, 0);
        r.hunter = true;
        r.waypoint = NextWaypoint(pos, true);
        return r;
    }

    // Where a thief with loot runs: the nearest living ordinary anthill (null: none).
    public Anthill ThiefHome(Vector3 pos)
    {
        Anthill best = null;
        float bestDist = float.MaxValue;
        for (int i = 0; i < anthills.Count; i++)
        {
            var h = anthills[i];
            if (h.IsRuins || h.abomination || !h.hasQueen) continue;
            float d = FlatDistance(pos, h.position);
            if (d < bestDist)
            {
                bestDist = d;
                best = h;
            }
        }
        return best;
    }

    // The thief got home: the loot feeds the hill.
    public void ThiefDelivered(Anthill h, int amount) => AddSupplies(h, amount * settings.thiefSupplyPerUnit);

    // Debug: a hunter right here.
    public Raid DebugSpawnHunter(Vector3 pos) => SpawnHunter(new Vector3(pos.x, ants.GroundHeight(pos), pos.z));
}
