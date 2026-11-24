using System.Collections.Generic;
using UnityEngine;

// Deterministic layouts of the points of interest (Docs/Design/MAP_POI.md). The same site + seed always gives the same
// plan: the scene builder uses it to pave, fence and dress the site, PoiSystem to build the buildings at runtime.
// Every layout is a planned Soviet complex: a gate with a checkpoint, a main axis, buildings that face the roads they
// are reached from, a service yard at the back (boiler house + chimney, water tower, garages).
//
// Prop tokens: "@poplar", "@birch", "@fruit", "@tree", "@pine", "@bush", "@house", "@car", "@flowers" are resolved by the
// scene builder (random model of that sort); anything else is an FBX name from Assets/Models/Props.
public static class PoiPlanner
{
    // Half extents of the whole site per kind (the ground is levelled over it, nearby villages are removed).
    public const float TownTierStep = 35f;   // each size tier adds this much to a town's half extent

    public static Vector2 HalfExtents(PoiKind kind, int tier)
    {
        var h = HalfExtents(kind);
        if (kind == PoiKind.Town) h += Vector2.one * (TownTierStep * Mathf.Clamp(tier, 0, 2));
        return h;
    }

    public static Vector2 HalfExtents(PoiKind kind)
    {
        switch (kind)
        {
            case PoiKind.City: return new Vector2(232f, 232f);
            case PoiKind.Sanatorium: return new Vector2(118f, 118f);
            case PoiKind.Factory: return new Vector2(155f, 118f);
            case PoiKind.Institute: return new Vector2(124f, 124f);
            case PoiKind.Town: return new Vector2(140f, 140f);
            default: return new Vector2(60f, 60f);
        }
    }

    // Village sites size themselves: the street (site.length) plus the yards, the second row of farmsteads,
    // and the cross street of a crossroads village (variant 1).
    public static Vector2 HalfExtents(PoiSite site)
    {
        if (site.kind != PoiKind.Village) return HalfExtents(site.kind, site.tier);
        float along = site.length * 0.5f + 16f;
        if (site.variant == 1) return new Vector2(Mathf.Max(CrossHalf(site) + 16f, 56f), along);
        return new Vector2(56f, along);
    }

    // Half length of a crossroads village's cross street (matches CountrysideBuilder.Village.CrossLength).
    public static float CrossHalf(PoiSite site) => Mathf.Max(site.length * 0.8f, 140f) * 0.5f;

    public static PoiPlan Plan(PoiSite site)
    {
        var plan = new PoiPlan { site = site, half = HalfExtents(site) };
        plan.SetFrame();
        var ctx = new Ctx(plan, site.seed);
        switch (site.kind)
        {
            case PoiKind.Sanatorium: Sanatorium(ctx); break;
            case PoiKind.Factory: Factory(ctx); break;
            case PoiKind.Institute: Institute(ctx); break;
            case PoiKind.Town: Town(ctx); break;
            case PoiKind.City: City(ctx); break;
            case PoiKind.Village: Village(ctx); break;
        }
        ctx.DropPropsInBuildings();
        return plan;
    }

    // ---------- helpers ----------

    class Ctx
    {
        public readonly PoiPlan p;
        public readonly System.Random rng;
        public Ctx(PoiPlan plan, int seed) { p = plan; rng = new System.Random(seed); }

        public float R() => (float)rng.NextDouble();
        public float R(float a, float b) => a + (b - a) * (float)rng.NextDouble();
        public int Next(int a, int b) => rng.Next(a, b);
        public T Pick<T>(params T[] items) => items[rng.Next(items.Length)];

        public void B(PoiRole role, PoiStyle style, float x, float z, float yaw, float w, float d, int floors, float floorH, PoiRoof roof, string name, bool portico = false, int tint = 0)
        {
            p.buildings.Add(new PoiBuildingSpec
            {
                role = role, style = style, roof = roof, pos = new Vector2(x, z), yaw = yaw, width = w, depth = d,
                floors = Mathf.Max(1, floors), floorH = floorH, portico = portico, name = name, tint = (byte)tint,
            });
        }

        // Village church: nave along the street (width = long side), bell tower at the +x end.
        public void Church(float x, float z, float yaw)
            => B(PoiRole.Church, PoiStyle.Plaster, x, z, yaw, 12f, 7f, 1, 6f, PoiRoof.Gable, "Церковь", false, PoiMaterials.ChurchTint);

        // A village house: one storey, gable roof, ridge along the street.
        public void House(float x, float z, float yaw)
        {
            float w = R(7f, 10.5f), d = R(5.2f, 6.8f);
            B(PoiRole.House, PoiStyle.Plaster, x, z, yaw, w, d, 1, 3f, PoiRoof.Gable, "Дом", false, Next(1, PoiMaterials.Palette.Length + 1));
        }

        public void Chimney(float x, float z, float height, string name = "Дымовая труба")
            => B(PoiRole.Chimney, PoiStyle.Brick, x, z, 0f, 3.2f, 3.2f, 1, height, PoiRoof.Flat, name);

        public void WaterTower(float x, float z, float height = 22f)
            => B(PoiRole.WaterTower, PoiStyle.Brick, x, z, 0f, 7f, 7f, 1, height, PoiRoof.Flat, "Водонапорная башня");

        public void Road(float ax, float az, float bx, float bz, float hw) => p.roads.Add((new Vector2(ax, az), new Vector2(bx, bz), hw));
        public void Plaza(float x, float z, float hx, float hz) => p.plazas.Add((new Vector2(x, z), new Vector2(hx, hz)));

        public void Prop(string name, float x, float z, float yaw, float scale = 1f)
            => p.props.Add(new PoiProp { name = name, pos = new Vector2(x, z), yaw = yaw, scale = scale });

        // Props every 'step' metres from a to b, 'side' metres to the left/right of the line (0 = on it).
        public void Line(string name, Vector2 a, Vector2 b, float step, float side, float yawOffset = 0f, bool bothSides = true, float skipNear = -1f, Vector2 skipAt = default)
        {
            float len = Vector2.Distance(a, b);
            if (len < 1f) return;
            Vector2 dir = (b - a) / len, n = new Vector2(dir.y, -dir.x);
            float yaw = Mathf.Atan2(n.x, n.y) * Mathf.Rad2Deg;
            for (float t = step * 0.5f; t < len; t += step)
            {
                Vector2 c = a + dir * t;
                if (skipNear > 0f && Vector2.Distance(c, skipAt) < skipNear) continue;
                if (side == 0f) { Prop(name, c.x, c.y, yaw + yawOffset); continue; }
                Vector2 q = c + n * side;
                Prop(name, q.x, q.y, yaw + 180f + yawOffset);
                if (bothSides) { q = c - n * side; Prop(name, q.x, q.y, yaw + yawOffset); }
            }
        }

