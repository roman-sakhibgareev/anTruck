using System.Collections.Generic;
using UnityEngine;

// Where the hidden trucks stand in a game. Every new game rolls new spots from the game's seed;
// the result is saved (HiddenTruckSave) so a loaded game finds each truck where it was. A spot
// is always next to cover: a tree, a house or any other solid scenery (MapLayers.Scenery), so
// the truck is half hidden even before its tarp is lifted. The truck parks along the wall with
// its nose out; the tarp, tow bar and colliders ride along because they are children of the site.
public static class HiddenTruckPlacer
{
    public const float NearestDistance = 450f;      // like the old fixed layout: small trucks near, the biggest farthest
    public const float FarthestDistance = 2700f;
    const float MapMargin = 140f;
    const float MinSiteSpacing = 300f;
    const float MinBaseDistance = 300f;
    const float HillClearance = 70f;                // from any living anthill
    const float TownMargin = 40f;                   // beyond AnthillSettings.townRadius from a living colony centre
    const float MaxSlopeDegrees = 6f;
    const float MaxCornerHeightDiff = 0.45f;
    const float WallGap = 1.6f;                     // truck side to wall / trunk
    const float CoverReach = 14f;                   // rays that look for cover
    const float NoseCorridor = 14f;                 // free run ahead of the nose (the tow truck drives in here)
    const int Rays = 16;
    const int StrictAttempts = 2500, RelaxedAttempts = 2500;
    const float PoiChance = 0.5f;                   // share of trucks hidden in a POI (town / walled complex)
    const float PoiDistanceSlack = 900f;            // a POI this far off the truck's wanted distance still counts
    const int PoiAttempts = 1500;
    const int ExtraPoiTries = 14;                   // extra copies: POIs tried per truck
    const float ExtraSpacing = 70f;                 // extra copies may share a POI (the 300 m spacing is for the open map)                   // tries inside the POI before the ordinary search

    static readonly Collider[] overlap = new Collider[8];

    public static HiddenTruckSave[] Capture(HiddenTruckSite[] sites)
    {
        var list = new List<HiddenTruckSave>();
        foreach (var s in sites)
        {
            var p = s.transform.position;
            if (s.Unplaced) continue;
            list.Add(new HiddenTruckSave { id = s.truckId, copy = s.copy, x = p.x, z = p.z, yaw = s.Yaw });
        }
        return list.ToArray();
    }

