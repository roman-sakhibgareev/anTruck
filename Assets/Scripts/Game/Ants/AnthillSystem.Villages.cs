using System.Collections.Generic;
using UnityEngine;

// The map's abandoned villages (AnthillSettings.villages, written by the scene builder) as ant ground:
//  - rich loot: forager columns walk to a village in reach now and then and bring home
//    villageLootMult x the supplies; a looted village is empty for villageLootCooldown s;
//  - towns: some starting towns (villageStartTowns) and the front line's new towns settle in
//    villages instead of open ground. The town is centred on the village; its hills stand on the
//    free ground in and around it (a hill keeps room for its biggest dome, so houses keep them
//    to the outskirts).
public partial class AnthillSystem
{
    float[] villageReady;           // game time each village may be looted again
    public int VillageLoots { get; private set; }

    AnthillSettings.VillageSite[] Villages => settings.villages;
    bool HasVillages => settings.villages != null && settings.villages.Length > 0;

    void ResetVillages()
    {
        villageReady = HasVillages ? new float[settings.villages.Length] : null;
        VillageLoots = 0;
    }

    // Index of the village whose built-up area (plus 'extra') contains the point, or -1.
    int VillageAt(Vector3 pos, float extra = 0f)
    {
        if (!HasVillages) return -1;
        var v = Villages;
        int best = -1;
        float bestDist = float.MaxValue;
        for (int i = 0; i < v.Length; i++)
        {
            float d = Mathf.Sqrt((pos.x - v[i].center.x) * (pos.x - v[i].center.x) + (pos.z - v[i].center.y) * (pos.z - v[i].center.y));
            if (d <= v[i].radius + extra && d < bestDist)
            {
                bestDist = d;
                best = i;
            }
        }
        return best;
    }

    Vector3 VillageCenter(int i)
    {
        var c = Villages[i].center;
        return new Vector3(c.x, 0f, c.y);
    }

    // Supplies of a column that looted at 'spot': villages are rich.
    float LootMultAt(Vector3 spot) => VillageAt(spot) >= 0 ? settings.villageLootMult : 1f;

    // A column's goal in a village within reach of the hill (not lately looted, not by the base).
    bool PickVillageForageSpot(Anthill h, out Vector3 spot)
    {
        spot = default;
        if (!HasVillages) return false;
        if (villageReady == null || villageReady.Length != Villages.Length) ResetVillages();
        float total = 0f;
        var weights = new float[Villages.Length];
        for (int i = 0; i < weights.Length; i++)
        {
            if (villageReady[i] > GameTime) continue;
            Vector3 c = VillageCenter(i);
            float d = FlatDistance(c, h.position);
            if (d > settings.villageForageRadius || FlatDistance(c, BaseCenter) < settings.forageBaseKeepOut + Villages[i].radius) continue;
            weights[i] = (4f + Villages[i].houses) / (1f + d / 300f);
            total += weights[i];
        }
        if (total <= 0f) return false;
        float roll = Range(0f, total);
        for (int i = 0; i < weights.Length; i++)
        {
            roll -= weights[i];
            if (weights[i] <= 0f || roll > 0f) continue;
            villageReady[i] = GameTime + settings.villageLootCooldown;
            VillageLoots++;
            spot = VillageCenter(i) + RandomOffset(Villages[i].radius * 0.5f);
            spot.y = ants.GroundHeight(spot);
            return true;
        }
        return false;
    }

    // Free ground for a first hill in or next to the village, as near its middle as there is room.
    bool FindVillageHillSpot(int village, out Vector3 spot)
    {
        spot = default;
        var v = Villages[village];
        Vector3 c = VillageCenter(village);
        float best = float.MaxValue;
        float reach = v.radius + 80f;
        for (int i = 0; i < 140; i++)
        {
            Vector3 p = c + RandomOffset(reach * Mathf.Sqrt(Range(0.02f, 1f)));
            if (FlatDistance(p, BaseCenter) < settings.expeditionMinBaseDistance) continue;
            float d = FlatDistance(p, c);
            if (d >= best) continue;
            if (!IsFreeSite(p, settings.MaxDiameter * 0.5f, 0)) continue;
            best = d;
            spot = p;
        }
        return best < float.MaxValue;
    }

