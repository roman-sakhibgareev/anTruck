using System.Collections.Generic;
using UnityEngine;

// Points of interest in the countryside bake (Docs/Design/MAP_POI.md): picks which villages become a sanatorium,
// a factory, the research institute or a small town, levels their ground, and bakes the fences, gates, props and
// asphalt. The buildings themselves are built at runtime by PoiSystem from the same deterministic PoiPlanner plan.
// Also paves the trunk roads and the roads into the POIs with an asphalt ribbon (the road tiles cannot follow curves).
public static partial class CountrysideBuilder
{
    static readonly string[] SanatoriumNames = { "Санаторий «Берёзка»", "Санаторий «Сосновый бор»", "Санаторий «Голубые дали»" };
    static readonly string[] FactoryNames = { "Завод «Красный Октябрь»", "Завод «Серп и Молот»", "Завод «Металлист»" };
    static readonly string[] CityNames = { "Новогорск", "Красногорск" };
    // The two maze cities (ROADMAP_2026_11 item 3): between Грушевка and Вербовка, and where the Чистые Пруды / Слобода cluster was.
    static readonly Vector2[] CityTargets = { new Vector2(871f, 1159f), new Vector2(314f, 2475f) };
    static readonly string[] InstituteNames = { "НИИ «Вектор»" };
    static readonly string[] TownNames = { "Красноднепровск", "Зареченск", "Первомайск", "Октябрьск", "Светлогорск", "Новоднепровск", "Комсомольск" };

    // ---------- Layout ----------

    // Turns some villages into POIs: the НИИ far out, two sanatoriums, two factories, five towns. Ordinary villages
    // too close to a POI are removed (the POI takes their place in the road network).
    static void PickPois(Layout L, int seed)
    {
        var rng = new System.Random(seed * 31 + 7);
        float half = L.mapSize * 0.5f;
        var want = new List<(PoiKind kind, float minBase)>
        {
            (PoiKind.Institute, 2000f), (PoiKind.Sanatorium, 900f), (PoiKind.Factory, 900f), (PoiKind.Sanatorium, 900f), (PoiKind.Factory, 900f),
            (PoiKind.Town, 600f), (PoiKind.Town, 600f), (PoiKind.Town, 600f), (PoiKind.Town, 600f), (PoiKind.Town, 600f),
        };
        var chosen = new List<Village>();
        int towns = 0, sans = 0, facs = 0;
        // Maze cities first: the village nearest to the target becomes the city (a new one is added when none is near),
        // and every village under its footprint is removed below, so the road network ends at the city gates.
        for (int ci = 0; ci < CityTargets.Length; ci++)
        {
            Village near = null;
            float nd = 450f;
            foreach (var v in L.villages)
            {
                float d = (v.center - CityTargets[ci]).magnitude;
                if (!v.IsPoi && d < nd) { nd = d; near = v; }
            }
            if (near == null) { near = new Village { center = CityTargets[ci], houses = 30, length = 200f }; L.villages.Add(near); }
            float cityReach = PoiPlanner.HalfExtents(PoiKind.City).magnitude;
            near.center = CityTargets[ci];   // roads are routed after this, so the city can stand exactly on its target
            near.kind = PoiKind.City;
            near.seed = rng.Next(1, int.MaxValue);
            near.name = CityNames[ci % CityNames.Length];
            near.houses = 60;
            near.length = 2f * (cityReach - 40f);
            near.church = false;
            near.variant = 0;
            chosen.Add(near);
        }
        foreach (var w in want)
        {
            int tier = w.kind == PoiKind.Town ? rng.Next(0, 3) : 0;   // towns come in three sizes, never smaller than the original
            float reach = PoiPlanner.HalfExtents(w.kind, tier).magnitude;
            var cands = new List<Village>();
            for (int pass = 0; pass < 2 && cands.Count == 0; pass++)
            {
                float minBase = pass == 0 ? w.minBase : w.minBase * 0.6f;
                foreach (var v in L.villages)
                {
                    if (v.IsPoi || v.center.magnitude < minBase) continue;
                    if (Mathf.Abs(v.center.x) > half - reach - 60f || Mathf.Abs(v.center.y) > half - reach - 60f) continue;
                    bool ok = true;
                    foreach (var c in chosen)
                    {
                        float need = c.kind == PoiKind.Town && w.kind == PoiKind.Town ? 700f : 900f;
                        if ((c.center - v.center).magnitude < need) { ok = false; break; }
                    }
                    if (ok) cands.Add(v);
                }
            }
            if (cands.Count == 0) { Debug.LogWarning($"POI: no site for {w.kind}"); continue; }
            Village pick;
            if (w.kind == PoiKind.Town)
            {
                // The biggest villages grow into towns.
                cands.Sort((a, b) => b.houses.CompareTo(a.houses));
                pick = cands[rng.Next(Mathf.Min(3, cands.Count))];
            }
            else pick = cands[rng.Next(cands.Count)];
            pick.kind = w.kind;
            pick.tier = tier;
            pick.seed = rng.Next(1, int.MaxValue);
            switch (w.kind)
            {
                case PoiKind.Town: pick.name = TownNames[towns++ % TownNames.Length]; pick.houses = 30; break;
                case PoiKind.Sanatorium: pick.name = SanatoriumNames[sans++ % SanatoriumNames.Length]; pick.houses = 18; break;
                case PoiKind.Factory: pick.name = FactoryNames[facs++ % FactoryNames.Length]; pick.houses = 20; break;
                default: pick.name = InstituteNames[0]; pick.houses = 14; break;
            }
            pick.length = 2f * (reach - 40f);    // exported radius = length / 2 + 40 = the site's reach
            pick.church = false;
            pick.variant = 0;
            chosen.Add(pick);
        }
        int removed = L.villages.RemoveAll(v => !v.IsPoi
            && chosen.Exists(c => (c.center - v.center).magnitude < PoiPlanner.HalfExtents(c.kind, c.tier).magnitude + 170f));
        var sb = new System.Text.StringBuilder($"POI: {chosen.Count} sites, {removed} nearby villages removed:");
        foreach (var c in chosen) sb.Append($" {c.kind} {c.name} ({c.center.x:0},{c.center.y:0});");
        Debug.Log(sb.ToString());
    }