    // Puts every site where the save says; sites the save does not know (a new game, an older
    // save, a changed truck list) are rolled from the seed.
    public static void Arrange(HiddenTruckSite[] sites, HiddenTruckSave[] saved, GameManager game)
    {
        var terrain = game.anthills != null ? game.anthills.terrain : null;
        if (terrain == null) return;
        var open = new List<HiddenTruckSite>();
        foreach (var s in sites)
        {
            HiddenTruckSave hit = null;
            if (saved != null) foreach (var r in saved) if (r.id == s.truckId && r.copy == s.copy) hit = r;
            if (hit != null) Apply(s, terrain, hit.x, hit.z, hit.yaw);
            else open.Add(s);
        }
        if (open.Count == 0) return;

        open.Sort((a, b) => a.copy != b.copy ? a.copy.CompareTo(b.copy) : SpecIndex(a).CompareTo(SpecIndex(b)));
        var rng = new System.Random(game.Seed ^ 0x517A3D);
        var taken = new List<Vector2>();
        foreach (var s in sites)
            if (!open.Contains(s)) taken.Add(new Vector2(s.transform.position.x, s.transform.position.z));
        // POIs (towns, sanatoriums, factories, institutes) that can still take a truck: one truck per POI.
        var freePois = new List<PoiSite>();
        foreach (var site in PoiSystem.Sites)
        {
            if (site.kind == PoiKind.Village) continue;
            bool used = false;
            foreach (var q in taken) if ((q - site.center).magnitude < site.radius + 60f) { used = true; break; }
            if (!used) freePois.Add(site);
        }
        for (int i = 0; i < open.Count; i++)
        {
            var s = open[i];
            float want = Mathf.Lerp(NearestDistance, FarthestDistance, Mathf.Clamp01((SpecIndex(s) - 1) / (float)Mathf.Max(1, TruckSpecs.All.Length - 2)));
            PoiSite? poi = null;
            // Extra copies always stand in a POI (nearest free one, any distance); the scene's own site rolls PoiChance.
            bool extra = s.copy > 0;
            if (!extra && rng.NextDouble() < PoiChance && PickPoi(freePois, want, PoiDistanceSlack, out int pi))
            {
                poi = freePois[pi];
                freePois.RemoveAt(pi);
            }
            Vector3 pos = default; float yaw = 0f; string how = "";
            bool found;
            if (extra)
            {
                // Try POIs nearest-first (free ones, then any non-village POI again): up to ExtraPoiTries POIs, trucks may share a big POI.
                found = false;
                var cand = new List<PoiSite>(freePois);
                foreach (var site in PoiSystem.Sites) if (site.kind != PoiKind.Village && !cand.Contains(site)) cand.Add(site);
                cand.Sort((a, b) => Mathf.Abs(a.center.magnitude - want).CompareTo(Mathf.Abs(b.center.magnitude - want)));
                for (int c = 0; c < cand.Count && c < ExtraPoiTries && !found; c++)
                {
                    found = TryFind(s, terrain, game, want, cand[c], taken, rng, ExtraSpacing, out pos, out yaw, out how);
                    if (found) freePois.Remove(cand[c]);
                }
            }
            else found = TryFind(s, terrain, game, want, poi, taken, rng, MinSiteSpacing, out pos, out yaw, out how);
            if (found)
            {
                Apply(s, terrain, pos.x, pos.z, yaw);
                taken.Add(new Vector2(pos.x, pos.z));
                s.PlacementNote = how;
            }
            else if (extra)
            {
                s.Unplaced = true;
                s.PlacementNote = "extra copy: no POI spot";
            }
            else
            {
                s.PlacementNote = "FALLBACK: scene position (no spot found)";
                Debug.LogWarning($"HiddenTruckPlacer: no spot for {s.truckId}, it stays at its scene position");
                var p = s.transform.position;
                taken.Add(new Vector2(p.x, p.z));
            }
        }
    }

    // The free POI whose distance from the base is closest to the truck's wanted distance (within PoiDistanceSlack).
    static bool PickPoi(List<PoiSite> pois, float want, float slack, out int index)
    {
        index = -1;
        float best = slack;
        for (int i = 0; i < pois.Count; i++)
        {
            float d = Mathf.Abs(pois[i].center.magnitude - want);
            if (d < best) { best = d; index = i; }
        }
        return index >= 0;
    }

    static int SpecIndex(HiddenTruckSite s)
    {
        for (int i = 0; i < TruckSpecs.All.Length; i++) if (TruckSpecs.All[i].id == s.truckId) return i;
        return 0;
    }

    // ---------- search ----------

