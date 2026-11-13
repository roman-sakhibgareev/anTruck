using UnityEngine;

// Ants take a POI from its middle (ROADMAP_2026_11 item 4): a new hill founded inside a city / factory / institute /
// sanatorium moves to the free spot nearest the POI centre, so the first hill stands in the middle and later ones
// spiral outwards (every spot keeps the usual spacing to the hills already there).
public partial class AnthillSystem
{
    Vector3 PoiCentreSpot(Vector3 pos, int colonyId)
    {
        var sites = PoiSystem.Sites;
        int si = PoiSystem.SiteAt(pos, 12f);
        if (si < 0) return pos;
        var site = sites[si];
        if (site.kind == PoiKind.Village) return pos;
        // Buildings come first: a spot already on a live building stays (FindPoiSpot checked the spacing); otherwise the
        // live building nearest the centre that has room. IsFreeSite below rejects scenery, so it only finds ground
        // NEXT to buildings.
        var onB = PoiSystem.Nearest(pos);
        if (onB != null && !onB.Ruined && FlatDistance(onB.transform.position, pos) < 6f) return pos;
        Vector3 cen = new Vector3(site.center.x, 0f, site.center.y);
        PoiBuilding best = null;
        float bestD = float.MaxValue;
        foreach (var pb in PoiSystem.Buildings)
        {
            if (pb == null || pb.Ruined) continue;
            Vector3 bp = pb.transform.position; bp.y = 0f;
            if (FlatDistance(bp, cen) > Mathf.Max(30f, site.radius)) continue;
            float d = FlatDistance(bp, cen);
            if (d >= bestD || TownSystem.BlocksSettle(bp) || !PoiSpotFree(bp)) continue;
            best = pb; bestD = d;
        }
        if (best != null) { Vector3 bp = best.transform.position; bp.y = 0f; return bp; }
        Vector3 c = new Vector3(site.center.x, 0f, site.center.y);
        float reach = Mathf.Max(30f, site.radius);
        float hillR = settings.MaxDiameter * 0.5f;
        float step = Mathf.Max(8f, hillR * 0.6f);
        for (float d = 0f; d <= reach; d += step)
        {
            int n = d < 1f ? 1 : Mathf.Max(6, Mathf.RoundToInt(2f * Mathf.PI * d / step));
            float turn = Range(0f, 360f);
            for (int k = 0; k < n; k++)
            {
                float a = (turn + 360f * k / n) * Mathf.Deg2Rad;
                var p = c + new Vector3(Mathf.Sin(a) * d, 0f, Mathf.Cos(a) * d);
                if (!IsFreeSite(p, hillR, colonyId)) continue;
                return p;
            }
        }
        return pos;
    }

    // A hill founded in / on a POI building fills it with dirt, sticks and stones (PoiBuilding.Infest): the building stays,
    // tougher, one structure with the hill. A growing hill infests every building its dome reaches. Called at founding and growth.
    void InfestBuildingsUnder(Vector3 pos, float radius)
    {
        var list = PoiSystem.Buildings;
        for (int i = 0; i < list.Count; i++)
        {
            var pb = list[i];
            if (pb == null || pb.Ruined) continue;
            pb.Infest(pos, radius);
        }
    }
}