        // A fenced rectangle; gaps = (centre on the run, width) given per side as world-local points on the fence line.
        public void FenceRect(float hx, float hz, string style, params Vector2[] gates)
        {
            var corners = new[] { new Vector2(-hx, -hz), new Vector2(hx, -hz), new Vector2(hx, hz), new Vector2(-hx, hz) };
            for (int i = 0; i < 4; i++)
            {
                Vector2 a = corners[i], b = corners[(i + 1) % 4];
                var f = new PoiFence { a = a, b = b, style = style, gaps = new List<Vector2>() };
                float len = Vector2.Distance(a, b);
                Vector2 dir = (b - a) / len;
                foreach (var g in gates)
                {
                    // gate given as (point on fence line); width packed in a parallel call (see Gate)
                    float t = Vector2.Dot(g - a, dir);
                    float off = Mathf.Abs((g - a).x * dir.y - (g - a).y * dir.x);
                    if (off < 1f && t > 0f && t < len) f.gaps.Add(new Vector2(t - gateHalf[g], t + gateHalf[g]));
                }
                p.fences.Add(f);
            }
        }
        readonly Dictionary<Vector2, float> gateHalf = new Dictionary<Vector2, float>();
        public Vector2 Gate(float x, float z, float width) { var g = new Vector2(x, z); gateHalf[g] = width * 0.5f; return g; }

        public void Entrance(float x, float z) => p.entrances.Add(new Vector2(x, z));

        // Trees scattered in a local rectangle, away from buildings and roads.
        public void Grove(string token, float x0, float z0, float x1, float z1, int count, float clear = 4f)
        {
            for (int i = 0; i < count * 3 && count > 0; i++)
            {
                var q = new Vector2(R(x0, x1), R(z0, z1));
                if (p.InBuilding(q, clear) || OnRoad(q, 3f)) continue;
                Prop(token, q.x, q.y, R(0f, 360f));
                count--;
            }
        }

        public bool OnRoad(Vector2 q, float margin)
        {
            foreach (var r in p.roads)
            {
                Vector2 ab = r.b - r.a;
                float t = Mathf.Clamp01(Vector2.Dot(q - r.a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-4f));
                if (Vector2.Distance(q, r.a + ab * t) < r.halfWidth + margin) return true;
            }
            foreach (var pl in p.plazas)
                if (Mathf.Abs(q.x - pl.center.x) < pl.half.x + margin * 0.5f && Mathf.Abs(q.y - pl.center.y) < pl.half.y + margin * 0.5f) return true;
            return false;
        }

        public void DropPropsInBuildings()
        {
            for (int i = p.props.Count - 1; i >= 0; i--)
            {
                var pr = p.props[i];
                float margin = pr.name.StartsWith("@") ? 2.5f : 1.2f;
                if (p.InBuilding(pr.pos, margin)) p.props.RemoveAt(i);
            }
        }
    }

    // ---------- village ----------

    // A village: houses on both sides of one street (local +z = the street), a second row of farmsteads for the
    // bigger ones, a cross street for the crossroads variant, a church for the biggest. Every house is a
    // PoiBuilding (destructible sections, ant infestation); yards, fences and trees are dressed by the scene builder.
    static void Village(Ctx c)
    {
        var site = c.p.site;
        int houses = Mathf.Max(3, site.houses);
        int crossHouses = site.variant == 1 ? houses / 3 : 0;
        float half = site.length * 0.5f;
        bool churchLeft = site.church;
        StreetRow(c, 0, half, houses - crossHouses, 0f, ref churchLeft);
        if (crossHouses > 0)
        {
            float ch = CrossHalf(site);
            bool none = false;
            StreetRow(c, 1, ch, crossHouses, 38f, ref none);
        }
        // Second row of farmsteads.
        for (int k = 0; k < houses / 5; k++)
        {
            int side = k % 2 == 0 ? 1 : -1;
            float along = c.R(-half + 12f, half - 12f);
            if (site.variant == 1 && Mathf.Abs(along) < 24f) continue;
            float x = side * c.R(38f, 50f);
            c.House(x, along, -side * 90f + c.R(-20f, 20f));
        }
        // Well on the street (a crossroads village: on the corner).
        c.Prop("@well", site.variant == 1 ? 6.5f : 6f, site.variant == 1 ? 6.5f : c.R(-6f, 6f), 0f);
        for (int k = 0; k < 6; k++)
            c.Prop(c.R() < 0.6f ? "@poplar" : "@birch", (c.R() < 0.5f ? -1f : 1f) * c.R(6f, 8f), c.R(-half, half), c.R(0f, 360f));
        for (int k = 0; k < 14; k++)
            c.Prop("@bush", c.R(-45f, 45f), c.R(-half - 10f, half + 10f), 0f);
    }

    // Houses along one street axis (0 = local z, 1 = local x), both sides, facing it. Returns how many were placed.
    static int StreetRow(Ctx c, int axis, float half, int count, float skipNear, ref bool church)
    {
        int placed = 0;
        for (int side = -1; side <= 1; side += 2)
        {
            float s = -half + 8f + c.R(0f, 6f);
            while (s < half - 8f && placed < count)
            {
                if (Mathf.Abs(s) < skipNear) { s = skipNear + c.R(0f, 4f); continue; }
                float off = side * c.R(11f, 14f);
                // axis 0: street along z, houses at x = off facing -side*x; axis 1: street along x, houses at z = off.
                float x = axis == 0 ? off : s, z = axis == 0 ? s : off;
                float yaw = axis == 0 ? (side > 0 ? -90f : 90f) : (side > 0 ? 180f : 0f);
                yaw += c.R(-6f, 6f);
                if (church && Mathf.Abs(s) >= 14f) { c.Church(x, z, yaw); church = false; }
                else c.House(x, z, yaw);
                placed++;
                s += c.R(15f, 22f);
            }
        }
        return placed;
    }

    // ---------- sanatorium ----------