    // A starting town in a village on its sector of the compass (any bearing as a second try).
    bool TryVillageStartTown(float bearing, float span, System.Random rng, out Vector3 center, out Vector3 hill)
    {
        center = hill = default;
        if (!HasVillages) return false;
        var order = new List<int>();
        for (int i = 0; i < Villages.Length; i++) order.Add(i);
        for (int i = order.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (order[i], order[j]) = (order[j], order[i]);
        }
        for (int pass = 0; pass < 2; pass++)
        {
            int tries = 0;
            foreach (int i in order)
            {
                Vector3 c = VillageCenter(i);
                Vector3 fromBase = c - BaseCenter;
                fromBase.y = 0f;
                if (fromBase.magnitude < settings.colonyStartDistance) continue;
                if (pass == 0 && Mathf.Abs(Mathf.DeltaAngle(Mathf.Atan2(fromBase.x, fromBase.z) * Mathf.Rad2Deg, bearing)) > span) continue;
                if (VillageTaken(c)) continue;
                if (++tries > 10) break;
                if (!FindVillageHillSpot(i, out Vector3 spot)) continue;
                center = c;
                hill = spot;
                return true;
            }
        }
        return false;
    }

    // Another town already sits there (centres of two towns stay colonySpacing apart).
    bool VillageTaken(Vector3 c)
    {
        for (int k = 0; k < colonies.Count; k++)
            if (FlatDistance(c, colonies[k].center) < settings.colonySpacing) return true;
        return false;
    }

    // A village for the next front town: close to the ideal spot one frontStep closer to the base,
    // nearer to the base than 'from' by a good part of a step.
    bool FindVillageFrontSpot(Vector3 from, out Vector3 spot, out Vector3 center)
    {
        spot = center = default;
        if (!HasVillages) return false;
        Vector3 toBase = BaseCenter - from;
        toBase.y = 0f;
        if (toBase.sqrMagnitude < 1f) return false;
        Vector3 ideal = from + toBase.normalized * settings.frontStep;
        float fromBaseDist = FlatDistance(from, BaseCenter);
        var scored = new List<(float score, int i)>();
        for (int i = 0; i < Villages.Length; i++)
        {
            Vector3 c = VillageCenter(i);
            float baseDist = FlatDistance(c, BaseCenter);
            if (baseDist < settings.expeditionMinBaseDistance + Villages[i].radius) continue;
            if (baseDist > fromBaseDist - settings.frontStep * 0.25f) continue;
            float miss = FlatDistance(c, ideal);
            if (miss > settings.frontStep * settings.villageReach + Villages[i].radius) continue;
            if (VillageTaken(c)) continue;
            scored.Add((miss - Villages[i].houses * 2f, i));
        }
        scored.Sort((a, b) => a.score.CompareTo(b.score));
        for (int k = 0; k < Mathf.Min(3, scored.Count); k++)
        {
            if (!FindVillageHillSpot(scored[k].i, out spot)) continue;
            center = VillageCenter(scored[k].i);
            return true;
        }
        return false;
    }

    // Debug: a spot beside the nearest village that has a town in it (else the nearest village).
    public bool NearestVillage(Vector3 from, out Vector3 spot)
    {
        spot = default;
        if (!HasVillages) return false;
        int best = -1;
        float bestScore = float.MaxValue;
        for (int i = 0; i < Villages.Length; i++)
        {
            float d = FlatDistance(VillageCenter(i), from);
            bool town = false;
            for (int k = 0; k < colonies.Count; k++) if (VillageAt(colonies[k].center) == i) town = true;
            float score = d - (town ? 600f : 0f);
            if (score < bestScore)
            {
                bestScore = score;
                best = i;
            }
        }
        if (best < 0) return false;
        spot = VillageCenter(best) + Vector3.right * (Villages[best].radius + 30f);
        return true;
    }

    public string VillageReport()
    {
        if (!HasVillages) return "no villages in the settings (rebuild the scene)";
        int towns = 0, looted = 0;
        for (int i = 0; i < Villages.Length; i++)
        {
            for (int k = 0; k < colonies.Count; k++) if (VillageAt(colonies[k].center) == i) { towns++; break; }
            if (villageReady != null && i < villageReady.Length && villageReady[i] > GameTime) looted++;
        }
        return $"villages {Villages.Length}: {towns} hold an ant town, {looted} looted now, {VillageLoots} column trips so far";
    }
}