    static PoiSite SiteOf(Village v, long skip) => new PoiSite
    {
        kind = v.kind, tier = v.tier, center = v.center, dir = v.dir, seed = v.seed, skip = skip, name = v.name,
        radius = PoiPlanner.HalfExtents(v.kind, v.tier).magnitude,
    };

    static Vector2 NearestEntrance(PoiPlan plan, Vector2 to)
    {
        Vector2 best = plan.site.center;
        float bd = float.MaxValue;
        foreach (var e in plan.entrances)
        {
            Vector2 w = plan.World(e);
            float d = (w - to).sqrMagnitude;
            if (d < bd) { bd = d; best = w; }
        }
        return best;
    }

    // Level ground over the site rectangle (+margin), eased back to the hills over 'fade' metres.
    static void StampFlatRect(Layout L, PoiPlan plan, float margin, float fade)
    {
        float reach = plan.half.magnitude + margin + fade;
        Vector2 c = plan.site.center;
        for (int z = Mathf.Max(0, L.Px(c.y - reach)); z <= Mathf.Min(Grid - 1, L.Px(c.y + reach)); z++)
        for (int x = Mathf.Max(0, L.Px(c.x - reach)); x <= Mathf.Min(Grid - 1, L.Px(c.x + reach)); x++)
        {
            float lv = RectLevel(plan, new Vector2(L.World(x), L.World(z)), margin, fade);
            if (lv > L.flat[z, x]) L.flat[z, x] = lv;
        }
    }

    static float RectLevel(PoiPlan plan, Vector2 world, float margin, float fade)
    {
        Vector2 l = plan.Local(world);
        float outside = new Vector2(Mathf.Max(Mathf.Abs(l.x) - plan.half.x - margin, 0f), Mathf.Max(Mathf.Abs(l.y) - plan.half.y - margin, 0f)).magnitude;
        return 1f - Mathf.SmoothStep(0f, 1f, outside / fade);
    }

    // 0..1: how fully the terrain at (x, z) is levelled for a POI (1 = exactly the base level, so the runtime
    // buildings stand on flat ground). Used by the scene builder's height pass.
    public static float PoiLevel(Layout L, float x, float z)
    {
        float best = 0f;
        var w = new Vector2(x, z);
        foreach (var plan in L.poiPlans)
        {
            float r = plan.half.magnitude + 60f;
            if ((w - plan.site.center).sqrMagnitude > r * r) continue;
            best = Mathf.Max(best, RectLevel(plan, w, 6f, 40f));
        }
        return best;
    }