    static bool TryFind(HiddenTruckSite site, Terrain terrain, GameManager game, float wantDist, PoiSite? poi, List<Vector2> taken,
        System.Random rng, float spacing, out Vector3 pos, out float yaw, out string how)
    {
        pos = default;
        yaw = 0f;
        how = "";
        var spec = site.Spec;
        var settings = game.anthillSettings;
        bool wantVillage = site.coverName != null && (site.coverName.Contains("Junk") || site.coverName.Contains("Shed"));
        float half = terrain.terrainData.size.x * 0.5f - MapMargin;

        // Half of the trucks that do not need a village hide in the wild (tree groups, field edges, dead ends).
        bool preferWild = poi == null && !wantVillage && rng.NextDouble() < 0.5;
        // A POI truck first tries spots inside its POI (against a building or a fence), then the ordinary search.
        int poiTries = poi != null ? PoiAttempts : 0;
        bool poiOnly = site.copy > 0;   // extra copies never fall back to the open map
        for (int attempt = 0; attempt < poiTries + StrictAttempts + RelaxedAttempts; attempt++)
        {
            bool inPoi = attempt < poiTries;
            if (poiOnly && attempt >= poiTries) break;
            int a = attempt - poiTries;
            bool strict = inPoi || a < StrictAttempts;
            Vector2 p;
            if (inPoi)
            {
                var ps = poi.Value;
                float r = ps.radius * Mathf.Sqrt((float)rng.NextDouble());
                float pa = (float)rng.NextDouble() * Mathf.PI * 2f;
                p = ps.center + new Vector2(Mathf.Cos(pa), Mathf.Sin(pa)) * r;
                if (p.magnitude < MinBaseDistance) continue;
            }
            else
            {
                float band = 120f + a * 0.4f;
                float dist = wantDist + ((float)rng.NextDouble() - 0.5f) * 2f * band;
                float ang = (float)rng.NextDouble() * Mathf.PI * 2f;
                p = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * dist;
                if (dist < MinBaseDistance) continue;
            }
            if (Mathf.Abs(p.x) > half || Mathf.Abs(p.y) > half) continue;
            bool apart = true;
            foreach (var q in taken) if ((q - p).sqrMagnitude < spacing * spacing) { apart = false; break; }
            if (!apart) continue;
            if (!OutsideAntLand(game, settings, p)) continue;
            bool inVillage = InVillage(settings, p, 60f);
            if (strict && !inPoi && wantVillage && !inVillage) continue;
            bool wildHunt = preferWild && a < StrictAttempts / 2;
            if (wildHunt && inVillage) continue;

            float y = terrain.SampleHeight(new Vector3(p.x, 0f, p.y)) + terrain.transform.position.y;
            if (SlopeAt(terrain, p.x, p.y) > MaxSlopeDegrees) continue;
            var origin = new Vector3(p.x, y + 1.4f, p.y);
            // Cheap reject: any scenery within reach at all?
            if (!Physics.CheckSphere(origin, CoverReach, 1 << MapLayers.Scenery, QueryTriggerInteraction.Ignore)) continue;

            // The nearest wall / trunk around the spot decides the parking line.
            if (!NearestWall(origin, out RaycastHit wall)) continue;
            Vector3 n = wall.normal;
            n.y = 0f;
            if (n.sqrMagnitude < 0.1f) continue;
            n.Normalize();
            Vector3 along = new Vector3(-n.z, 0f, n.x);
            int first = rng.Next(2);   // random nose direction first, the other one is the fallback
            for (int dir = 0; dir < 2; dir++)
            {
                Vector3 fwd = (dir + first) % 2 == 0 ? along : -along;
                float cy = Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg;
                var rot = Quaternion.Euler(0f, cy, 0f);
                Vector3 centerFlat = wall.point + n * (spec.halfWidth + WallGap);
                // origin of the truck so that the body box is centred on centerFlat
                Vector3 originFlat = centerFlat - rot * new Vector3(0f, 0f, (spec.zFront + spec.zRear) * 0.5f);
                if (!ValidateSpot(terrain, game, spec, originFlat, cy, strict, wildHunt, out string why)) continue;
                if (inPoi)
                {
                    // Hidden from outside the POI: buildings / fences must block the view from the surrounding ring
                    // (strict for the first part of the search, a little exposure allowed near the end).
                    float seen = ExposedFromOutside(terrain, poi.Value, originFlat + rot * new Vector3(0f, spec.height * 0.5f, (spec.zFront + spec.zRear) * 0.5f));
                    if (seen > (attempt < poiTries * 2 / 3 ? 0.07f : 0.25f)) continue;
                }
                pos = new Vector3(originFlat.x, 0f, originFlat.z);
                yaw = cy;
                string where = inPoi ? $"POI {poi.Value.kind} '{poi.Value.name}'" : inVillage ? "village" : "wild";
                how = $"{(strict ? "strict" : "relaxed")}, {where}, {why}, attempt {attempt}";
                return true;
            }
        }
        return false;
    }