    // A health resort: a columned main building with two wings round a fountain square, an avenue of trees from
    // the gate, dormitories on both sides, canteen and club behind, the service yard in a back corner.
    static void Sanatorium(Ctx c)
    {
        float m = c.R() < 0.5f ? -1f : 1f;      // mirror of the asymmetric back part
        int dormFloors = c.R() < 0.5f ? 3 : 4;
        const float F = 112f;
        var gate = c.Gate(0f, F, 10f);
        var service = c.Gate(m * F, -96f, 8f);
        c.FenceRect(F, F, "Fence_Picket_Blue", gate, service);
        c.Entrance(0f, F + 12f);
        c.Entrance(m * (F + 12f), -96f);

        // Roads: the avenue, the square, the ring round the main building, the service road.
        c.Road(0f, F + 12f, 0f, -16f, 3.5f);
        c.Plaza(0f, 14f, 20f, 14f);
        c.Road(-66f, 34f, 66f, 34f, 2.5f);
        c.Road(-48f, 34f, -48f, -96f, 3f);
        c.Road(48f, 34f, 48f, -96f, 3f);
        c.Road(-100f, -96f, m * (F + 12f), -96f, 3f);

        // Buildings.
        c.B(PoiRole.MainBlock, PoiStyle.Plaster, 0f, -30f, 0f, 72f, 16f, 4, 3.4f, PoiRoof.Flat, "Главный корпус", true);
        c.B(PoiRole.Block, PoiStyle.Plaster, -29f, -11f, 0f, 14f, 22f, 3, 3.4f, PoiRoof.Flat, "Лечебный корпус");
        c.B(PoiRole.Block, PoiStyle.Plaster, 29f, -11f, 0f, 14f, 22f, 3, 3.4f, PoiRoof.Flat, "Процедурный корпус");
        c.B(PoiRole.Dormitory, PoiStyle.Plaster, -74f, 34f, 90f, 52f, 14f, dormFloors, 3.2f, PoiRoof.Flat, "Спальный корпус №1");
        c.B(PoiRole.Dormitory, PoiStyle.Plaster, 74f, 34f, -90f, 52f, 14f, dormFloors, 3.2f, PoiRoof.Flat, "Спальный корпус №2");
        c.B(PoiRole.Canteen, PoiStyle.Plaster, -m * 72f, -64f, m * 90f, 30f, 20f, 1, 4.6f, PoiRoof.Flat, "Столовая");
        c.B(PoiRole.Club, PoiStyle.Plaster, m * 72f, -62f, -m * 90f, 28f, 22f, 2, 4.4f, PoiRoof.Gable, "Клуб", true);
        c.B(PoiRole.Boiler, PoiStyle.Brick, m * 90f, -106f, 0f, 16f, 10f, 1, 6f, PoiRoof.Flat, "Котельная");
        c.Chimney(m * 102f, -106f, 30f);
        c.WaterTower(-m * 96f, -100f);
        c.B(PoiRole.Garages, PoiStyle.Brick, m * 98f, -78f, -m * 90f, 24f, 7f, 1, 3.2f, PoiRoof.Flat, "Гаражи");
        c.B(PoiRole.Checkpoint, PoiStyle.Plaster, m * 11f, F - 6f, 0f, 6f, 4f, 1, 3f, PoiRoof.Flat, "Проходная");
        c.B(PoiRole.Fountain, PoiStyle.Concrete, 0f, 14f, 0f, 12f, 12f, 1, 1f, PoiRoof.Flat, "Фонтан");

        // Avenue: lamps, benches between them, a row of trees each side.
        c.Line("Streetlamp_Soviet", new Vector2(0f, F - 4f), new Vector2(0f, 30f), 16f, 5.5f);
        c.Line("Bench_Wooden", new Vector2(0f, F - 12f), new Vector2(0f, 32f), 16f, 5.2f, 0f);
        c.Line("@poplar", new Vector2(0f, F - 2f), new Vector2(0f, 30f), 9f, 9.5f);
        c.Line("Trash_Bin_Metal", new Vector2(0f, F - 20f), new Vector2(0f, 34f), 32f, 5.4f);
        // The square: benches round the fountain, flower beds, lamps at the corners.
        for (int i = 0; i < 8; i++)
        {
            float a = i * 45f * Mathf.Deg2Rad;
            c.Prop(i % 2 == 0 ? "Bench_Wooden" : "@flowers", Mathf.Sin(a) * 11f, 14f + Mathf.Cos(a) * 11f, i * 45f + 180f);
        }
        foreach (var sx in new[] { -1f, 1f }) foreach (var sz in new[] { -1f, 1f })
            c.Prop("Streetlamp_Soviet", sx * 21f, 14f + sz * 15f, 0f);
        c.Line("@flowers", new Vector2(-30f, -19f), new Vector2(30f, -19f), 7f, 0f);
        // Ring and service roads: lamps.
        c.Line("Streetlamp_Soviet", new Vector2(-48f, 30f), new Vector2(-48f, -92f), 24f, 4.5f, 0f, false);
        c.Line("Streetlamp_Soviet", new Vector2(48f, 30f), new Vector2(48f, -92f), 24f, -4.5f, 0f, false);
        // Park between the avenue and the dormitories; birches behind the main building.
        c.Grove("@tree", -64f, 46f, -12f, 104f, 16);
        c.Grove("@tree", 12f, 46f, 64f, 104f, 16);
        c.Grove("@birch", -100f, -50f, -56f, 20f, 7);
        c.Grove("@birch", 56f, -50f, 100f, 20f, 7);
        c.Grove("@bush", -40f, -52f, 40f, -42f, 6, 2f);
        // Playground by dormitory 1, gazebo-less: swings and a slide.
        c.Prop("Swing_Set", -88f, 76f, 90f);
        c.Prop("Sandbox_Slide", -88f, 88f, 90f);
        c.Prop("Bench_Wooden", -80f, 82f, -90f);
        // Gate: phone box, kiosk; outside a bus stop and parked cars.
        c.Prop("Phone_Booth", m * 17f, F - 4f, 180f);
        c.Prop("Kiosk_Soviet", -m * 14f, F - 6f, 180f);
        c.Prop("Bus_Stop_Soviet", 12f, F + 18f, 180f);
        c.Prop("Bus_Sign_Pole", 17f, F + 17f, 180f);
        c.Prop("@car", -14f, F + 18f, 90f);
        c.Prop("@car", -22f, F + 18f, 90f);
        c.Prop("Van_UAZ452_Bukhanka", m * 92f, -88f, 0f);
        // Service yard.
        c.Prop("Fuel_Tank_Horizontal", m * 78f, -104f, 90f);
        c.Prop("Pallets_Stack", m * 82f, -96f, c.R(0f, 360f));
        c.Prop("Barrels_Rusty", m * 104f, -96f, c.R(0f, 360f));
        c.Prop("Woodpile", m * 76f, -96f, 0f);
        c.Prop("Transformer_Substation", -m * 80f, -104f, 0f);
    }