    static bool InSpec(PoiBuildingSpec b, Vector2 local, float margin)
    {
        var q = Quaternion.Euler(0f, -b.yaw, 0f);
        Vector3 o = q * new Vector3(local.x - b.pos.x, 0f, local.y - b.pos.y);
        float hw = b.width * 0.5f + margin, hd = b.depth * 0.5f + margin;
        if (b.role == PoiRole.Chimney || b.role == PoiRole.WaterTower || b.role == PoiRole.Fountain || b.role == PoiRole.Dome) { hw = Mathf.Max(hw, hd); hd = hw; }
        return Mathf.Abs(o.x) <= hw && Mathf.Abs(o.z) <= hd;
    }

    // A map road (or track) that runs through a POI building: that building is not built (bit in PoiSite.skip).
    static void MarkSkippedBuildings(Layout L)
    {
        int total = 0;
        foreach (var plan in L.poiPlans)
        {
            long skip = 0;
            float reach = plan.half.magnitude + 20f;
            int count = Mathf.Min(64, plan.buildings.Count);
            foreach (var r in L.roads)
            {
                for (int i = 0; i + 1 < r.points.Count; i++)
                {
                    Vector2 a = r.points[i], b = r.points[i + 1], ab = b - a;
                    float t = Mathf.Clamp01(Vector2.Dot(plan.site.center - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-4f));
                    if (Vector2.Distance(plan.site.center, a + ab * t) > reach) continue;
                    int steps = Mathf.Max(1, Mathf.CeilToInt(ab.magnitude / 2f));
                    for (int s = 0; s <= steps; s++)
                    {
                        Vector2 l = plan.Local(Vector2.Lerp(a, b, s / (float)steps));
                        for (int bi = 0; bi < count; bi++)
                            if (((skip >> bi) & 1L) == 0 && InSpec(plan.buildings[bi], l, r.halfWidth + 2f)) skip |= 1L << bi;
                    }
                }
            }
            plan.site.skip = skip;
            for (int bi = 0; bi < count; bi++) if (((skip >> bi) & 1L) != 0) total++;
        }
        if (total > 0) Debug.Log($"POI: {total} buildings left out (a map road runs through them).");
    }

    // The POI sites for AnthillSettings (PoiSystem builds the buildings from them at runtime).
    public static PoiSite[] PoiSites(Layout L)
    {
        var res = new PoiSite[L.poiPlans.Count];
        for (int i = 0; i < res.Length; i++) res[i] = L.poiPlans[i].site;
        return res;
    }

    // ---------- Bake ----------

    static readonly string[] PoiCars = { "Car_VAZ2101_Rusty", "Car_VAZ2101_Red", "Car_Moskvich412_Rusty", "Car_Volga_GAZ21", "Car_ZAZ965_Rusty", "Van_UAZ452_Bukhanka" };

    static void BuildPoi(PoiPlan plan)
    {
        villageInfest = 0f;
        foreach (var f in plan.fences) PoiFenceRun(plan, f);
        foreach (var p in plan.props) PoiPlaceProp(plan, p);
    }

    // One straight fence run: sections between the gaps, an open gate in each gap. Every section is its own
    // destructible (Place records it), concrete slabs are Rock kind (need a heavy hit), pickets break easily.
    static void PoiFenceRun(PoiPlan plan, PoiFence f)
    {
        Vector2 a = plan.World(f.a), b = plan.World(f.b);
        float len = Vector2.Distance(a, b);
        if (len < 1f) return;
        Vector2 dir = (b - a) / len;
        float yaw = Mathf.Atan2(-dir.y, dir.x) * Mathf.Rad2Deg;
        var sec = Prop(f.style);
        float secLen = sec != null ? Mathf.Max(1.5f, sec.size.x) : 2.5f;
        bool picket = f.style.Contains("Picket");

        void Run(float t0, float t1)
        {
            float l = t1 - t0;
            if (l < 0.6f) return;
            int n = Mathf.Max(1, Mathf.RoundToInt(l / secLen));
            float step = l / n, scale = step / secLen;
            for (int i = 0; i < n; i++)
            {
                Vector2 p0 = a + dir * (t0 + i * step), p1 = p0 + dir * step, pm = (p0 + p1) * 0.5f;
                if (Blocked(pm.x, pm.y)) continue;
                if (sec != null) Place(f.style, pm.x, pm.y, yaw, scale, true, 0f, 1f);
                else Fence(p0.x, p0.y, p1.x, p1.y);
            }
            if (picket)
            {
                Vector2 e0 = a + dir * t0, e1 = a + dir * t1;
                if (!Blocked(e0.x, e0.y)) Place("Fence_Post_Wood", e0.x, e0.y, 0f, 1f, true);
                if (!Blocked(e1.x, e1.y)) Place("Fence_Post_Wood", e1.x, e1.y, 0f, 1f, true);
            }
        }

        var gaps = f.gaps != null ? new List<Vector2>(f.gaps) : new List<Vector2>();
        gaps.Sort((p, q) => p.x.CompareTo(q.x));
        float t = 0f;
        foreach (var g in gaps)
        {
            Run(t, Mathf.Clamp(g.x, t, len));
            // Open gate (no collider) across the gap; the truck smashes it like a village gate.
            Vector2 gc = a + dir * ((g.x + g.y) * 0.5f);
            var gate = Prop("Gate_Metal_Soviet");
            if (gate != null)
            {
                float gs = Mathf.Clamp((g.y - g.x) / Mathf.Max(1f, gate.size.x), 0.8f, 2.5f);
                Place("Gate_Metal_Soviet", gc.x, gc.y, yaw, gs);
            }
            t = Mathf.Clamp(g.y, t, len);
        }
        Run(t, len);
    }

