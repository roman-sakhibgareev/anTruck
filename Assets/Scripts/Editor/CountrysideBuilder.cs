using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// Generates the Ukrainian countryside of the prototype map: a network of small villages
// (whitewashed houses with gable roofs, fences, wells, a church in the bigger ones), dirt roads
// between them, fields, shelterbelts, forests, bushes, haystacks, windmills and power poles.
// The layout (PrototypeSceneBuilder passes it to the terrain) flattens the ground around
// villages and roads and paints roads and fields into the terrain layers; the scenery itself is
// combined into a few meshes per 320 m chunk (one visual mesh with a submesh per material, one
// collision mesh with houses and trunks on the Scenery layer).
public static partial class CountrysideBuilder
{
    const string Dir = "Assets/Prototype/Scenery";
    public const int Grid = 2048;
    const float TrackHalfWidth = 2.4f;   // ~5 m wide: about 1.5 cells on the 6400 m map

    // The layout of the last Generate call (hidden truck sites are placed against it).
    public static Layout LastLayout;

    public class Village
    {
        public Vector2 center;
        public Vector2 dir;         // street direction
        public float length;
        public int houses;
        public bool church;
        public int variant;         // 0 one street, 1 crossroads (a second street across the middle)
        // Point of interest (MAP_POI.md): Village = an ordinary village; else the site replaces it.
        public PoiKind kind;
        public int tier;            // Town size tier (PoiPlanner.TownTierStep)
        public int seed;
        public string name;
        public PoiPlan plan;        // built once the direction is known
        public bool IsPoi => kind != PoiKind.Village;
        public Vector2 CrossDir => new Vector2(dir.y, -dir.x);
        public float CrossLength => Mathf.Max(length * 0.8f, 140f);   // houses sit 38 m+ from the centre, past the main street's yards
    }

    public class Road
    {
        public List<Vector2> points = new List<Vector2>();
        public float halfWidth;
        public bool main;
        public bool track;          // off-road dirt track: narrow, not flattened, painted as dirt
        public bool asphalt;        // gets a paved ribbon mesh (trunk roads, roads to the POIs, POI streets)
    }

    public class Field
    {
        public Vector2 center, half;
        public float yaw;
        public int kind;            // 1 wheat, 2 sunflower, 3 plowed
    }

    public class Layout
    {
        public float mapSize;
        public readonly List<Village> villages = new List<Village>();
        public readonly List<Road> roads = new List<Road>();
        public readonly List<Field> fields = new List<Field>();
        public readonly List<Road> poiRoads = new List<Road>();         // paved streets inside the POIs (asphalt ribbons)
        public readonly List<PoiPlan> poiPlans = new List<PoiPlan>();   // one per POI village, same order as they appear in 'villages'
        public float[,] road = new float[Grid, Grid];       // [z, x] road coverage 0..1
        public float[,] flat = new float[Grid, Grid];       // how much the hills are flattened here
        public byte[,] field = new byte[Grid, Grid];        // field kind
        public float[,] trail = new float[Grid, Grid];      // [z, x] off-road track coverage 0..1
        public readonly List<Vector2> trackEnds = new List<Vector2>();   // where wild trails stop
        public float cell => mapSize / Grid;

        public int Px(float world) => Mathf.Clamp(Mathf.RoundToInt((world + mapSize * 0.5f) / mapSize * (Grid - 1)), 0, Grid - 1);
        public float World(int pixel) => pixel / (float)(Grid - 1) * mapSize - mapSize * 0.5f;
        public float RoadAt(float x, float z) => road[Px(z), Px(x)];
        public float FlatAt(float x, float z) => flat[Px(z), Px(x)];
        public float TrailAt(float x, float z) => trail[Px(z), Px(x)];
        public bool Occupied(float x, float z)
        {
            int px = Px(x), pz = Px(z);
            return field[pz, px] != 0 || flat[pz, px] > 0.02f || road[pz, px] > 0.02f || trail[pz, px] > 0.02f;
        }
    }

    // ---------- Layout ----------

    public static Layout Generate(float mapSize, int seed)
    {
        var rng = new System.Random(seed);
        float R() => (float)rng.NextDouble();
        var L = new Layout { mapSize = mapSize };
        float half = mapSize * 0.5f;
        float k = mapSize / 3200f;                 // 1 = the original 3200 m map

        // Villages on a jittered grid, none near the base (the base sits at the origin).
        // Fewer per square km than before and a noise field that leaves whole regions empty:
        // the empty land is where the dead ends and the off-road tracks go.
        int cells = Mathf.Max(6, Mathf.RoundToInt(5.1f * k));
        float cell = (mapSize - 500f) / cells;
        float noiseOffset = (seed % 977) * 0.37f;
        for (int cz = 0; cz < cells; cz++)
        for (int cx = 0; cx < cells; cx++)
        {
            var c = new Vector2(-half + 250f + (cx + 0.5f) * cell + (R() - 0.5f) * cell * 0.6f,
                                -half + 250f + (cz + 0.5f) * cell + (R() - 0.5f) * cell * 0.6f);
            float wild = Mathf.PerlinNoise(c.x * 0.0009f + noiseOffset, c.y * 0.0009f + noiseOffset * 1.3f);
            if (c.magnitude < 360f || R() < 0.1f || wild < 0.3f) continue;
            int houses = 8 + rng.Next(0, 17);
            L.villages.Add(new Village { center = c, houses = houses, church = houses >= 17 && R() < 0.8f, length = 50f + houses * 6f });
        }
        // Points of interest (MAP_POI.md): some villages become a sanatorium, a factory, the НИИ or a small town.
        PickPois(L, seed);
        foreach (var v in L.villages)
            if (!v.IsPoi && v.houses >= 14 && R() < 0.5f) v.variant = 1;   // crossroads village

        // Road network: the base gate (node 0) and every village, joined by a minimum spanning
        // tree grown from the base. Roads that carry five or more villages behind them are
        // trunk roads (wider, poles and alleys); the branches get narrower, and a lone far-off
        // leaf may get only a dirt track. Loops are rare (one in five villages), so most of the
        // network is a tree with dead ends rather than a mesh.
        var nodes = new List<Vector2> { new Vector2(0f, 84f) };    // north gate (the base wall is at z = 65; 128x128 base: 65 too)
        foreach (var v in L.villages) nodes.Add(v.center);
        int n = nodes.Count;
        var parent = new int[n];
        var inTree = new bool[n];
        var best = new float[n];
        var order = new List<int>();
        for (int i = 0; i < n; i++) { best[i] = float.MaxValue; parent[i] = -1; }
        best[0] = 0f;
        for (int step = 0; step < n; step++)
        {
            int u = -1;
            for (int i = 0; i < n; i++) if (!inTree[i] && (u < 0 || best[i] < best[u])) u = i;
            inTree[u] = true;
            order.Add(u);
            for (int i = 0; i < n; i++)
            {
                float d = Vector2.Distance(nodes[u], nodes[i]);
                if (!inTree[i] && d < best[i]) { best[i] = d; parent[i] = u; }
            }
        }
        var sub = new int[n];
        for (int i = 0; i < n; i++) sub[i] = 1;
        for (int s = order.Count - 1; s > 0; s--) sub[parent[order[s]]] += sub[order[s]];

        var edges = new List<(int a, int b, int kind)>();    // kind 2 trunk, 1 road, 0 dirt track
        var linked = new HashSet<long>();
        var remote = new bool[n];
        for (int s = 1; s < order.Count; s++)
        {
            int u = order[s];
            int kind = sub[u] >= 5 ? 2 : 1;
            // Every village gets a real road (a lone far leaf used to get only a dirt track, which read as 'no road').
            edges.Add((parent[u], u, kind));
            linked.Add(Pair(parent[u], u));
        }
        for (int i = 1; i < n; i++)
        {
            if (remote[i] || R() > 0.2f) continue;
            int bj = -1;
            float bd = 640f;
            for (int j = 1; j < n; j++)
            {
                if (j == i || remote[j] || linked.Contains(Pair(i, j))) continue;
                float d = Vector2.Distance(nodes[i], nodes[j]);
                if (d < bd) { bd = d; bj = j; }
            }
            if (bj < 0) continue;
            linked.Add(Pair(i, bj));
            edges.Add((i, bj, 1));
        }

        // The street of a village runs towards its tree parent (so the road continues it).
        for (int i = 1; i < n; i++)
        {
            var v = L.villages[i - 1];
            Vector2 toParent = nodes[parent[i]] - v.center;
            v.dir = toParent.sqrMagnitude > 1f ? toParent.normalized : Vector2.right;
            if (v.IsPoi)
            {
                // The site faces its parent: the front gate / main street looks down the road to the base.
                var plan = PoiPlanner.Plan(SiteOf(v, 0L));
                L.poiPlans.Add(plan);
                v.plan = plan;
                foreach (var r in plan.roads)
                {
                    var pr = new Road { halfWidth = r.halfWidth, main = false, asphalt = true };
                    // Run each street on by its half-width at both ends: corners and T-junctions of the ring roads
                    // come out filled square instead of notched, and a street reaches the far edge of the one it joins.
                    Vector2 ra = r.a, rb = r.b, rd = (rb - ra).normalized;
                    pr.points.Add(plan.World(ra - rd * r.halfWidth));
                    pr.points.Add(plan.World(rb + rd * r.halfWidth));
                    L.poiRoads.Add(pr);
                }
                foreach (var pz in plan.plazas)
                {
                    // Road coverage over the square (a fat segment along its long side).
                    bool alongX = pz.half.x >= pz.half.y;
                    float hw = Mathf.Min(pz.half.x, pz.half.y), run = Mathf.Max(pz.half.x, pz.half.y) - hw;
                    Vector2 ax = alongX ? new Vector2(run, 0f) : new Vector2(0f, run);
                    var pr = new Road { halfWidth = hw, main = false, asphalt = false };
                    pr.points.Add(plan.World(pz.center - ax));
                    pr.points.Add(plan.World(pz.center + ax));
                    L.poiRoads.Add(pr);
                }
                continue;
            }
            var street = new Road { halfWidth = 4f, main = false };
            street.points.Add(v.center - v.dir * v.length * 0.5f);
            street.points.Add(v.center + v.dir * v.length * 0.5f);
            L.roads.Add(street);
            if (v.variant == 1)
            {
                var cross = new Road { halfWidth = 3.4f, main = false };
                cross.points.Add(v.center - v.CrossDir * v.CrossLength * 0.5f);
                cross.points.Add(v.center + v.CrossDir * v.CrossLength * 0.5f);
                L.roads.Add(cross);
            }
        }
        // Roads join a village at the end of its street (the street is the through road, houses line it), nearest end to the other node.
        Vector2 NearestStreetEndOf(Village vv, Vector2 other)
        {
            Vector2 best2 = vv.center;
            float bd2 = float.MaxValue;
            for (int s = -1; s <= 1; s += 2)
            {
                Vector2 e1 = vv.center + vv.dir * (s * vv.length * 0.5f);
                Vector2 e2 = vv.center + vv.CrossDir * (s * vv.CrossLength * 0.5f);
                if (Vector2.Distance(e1, other) < bd2) { bd2 = Vector2.Distance(e1, other); best2 = e1; }
                if (vv.variant == 1 && Vector2.Distance(e2, other) < bd2) { bd2 = Vector2.Distance(e2, other); best2 = e2; }
            }
            return best2;
        }
        // A map road ends at a village's street end (its street runs through it) or at the POI entrance nearest to the other end.
        Vector2 End(int node, Vector2 other)
        {
            if (node == 0) return nodes[0];
            var vv = L.villages[node - 1];
            return vv.IsPoi ? NearestEntrance(vv.plan, other) : NearestStreetEndOf(vv, other);
        }
        // The south gate: a road to the nearest village in the south (none if there is no village there).
        {
            var southGate = new Vector2(0f, -84f);
            int bj = -1;
            float bd = float.MaxValue;
            for (int j = 1; j < n; j++)
            {
                if (nodes[j].y > -150f) continue;
                float d = Vector2.Distance(southGate, nodes[j]);
                if (d < bd) { bd = d; bj = j; }
            }
            if (bj > 0)
            {
                var southRoad = new Road { halfWidth = 2.6f, main = false };
                southRoad.points = WavyPath(southGate, End(bj, southGate), rng, 0.07f, 35f, 1.5f);
                southRoad.asphalt = L.villages[bj - 1].IsPoi;
                L.roads.Add(southRoad);
            }
        }
        foreach (var e in edges)
        {
            bool track = e.kind == 0;
            bool toPoi = (e.a > 0 && L.villages[e.a - 1].IsPoi) || (e.b > 0 && L.villages[e.b - 1].IsPoi);
            var road = new Road { halfWidth = track ? TrackHalfWidth : e.kind == 2 ? 3.6f : 2.6f, main = e.kind == 2, track = track,
                asphalt = !track && (e.kind == 2 || toPoi) };
            Vector2 pa = End(e.a, nodes[e.b]);
            Vector2 pb = End(e.b, pa);
            pa = End(e.a, pb);
            road.points = WavyPath(pa, pb, rng, track ? 0.12f : 0.07f, track ? 60f : 35f, track ? 2.5f : 1.5f);
            L.roads.Add(road);
        }

        foreach (var road in L.roads) { if (road.track) StampTrack(L, road); else StampRoad(L, road); }
        foreach (var road in L.poiRoads) StampRoad(L, road);
        foreach (var plan in L.poiPlans) StampFlatRect(L, plan, 10f, 40f);

        // Fields around the villages.
        foreach (var v in L.villages)
        {
            int want = 2 + rng.Next(0, 3);
            for (int attempt = 0; attempt < 14 && want > 0; attempt++)
            {
                float ang = R() * 6.28f, dist = 120f + R() * 150f;
                var f = new Field
                {
                    center = v.center + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * dist,
                    half = new Vector2(35f + R() * 55f, 25f + R() * 35f),
                    yaw = (R() < 0.6f ? Mathf.Atan2(v.dir.x, v.dir.y) * Mathf.Rad2Deg : R() * 180f) + (R() < 0.5f ? 90f : 0f),
                    kind = 1 + rng.Next(0, 3),
                };
                if (f.center.magnitude < 300f || Mathf.Abs(f.center.x) > half - 120f || Mathf.Abs(f.center.y) > half - 120f) continue;
                if (!FieldFree(L, f)) continue;
                StampField(L, f);
                L.fields.Add(f);
                want--;
            }
        }
        foreach (var v in L.villages)
        {
            if (v.IsPoi) continue;
            StampFlat(L, v.center - v.dir * v.length * 0.5f, v.center + v.dir * v.length * 0.5f, 62f, 24f);
            if (v.variant == 1) StampFlat(L, v.center - v.CrossDir * v.CrossLength * 0.5f, v.center + v.CrossDir * v.CrossLength * 0.5f, 50f, 22f);
        }

        AddTracks(L, rng, nodes, remote, k);
        MarkSkippedBuildings(L);
        LastLayout = L;
        return L;
    }