    // ---------- factory ----------

    // A works: offices by the gate, a square with a monument, workshops along the main road and the cross road, the
    // boiler house with two chimneys, warehouses and yards full of material, a back gate.
    static void Factory(Ctx c)
    {
        float m = c.R() < 0.5f ? -1f : 1f;
        const float FX = 150f, FZ = 112f;
        var gate = c.Gate(0f, FZ, 12f);
        var back = c.Gate(0f, -FZ, 10f);
        c.FenceRect(FX, FZ, "Fence_Concrete_Slab", gate, back);
        c.Entrance(0f, FZ + 12f);
        c.Entrance(0f, -FZ - 12f);

        c.Road(0f, FZ + 12f, 0f, -FZ - 12f, 4.5f);
        c.Road(-FX + 6f, 0f, FX - 6f, 0f, 4f);
        c.Road(-m * 76f, 0f, -m * 76f, 60f, 3f);
        c.Road(m * 110f, 0f, m * 110f, -90f, 3f);
        c.Plaza(-m * 28f, 102f, 22f, 7f);
        c.Plaza(0f, FZ + 14f, 40f, 6f);      // parking outside the gate

        c.B(PoiRole.Admin, PoiStyle.Brick, -m * 50f, 88f, 0f, 54f, 14f, 3, 3.5f, PoiRoof.Flat, "Заводоуправление", true);
        c.B(PoiRole.Checkpoint, PoiStyle.Brick, m * 13f, FZ - 6f, 0f, 8f, 5f, 1, 3.2f, PoiRoof.Flat, "Проходная");
        c.B(PoiRole.Workshop, PoiStyle.Industrial, m * 66f, 52f, 180f, 66f, 34f, 1, 13f, PoiRoof.Sawtooth, "Цех №1");
        c.B(PoiRole.Workshop, PoiStyle.Brick, -m * 68f, -52f, 0f, 76f, 36f, 1, 14f, PoiRoof.Gable, "Цех №2");
        c.B(PoiRole.Workshop, PoiStyle.Industrial, m * 54f, -54f, 0f, 56f, 32f, 1, 11f, PoiRoof.Sawtooth, "Цех №3");
        c.B(PoiRole.Boiler, PoiStyle.Brick, -m * 118f, 36f, -m * 90f, 22f, 18f, 1, 10f, PoiRoof.Flat, "Котельная");
        c.Chimney(-m * 132f, 24f, 42f);
        c.Chimney(-m * 132f, 48f, 36f);
        c.B(PoiRole.Warehouse, PoiStyle.Industrial, -m * 40f, 40f, m * 90f, 40f, 18f, 1, 7f, PoiRoof.Gable, "Склад №1");
        c.B(PoiRole.Warehouse, PoiStyle.Industrial, m * 132f, -50f, -m * 90f, 44f, 16f, 1, 7f, PoiRoof.Gable, "Склад №2");
        c.B(PoiRole.Garages, PoiStyle.Brick, -m * 120f, -98f, 0f, 40f, 8f, 1, 4f, PoiRoof.Flat, "Гараж заводского транспорта");
        c.WaterTower(m * 134f, 92f, 26f);

        // Square: monument, billboard, lamps, flowers.
        c.Prop("Monument_Obelisk_Star", -m * 28f, 102f, 0f);
        c.Prop("@flowers", -m * 20f, 102f, 0f);
        c.Prop("@flowers", -m * 36f, 102f, 0f);
        c.Prop("Billboard_Rusty", m * 30f, 104f, 180f);
        c.Line("Streetlamp_Soviet", new Vector2(0f, FZ - 4f), new Vector2(0f, -FZ + 4f), 24f, 6.5f);
        c.Line("Streetlamp_Soviet", new Vector2(-FX + 10f, 0f), new Vector2(FX - 10f, 0f), 28f, 6f, 0f, true, 10f, Vector2.zero);
        // Parking outside: cars and a bus stop.
        for (int i = 0; i < 6; i++) if (c.R() < 0.7f) c.Prop("@car", -36f + i * 6f + (i >= 3 ? 36f : 0f), FZ + 16f, 0f);
        c.Prop("Bus_Stop_Soviet", 22f, FZ + 22f, 180f);
        c.Line("@poplar", new Vector2(-FX + 6f, FZ + 9f), new Vector2(-14f, FZ + 9f), 10f, 0f);
        c.Line("@poplar", new Vector2(14f, FZ + 9f), new Vector2(FX - 6f, FZ + 9f), 10f, 0f);
        // Boiler yard: fuel tanks and coal.
        for (int i = 0; i < 3; i++) c.Prop("Fuel_Tank_Horizontal", -m * 100f, 60f + i * 7f, 0f);
        c.Prop("Pipe_Stack", -m * 98f, 20f, 90f);
        // Workshop yards: material, cable drums, slabs, a trailer.
        string[] yard = { "Cable_Drum", "Pipe_Stack", "Concrete_Slabs_Stack", "Pallets_Stack", "Crates_Stack", "Barrels_Rusty", "Tires_Stack", "Gas_Cylinders", "Scrap_Heap" };
        for (int i = 0; i < 10; i++) c.Prop(c.Pick(yard), m * c.R(36f, 100f), c.R(14f, 30f), c.R(0f, 360f));
        for (int i = 0; i < 10; i++) c.Prop(c.Pick(yard), c.R(-140f, 140f), c.R(-104f, -78f), c.R(0f, 360f));
        c.Prop("Trailer_Tank_Rusty", m * 20f, -24f, 0f);
        c.Prop("Tractor_Old", -m * 20f, -20f, 90f);
        for (int i = 0; i < 3; i++) c.Prop("Silo_Concrete", m * 92f, -12f - i * 11f, 0f);
        c.Prop("Transformer_Substation", m * 134f, 70f, -m * 90f);
        c.Prop("Transformer_Substation", m * 134f, 58f, -m * 90f);
        c.Prop("Van_UAZ452_Bukhanka", -m * 104f, -88f, 0f);
        // Receiving and fabrication yards leave the cross streets open for trucks.
        c.Plaza(-m * 42f, 21f, 15f, 8f);
        c.Prop("Trailer_Tank_Rusty", -m * 42f, 20f, 90f);
        c.Prop("Pallets_Stack", -m * 54f, 19f, 0f);
        c.Prop("Crates_Stack", -m * 31f, 25f, 0f);
        c.Plaza(m * 56f, -23f, 18f, 8f);
        c.Prop("Pipe_Stack", m * 48f, -26f, 90f);
        c.Prop("Concrete_Slabs_Stack", m * 65f, -26f, 90f);
    }