    // Share (0..1) of 16 viewpoints on a ring just outside the POI that have a clear line to the point.
    static float ExposedFromOutside(Terrain terrain, PoiSite ps, Vector3 target)
    {
        const int views = 16;
        int seen = 0;
        float ringR = ps.radius + 35f;
        for (int i = 0; i < views; i++)
        {
            float a = i / (float)views * Mathf.PI * 2f;
            Vector2 q = ps.center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * ringR;
            float qy = terrain.SampleHeight(new Vector3(q.x, 0f, q.y)) + terrain.transform.position.y + 2.5f;
            if (!Physics.Linecast(new Vector3(q.x, qy, q.y), target, 1 << MapLayers.Scenery, QueryTriggerInteraction.Ignore)) seen++;
        }
        return seen / (float)views;
    }

    static bool NearestWall(Vector3 origin, out RaycastHit best)
    {
        best = default;
        float bestD = float.MaxValue;
        for (int i = 0; i < Rays; i++)
        {
            float a = i / (float)Rays * Mathf.PI * 2f;
            var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            if (Physics.Raycast(origin, d, out RaycastHit hit, CoverReach, 1 << MapLayers.Scenery, QueryTriggerInteraction.Ignore) && hit.distance < bestD)
            {
                bestD = hit.distance;
                best = hit;
            }
        }
        return bestD < float.MaxValue;
    }

    static bool ValidateSpot(Terrain terrain, GameManager game, TruckSpec spec, Vector3 originFlat, float yaw, bool strict, bool wildHunt, out string why)
    {
        why = "";
        var rot = Quaternion.Euler(0f, yaw, 0f);
        float zc = (spec.zFront + spec.zRear) * 0.5f;
        float hx = spec.halfWidth, hz = spec.Length * 0.5f;

        // Ground under the footprint: not steep, not a road, no big height step.
        float minH = float.MaxValue, maxH = float.MinValue;
        for (int k = 0; k < 9; k++)
        {
            float lx = (k % 3 - 1) * (hx + 1.2f), lz = zc + (k / 3 - 1) * (hz + 1.2f);
            Vector3 w = originFlat + rot * new Vector3(lx, 0f, lz);
            float h = terrain.SampleHeight(new Vector3(w.x, 0f, w.z));
            minH = Mathf.Min(minH, h);
            maxH = Mathf.Max(maxH, h);
            if (SlopeAt(terrain, w.x, w.z) > MaxSlopeDegrees) return false;
            if (RoadAt(terrain, w.x, w.z) > 0.12f) return false;
        }
        if (maxH - minH > MaxCornerHeightDiff) return false;
        float gy = terrain.SampleHeight(new Vector3(originFlat.x, 0f, originFlat.z)) + terrain.transform.position.y;

        // No scenery under the truck and its tarp.
        Vector3 boxCenter = new Vector3(originFlat.x, gy, originFlat.z) + rot * new Vector3(0f, spec.height * 0.5f + 0.4f, zc);
        Vector3 boxHalf = new Vector3(hx + 0.9f, spec.height * 0.5f + 0.1f, hz + 0.9f);
        if (Physics.CheckBox(boxCenter, boxHalf, rot, 1 << MapLayers.Scenery, QueryTriggerInteraction.Ignore)) return false;

        // Cover: enough solid scenery around the truck to hide it.
        Vector3 eye = boxCenter + Vector3.up * 0.2f;
        int near = 0, far = 0;
        for (int i = 0; i < Rays; i++)
        {
            float a = i / (float)Rays * Mathf.PI * 2f;
            var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            if (Physics.Raycast(eye + d * hz * 0.5f, d, out RaycastHit hit, CoverReach + 4f, 1 << MapLayers.Scenery, QueryTriggerInteraction.Ignore))
            {
                far++;
                if (hit.distance < 8f) near++;
            }
        }
        // wild spots have fewer solid things around (a tree group, a lone tree and a bush), so they may pass with less
        if (wildHunt ? (near < 1 || far < 2) : strict ? (near < 2 || far < 4) : (near < 1)) return false;

        // The nose looks out: a free corridor for the tow truck, ending on open ground.
        Vector3 fwd = rot * Vector3.forward;
        Vector3 noseStart = boxCenter + fwd * (hz + 0.2f);
        var corridorHalf = new Vector3(hx + 0.6f, spec.height * 0.5f, 0.3f);
        if (Physics.BoxCast(noseStart, corridorHalf, fwd, out _, rot, NoseCorridor, 1 << MapLayers.Scenery, QueryTriggerInteraction.Ignore)) return false;
        Vector3 mouth = noseStart + fwd * (NoseCorridor + 3f);
        if (Physics.CheckSphere(mouth + Vector3.up * 1.5f, 3f, 1 << MapLayers.Scenery, QueryTriggerInteraction.Ignore)) return false;
        why = $"cover {near}/{far} rays";
        return true;
    }