    // Dirt tracks that are not part of the road network (see Docs/Design/BIG_MAP_AND_STARTING_TOWNS.md):
    // a field track out of most villages, cut-throughs between near villages that have no road,
    // and trails that leave a road or a village into the wild and simply stop (a hunter's camp,
    // a logging site, an abandoned car: LayoutTrackEnds).
    static void AddTracks(Layout L, System.Random rng, List<Vector2> nodes, bool[] remote, float k)
    {
        float R() => (float)rng.NextDouble();
        float half = L.mapSize * 0.5f;
        int trackStart = L.roads.Count;

        Vector2 NearestStreetEnd(Village v, Vector2 to)
        {
            if (v.IsPoi) return NearestEntrance(v.plan, to);
            Vector2 a = v.center - v.dir * v.length * 0.5f, b = v.center + v.dir * v.length * 0.5f;
            return (to - a).sqrMagnitude < (to - b).sqrMagnitude ? a : b;
        }

        // Field tracks.
        foreach (var v in L.villages)
        {
            if (R() > 0.55f || v.IsPoi) continue;
            Field nearest = null;
            float bestD = 420f;
            foreach (var f in L.fields)
            {
                float d = Vector2.Distance(f.center, v.center);
                if (d < bestD) { bestD = d; nearest = f; }
            }
            if (nearest == null) continue;
            var track = new Road { halfWidth = TrackHalfWidth, track = true };
            track.points = WavyPath(NearestStreetEnd(v, nearest.center), nearest.center, rng, 0.1f, 40f, 2f);
            L.roads.Add(track);
        }

        // Cut-throughs between villages that have no road between them.
        for (int i = 0; i < L.villages.Count; i++)
        for (int j = i + 1; j < L.villages.Count; j++)
        {
            var a = L.villages[i];
            var b = L.villages[j];
            float d = Vector2.Distance(a.center, b.center);
            if (d > 560f || R() > 0.22f || remote[i + 1] || remote[j + 1] || RoadBetween(L, a.center, b.center)) continue;
            var track = new Road { halfWidth = TrackHalfWidth, track = true };
            track.points = WavyPath(NearestStreetEnd(a, b.center), NearestStreetEnd(b, a.center), rng, 0.1f, 50f, 2f);
            L.roads.Add(track);
        }

        // Wild trails: a random walk away from a road or a street end, that stops after a while.
        var seeds = new List<(Vector2 p, Vector2 outward)>();
        foreach (var r in L.roads)
        {
            if (r.track || r.points.Count < 2) continue;
            for (int i = 0; i + 1 < r.points.Count; i += 3)
            {
                Vector2 dir = (r.points[i + 1] - r.points[i]).normalized;
                seeds.Add((r.points[i], new Vector2(-dir.y, dir.x)));
            }
        }
        int trails = Mathf.RoundToInt(16f * k);
        for (int attempt = 0; attempt < trails * 6 && trails > 0 && seeds.Count > 0; attempt++)
        {
            var s = seeds[rng.Next(seeds.Count)];
            if (s.p.magnitude < 250f) continue;
            Vector2 heading = (s.outward * (R() < 0.5f ? 1f : -1f) + new Vector2(R() - 0.5f, R() - 0.5f) * 0.5f).normalized;
            var track = new Road { halfWidth = TrackHalfWidth, track = true };
            Vector2 p = s.p;
            float want = 180f + R() * 520f, walked = 0f;
            bool clear = false;     // has left the flat ground of the road / village it started at
            track.points.Add(p);
            while (walked < want)
            {
                heading = (Quaternion.Euler(0f, 0f, (R() - 0.5f) * 36f) * heading).normalized;
                Vector2 next = p + heading * 22f;
                if (Mathf.Abs(next.x) > half - 90f || Mathf.Abs(next.y) > half - 90f) break;
                bool busy = L.flat[L.Px(next.y), L.Px(next.x)] > 0.15f || L.field[L.Px(next.y), L.Px(next.x)] != 0;
                if (!busy) clear = true;
                else if (clear) break;
                p = next;
                walked += 22f;
                track.points.Add(p);
            }
            if (walked < 120f) continue;
            L.roads.Add(track);
            L.trackEnds.Add(p);
            trails--;
        }

        for (int i = trackStart; i < L.roads.Count; i++) StampTrack(L, L.roads[i]);
        Debug.Log($"Countryside tracks: {L.roads.Count - trackStart} off-road tracks, {L.trackEnds.Count} dead-end trails.");
    }

    // A road already joins the two points (a road point within 60 m of both ends).
    static bool RoadBetween(Layout L, Vector2 a, Vector2 b)
    {
        foreach (var r in L.roads)
        {
            if (r.track || r.points.Count < 3) continue;
            bool nearA = false, nearB = false;
            foreach (var p in r.points)
            {
                if ((p - a).sqrMagnitude < 90f * 90f) nearA = true;
                if ((p - b).sqrMagnitude < 90f * 90f) nearB = true;
            }
            if (nearA && nearB) return true;
        }
        return false;
    }