    static void PoiPlaceProp(PoiPlan plan, PoiProp p)
    {
        Vector2 w = plan.World(p.pos);
        float yaw = plan.WorldYaw(p.yaw), sc = p.scale > 0f ? p.scale : 1f;
        switch (p.name)
        {
            case "@poplar": Tree(w.x, w.y, TreeKind.Poplar, sc); return;
            case "@birch": Tree(w.x, w.y, TreeKind.Birch, sc); return;
            case "@fruit": Tree(w.x, w.y, TreeKind.Fruit, sc); return;
            case "@pine": Tree(w.x, w.y, TreeKind.Pine, sc); return;
            case "@tree": Tree(w.x, w.y, R() < 0.2f ? TreeKind.Autumn : TreeKind.Oak, sc); return;
            case "@bush": Bush(w.x, w.y); return;
            case "@house": House(w.x, w.y, yaw, R() < 0.15f); return;
            case "@flowers":
                if (!Blocked(w.x, w.y)) Place(Pick("Flowers_Bed", "Flowers_Hollyhock"), w.x, w.y, yaw, sc);
                return;
            case "@car":
                if (!Blocked(w.x, w.y)) Place(PoiCars[rng.Next(PoiCars.Length)], w.x, w.y, yaw + R(-4f, 4f), 1f, true, 0f, 0.95f);
                return;
        }
        if (p.name.StartsWith("@") || Blocked(w.x, w.y)) return;
        string n = p.name;
        // Thin upright things: a post collider instead of the bounding box (lamp arms, sign plates, guy wires).
        if (n.StartsWith("Streetlamp") || n.StartsWith("Sign_") || n == "Bus_Sign_Pole" || n == "Radio_Mast")
        {
            if (!Place(n, w.x, w.y, yaw, sc)) return;
            bool low = n.StartsWith("Sign_") || n == "Bus_Sign_Pole";
            SolidPost(w.x, w.y, n == "Radio_Mast" ? 0.4f : low ? 0.15f : 0.2f, low ? 2.5f : 5f);
            return;
        }
        Place(n, w.x, w.y, yaw, sc, true, 0f, 0.95f);   // AddSolid skips the low ones
    }

    // ---------- Asphalt ----------

    const string AsphaltMat = "P_Asphalt", AsphaltOldMat = "P_AsphaltOld", LineMat = "P_LineWhite";

    // Paved ribbons on the trunk roads, the roads into the POIs and the POI streets; squares are paved too.
    // Village streets stay dirt: the asphalt stops at the village edge. No collider (the terrain carries the truck),
    // not destructible.
    static void PaveRoads(Layout lay)
    {
        // Take the colours from the road tiles (Road_Asphalt_Straight / _Worn) so it matches the showcase pieces.
        Prop("Road_Asphalt_Straight");
        Prop("Road_Asphalt_Worn");
        if (!Palette.ContainsKey(AsphaltMat)) Palette[AsphaltMat] = new Color(0.24f, 0.24f, 0.25f);
        if (!Palette.ContainsKey(AsphaltOldMat)) Palette[AsphaltOldMat] = new Color(0.33f, 0.32f, 0.31f);
        if (!Palette.ContainsKey(LineMat)) Palette[LineMat] = new Color(0.86f, 0.86f, 0.8f);

        int index = 0;
        float km = 0f;
        foreach (var r in lay.roads)
        {
            if (!r.asphalt || r.track) continue;
            // ~2 cm above the terrain (the wheels ride the terrain collider); the PS1 depth offset hides terrain LOD
            km += Ribbon(r.points, r.halfWidth, 0.02f + (index++ % 4) * 0.004f, r.main, AsphaltMat, true);
        }
        foreach (var r in lay.poiRoads)
            if (r.asphalt) km += Ribbon(r.points, r.halfWidth, 0.025f, false, AsphaltMat, false);
        foreach (var plan in lay.poiPlans)
            foreach (var pz in plan.plazas) PavePlaza(plan, pz.center, pz.half);
        Debug.Log($"Asphalt: {km / 1000f:0.0} km of paved road.");
    }