    // ---------- research institute ----------

    // A closed institute: a concrete wall with watchtowers, a guarded checkpoint, the main laboratory block, a second
    // lab, the experimental hall under a dome, a bunker entrance, antennas and its own boiler house.
    static void Institute(Ctx c)
    {
        float m = c.R() < 0.5f ? -1f : 1f;
        const float F = 118f;
        var gate = c.Gate(0f, F, 10f);
        c.FenceRect(F, F, "Fence_Concrete_Slab", gate);
        c.Entrance(0f, F + 12f);

        c.Road(0f, F + 12f, 0f, 40f, 4f);
        c.Plaza(0f, 46f, 26f, 7f);
        c.Road(-96f, 56f, 96f, 56f, 3.5f);
        c.Road(-96f, 56f, -96f, -96f, 3f);
        c.Road(96f, 56f, 96f, -96f, 3f);
        c.Road(-96f, -96f, 96f, -96f, 3f);
        c.Road(0f, 16f, 0f, -96f, 3f);

        c.B(PoiRole.Lab, PoiStyle.Panel, 0f, 28f, 0f, 64f, 18f, 5, 3.4f, PoiRoof.Flat, "Главный лабораторный корпус");
        c.B(PoiRole.Lab, PoiStyle.Concrete, -m * 60f, -36f, m * 90f, 46f, 16f, 3, 3.5f, PoiRoof.Flat, "Корпус Б");
        c.B(PoiRole.Dome, PoiStyle.Concrete, m * 54f, -40f, 0f, 32f, 32f, 1, 9f, PoiRoof.Flat, "Экспериментальный корпус");
        c.B(PoiRole.Bunker, PoiStyle.Concrete, 0f, -74f, 0f, 14f, 10f, 1, 3.2f, PoiRoof.Flat, "Вход в бункер");
        c.B(PoiRole.Checkpoint, PoiStyle.Concrete, m * 12f, F - 7f, 0f, 9f, 6f, 1, 3.2f, PoiRoof.Flat, "КПП");
        c.B(PoiRole.Garages, PoiStyle.Concrete, -m * 66f, 90f, 0f, 38f, 8f, 1, 4f, PoiRoof.Flat, "Гаражи");
        c.B(PoiRole.Boiler, PoiStyle.Brick, m * 76f, 92f, 0f, 18f, 12f, 1, 6f, PoiRoof.Flat, "Котельная");
        c.Chimney(m * 90f, 92f, 30f);
        c.WaterTower(-m * 104f, -104f, 20f);
        foreach (var sx in new[] { -1f, 1f }) foreach (var sz in new[] { -1f, 1f })
            c.B(PoiRole.Watchtower, PoiStyle.Concrete, sx * (F - 6f), sz * (F - 6f), sx * sz > 0f ? 45f : -45f, 3.6f, 3.6f, 1, 7f, PoiRoof.Flat, "Вышка");

        // Wire on the wall, the guarded gate.
        for (float t = -F + 10f; t < F - 10f; t += 22f)
        {
            c.Prop("Barbed_Wire_Roll", t, -F + 3f, 0f);
            c.Prop("Barbed_Wire_Roll", -F + 3f, t, 90f);
            c.Prop("Barbed_Wire_Roll", F - 3f, t, 90f);
            if (Mathf.Abs(t) > 14f) c.Prop("Barbed_Wire_Roll", t, F - 3f, 0f);
        }
        c.Prop("Concrete_Barriers", -5f, F + 20f, 0f);
        c.Prop("Concrete_Barriers", 5f, F + 28f, 0f);
        c.Prop("Hedgehog_Antitank", -14f, F + 16f, c.R(0f, 360f));
        c.Prop("Hedgehog_Antitank", 14f, F + 16f, c.R(0f, 360f));
        c.Prop("Sandbag_Nest", -m * 12f, F - 6f, 180f);
        c.Prop("Sandbag_Wall", m * 20f, F + 6f, 0f);
        c.Prop("Sign_Stop", -7f, F + 8f, 180f);
        c.Prop("Sign_Round_Blue", 7f, F + 8f, 180f);
        // Antennas and power behind the dome.
        c.Prop("Radio_Mast", m * 80f, -78f, 0f);
        c.Prop("Radio_Mast", m * 104f, -20f, 0f);
        c.Prop("Transformer_Substation", m * 24f, -78f, 0f);
        c.Prop("Transformer_Substation", m * 34f, -78f, 0f);
        c.Prop("Cable_Drum", m * 30f, -62f, c.R(0f, 360f));
        c.Prop("Fuel_Tank_Horizontal", m * 64f, 76f, 90f);
        c.Prop("Ammo_Crates_Stack", -m * 40f, 76f, 0f);
        c.Prop("Tent_Military", -m * 90f, 30f, m * 90f);
        c.Prop("Van_UAZ452_Bukhanka", -m * 50f, 78f, 0f);
        // Instrument yard and bunker apron mark the two service approaches.
        c.Plaza(m * 54f, -11f, 18f, 9f);
        c.Prop("Concrete_Barriers", m * 62f, -7f, 90f);
        c.Prop("Cable_Drum", m * 49f, -14f, 0f);
        c.Prop("Transformer_Substation", m * 68f, -14f, 0f);
        c.Plaza(-m * 19f, -75f, 10f, 9f);
        c.Prop("Van_UAZ452_Bukhanka", -m * 20f, -75f, 0f);
        c.Prop("Ammo_Crates_Stack", -m * 26f, -80f, 0f);
        c.Prop("Streetlamp_Soviet", -m * 15f, F - 11f, 0f);
        c.Prop("Van_UAZ452_Bukhanka", m * 18f, 48f, 90f);
        c.Line("Streetlamp_Soviet", new Vector2(0f, F - 4f), new Vector2(0f, 42f), 18f, 5.5f);
        c.Line("Streetlamp_Soviet", new Vector2(-92f, 56f), new Vector2(92f, 56f), 26f, 5f, 0f, false);
        c.Line("Streetlamp_Soviet", new Vector2(-96f, 50f), new Vector2(-96f, -92f), 30f, 4.5f, 0f, false);
        c.Line("Streetlamp_Soviet", new Vector2(96f, 50f), new Vector2(96f, -92f), 30f, -4.5f, 0f, false);
        c.Line("@flowers", new Vector2(-20f, 42f), new Vector2(20f, 42f), 8f, 0f);
        c.Grove("@pine", -90f, -90f, 90f, 10f, 14);
        c.Grove("@birch", -90f, 62f, 90f, 104f, 8);
    }