    // ---------- helpers ----------

    static bool OutsideAntLand(GameManager game, AnthillSettings settings, Vector2 p)
    {
        var anthills = game.anthills;
        if (anthills == null) return true;
        var flat = new Vector3(p.x, 0f, p.y);
        foreach (var h in anthills.Anthills)
        {
            if (h == null || h.IsRuins) continue;
            var d = h.position - flat;
            d.y = 0f;
            if (d.sqrMagnitude < HillClearance * HillClearance) return false;
        }
        float townR = (settings != null ? settings.townRadius : 140f) + TownMargin;
        foreach (var c in anthills.Colonies)
        {
            if (c == null || !c.Alive) continue;
            var d = c.center - flat;
            d.y = 0f;
            if (d.sqrMagnitude < townR * townR) return false;
        }
        return true;
    }

    static bool InVillage(AnthillSettings settings, Vector2 p, float extra)
    {
        if (settings == null || settings.villages == null) return false;
        foreach (var v in settings.villages)
            if ((v.center - p).magnitude <= v.radius + extra) return true;
        return false;
    }

    public static float SlopeAt(Terrain terrain, float x, float z)
    {
        var data = terrain.terrainData;
        var local = new Vector3(x, 0f, z) - terrain.transform.position;
        return data.GetSteepness(Mathf.Clamp01(local.x / data.size.x), Mathf.Clamp01(local.z / data.size.z));
    }

    // Road or crop field coverage 0..1 at a point (ground a hidden truck must not stand on).
    static float RoadAt(Terrain terrain, float x, float z)
    {
        var data = terrain.terrainData;
        if (data.alphamapLayers <= MapLayers.RoadLayer) return 0f;
        var local = new Vector3(x, 0f, z) - terrain.transform.position;
        int ax = Mathf.Clamp(Mathf.RoundToInt(local.x / data.size.x * (data.alphamapWidth - 1)), 0, data.alphamapWidth - 1);
        int az = Mathf.Clamp(Mathf.RoundToInt(local.z / data.size.z * (data.alphamapHeight - 1)), 0, data.alphamapHeight - 1);
        var a = data.GetAlphamaps(ax, az, 1, 1);
        float worst = a[0, 0, MapLayers.RoadLayer];
        // Crop fields (layers after the road: wheat, sunflowers) are open ground too: no cover there.
        for (int l = MapLayers.RoadLayer + 1; l < data.alphamapLayers; l++) worst = Mathf.Max(worst, a[0, 0, l]);
        return worst;
    }

    // Moves the site to (x, z) with the given yaw, lying on the ground.
    static void Apply(HiddenTruckSite site, Terrain terrain, float x, float z, float yaw)
    {
        var data = terrain.terrainData;
        var local = new Vector3(x, 0f, z) - terrain.transform.position;
        float y = terrain.SampleHeight(new Vector3(x, 0f, z)) + terrain.transform.position.y;
        Vector3 normal = data.GetInterpolatedNormal(Mathf.Clamp01(local.x / data.size.x), Mathf.Clamp01(local.z / data.size.z));
        site.transform.SetPositionAndRotation(new Vector3(x, y, z), Quaternion.FromToRotation(Vector3.up, normal) * Quaternion.Euler(0f, yaw, 0f));
        site.Yaw = yaw;
    }
}

[System.Serializable]
public class HiddenTruckSave
{
    public string id;
    public int copy;   // 0 = the truck's own site, 1.. = extra POI copies (old saves have none)
    public float x, z, yaw;
}