    // The street of an ordinary village (and its well-trodden middle) stays dirt; the base pad has its own surface.
    static bool ClipAsphalt(Vector2 p)
    {
        if (p.magnitude < 75f) return true;
        foreach (var v in layout.villages)
            if (!v.IsPoi && (p - v.center).sqrMagnitude < Sq(v.length * 0.5f + 4f)) return true;
        return false;
    }

    static float Sq(float x) => x * x;

    // Returns the paved length in metres.
    static float Ribbon(List<Vector2> pts, float hw, float lift, bool dashed, string mat, bool clip)
    {
        if (pts == null || pts.Count < 2) return 0f;
        const float Step = 3f;
        var s = new List<Vector2> { pts[0] };
        float carry = Step;
        for (int i = 0; i + 1 < pts.Count; i++)
        {
            Vector2 a = pts[i], b = pts[i + 1];
            float len = Vector2.Distance(a, b);
            if (len < 1e-3f) continue;
            Vector2 d = (b - a) / len;
            float t = carry;
            for (; t < len; t += Step) s.Add(a + d * t);
            carry = t - len;
        }
        if ((s[s.Count - 1] - pts[pts.Count - 1]).sqrMagnitude > 0.25f) s.Add(pts[pts.Count - 1]);
        if (s.Count < 2) return 0f;

        var nrm = new Vector2[s.Count];
        for (int i = 0; i < s.Count; i++)
        {
            Vector2 tg = s[Mathf.Min(i + 1, s.Count - 1)] - s[Mathf.Max(i - 1, 0)];
            tg = tg.sqrMagnitude > 1e-6f ? tg.normalized : Vector2.up;
            nrm[i] = new Vector2(tg.y, -tg.x);
        }
        Vector3 V(Vector2 p, float extra) => new Vector3(p.x, Ground(p.x, p.y) + lift + extra, p.y);

        // Which segments are paved, and how far (along the road) each one is from where the paving stops, so the
        // asphalt crumbles into the dirt road over FadeLen instead of ending in a straight cut.
        int segs = s.Count - 1;
        var on = new bool[segs];
        var segLen = new float[segs];
        for (int i = 0; i < segs; i++)
        {
            Vector2 m = (s[i] + s[i + 1]) * 0.5f;
            on[i] = !(clip && ClipAsphalt(m)) && Mathf.Abs(m.x) <= mapHalf - 5f && Mathf.Abs(m.y) <= mapHalf - 5f;
            segLen[i] = Vector2.Distance(s[i], s[i + 1]);
        }
        // Distance from each segment's centre to the nearest unpaved segment (the polyline's own ends do not count:
        // there the road runs on into a POI or another paved road). -1 = "the previous segment was unpaved".
        var edge = new float[segs];
        float run = float.MaxValue;
        for (int i = 0; i < segs; i++)
        {
            if (!on[i]) { run = -1f; edge[i] = float.MaxValue; continue; }
            if (run < 0f) run = segLen[i] * 0.5f;
            else if (run < float.MaxValue) run += (segLen[i - 1] + segLen[i]) * 0.5f;
            edge[i] = run;
        }
        run = float.MaxValue;
        for (int i = segs - 1; i >= 0; i--)
        {
            if (!on[i]) { run = -1f; continue; }
            if (run < 0f) run = segLen[i] * 0.5f;
            else if (run < float.MaxValue) run += (segLen[i + 1] + segLen[i]) * 0.5f;
            edge[i] = Mathf.Min(edge[i], run);
        }

        float paved = 0f;
        for (int i = 0; i < segs; i++)
        {
            if (!on[i]) continue;
            Vector2 m = (s[i] + s[i + 1]) * 0.5f;
            var chunk = ChunkAt(m.x, m.y);
            var buf = Mat(chunk, mat);
            Vector2 l0 = s[i] + nrm[i] * hw, r0 = s[i] - nrm[i] * hw, l1 = s[i + 1] + nrm[i + 1] * hw, r1 = s[i + 1] - nrm[i + 1] * hw;
            if (edge[i] < FadeLen)
            {
                CrumbleSegment(buf, s[i], s[i + 1], nrm[i], nrm[i + 1], hw, edge[i], segLen[i], lift);
                paved += segLen[i] * 0.5f;
                continue;
            }
            Vector3 c0 = V(s[i], 0f), c1 = V(s[i + 1], 0f);
            Quad(buf, V(l0, 0f), c0, c1, V(l1, 0f), Vector3.up);
            Quad(buf, c0, V(r0, 0f), V(r1, 0f), c1, Vector3.up);
            paved += segLen[i];
            if (dashed && i % 2 == 0)
            {
                const float lw = 0.07f;
                var line = Mat(chunk, LineMat);
                Quad(line, V(s[i] + nrm[i] * lw, 0.02f), V(s[i] - nrm[i] * lw, 0.02f), V(s[i + 1] - nrm[i + 1] * lw, 0.02f), V(s[i + 1] + nrm[i + 1] * lw, 0.02f), Vector3.up);
            }
        }
        return paved;
    }

