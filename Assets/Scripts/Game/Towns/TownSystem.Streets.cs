using System.Collections.Generic;
using UnityEngine;

// Phase 2: street fighting. Inside a POI the buildings block the ants' sight (a group only notices the truck
// with a clear line, or when it is close), and an infested POI ambushes a truck that drives in: its hills'
// spare soldiers pour out of the buildings next to the truck and nearby groups join in.
public partial class TownSystem
{
    const float SightBlockMinDist = 18f;    // closer than this they always notice the truck
    const float SightCacheTime = 0.4f;
    const float AmbushCooldown = 300f;
    const float AmbushRouseRadius = 260f;
    const float AmbushDelay = 6f;           // the trap springs after this long inside (play test: instant was a death sentence)
    const float AmbushDoorMin = 25f, AmbushDoorMax = 90f;
    int ambushArmSite = -1;
    float ambushSpringAt;

    int truckSite = -1;                     // POI the local truck is in (or next to), -1 = none
    readonly Dictionary<int, (float time, bool sees)> sightCache = new Dictionary<int, (float, bool)>();
    static readonly RaycastHit[] sightHits = new RaycastHit[8];

    void UpdateTruckSite()
    {
        var truck = Truck;
        var st = truck != null && truck.IsAlive ? SiteNear(truck.transform.position, 30f) : null;
        truckSite = st != null ? st.index : -1;
    }

    // AntManager.GroupIntent: may this group notice the truck? Only POIs matter (open field: always yes).
    public static bool Sees(AntGroup g, Vector3 antPos, TruckEntity truck)
    {
        var t = Instance;
        if (t == null || t.truckSite < 0 || truck == null || g == null) return true;
        Vector3 tp = truck.transform.position;
        Vector3 d = tp - antPos; d.y = 0f;
        if (d.sqrMagnitude < SightBlockMinDist * SightBlockMinDist) return true;
        float now = Time.time;
        if (t.sightCache.TryGetValue(g.id, out var c) && now - c.time < SightCacheTime) return c.sees;
        bool sees = ClearLine(antPos + Vector3.up * 1.2f, tp + Vector3.up * 1.6f);
        t.sightCache[g.id] = (now, sees);
        if (t.sightCache.Count > 512) t.sightCache.Clear();
        return sees;
    }

    // False when a POI building stands between the two points (other scenery does not block: trees, fences).
    static bool ClearLine(Vector3 a, Vector3 b)
    {
        Vector3 dir = b - a;
        float len = dir.magnitude;
        if (len < 0.01f) return true;
        int n = Physics.RaycastNonAlloc(a, dir / len, sightHits, len, 1 << MapLayers.Scenery, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var b2 = PoiBuilding.Of(sightHits[i].collider);
            if (b2 != null && !b2.Ruined) return false;
        }
        return true;
    }

    void TickAmbush()
    {
        if (truckSite < 0 || game.anthills == null) { ambushArmSite = -1; return; }
        var st = sites[truckSite];
        var truck = Truck;
        if (st.Owner != TownOwner.Infested || truck == null || truck.IgnoredByAnts || Now < st.ambushReadyAt) { ambushArmSite = -1; return; }
        Vector3 tp = truck.transform.position;
        Vector3 d = tp - st.center; d.y = 0f;
        if (d.magnitude > st.radius) { ambushArmSite = -1; return; }
        // Armed on entry, springs a few seconds later (a warning toast in between).
        if (ambushArmSite != st.index)
        {
            ambushArmSite = st.index;
            ambushSpringAt = Now + AmbushDelay;
            Toast("В зданиях что-то шевелится…");
            return;
        }
        if (Now < ambushSpringAt) return;
        ambushArmSite = -1;
        st.ambushReadyAt = Now + AmbushCooldown;

        // Doors: the fronts of the buildings closest to the truck (not right on top of it).
        var doors = new List<Vector3>();
        var near = new List<PoiBuilding>(st.buildings);
        near.RemoveAll(b => b == null || b.Ruined);
        near.Sort((a, b) => (a.transform.position - tp).sqrMagnitude.CompareTo((b.transform.position - tp).sqrMagnitude));
        foreach (var b in near)
        {
            Vector3 door = b.transform.position + b.transform.forward * (b.Spec.depth * 0.5f + 2f);
            float dd = (door - tp).sqrMagnitude;
            if (dd < AmbushDoorMin * AmbushDoorMin || dd > AmbushDoorMax * AmbushDoorMax) continue;
            doors.Add(door);
            if (doors.Count >= 3) break;
        }
        int soldiers = 2 + (int)st.poi.kind / 2;
        int spawned = 0;
        foreach (var door in doors)
            spawned += game.anthills.SpawnAmbush(door, soldiers, st.center, st.radius + InfestMargin, truck);
        int roused = game.anthills.RouseNear(st.center, AmbushRouseRadius, truck);
        if (spawned + roused > 0) Toast("Засада! Муравьи лезут из зданий");
    }
}