    // A curving polyline from a to b (a sine bend, 'waves' half-periods, amplitude capped).
    static List<Vector2> WavyPath(Vector2 a, Vector2 b, System.Random rng, float ampFactor, float ampMax, float wavesMax)
    {
        var pts = new List<Vector2>();
        float len = Vector2.Distance(a, b);
        int segs = Mathf.Max(2, Mathf.CeilToInt(len / 24f));
        Vector2 side = new Vector2(-(b - a).y, (b - a).x).normalized;
        float amp = Mathf.Min(ampMax, len * ampFactor);
        float phase = (float)rng.NextDouble() * 6.28f, waves = 1f + (float)rng.NextDouble() * (wavesMax - 1f);
        for (int s = 0; s <= segs; s++)
        {
            float t = s / (float)segs;
            float bend = Mathf.Sin(t * Mathf.PI * waves + phase) * amp * Mathf.Sin(t * Mathf.PI);
            pts.Add(Vector2.Lerp(a, b, t) + side * bend);
        }
        return pts;
    }

    static long Pair(int a, int b) => a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;

    static void StampRoad(Layout L, Road r)
    {
        float cell = L.cell;
        for (int i = 0; i + 1 < r.points.Count; i++)
        {
            Vector2 a = r.points[i], b = r.points[i + 1];
            float len = Vector2.Distance(a, b);
            int steps = Mathf.Max(1, Mathf.CeilToInt(len / (cell * 0.6f)));
            for (int s = 0; s <= steps; s++)
            {
                Vector2 p = Vector2.Lerp(a, b, s / (float)steps);
                float reach = r.halfWidth + 16f;
                int rad = Mathf.CeilToInt(reach / cell) + 1;
                int cx = L.Px(p.x), cz = L.Px(p.y);
                for (int z = Mathf.Max(0, cz - rad); z <= Mathf.Min(Grid - 1, cz + rad); z++)
                for (int x = Mathf.Max(0, cx - rad); x <= Mathf.Min(Grid - 1, cx + rad); x++)
                {
                    float d = Vector2.Distance(new Vector2(L.World(x), L.World(z)), p);
                    float cov = Mathf.Clamp01((r.halfWidth + 0.6f - d) / Mathf.Max(1.4f, cell));
                    if (cov > L.road[z, x]) L.road[z, x] = cov;
                    float fl = Mathf.Clamp01((r.halfWidth + 16f - d) / 14f);
                    if (fl > L.flat[z, x]) L.flat[z, x] = fl;
                }
            }
        }
    }

    // An off-road track: dirt coverage in 'trail', only a light smoothing of the ground around it.
    static void StampTrack(Layout L, Road r)
    {
        float cell = L.cell;
        for (int i = 0; i + 1 < r.points.Count; i++)
        {
            Vector2 a = r.points[i], b = r.points[i + 1];
            float len = Vector2.Distance(a, b);
            int steps = Mathf.Max(1, Mathf.CeilToInt(len / (cell * 0.6f)));
            for (int s = 0; s <= steps; s++)
            {
                Vector2 p = Vector2.Lerp(a, b, s / (float)steps);
                float reach = r.halfWidth + 5f;
                int rad = Mathf.CeilToInt(reach / cell) + 1;
                int cx = L.Px(p.x), cz = L.Px(p.y);
                for (int z = Mathf.Max(0, cz - rad); z <= Mathf.Min(Grid - 1, cz + rad); z++)
                for (int x = Mathf.Max(0, cx - rad); x <= Mathf.Min(Grid - 1, cx + rad); x++)
                {
                    float d = Vector2.Distance(new Vector2(L.World(x), L.World(z)), p);
                    float cov = Mathf.Clamp01((r.halfWidth + 0.6f - d) / Mathf.Max(1.4f, cell));
                    if (cov > L.trail[z, x]) L.trail[z, x] = cov;
                    float fl = Mathf.Clamp01((reach - d) / 5f) * 0.5f;
                    if (fl > L.flat[z, x]) L.flat[z, x] = fl;
                }
            }
        }
    }