    // Length (m) over which the asphalt crumbles into the dirt road where the paving stops.
    const float FadeLen = 20f;

    // One ribbon segment near the end of the paving, built from ~1 m patches: the further from the paved road,
    // the narrower the strip (the edges break off first) and the more patches are missing.
    static void CrumbleSegment(Buf buf, Vector2 a, Vector2 b, Vector2 na, Vector2 nb, float hw, float edge, float segLen, float lift)
    {
        float t = Mathf.Clamp01(edge / FadeLen);
        int nu = Mathf.Max(1, Mathf.CeilToInt(segLen)), nw = Mathf.Max(2, Mathf.CeilToInt(hw * 2f));
        Vector2 P(float u, float w) => Vector2.Lerp(a + na * (hw * w), b + nb * (hw * w), u);
        Vector3 V(Vector2 p) => new Vector3(p.x, Ground(p.x, p.y) + lift, p.y);
        for (int iu = 0; iu < nu; iu++)
        for (int iw = 0; iw < nw; iw++)
        {
            float u0 = iu / (float)nu, u1 = (iu + 1) / (float)nu;
            float w0 = -1f + 2f * iw / nw, w1 = -1f + 2f * (iw + 1) / nw;
            Vector2 c = P((u0 + u1) * 0.5f, (w0 + w1) * 0.5f);
            float h = Mathf.Repeat(Mathf.Sin(Mathf.Round(c.x * 2f) * 12.9898f + Mathf.Round(c.y * 2f) * 78.233f) * 43758.547f, 1f);
            float tc = Mathf.Clamp01(t + (h - 0.5f) * 0.25f);
            if (Mathf.Abs((w0 + w1) * 0.5f) > 0.3f + 0.7f * tc) continue;   // edges go first
            if (h > 0.08f + 0.92f * tc) continue;                        // then holes
            Quad(buf, V(P(u0, w1)), V(P(u0, w0)), V(P(u1, w0)), V(P(u1, w1)), Vector3.up);
        }
    }

    // A paved square (local rectangle of the plan), a little below the streets so they draw over it.
    static void PavePlaza(PoiPlan plan, Vector2 center, Vector2 half)
    {
        const float Cell = 4f, Lift = 0.015f;
        int nx = Mathf.Max(1, Mathf.CeilToInt(half.x * 2f / Cell)), nz = Mathf.Max(1, Mathf.CeilToInt(half.y * 2f / Cell));
        Vector3 P(int ix, int iz)
        {
            Vector2 l = center + new Vector2(-half.x + ix * half.x * 2f / nx, -half.y + iz * half.y * 2f / nz);
            Vector2 w = plan.World(l);
            return new Vector3(w.x, Ground(w.x, w.y) + Lift, w.y);
        }
        for (int ix = 0; ix < nx; ix++)
        for (int iz = 0; iz < nz; iz++)
        {
            Vector3 p00 = P(ix, iz), p10 = P(ix + 1, iz), p11 = P(ix + 1, iz + 1), p01 = P(ix, iz + 1);
            Vector3 mid = (p00 + p11) * 0.5f;
            Quad(Mat(ChunkAt(mid.x, mid.z), AsphaltOldMat), p00, p10, p11, p01, Vector3.up);
        }
    }
}