    // ---------- town ----------

    // A district town: a main street through a square with the House of Culture and the council facing each other,
    // a monument, two cross streets, blocks of five-storey flats with yards and playgrounds, a school with a sports
    // ground, a department store, garage rows, the boiler house and a private sector at the edge.
    static void Town(Ctx c)
    {
        int tier = Mathf.Clamp(c.p.site.tier, 0, 2);
        float H = 135f + TownTierStep * tier;
        c.Entrance(0f, H + 8f);
        c.Entrance(0f, -H - 8f);
        c.Entrance(H + 6f, 70f);
        c.Entrance(-H - 6f, -70f);

        c.Road(0f, H + 8f, 0f, -H - 8f, 4.5f);
        c.Road(-H - 6f, 70f, H + 6f, 70f, 3.5f);
        c.Road(-H - 6f, -70f, H + 6f, -70f, 3.5f);
        c.Road(-80f, -H, -80f, H, 3f);
        c.Road(80f, -H, 80f, H, 3f);
        c.Plaza(0f, 0f, 28f, 22f);

        c.B(PoiRole.CultureHouse, PoiStyle.Plaster, -46f, 0f, 90f, 34f, 20f, 2, 4.6f, PoiRoof.Flat, "Дом культуры", true);
        c.B(PoiRole.Council, PoiStyle.Brick, 46f, 0f, -90f, 30f, 14f, 3, 3.4f, PoiRoof.Flat, "Исполком");
        c.B(PoiRole.Shop, PoiStyle.Silicate, 42f, 46f, -90f, 30f, 16f, 2, 4f, PoiRoof.Flat, "Универмаг");
        c.B(PoiRole.School, PoiStyle.Brick, -108f, -106f, 0f, 46f, 14f, 3, 3.5f, PoiRoof.Flat, "Школа");
        c.Plaza(-108f, -84f, 20f, 9f);
        c.B(PoiRole.Boiler, PoiStyle.Brick, -108f, 50f, 0f, 14f, 10f, 1, 6f, PoiRoof.Flat, "Котельная");
        c.Chimney(-96f, 58f, 28f);
        c.WaterTower(124f, -48f, 20f);

        // Five-storey blocks (khrushchevkas); a slot may hold garages or a private sector instead.
        void Flats(float x, float z, float yaw, float len, string name)
        {
            float r = c.R();
            int floors = r < 0.6f ? 5 : 4;
            c.B(PoiRole.Khrushchevka, c.R() < 0.5f ? PoiStyle.Panel : PoiStyle.Silicate, x, z, yaw, len, 12f, floors, 3f, PoiRoof.Flat, name);
            // Yard behind: a playground and benches, a couple of trees.
            Vector3 back = Quaternion.Euler(0f, yaw, 0f) * new Vector3(0f, 0f, -15f);
            Vector3 side = Quaternion.Euler(0f, yaw, 0f) * new Vector3(len * 0.25f, 0f, 0f);
            c.Prop("Swing_Set", x + back.x - side.x, z + back.z - side.z, yaw);
            c.Prop("Sandbox_Slide", x + back.x + side.x, z + back.z + side.z, yaw);
            c.Prop("Bench_Wooden", x + back.x, z + back.z, yaw);
            c.Prop("Clothesline_Laundry", x + back.x * 1.5f, z + back.z * 1.5f, yaw + 90f);
            Vector3 front = Quaternion.Euler(0f, yaw, 0f) * new Vector3(0f, 0f, 9f);
            c.Prop("@tree", x + front.x - side.x * 1.6f, z + front.z - side.z * 1.6f, 0f);
            c.Prop("@tree", x + front.x + side.x * 1.6f, z + front.z + side.z * 1.6f, 0f);
        }
        void Private(float x, float z, float yaw)
        {
            Vector3 along = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
            for (int i = -2; i <= 1; i++) c.Prop("@house", x + along.x * (i + 0.5f) * 14f, z + along.z * (i + 0.5f) * 14f, yaw);
        }
        int n = 1;
        Flats(-42f, 45f, 90f, 40f, $"Жилой дом №{n++}");
        Flats(42f, -45f, -90f, 40f, $"Жилой дом №{n++}");
        Flats(108f, 0f, -90f, 56f, $"Жилой дом №{n++}");
        Flats(-108f, 0f, 90f, 56f, $"Жилой дом №{n++}");
        Flats(40f, 100f, 180f, 56f, $"Жилой дом №{n++}");
        Flats(-40f, -100f, 0f, 56f, $"Жилой дом №{n++}");
        if (c.R() < 0.6f) Flats(-40f, 100f, 180f, 56f, $"Жилой дом №{n++}"); else Private(-40f, 104f, 180f);
        if (c.R() < 0.6f) Flats(40f, -100f, 0f, 56f, $"Жилой дом №{n++}"); else Private(40f, -104f, 0f);
        if (c.R() < 0.5f) Flats(108f, 100f, -90f, 40f, $"Жилой дом №{n++}"); else Private(112f, 100f, -90f);
        if (c.R() < 0.5f) Flats(108f, -100f, -90f, 40f, $"Жилой дом №{n++}"); else Private(112f, -100f, -90f);
        Private(-112f, 104f, 90f);
        c.B(PoiRole.Garages, PoiStyle.Brick, 108f, 53f, -90f, 24f, 7f, 1, 3f, PoiRoof.Flat, "Гаражи");
        c.B(PoiRole.Garages, PoiStyle.Brick, -60f, -122f, 0f, 30f, 7f, 1, 3f, PoiRoof.Flat, "Гаражи");

        // The square: monument, benches, flowers, lamps.
        c.Prop("Monument_Soldier", -16f, 0f, 90f);
        c.Prop("@flowers", -16f, 6f, 0f);
        c.Prop("@flowers", -16f, -6f, 0f);
        foreach (var sx in new[] { -1f, 1f })
        {
            c.Prop("Bench_Wooden", sx * 12f, 18f, 180f);
            c.Prop("Bench_Wooden", sx * 12f, -18f, 0f);
            foreach (var sz in new[] { -1f, 1f }) c.Prop("Streetlamp_Soviet", sx * 26f, sz * 20f, 0f);
        }
        c.Prop("Kiosk_Soviet", 20f, 26f, -90f);
        c.Prop("Phone_Booth", 24f, -26f, -90f);
        c.Prop("Bus_Stop_Soviet", 8f, 34f, -90f);
        c.Prop("Bus_Sign_Pole", 7f, 40f, -90f);
        c.Prop("Billboard_Rusty", 9f, -40f, -90f);
        // Streets: lamps, poplars on the main street, parked cars.
        c.Line("Streetlamp_Soviet", new Vector2(0f, H), new Vector2(0f, -H), 25f, 6.5f, 0f, true, 30f, Vector2.zero);
        c.Line("@poplar", new Vector2(0f, H), new Vector2(0f, -H), 12f, 8.5f, 0f, true, 34f, Vector2.zero);
        foreach (float z in new[] { 70f, -70f }) c.Line("Streetlamp_Soviet", new Vector2(-H, z), new Vector2(H, z), 30f, 5.5f, 0f, false, 8f, new Vector2(0f, z));
        foreach (float x in new[] { 80f, -80f }) c.Line("Streetlamp_Soviet", new Vector2(x, -H), new Vector2(x, H), 32f, 5f, 0f, false, 8f, new Vector2(x, 70f));
        for (int i = 0; i < 9; i++)
        {
            float z = c.R(-H + 10f, H - 10f);
            if (Mathf.Abs(z) < 30f || Mathf.Abs(Mathf.Abs(z) - 70f) < 10f) continue;
            float sd = c.R() < 0.5f ? -1f : 1f;
            c.Prop("@car", sd * 6.2f, z, sd > 0f ? 0f : 180f);
        }
        // Bigger towns: one more ring of five-storey blocks per tier along the edges (the streets already run out to H).
        for (int k = 1; k <= tier; k++)
        {
            float r = 135f + TownTierStep * (k - 1) + 20f;
            foreach (float sd in new[] { -1f, 1f })
            {
                foreach (float x in new[] { -100f, -45f, 45f, 100f })
                    if (c.R() < 0.85f) Flats(x, sd * r, sd > 0f ? 180f : 0f, 40f, $"Жилой дом №{n++}");
                foreach (float z in new[] { -105f, -28f, 28f, 105f })
                    if (c.R() < 0.85f) Flats(sd * r, z, sd > 0f ? -90f : 90f, 40f, $"Жилой дом №{n++}");
            }
            c.Line("Streetlamp_Soviet", new Vector2(-r, -r), new Vector2(r, -r), 30f, 0f);
            c.Line("Streetlamp_Soviet", new Vector2(-r, r), new Vector2(r, r), 30f, 0f);
        }
        c.Grove("@tree", -70f, -60f, -10f, -26f, 6);
        c.Grove("@tree", 10f, 26f, 70f, 60f, 4);
        c.Grove("@bush", -H, -H, H, H, 14, 3f);
        // School: sports ground with goals-like crates stand-in, trees.
        c.Line("@birch", new Vector2(-128f, -122f), new Vector2(-88f, -122f), 8f, 0f);
    }