    // Flattened ground around a segment (the street of a village).
    static void StampFlat(Layout L, Vector2 a, Vector2 b, float fullRadius, float fade)
    {
        float cell = L.cell;
        int rad = Mathf.CeilToInt((fullRadius + fade) / cell) + 1;
        Vector2 min = Vector2.Min(a, b), max = Vector2.Max(a, b);
        for (int z = Mathf.Max(0, L.Px(min.y) - rad); z <= Mathf.Min(Grid - 1, L.Px(max.y) + rad); z++)
        for (int x = Mathf.Max(0, L.Px(min.x) - rad); x <= Mathf.Min(Grid - 1, L.Px(max.x) + rad); x++)
        {
            Vector2 p = new Vector2(L.World(x), L.World(z));
            Vector2 ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-4f));
            float d = Vector2.Distance(p, a + ab * t);
            float fl = Mathf.Clamp01((fullRadius + fade - d) / fade);
            if (fl > L.flat[z, x]) L.flat[z, x] = fl;
        }
    }

    static bool FieldFree(Layout L, Field f)
    {
        Quaternion q = Quaternion.Euler(0f, f.yaw, 0f);
        for (int ix = -2; ix <= 2; ix++)
        for (int iz = -2; iz <= 2; iz++)
        {
            Vector3 o = q * new Vector3(ix * 0.5f * f.half.x, 0f, iz * 0.5f * f.half.y);
            float x = f.center.x + o.x, z = f.center.y + o.z;
            if (Mathf.Abs(x) > L.mapSize * 0.5f - 40f || Mathf.Abs(z) > L.mapSize * 0.5f - 40f) return false;
            int px = L.Px(x), pz = L.Px(z);
            if (L.road[pz, px] > 0.01f || L.trail[pz, px] > 0.01f || L.field[pz, px] != 0 || L.flat[pz, px] > 0.5f) return false;
        }
        return true;
    }

    static void StampField(Layout L, Field f)
    {
        Quaternion inv = Quaternion.Euler(0f, -f.yaw, 0f);
        // The ground is levelled inside the field and eased back to the hills over 'feather' metres outside it, so the
        // edges are a gentle slope instead of a step the truck gets stuck on.
        const float feather = 45f;
        float reach = Mathf.Max(f.half.x, f.half.y) * 1.5f + feather;
        for (int z = Mathf.Max(0, L.Px(f.center.y - reach)); z <= Mathf.Min(Grid - 1, L.Px(f.center.y + reach)); z++)
        for (int x = Mathf.Max(0, L.Px(f.center.x - reach)); x <= Mathf.Min(Grid - 1, L.Px(f.center.x + reach)); x++)
        {
            Vector3 l = inv * new Vector3(L.World(x) - f.center.x, 0f, L.World(z) - f.center.y);
            float outside = new Vector2(Mathf.Max(Mathf.Abs(l.x) - f.half.x, 0f), Mathf.Max(Mathf.Abs(l.z) - f.half.y, 0f)).magnitude;
            if (outside > feather) continue;
            if (outside <= 0f && L.road[z, x] < 0.01f) L.field[z, x] = (byte)f.kind;
            float level = 1f - Mathf.SmoothStep(0f, 1f, outside / feather);
            L.flat[z, x] = Mathf.Max(L.flat[z, x], level);
        }
    }

    // ---------- Terrain layers ----------

    // Weights for the five terrain layers: grass, dirt, road, wheat, sunflower.
    public static float[,,] PaintAlphamaps(TerrainData data, Layout L, float baseLevel)
    {
        var a = new float[Grid, Grid, 5];
        for (int z = 0; z < Grid; z++)
        for (int x = 0; x < Grid; x++)
        {
            float nx = x / (float)(Grid - 1), nz = z / (float)(Grid - 1);
            float height = data.GetInterpolatedHeight(nx, nz);
            float slope = data.GetSteepness(nx, nz);
            float dirt = Mathf.Max(Mathf.Clamp01((slope - 8f) / 8f), Mathf.Clamp01((baseLevel - 6f - height) / 3f));
            float grass = 1f - dirt;
            float wheat = 0f, sun = 0f;
            switch (L.field[z, x])
            {
                case 1: wheat = 1f; break;
                case 2: sun = 1f; break;
                case 3: dirt = 1f; break;
            }
            if (wheat + sun > 0f) { grass = 0f; dirt = 0f; }
            else if (L.field[z, x] == 3) grass = 0f;
            float road = L.road[z, x];
            float keep = 1f - road;
            // Off-road tracks are bare dirt (also through a field).
            float trail = L.trail[z, x] * keep;
            float rest = keep - trail;
            a[z, x, 0] = grass * rest;
            a[z, x, 1] = dirt * rest + trail;
            a[z, x, 2] = road;
            a[z, x, 3] = wheat * rest;
            a[z, x, 4] = sun * rest;
        }
        double sr = 0, sd = 0, sw = 0;
        for (int z = 0; z < Grid; z += 4) for (int x = 0; x < Grid; x += 4) { sr += a[z, x, 2]; sd += a[z, x, 1]; sw += a[z, x, 3] + a[z, x, 4]; }
        Debug.Log($"Alphamap sums (1/16 sample): dirt {sd:0} road {sr:0} fields {sw:0}");
        return a;
    }

    // Grass tufts (terrain details), denser away from roads and fields.
    public static void PaintGrass(TerrainData data, Layout L, Texture2D grassTexture)
    {
        const int res = 2048;
        data.SetDetailResolution(res, 16);
        data.detailPrototypes = new[]
        {
            new DetailPrototype
            {
                prototypeTexture = grassTexture,
                renderMode = DetailRenderMode.GrassBillboard,
                minWidth = 1.2f, maxWidth = 2.2f, minHeight = 0.8f, maxHeight = 1.6f,
                noiseSpread = 12f,
                healthyColor = new Color(0.55f, 0.68f, 0.3f),
                dryColor = new Color(0.72f, 0.66f, 0.32f),
                useInstancing = false,
            },
        };
        var rng = new System.Random(5);
        var layer = new int[res, res];
        for (int z = 0; z < res; z++)
        for (int x = 0; x < res; x++)
        {
            int gx = x * (Grid - 1) / (res - 1), gz = z * (Grid - 1) / (res - 1);
            if (L.road[gz, gx] > 0.05f || L.trail[gz, gx] > 0.05f || L.field[gz, gx] != 0) continue;
            float wx = L.World(gx), wz = L.World(gz);
            if (Mathf.Abs(wx) < 100f && Mathf.Abs(wz) < 100f) continue;   // the base
            float patch = Mathf.PerlinNoise(wx * 0.02f + 3f, wz * 0.02f + 9f);
            int count = patch > 0.35f ? (int)(2 + patch * 5f) : 0;
            layer[z, x] = count + (rng.NextDouble() < 0.3 ? 1 : 0);
        }
        data.SetDetailLayer(0, 0, 0, layer);
    }

    public static Texture2D MakeGrassTexture()
    {
        const int w = 128, h = 128;
        var rng = new System.Random(3);
        var px = new Color[w * h];
        for (int i = 0; i < px.Length; i++) px[i] = new Color(1f, 1f, 1f, 0f);
        for (int blade = 0; blade < 26; blade++)
        {
            float x0 = 10f + (float)rng.NextDouble() * (w - 20f);
            float lean = ((float)rng.NextDouble() - 0.5f) * 36f;
            float height = 60f + (float)rng.NextDouble() * 62f;
            float width = 2.2f + (float)rng.NextDouble() * 2.2f;
            for (int y = 0; y < height; y++)
            {
                float t = y / height;
                float cx = x0 + lean * t * t;
                float bw = width * (1f - t) + 0.4f;
                float shade = 0.55f + 0.45f * t;
                for (int x = Mathf.FloorToInt(cx - bw); x <= Mathf.CeilToInt(cx + bw); x++)
                    if (x >= 0 && x < w) px[y * w + x] = new Color(shade, shade, shade, 1f);
            }
        }
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = "GrassTex", wrapMode = TextureWrapMode.Clamp, alphaIsTransparency = true };
        tex.SetPixels(px);
        tex.Apply();
        return tex;
    }

    // ---------- Scenery ----------

    class Buf
    {
        public readonly List<Vector3> v = new List<Vector3>();
        public readonly List<Vector3> n = new List<Vector3>();
        public readonly List<int> t = new List<int>();
    }

    class Chunk
    {
        public readonly Dictionary<string, Buf> byMaterial = new Dictionary<string, Buf>();
        public readonly Buf solid = new Buf();
        public readonly List<DRec> recs = new List<DRec>();
    }

    // Destroyable object (DESTRUCTIBLE_PROPS.md): index ranges it occupies in the chunk's buffers.
    class DSeg { public string mat; public int from, count; }
    class DRec
    {
        public DestructKind kind;
        public Vector3 pos;
        public float radius, height, hx, hz, yaw;   // footprint box: half sizes along the object's own axes
        public readonly List<DSeg> segs = new List<DSeg>();
        public int solidFrom, solidCount;
    }

    static Chunk recChunk;
    static DestructKind recKind;
    static Dictionary<string, int> recMark;
    static int recSolidMark;

    // Everything added to 'c' until RecEnd belongs to one destroyable object.
    static void RecBegin(Chunk c, DestructKind kind)
    {
        recChunk = c; recKind = kind;
        recMark = new Dictionary<string, int>();
        foreach (var kv in c.byMaterial) recMark[kv.Key] = kv.Value.t.Count;
        recSolidMark = c.solid.t.Count;
    }

    // 'pos' = object centre at its base height; the record keeps what was added since RecBegin.
    static void RecEnd(Vector3 pos, float radius, float height, float hx, float hz, float yaw)
    {
        var c = recChunk;
        recChunk = null;
        var r = new DRec { kind = recKind, pos = pos, radius = radius, height = height, hx = hx, hz = hz, yaw = yaw };
        foreach (var kv in c.byMaterial)
        {
            recMark.TryGetValue(kv.Key, out int from);
            if (kv.Value.t.Count > from) r.segs.Add(new DSeg { mat = kv.Key, from = from, count = kv.Value.t.Count - from });
        }
        r.solidFrom = recSolidMark;
        r.solidCount = c.solid.t.Count - recSolidMark;
        recMark = null;
        if (r.segs.Count > 0) c.recs.Add(r);
    }

    static readonly Dictionary<string, Color> Palette = new Dictionary<string, Color>
    {
        { "wallWhite", new Color(0.80f, 0.78f, 0.70f) },
        { "wallCream", new Color(0.72f, 0.66f, 0.48f) },
        { "wallBlue", new Color(0.46f, 0.55f, 0.58f) },
        { "wallGreen", new Color(0.52f, 0.60f, 0.46f) },
        { "roofRed", new Color(0.40f, 0.24f, 0.18f) },
        { "roofGray", new Color(0.36f, 0.38f, 0.4f) },
        { "roofGreen", new Color(0.26f, 0.36f, 0.28f) },
        { "roofThatch", new Color(0.56f, 0.48f, 0.30f) },
        { "roofBlue", new Color(0.28f, 0.34f, 0.40f) },
        { "window", new Color(0.14f, 0.20f, 0.30f) },
        { "door", new Color(0.35f, 0.22f, 0.12f) },
        { "brick", new Color(0.5f, 0.25f, 0.2f) },
        { "wood", new Color(0.5f, 0.38f, 0.25f) },
        { "trunk", new Color(0.33f, 0.24f, 0.15f) },
        { "birch", new Color(0.86f, 0.86f, 0.8f) },
        { "leafOak", new Color(0.22f, 0.42f, 0.17f) },
        { "leafLight", new Color(0.34f, 0.44f, 0.20f) },
        { "leafPine", new Color(0.1f, 0.28f, 0.16f) },
        { "leafAutumn", new Color(0.40f, 0.38f, 0.16f) },
        { "bush", new Color(0.24f, 0.36f, 0.18f) },
        { "hay", new Color(0.62f, 0.54f, 0.32f) },
        { "gold", new Color(0.62f, 0.52f, 0.22f) },
        { "stone", new Color(0.55f, 0.55f, 0.52f) },
        { "pole", new Color(0.28f, 0.2f, 0.14f) },
    };
    static readonly string[] Walls = { "wallWhite", "wallWhite", "wallWhite", "wallCream", "wallBlue", "wallGreen" };
    static readonly string[] Roofs = { "roofRed", "roofRed", "roofGray", "roofGray", "roofGreen", "roofThatch", "roofBlue" };

    static Dictionary<long, Chunk> chunks;
    static float chunkSize = 320f, mapHalf;
    static Terrain terrain;
    static System.Random rng;
    static Layout layout;

    // Map-wide scatter counts follow the map's side length (not its area): the chunk meshes stay
    // resident, and four times the props would be ~2.4 GB of meshes (see BIG_MAP_AND_STARTING_TOWNS.md).
    static float mapScale = 1f;
    static int N(int count) => Mathf.RoundToInt(count * mapScale);

    static float R() => (float)rng.NextDouble();
    static float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);

    static float Ground(float x, float z)
    {
        var d = terrain.terrainData;
        return d.GetInterpolatedHeight((x + mapHalf) / layout.mapSize, (z + mapHalf) / layout.mapSize) + terrain.transform.position.y;
    }

    static Chunk ChunkAt(float x, float z)
    {
        int cx = Mathf.FloorToInt((x + mapHalf) / chunkSize), cz = Mathf.FloorToInt((z + mapHalf) / chunkSize);
        long key = ((long)cx << 32) | (uint)cz;
        if (!chunks.TryGetValue(key, out var c)) chunks[key] = c = new Chunk();
        return c;
    }

    static Buf Mat(Chunk c, string name)
    {
        if (!c.byMaterial.TryGetValue(name, out var b)) c.byMaterial[name] = b = new Buf();
        return b;
    }

    // --- primitives (flat shaded, faces turned to point away from 'hint') ---

    static void Tri(Buf b, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 outward)
    {
        Vector3 nrm = Vector3.Cross(p1 - p0, p2 - p0);
        if (nrm.sqrMagnitude < 1e-10f) return;
        nrm.Normalize();
        if (Vector3.Dot(nrm, outward) < 0f) { (p1, p2) = (p2, p1); nrm = -nrm; }
        int i = b.v.Count;
        b.v.Add(p0); b.v.Add(p1); b.v.Add(p2);
        b.n.Add(nrm); b.n.Add(nrm); b.n.Add(nrm);
        b.t.Add(i); b.t.Add(i + 1); b.t.Add(i + 2);
    }

    static void Quad(Buf b, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 outward)
    {
        Tri(b, p0, p1, p2, outward);
        Tri(b, p0, p2, p3, outward);
    }

    // Box at 'center' (world), size (x, y, z), rotated about Y.
    static void Box(Buf b, Vector3 center, Vector3 size, float yaw)
    {
        Quaternion q = Quaternion.Euler(0f, yaw, 0f);
        var c = new Vector3[8];
        for (int i = 0; i < 8; i++)
            c[i] = center + q * new Vector3(((i & 1) == 0 ? -1 : 1) * size.x * 0.5f, ((i & 2) == 0 ? -1 : 1) * size.y * 0.5f, ((i & 4) == 0 ? -1 : 1) * size.z * 0.5f);
        void F(int a, int bb, int cc, int d) => Quad(b, c[a], c[bb], c[cc], c[d], (c[a] + c[bb] + c[cc] + c[d]) * 0.25f - center);
        F(0, 1, 3, 2); F(4, 5, 7, 6);     // -z, +z
        F(0, 2, 6, 4); F(1, 3, 7, 5);     // -x, +x
        F(2, 3, 7, 6);                    // top
    }

    // Local-space helper for objects with a position and a yaw.
    struct Frame
    {
        public Vector3 origin;
        public Quaternion q;
        public Frame(Vector3 origin, float yaw) { this.origin = origin; q = Quaternion.Euler(0f, yaw, 0f); }
        public Vector3 P(float x, float y, float z) => origin + q * new Vector3(x, y, z);
    }

    // Gable roof over a w x d footprint with the ridge along local x.
    static void GableRoof(Buf b, Frame f, float w, float d, float eaveY, float rise, float overhang)
    {
        float hx = w * 0.5f + overhang, hz = d * 0.5f + overhang, ridge = eaveY + rise;
        Quad(b, f.P(-hx, eaveY, hz), f.P(hx, eaveY, hz), f.P(hx, ridge, 0f), f.P(-hx, ridge, 0f), f.q * new Vector3(0f, 1f, 1f));
        Quad(b, f.P(-hx, eaveY, -hz), f.P(hx, eaveY, -hz), f.P(hx, ridge, 0f), f.P(-hx, ridge, 0f), f.q * new Vector3(0f, 1f, -1f));
        Tri(b, f.P(hx, eaveY, -hz), f.P(hx, eaveY, hz), f.P(hx, ridge, 0f), f.q * Vector3.right);
        Tri(b, f.P(-hx, eaveY, -hz), f.P(-hx, eaveY, hz), f.P(-hx, ridge, 0f), f.q * Vector3.left);
    }

    static void Prism(Buf b, Vector3 baseCenter, float radius, float height, int sides, float topRadius = -1f)
    {
        if (topRadius < 0f) topRadius = radius;
        for (int i = 0; i < sides; i++)
        {
            float a0 = i * Mathf.PI * 2f / sides, a1 = (i + 1) * Mathf.PI * 2f / sides;
            Vector3 b0 = baseCenter + new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)) * radius, b1 = baseCenter + new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1)) * radius;
            Vector3 t0 = baseCenter + Vector3.up * height + new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)) * topRadius, t1 = baseCenter + Vector3.up * height + new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1)) * topRadius;
            Vector3 mid = (b0 + b1) * 0.5f - baseCenter;
            mid.y = 0f;
            Quad(b, b0, b1, t1, t0, mid);
        }
    }

    static void Cone(Buf b, Vector3 baseCenter, float radius, float height, int sides)
    {
        Vector3 tip = baseCenter + Vector3.up * height;
        for (int i = 0; i < sides; i++)
        {
            float a0 = i * Mathf.PI * 2f / sides, a1 = (i + 1) * Mathf.PI * 2f / sides;
            Vector3 b0 = baseCenter + new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)) * radius, b1 = baseCenter + new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1)) * radius;
            Vector3 mid = (b0 + b1) * 0.5f - baseCenter;
            mid.y = radius * 0.5f;
            Tri(b, b0, b1, tip, mid);
        }
        // Underside (seen when the cone is stacked)
        for (int i = 0; i < sides; i++)
        {
            float a0 = i * Mathf.PI * 2f / sides, a1 = (i + 1) * Mathf.PI * 2f / sides;
            Tri(b, baseCenter, baseCenter + new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)) * radius, baseCenter + new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1)) * radius, Vector3.down);
        }
    }

    static readonly Vector3[] IcoV = MakeIcoVertices();
    static readonly int[] IcoF =
    {
        0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
        3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
    };

    static Vector3[] MakeIcoVertices()
    {
        float t = (1f + Mathf.Sqrt(5f)) * 0.5f;
        var v = new[]
        {
            new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
            new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
            new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1),
        };
        for (int i = 0; i < v.Length; i++) v[i].Normalize();
        return v;
    }

    // Lumpy ellipsoid (crowns, bushes, haystacks, domes).
    static void Blob(Buf b, Vector3 center, Vector3 radii, float lumpiness = 0.12f)
    {
        var p = new Vector3[IcoV.Length];
        for (int i = 0; i < p.Length; i++)
        {
            float k = 1f + (R() - 0.5f) * 2f * lumpiness;
            p[i] = center + Vector3.Scale(IcoV[i] * k, radii);
        }
        for (int i = 0; i < IcoF.Length; i += 3)
            Tri(b, p[IcoF[i]], p[IcoF[i + 1]], p[IcoF[i + 2]], (p[IcoF[i]] + p[IcoF[i + 1]] + p[IcoF[i + 2]]) / 3f - center);
    }

    // --- objects ---

    static bool Blocked(float x, float z, float margin = 0f)
    {
        if (Mathf.Abs(x) > mapHalf - 30f || Mathf.Abs(z) > mapHalf - 30f) return true;
        if (new Vector2(x, z).magnitude < 150f) return true;
        if (layout.RoadAt(x, z) > 0.04f || layout.TrailAt(x, z) > 0.04f) return true;
        // The POI buildings are built at runtime: keep their footprints clear.
        var w = new Vector2(x, z);
        foreach (var plan in layout.poiPlans)
            if (plan.Contains(w, 0f) && plan.InBuilding(plan.Local(w), 1.5f + margin)) return true;
        return false;
    }

    static void House(float x, float z, float yaw, bool big)
    {
        if (PropHouse(x, z, yaw, big)) return;
        float w = R(7f, 10.5f) * (big ? 1.2f : 1f), d = R(5.2f, 6.8f), wallH = 3f;
        Quaternion q = Quaternion.Euler(0f, yaw, 0f);
        for (int ix = -1; ix <= 1; ix += 2)
        for (int iz = -1; iz <= 1; iz += 2)
        {
            Vector3 c = q * new Vector3(ix * (w * 0.5f + 1.5f), 0f, iz * (d * 0.5f + 1.5f));
            if (Blocked(x + c.x, z + c.z)) return;
        }
        var chunk = ChunkAt(x, z);
        float y = Ground(x, z);
        var f = new Frame(new Vector3(x, y, z), yaw);
        RecBegin(chunk, DestructKind.House);
        string wall = Walls[rng.Next(Walls.Length)], roof = Roofs[rng.Next(Roofs.Length)];
        Box(Mat(chunk, wall), f.P(0f, wallH * 0.5f - 0.2f, 0f), new Vector3(w, wallH + 0.4f, d), yaw);
        Box(chunk.solid, f.P(0f, 2.2f, 0f), new Vector3(w, 5f, d), yaw);
        GableRoof(Mat(chunk, roof), f, w, d, wallH, 2.3f, 0.55f);
        Box(Mat(chunk, "door"), f.P(R(-1f, 1f), 1f, d * 0.5f + 0.04f), new Vector3(1f, 2f, 0.1f), yaw);
        float wx = w * 0.3f;
        Box(Mat(chunk, "window"), f.P(-wx - 1.2f, 1.7f, d * 0.5f + 0.04f), new Vector3(1.1f, 1.2f, 0.1f), yaw);
        Box(Mat(chunk, "window"), f.P(wx + 1.2f, 1.7f, d * 0.5f + 0.04f), new Vector3(1.1f, 1.2f, 0.1f), yaw);
        Box(Mat(chunk, "window"), f.P(w * 0.5f + 0.04f, 1.7f, 0f), new Vector3(0.1f, 1.2f, 1.1f), yaw);
        Box(Mat(chunk, "window"), f.P(-w * 0.5f - 0.04f, 1.7f, 0f), new Vector3(0.1f, 1.2f, 1.1f), yaw);
        Box(Mat(chunk, "brick"), f.P(w * 0.25f, wallH + 1.9f, -d * 0.15f), new Vector3(0.7f, 1.8f, 0.7f), yaw);
        RecEnd(new Vector3(x, y, z), Mathf.Max(w, d) * 0.5f, wallH + 2.3f, w * 0.5f, d * 0.5f, yaw);
    }

    static void Church(float x, float z, float yaw)
    {
        var chunk = ChunkAt(x, z);
        var f = new Frame(new Vector3(x, Ground(x, z), z), yaw);
        RecBegin(chunk, DestructKind.House);
        Box(Mat(chunk, "wallWhite"), f.P(0f, 3f, 0f), new Vector3(7f, 6.4f, 12f), yaw);
        Box(chunk.solid, f.P(0f, 3f, 0f), new Vector3(7f, 6.4f, 12f), yaw);
        // Ridge along local z for the nave.
        var nave = new Frame(f.origin, yaw + 90f);
        GableRoof(Mat(chunk, "roofGreen"), nave, 12f, 7f, 6.2f, 2.8f, 0.5f);
        Box(Mat(chunk, "wallWhite"), f.P(0f, 5.5f, 7.5f), new Vector3(4.2f, 11f, 4.2f), yaw);
        Box(chunk.solid, f.P(0f, 5.5f, 7.5f), new Vector3(4.2f, 11f, 4.2f), yaw);
        Blob(Mat(chunk, "gold"), f.P(0f, 12.6f, 7.5f), new Vector3(2.4f, 2.8f, 2.4f), 0.03f);
        Box(Mat(chunk, "gold"), f.P(0f, 16.2f, 7.5f), new Vector3(0.18f, 1.8f, 0.18f), yaw);
        Box(Mat(chunk, "gold"), f.P(0f, 16.6f, 7.5f), new Vector3(1f, 0.18f, 0.18f), yaw);
        Blob(Mat(chunk, "gold"), f.P(0f, 7.6f, -1.5f), new Vector3(1.7f, 2f, 1.7f), 0.03f);
        Box(Mat(chunk, "window"), f.P(3.54f, 3.2f, 0f), new Vector3(0.1f, 2f, 1.1f), yaw);
        Box(Mat(chunk, "window"), f.P(-3.54f, 3.2f, 0f), new Vector3(0.1f, 2f, 1.1f), yaw);
        Box(Mat(chunk, "door"), f.P(0f, 1.3f, 9.64f), new Vector3(1.6f, 2.6f, 0.1f), yaw);
        // Nave z -6..6 plus the bell tower to 9.6: one record over the whole footprint.
        RecEnd(f.P(0f, 0f, 1.8f), 8f, 17.5f, 3.5f, 7.8f, yaw);
    }

    static void Well(float x, float z)
    {
        if (PropWell(x, z)) return;
        var chunk = ChunkAt(x, z);
        float y = Ground(x, z);
        RecBegin(chunk, DestructKind.Shed);
        Prism(Mat(chunk, "stone"), new Vector3(x, y, z), 0.95f, 1f, 8);
        Prism(chunk.solid, new Vector3(x, y, z), 0.95f, 1.2f, 6);
        Box(Mat(chunk, "wood"), new Vector3(x - 0.9f, y + 1.5f, z), new Vector3(0.15f, 3f, 0.15f), 0f);
        Box(Mat(chunk, "wood"), new Vector3(x + 0.9f, y + 1.5f, z), new Vector3(0.15f, 3f, 0.15f), 0f);
        GableRoof(Mat(chunk, "roofRed"), new Frame(new Vector3(x, y, z), 0f), 2.2f, 1.8f, 3f, 0.9f, 0.3f);
        RecEnd(new Vector3(x, y, z), 1.2f, 3.9f, 1.1f, 1.1f, 0f);
    }

    static void Haystack(float x, float z)
    {
        if (PropHaystack(x, z)) return;
        if (Blocked(x, z)) return;
        var chunk = ChunkAt(x, z);
        float y = Ground(x, z);
        RecBegin(chunk, DestructKind.Haystack);
        Blob(Mat(chunk, "hay"), new Vector3(x, y + 1.1f, z), new Vector3(2.1f, 2.3f, 2.1f), 0.06f);
        RecEnd(new Vector3(x, y, z), 2.1f, 3.4f, 2.1f, 2.1f, 0f);
    }

    static void Pole(float x, float z, float yaw)
    {
        if (PropPole(x, z, yaw)) return;
        var chunk = ChunkAt(x, z);
        float y = Ground(x, z);
        RecBegin(chunk, DestructKind.Pole);
        Prism(Mat(chunk, "pole"), new Vector3(x, y, z), 0.13f, 7.8f, 5);
        Box(Mat(chunk, "pole"), new Vector3(x, y + 7.2f, z), new Vector3(2.4f, 0.14f, 0.14f), yaw);
        RecEnd(new Vector3(x, y, z), 0.5f, 7.8f, 0.4f, 0.4f, 0f);
    }

    static void Windmill(float x, float z, float yaw)
    {
        var chunk = ChunkAt(x, z);
        float y = Ground(x, z);
        RecBegin(chunk, DestructKind.House);
        Prism(Mat(chunk, "wallWhite"), new Vector3(x, y - 0.3f, z), 3.6f, 10f, 8, 2.4f);
        Prism(chunk.solid, new Vector3(x, y - 0.3f, z), 3.6f, 10f, 6, 2.4f);
        Cone(Mat(chunk, "roofRed"), new Vector3(x, y + 9.7f, z), 3f, 3f, 8);
        var f = new Frame(new Vector3(x, y + 9f, z), yaw);
        for (int i = 0; i < 4; i++)
        {
            Vector3 hub = f.P(0f, 0f, 3.2f);
            Quaternion rot = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(0f, 0f, i * 90f + 20f);
            Vector3 along = rot * Vector3.up;
            BladeBox(Mat(chunk, "wood"), hub, along, f.q * Vector3.forward, 8.4f, 0.5f);
        }
        RecEnd(new Vector3(x, y, z), 3.6f, 12.7f, 3.6f, 3.6f, 0f);
    }

    // Thin slab from 'hub' along 'along' (length), 'width' wide, facing 'normal'.
    static void BladeBox(Buf b, Vector3 hub, Vector3 along, Vector3 normal, float length, float width)
    {
        Vector3 side = Vector3.Cross(along, normal).normalized * width * 0.5f;
        Vector3 tip = hub + along * length;
        Vector3 t = normal * 0.06f;
        Quad(b, hub - side + t, hub + side + t, tip + side + t, tip - side + t, normal);
        Quad(b, hub - side - t, hub + side - t, tip + side - t, tip - side - t, -normal);
    }

    enum TreeKind { Oak, Birch, Pine, Poplar, Fruit, Autumn }

    static void Tree(float x, float z, TreeKind kind, float scale = 1f)
    {
        if (PropTree(x, z, kind, scale)) return;
        if (Blocked(x, z)) return;
        var chunk = ChunkAt(x, z);
        float y = Ground(x, z) - 0.2f;
        Vector3 p = new Vector3(x, y, z);
        float s = scale * R(0.85f, 1.25f);
        RecBegin(chunk, DestructKind.Tree);
        TreeShape(chunk, p, s, kind);
        RecEnd(p, Mathf.Max(0.5f, 0.45f * s), 8f * s, 0.5f, 0.5f, 0f);
    }

    static void TreeShape(Chunk chunk, Vector3 p, float s, TreeKind kind)
    {
        switch (kind)
        {
            case TreeKind.Pine:
            {
                Prism(Mat(chunk, "trunk"), p, 0.35f * s, 3f * s, 5);
                var leaf = Mat(chunk, "leafPine");
                Cone(leaf, p + Vector3.up * 1.8f * s, 3.2f * s, 4.2f * s, 7);
                Cone(leaf, p + Vector3.up * 4.2f * s, 2.4f * s, 3.8f * s, 7);
                Cone(leaf, p + Vector3.up * 6.4f * s, 1.6f * s, 3.4f * s, 7);
                Prism(chunk.solid, p, 0.45f * s, 5f, 4);
                break;
            }
            case TreeKind.Poplar:
            {
                Prism(Mat(chunk, "trunk"), p, 0.3f * s, 4f * s, 5);
                Blob(Mat(chunk, "leafOak"), p + Vector3.up * 8.5f * s, new Vector3(1.5f, 6.2f, 1.5f) * s, 0.1f);
                Prism(chunk.solid, p, 0.4f * s, 5f, 4);
                break;
            }
            case TreeKind.Birch:
            {
                Prism(Mat(chunk, "birch"), p, 0.22f * s, 5.2f * s, 5, 0.15f * s);
                Blob(Mat(chunk, "leafLight"), p + Vector3.up * 6.2f * s, new Vector3(2.4f, 3f, 2.4f) * s);
                Prism(chunk.solid, p, 0.35f * s, 5f, 4);
                break;
            }
            case TreeKind.Fruit:
            {
                Prism(Mat(chunk, "trunk"), p, 0.25f * s, 2f * s, 5);
                Blob(Mat(chunk, "leafLight"), p + Vector3.up * 3.2f * s, new Vector3(2.3f, 1.8f, 2.3f) * s);
                Prism(chunk.solid, p, 0.35f * s, 3f, 4);
                break;
            }
            case TreeKind.Autumn:
            {
                Prism(Mat(chunk, "trunk"), p, 0.4f * s, 3.5f * s, 5);
                Blob(Mat(chunk, "leafAutumn"), p + Vector3.up * 5.6f * s, new Vector3(3.5f, 3f, 3.5f) * s);
                Prism(chunk.solid, p, 0.5f * s, 5f, 4);
                break;
            }
            default:
            {
                Prism(Mat(chunk, "trunk"), p, 0.42f * s, 3.2f * s, 5);
                var leaf = Mat(chunk, "leafOak");
                Blob(leaf, p + Vector3.up * 5.4f * s, new Vector3(3.6f, 2.8f, 3.6f) * s);
                Blob(leaf, p + new Vector3(R(-1.5f, 1.5f), 6.8f * s, R(-1.5f, 1.5f)), new Vector3(2.4f, 2f, 2.4f) * s);
                Prism(chunk.solid, p, 0.55f * s, 5f, 4);
                break;
            }
        }
    }

    static TreeKind RandomForestKind(int style)
    {
        float r = R();
        switch (style)
        {
            // Soviet-like mix (central Russia): birch first, pine and spruce, a little oak and maple.
            case 0: return r < 0.2f ? TreeKind.Oak : r < 0.82f ? TreeKind.Birch : TreeKind.Autumn;
            case 1: return r < 0.75f ? TreeKind.Pine : TreeKind.Birch;
            default: return r < 0.12f ? TreeKind.Oak : r < 0.55f ? TreeKind.Birch : r < 0.93f ? TreeKind.Pine : TreeKind.Autumn;
        }
    }

    static void Bush(float x, float z)
    {
        if (PropBush(x, z)) return;
        if (Blocked(x, z)) return;
        float rx = R(0.9f, 1.9f), ry = R(0.6f, 1.1f);
        var chunk = ChunkAt(x, z);
        float y = Ground(x, z);
        RecBegin(chunk, DestructKind.Bush);
        Blob(Mat(chunk, "bush"), new Vector3(x, y + ry * 0.5f, z), new Vector3(rx, ry, rx * R(0.8f, 1.2f)), 0.15f);
        RecEnd(new Vector3(x, y, z), rx, ry * 1.5f, rx, rx, 0f);
    }

    static void Fence(float x0, float z0, float x1, float z1)
    {
        if (PropFence(x0, z0, x1, z1, true)) return;
        Vector2 a = new Vector2(x0, z0), b = new Vector2(x1, z1);
        float len = Vector2.Distance(a, b);
        if (len < 1f) return;
        Vector2 mid = (a + b) * 0.5f;
        if (Blocked(mid.x, mid.y)) return;
        float yaw = Mathf.Atan2(b.x - a.x, b.y - a.y) * Mathf.Rad2Deg;
        var chunk = ChunkAt(mid.x, mid.y);
        float y = Ground(mid.x, mid.y);
        RecBegin(chunk, DestructKind.Fence);
        FenceShape(chunk, a, b, mid, y, len, yaw);
        RecEnd(new Vector3(mid.x, y, mid.y), len * 0.5f, 1.1f, 0.1f, len * 0.5f, yaw);
    }

    static void FenceShape(Chunk chunk, Vector2 a, Vector2 b, Vector2 mid, float y, float len, float yaw)
    {
        Box(Mat(chunk, "wood"), new Vector3(mid.x, y + 0.75f, mid.y), new Vector3(0.1f, 0.12f, len), yaw);
        Box(Mat(chunk, "wood"), new Vector3(mid.x, y + 0.45f, mid.y), new Vector3(0.1f, 0.12f, len), yaw);
        int posts = Mathf.Max(2, Mathf.RoundToInt(len / 2.5f));
        for (int i = 0; i <= posts; i++)
        {
            Vector2 p = Vector2.Lerp(a, b, i / (float)posts);
            Box(Mat(chunk, "wood"), new Vector3(p.x, Ground(p.x, p.y) + 0.5f, p.y), new Vector3(0.14f, 1.1f, 0.14f), yaw);
        }
    }

    static void BuildVillage(Village v)
    {
        // Some villages are overrun by the ants' dirt.
        villageInfest = R() < 0.26f ? R(0.25f, 0.55f) : 0f;
        Vector2 dir = v.dir, normal = new Vector2(dir.y, -dir.x);
        float half = v.length * 0.5f;
        // Crossroads village: a third of the houses line the cross street, beyond the main street's back yards.
        int crossHouses = v.variant == 1 ? v.houses / 3 : 0;
        StreetHouses(v, v.center, dir, half, v.houses - crossHouses, v.church, 0f);
        if (crossHouses > 0)
        {
            Vector2 cd = v.CrossDir;
            StreetHouses(v, v.center, cd, v.CrossLength * 0.5f, crossHouses, false, 38f);
        }
        // Second row of farmsteads for the bigger villages.
        for (int k = 0; k < v.houses / 5; k++)
        {
            int side = k % 2 == 0 ? 1 : -1;
            float along = R(-half + 12f, half - 12f);
            if (v.variant == 1 && Mathf.Abs(along) < 24f) continue;     // the cross street's houses are there
            Vector2 pos = v.center + dir * along + normal * (side * R(38f, 50f));
            Vector2 toStreet = -normal * side;
            House(pos.x, pos.y, Mathf.Atan2(toStreet.x, toStreet.y) * Mathf.Rad2Deg + R(-20f, 20f), false);
        }
        // Well and poplars by the street, bushes around.
        Vector2 wp = v.center + normal * 6f + dir * R(-6f, 6f);
        if (v.variant == 1) wp = v.center + (normal + dir) * 6.5f;    // on the corner of the crossroads
        Well(wp.x, wp.y);
        for (int k = 0; k < 6; k++)
        {
            Vector2 tp = v.center + dir * R(-half, half) + normal * (R() < 0.5f ? -1f : 1f) * R(6f, 8f);
            Tree(tp.x, tp.y, R() < 0.6f ? TreeKind.Poplar : TreeKind.Birch);
        }
        for (int k = 0; k < 14; k++)
        {
            Vector2 bp = v.center + dir * R(-half - 10f, half + 10f) + normal * R(-45f, 45f);
            Bush(bp.x, bp.y);
        }
        PropVillage(v, villageIndex);
        villageInfest = 0f;
    }

    // Houses on both sides of a street (centre c, direction dir, half length), facing it; 'skipNear' keeps the
    // first metres from the centre free (the cross street starts behind the main street's yards).
    static void StreetHouses(Village v, Vector2 c, Vector2 dir, float half, int count, bool church, float skipNear)
    {
        Vector2 normal = new Vector2(dir.y, -dir.x);
        int placed = 0;
        for (int side = -1; side <= 1; side += 2)
        {
            float s = -half + 8f + R(0f, 6f);
            while (s < half - 8f && placed < count)
            {
                if (Mathf.Abs(s) < skipNear) { s = skipNear + R(0f, 4f); continue; }
                float offset = side * R(11f, 14f);
                Vector2 pos = c + dir * s + normal * offset;
                Vector2 toStreet = -normal * side;
                float yaw = Mathf.Atan2(toStreet.x, toStreet.y) * Mathf.Rad2Deg + R(-6f, 6f);
                if (church && placed == 0 && side == 1)
                {
                    Church(pos.x, pos.y, yaw);
                }
                else
                {
                    House(pos.x, pos.y, yaw, placed % 7 == 3);
                    // Yard: fence along the street, orchard and haystack behind the house.
                    Vector2 along = dir * 6f;
                    Vector2 fenceLine = c + dir * s + normal * (side * 7.2f);
                    Fence(fenceLine.x - along.x, fenceLine.y - along.y, fenceLine.x + along.x, fenceLine.y + along.y);
                    PropYard(v, pos, yaw, dir, normal, side, s);
                    for (int k = 0; k < 3; k++)
                    {
                        Vector2 back = c + dir * (s + R(-7f, 7f)) + normal * (side * R(21f, 32f));
                        Tree(back.x, back.y, TreeKind.Fruit);
                    }
                    if (R() < 0.35f)
                    {
                        Vector2 hay = c + dir * (s + R(-5f, 5f)) + normal * (side * R(19f, 24f));
                        Haystack(hay.x, hay.y);
                    }
                }
                placed++;
                s += R(15f, 22f);
            }
        }
    }

    // --- assembling ---

    public static void Build(Terrain terrainObject, Layout lay, int seed)
    {
        terrain = terrainObject;
        layout = lay;
        rng = new System.Random(seed);
        mapHalf = lay.mapSize * 0.5f;
        mapScale = lay.mapSize / 3200f;
        chunks = new Dictionary<long, Chunk>();
        propCache.Clear();
        propsMissing = 0;
        villageInfest = 0f;

        for (villageIndex = 0; villageIndex < lay.villages.Count; villageIndex++)
        {
            var v = lay.villages[villageIndex];
            if (v.IsPoi) BuildPoi(v.plan); else BuildVillage(v);
        }
        PaveRoads(lay);

        // Windmills on the edge of a few villages.
        for (int i = 0; i < lay.villages.Count; i += 6)
        {
            var v = lay.villages[i];
            if (v.IsPoi) continue;
            Vector2 p = v.center + new Vector2(v.dir.y, -v.dir.x) * R(90f, 130f) + v.dir * R(-40f, 40f);
            if (!Blocked(p.x, p.y) && !lay.Occupied(p.x, p.y)) Windmill(p.x, p.y, R(0f, 360f));
        }

        // Power poles and poplar alleys along the main roads.
        foreach (var road in lay.roads)
        {
            if (!road.main) continue;
            bool alley = R() < 0.45f;
            float carry = 0f, carryTree = 0f;
            for (int i = 0; i + 1 < road.points.Count; i++)
            {
                Vector2 a = road.points[i], b = road.points[i + 1];
                float len = Vector2.Distance(a, b);
                Vector2 dir = (b - a) / Mathf.Max(len, 0.01f), nrm = new Vector2(dir.y, -dir.x);
                for (float t = carry; t < len; t += 48f)
                {
                    Vector2 p = a + dir * t + nrm * 6.2f;
                    if (!Blocked(p.x, p.y) && layout.FlatAt(p.x, p.y) < 0.98f) Pole(p.x, p.y, Mathf.Atan2(nrm.x, nrm.y) * Mathf.Rad2Deg);
                    carry = t + 48f - len;
                }
                if (!alley) continue;
                for (float t = carryTree; t < len; t += 13f)
                    for (int side = -1; side <= 1; side += 2)
                    {
                        Vector2 p = a + dir * t - nrm * (side * 8.5f);
                        if (R() < 0.85f) Tree(p.x, p.y, R() < 0.6f ? TreeKind.Poplar : TreeKind.Birch);
                        carryTree = t + 13f - len;
                    }
            }
        }

        // Shelterbelts along field edges and haystacks in the fields.
        foreach (var f in lay.fields)
        {
            Quaternion q = Quaternion.Euler(0f, f.yaw, 0f);
            if (R() < 0.7f)
            {
                bool longSide = f.half.x >= f.half.y;
                float len = longSide ? f.half.x : f.half.y;
                int sign = R() < 0.5f ? -1 : 1;
                for (float t = -len; t <= len; t += 9f)
                {
                    Vector3 o = longSide ? new Vector3(t, 0f, sign * (f.half.y + 5f)) : new Vector3(sign * (f.half.x + 5f), 0f, t);
                    Vector3 w = q * o;
                    float x = f.center.x + w.x, z = f.center.y + w.z;
                    if (lay.field[lay.Px(z), lay.Px(x)] != 0) continue;
                    Tree(x, z, R() < 0.5f ? TreeKind.Oak : TreeKind.Birch);
                    if (R() < 0.6f) Bush(x + R(-3f, 3f), z + R(-3f, 3f));
                }
            }
            if (f.kind == 1)
                for (int k = 0; k < 3; k++)
                {
                    Vector3 w = q * new Vector3(R(-f.half.x, f.half.x) * 0.8f, 0f, R(-f.half.y, f.half.y) * 0.8f);
                    Haystack(f.center.x + w.x, f.center.y + w.z);
                }
        }

        // Forests and copses away from everything else.
        int forests = 0;
        for (int attempt = 0; attempt < N(800) && forests < N(42); attempt++)
        {
            float cx = R(-mapHalf + 80f, mapHalf - 80f), cz = R(-mapHalf + 80f, mapHalf - 80f);
            float radius = R(64f, 210f);
            if (new Vector2(cx, cz).magnitude < 260f + radius) continue;
            bool free = true;
            for (int k = 0; k < 8 && free; k++)
            {
                float a = k * Mathf.PI / 4f;
                if (lay.Occupied(cx + Mathf.Cos(a) * radius, cz + Mathf.Sin(a) * radius)) free = false;
            }
            if (!free || lay.Occupied(cx, cz)) continue;
            forests++;
            int style = rng.Next(3);
            float spacing = style == 1 ? 13.4f : 15.5f;   // x2 radius, half the density
            float phase = R() * 100f;
            // Rotated grid with heavy jitter and a thin-out so no rows/columns show.
            float ga = R() * Mathf.PI, gc = Mathf.Cos(ga), gs = Mathf.Sin(ga);
            float jit = spacing * 0.5f;
            for (float gx = -radius * 1.2f; gx <= radius * 1.2f; gx += spacing)
            for (float gz = -radius * 1.2f; gz <= radius * 1.2f; gz += spacing)
            {
                if (R() < 0.12f) continue;
                float ux = gx + R(-jit, jit), uz = gz + R(-jit, jit);
                float dx = ux * gc - uz * gs, dz = ux * gs + uz * gc;
                float x = cx + dx, z = cz + dz;
                float edge = radius * (0.8f + 0.35f * Mathf.PerlinNoise(x * 0.04f + phase, z * 0.04f));
                if (Mathf.Sqrt(dx * dx + dz * dz) > edge || lay.Occupied(x, z)) continue;
                Tree(x, z, RandomForestKind(style));
                if (R() < 0.18f) Bush(x + R(-3f, 3f), z + R(-3f, 3f));
            }
        }

        // Lone trees and bushes everywhere.
        for (int i = 0; i < N(1300); i++)
        {
            float x = R(-mapHalf + 40f, mapHalf - 40f), z = R(-mapHalf + 40f, mapHalf - 40f);
            if (lay.Occupied(x, z)) continue;
            Tree(x, z, R() < 0.55f ? TreeKind.Oak : R() < 0.6f ? TreeKind.Birch : TreeKind.Autumn);
        }
        for (int i = 0; i < N(3600); i++)
        {
            float x = R(-mapHalf + 40f, mapHalf - 40f), z = R(-mapHalf + 40f, mapHalf - 40f);
            if (lay.Occupied(x, z)) continue;
            int cluster = 1 + rng.Next(0, 3);
            for (int k = 0; k < cluster; k++) Bush(x + R(-3f, 3f), z + R(-3f, 3f));
        }

        PropScatter(lay);
        LogPropStats();
        var vl = new System.Text.StringBuilder("Villages:");
        foreach (var vv in lay.villages) vl.Append(vv.IsPoi ? $" [{vv.kind} {vv.name} {vv.center.x:0},{vv.center.y:0}]" : $" ({vv.center.x:0},{vv.center.y:0} h{vv.houses}{(vv.variant == 1 ? " +" : "")})");
        Debug.Log(vl.ToString());
        if (propsMissing > 0) Debug.LogWarning($"Countryside: {propsMissing} props missing, procedural ones used.");
        Emit();
    }

    static int villageIndex;

    // PS1 look baked into the scenery: plain Lit material without gloss, the 64 px style tile of its name (ToMesh
    // projects the UVs), colour graded like the baked model materials. No runtime shader involved.
    static Material Mat(string name)
    {
        string path = $"{Dir}/Mat_{name}.mat";
        var lit = Shader.Find("Universal Render Pipeline/Lit");
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(lit);
            AssetDatabase.CreateAsset(m, path);
        }
        m.shader = lit;
        Ps1Style.PickTile(name, out var tile, out _, out _);
        m.SetTexture("_BaseMap", tile == null ? null : AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Resources/Style/" + tile + "_g.png"));
        m.SetTextureScale("_BaseMap", Vector2.one);
        m.SetTextureOffset("_BaseMap", Vector2.zero);
        m.SetColor("_BaseColor", ModelBake.Grade(Palette[name]));
        m.SetFloat("_Smoothness", 0f);
        m.SetFloat("_Metallic", 0f);
        m.SetFloat("_SpecularHighlights", 0f);
        m.SetFloat("_EnvironmentReflections", 0f);
        m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
        m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
        m.SetFloat("_Cull", 0f);   // double sided: single-sided FBX walls/roofs read as holes from outside
        m.doubleSidedGI = true;
        m.renderQueue = -1;
        EditorUtility.SetDirty(m);
        return m;
    }

    static Mesh ToMesh(string name, List<(string key, Buf buf)> parts)
    {
        var mesh = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        var verts = new List<Vector3>();
        var norms = new List<Vector3>();
        var uvs = new List<Vector2>();
        foreach (var (key, buf) in parts)
        {
            verts.AddRange(buf.v);
            norms.AddRange(buf.n);
            // style tile projected by the dominant axis of the normal (the baked tile texture covers 2x2 tile periods)
            Ps1Style.PickTile(key, out var tile, out float tiling, out _);
            float k = tile == null ? 0f : tiling * 0.5f;
            for (int i = 0; i < buf.v.Count; i++)
            {
                Vector3 p = buf.v[i] * k, n = buf.n[i];
                float ax = Mathf.Abs(n.x), ay = Mathf.Abs(n.y), az = Mathf.Abs(n.z);
                uvs.Add(ax >= ay && ax >= az ? new Vector2(p.z, p.y) : ay >= az ? new Vector2(p.x, p.z) : new Vector2(p.x, p.y));
            }
        }
        mesh.SetVertices(verts);
        mesh.SetNormals(norms);
        mesh.SetUVs(0, uvs);
        mesh.subMeshCount = parts.Count;
        int offset = 0;
        for (int i = 0; i < parts.Count; i++)
        {
            var idx = new List<int>(parts[i].buf.t.Count);
            foreach (int t in parts[i].buf.t) idx.Add(t + offset);
            mesh.SetTriangles(idx, i);
            offset += parts[i].buf.v.Count;
        }
        mesh.RecalculateBounds();
        return mesh;
    }

    static void Emit()
    {
        var root = new GameObject("Scenery").transform;
        int count = 0;
        destructibleCount = 0;
        foreach (var kv in chunks)
        {
            int cx = (int)(kv.Key >> 32), cz = (int)(kv.Key & 0xffffffffL);
            var parts = new List<(string, Buf)>();
            var names = new List<string>(kv.Value.byMaterial.Keys);
            names.Sort();
            foreach (var n in names) if (kv.Value.byMaterial[n].v.Count > 0) parts.Add((n, kv.Value.byMaterial[n]));
            if (parts.Count == 0) continue;

            var go = new GameObject($"Chunk_{cx}_{cz}", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(root, false);
            go.isStatic = true;
            var mesh = ToMesh($"Scenery_{cx}_{cz}", parts);
            AssetDatabase.CreateAsset(mesh, $"{Dir}/Chunk_{cx}_{cz}.asset");
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var mats = new Material[parts.Count];
            for (int i = 0; i < mats.Length; i++) mats[i] = Mat(parts[i].Item1);
            go.GetComponent<MeshRenderer>().sharedMaterials = mats;

            if (kv.Value.solid.v.Count > 0)
            {
                var solid = new GameObject("Solid", typeof(MeshCollider));
                solid.transform.SetParent(go.transform, false);
                solid.layer = MapLayersEditor.Scenery;
                solid.isStatic = true;
                var cmesh = ToMesh($"Solid_{cx}_{cz}", new List<(string, Buf)> { ("solid", kv.Value.solid) });
                AssetDatabase.CreateAsset(cmesh, $"{Dir}/Solid_{cx}_{cz}.asset");
                solid.GetComponent<MeshCollider>().sharedMesh = cmesh;
            }
            if (kv.Value.recs.Count > 0) AttachDestructibles(go, cx, cz, parts, kv.Value);
            count++;
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"Countryside: {destructibleCount} destroyable objects, {count} chunks, {layout.villages.Count} villages, {layout.roads.Count} roads, {layout.fields.Count} fields.");
        chunks = null;
    }

    static void AttachDestructibles(GameObject go, int cx, int cz, List<(string, Buf)> parts, Chunk chunk)
    {
        var recs = chunk.recs;
        var subOf = new Dictionary<string, int>();
        for (int i = 0; i < parts.Count; i++) subOf[parts[i].Item1] = i;
        var d = ScriptableObject.CreateInstance<ChunkDestructibleData>();
        d.mapHalf = mapHalf; d.chunkSize = chunkSize; d.cx = cx; d.cz = cz;
        int n = recs.Count;
        d.halfX = new float[n]; d.halfZ = new float[n]; d.yaw = new float[n];
        d.kind = new byte[n]; d.posR = new Vector4[n]; d.height = new float[n];
        d.segStart = new int[n + 1]; d.solidFrom = new int[n]; d.solidCount = new int[n];
        var sub = new List<int>(); var from = new List<int>(); var count = new List<int>();
        for (int i = 0; i < n; i++)
        {
            var r = recs[i];
            d.kind[i] = (byte)r.kind;
            d.posR[i] = new Vector4(r.pos.x, r.pos.y, r.pos.z, r.radius);
            d.height[i] = r.height; d.halfX[i] = r.hx; d.halfZ[i] = r.hz; d.yaw[i] = r.yaw;
            d.segStart[i] = sub.Count;
            foreach (var sg in r.segs) { sub.Add(subOf[sg.mat]); from.Add(sg.from); count.Add(sg.count); }
            d.solidFrom[i] = r.solidFrom; d.solidCount[i] = r.solidCount;
        }
        d.segStart[n] = sub.Count;
        d.segSub = sub.ToArray(); d.segFrom = from.ToArray(); d.segCount = count.ToArray();
        AssetDatabase.CreateAsset(d, $"{Dir}/Destr_{cx}_{cz}.asset");
        go.AddComponent<DestructibleChunk>().data = d;
        // The chunk mesh is edited at runtime: it must not be merged by static batching.
        GameObjectUtility.SetStaticEditorFlags(go, GameObjectUtility.GetStaticEditorFlags(go) & ~StaticEditorFlags.BatchingStatic);
        destructibleCount += n;
    }

    static int destructibleCount;

    public static void PrepareFolder()
    {
        foreach (var guid in AssetDatabase.FindAssets("t:ChunkDestructibleData", new[] { Dir })) AssetDatabase.DeleteAsset(AssetDatabase.GUIDToAssetPath(guid));
        AssetDatabase.DeleteAsset(Dir + "/Chunks");
        if (!AssetDatabase.IsValidFolder(Dir))
            AssetDatabase.CreateFolder("Assets/Prototype", "Scenery");
        foreach (var guid in AssetDatabase.FindAssets("t:Mesh", new[] { Dir })) AssetDatabase.DeleteAsset(AssetDatabase.GUIDToAssetPath(guid));
    }
}

static class MapLayersEditor
{
    public const int Scenery = MapLayers.Scenery;
}