    // ---------- maze city ----------

    // A big Soviet garrison town (военный городок) laid out as a maze. Three square ring roads (half-sizes 62 / 132 / 202 m)
    // around the central square; between the rings two rows of long five-storey slabs face each other across a 24 m
    // courtyard. The rows are continuous: the only ways through them are the radial connector streets, and those are
    // staggered (rotated pinwheel-style, a different offset in each band), so no street goes from the gate to the square
    // in a line: you drive round the ring to the next connector, in, round again, in again. Every road is a real 10 m street,
    // nothing stands on one. At most 62 buildings (the baked map's skip mask holds 64).
    static void City(Ctx c)
    {
        float H = 2.5f * 84f + 5f;
        const float R1 = 62f, R2 = 132f, R3 = 202f, RoadHw = 5f;
        c.Entrance(0f, H + 8f);
        c.Entrance(0f, -H - 8f);
        c.Entrance(H + 6f, 0f);
        c.Entrance(-H - 6f, 0f);
        // gates -> outer ring
        c.Road(0f, H + 8f, 0f, R3, RoadHw);
        c.Road(0f, -H - 8f, 0f, -R3, RoadHw);
        c.Road(H + 6f, 0f, R3, 0f, RoadHw);
        c.Road(-H - 6f, 0f, -R3, 0f, RoadHw);
        // rings
        foreach (float r in new[] { R1, R2, R3 })
        {
            c.Road(-r, r, r, r, RoadHw);
            c.Road(r, r, r, -r, RoadHw);
            c.Road(r, -r, -r, -r, RoadHw);
            c.Road(-r, -r, -r, r, RoadHw);
        }
        // radial connectors, one per side per band, rotated round the town; the offsets differ between the two bands
        float[] open1 = { 36f, -36f, -36f, 36f };      // sides: 0 north (+z), 1 east (+x), 2 south, 3 west
        float[] open2 = { -56f, 56f, 56f, -56f };
        for (int sd = 0; sd < 4; sd++)
        {
            int side = sd;
            Vector2 Pt(float t, float r) => side == 0 ? new Vector2(t, r) : side == 1 ? new Vector2(r, t) : side == 2 ? new Vector2(t, -r) : new Vector2(-r, t);
            var a1 = Pt(open1[sd], R1); var b1 = Pt(open1[sd], R2);
            var a2 = Pt(open2[sd], R2); var b2 = Pt(open2[sd], R3);
            c.Road(a1.x, a1.y, b1.x, b1.y, RoadHw);
            c.Road(a2.x, a2.y, b2.x, b2.y, RoadHw);
        }
        // the square and the four short axis streets from the inner ring to it
        c.Plaza(0f, 0f, 28f, 28f);
        c.Road(0f, R1 - 5f, 0f, 24f, 4f);
        c.Road(0f, -R1 + 5f, 0f, -24f, 4f);
        c.Road(R1 - 5f, 0f, 24f, 0f, 4f);
        c.Road(-R1 + 5f, 0f, -24f, 0f, 4f);

        int n = 1;
        void Flats(float x, float z, float yaw, float len)
        {
            int floors = c.R() < 0.6f ? 5 : 4;
            var style = c.Pick(PoiStyle.Panel, PoiStyle.Silicate, PoiStyle.Brick);
            c.B(PoiRole.Khrushchevka, style, x, z, yaw, len, 12f, floors, 3f, PoiRoof.Flat, "Жилой дом №" + n++);
        }
        // slab rows: two per band, centred 17 m off the ring road they face, running the whole side except at the connector
        void Seg(int sd, float r, float t0, float t1)
        {
            float len = t1 - t0;
            if (len < 30f) return;
            int cnt = Mathf.CeilToInt(len / 110f);
            float sl = len / cnt;
            for (int k = 0; k < cnt; k++)
            {
                float t = t0 + sl * (k + 0.5f);
                switch (sd)
                {
                    case 0: Flats(t, r, 180f, sl - 2f); break;
                    case 1: Flats(r, t, -90f, sl - 2f); break;
                    case 2: Flats(t, -r, 0f, sl - 2f); break;
                    default: Flats(-r, t, 90f, sl - 2f); break;
                }
            }
        }
        void Row(float r, float[] op)
        {
            float L = r - 12f;
            for (int sd = 0; sd < 4; sd++) { Seg(sd, r, -L, op[sd] - 10f); Seg(sd, r, op[sd] + 10f, L); }
        }
        Row(R1 + 17f, open1);
        Row(R2 - 17f, open1);
        Row(R2 + 17f, open2);
        Row(R3 - 17f, open2);
        // civic buildings round the square
        c.B(PoiRole.CultureHouse, PoiStyle.Plaster, -40f, 34f, 90f, 30f, 20f, 2, 4.6f, PoiRoof.Flat, "Дом культуры", true);
        c.B(PoiRole.Council, PoiStyle.Brick, 40f, 34f, -90f, 30f, 14f, 3, 3.4f, PoiRoof.Flat, "Горисполком");
        c.B(PoiRole.Shop, PoiStyle.Silicate, -40f, -34f, 90f, 30f, 16f, 2, 4f, PoiRoof.Flat, "Универмаг");
        c.B(PoiRole.School, PoiStyle.Brick, 40f, -34f, -90f, 36f, 14f, 3, 3.5f, PoiRoof.Flat, "Школа");
        // service yard outside the north-east corner of the outer ring
        c.B(PoiRole.Boiler, PoiStyle.Brick, 220f, 222f, 0f, 16f, 11f, 1, 6.5f, PoiRoof.Flat, "Котельная");
        c.Chimney(232f, 214f, 32f);
        c.WaterTower(212f, 228f, 22f);
        // the square
        c.Prop("Monument_Soldier", 0f, 0f, 90f);
        c.Prop("@flowers", 8f, 6f, 0f);
        c.Prop("@flowers", -8f, -6f, 0f);
        foreach (var sd in new[] { -1f, 1f })
        {
            c.Prop("Bench_Wooden", sd * 16f, 14f, 180f);
            c.Prop("Bench_Wooden", sd * 16f, -14f, 0f);
            foreach (var zz in new[] { -1f, 1f }) c.Prop("Streetlamp_Soviet", sd * 26f, zz * 22f, 0f);
        }
        c.Prop("Kiosk_Soviet", 22f, 22f, -90f);
        c.Prop("Phone_Booth", -22f, -22f, 90f);
        c.Prop("Bus_Stop_Soviet", 10f, 50f, -90f);
        c.Prop("Billboard_Rusty", -12f, -50f, 90f);
        // street lamps along the rings and the gate streets
        foreach (float r in new[] { R1, R2, R3 })
        {
            c.Line("Streetlamp_Soviet", new Vector2(-r, r), new Vector2(r, r), 30f, 7f, 0f, true);
            c.Line("Streetlamp_Soviet", new Vector2(r, r), new Vector2(r, -r), 30f, 7f, 0f, true);
            c.Line("Streetlamp_Soviet", new Vector2(r, -r), new Vector2(-r, -r), 30f, 7f, 0f, true);
            c.Line("Streetlamp_Soviet", new Vector2(-r, -r), new Vector2(-r, r), 30f, 7f, 0f, true);
        }
        c.Line("@poplar", new Vector2(0f, H + 8f), new Vector2(0f, R3 + 8f), 14f, 8f, 0f, true);
        c.Line("@poplar", new Vector2(0f, -H - 8f), new Vector2(0f, -R3 - 8f), 14f, 8f, 0f, true);
        c.Line("@poplar", new Vector2(H + 6f, 0f), new Vector2(R3 + 8f, 0f), 14f, 8f, 0f, true);
        c.Line("@poplar", new Vector2(-H - 6f, 0f), new Vector2(-R3 - 8f, 0f), 14f, 8f, 0f, true);
        // yard life in the courtyards (band centres), away from the connector openings
        foreach (var (rc, op) in new[] { (R1 + 35f, open1), (R2 + 35f, open2) })
            for (int sd = 0; sd < 4; sd++)
                for (int k = 0; k < 7; k++)
                {
                    float t = c.R(-(rc - 20f), rc - 20f);
                    if (Mathf.Abs(t - op[sd]) < 16f) continue;
                    Vector2 q = sd == 0 ? new Vector2(t, rc) : sd == 1 ? new Vector2(rc, t) : sd == 2 ? new Vector2(t, -rc) : new Vector2(-rc, t);
                    float roll = c.R();
                    if (roll < 0.25f) c.Prop("Swing_Set", q.x, q.y, c.R(0f, 360f));
                    else if (roll < 0.5f) c.Prop("Bench_Wooden", q.x, q.y, c.R(0f, 360f));
                    else if (roll < 0.65f) c.Prop("Clothesline_Laundry", q.x, q.y, c.Pick(0f, 90f));
                    else c.Prop("@tree", q.x, q.y, 0f);
                }
        c.Grove("@bush", -H, -H, H, H, 26, 3f);
    }
}
