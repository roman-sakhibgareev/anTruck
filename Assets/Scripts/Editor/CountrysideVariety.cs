using UnityEngine;

// Map variety props (Blender batch of 2026-10-08: animals, water, wild nature, village life,
// memorials, industry, military / camp, junk). Called from PropScatter and PropVillage; everything
// is baked into the chunk meshes like the other props. Design notes: Docs/Design/MAP_VARIETY_PROPS.md
public static partial class CountrysideBuilder
{
    // Ground height difference over a circle of radius r: ponds, silos and tents want flat ground.
    static bool FlatEnough(float x, float z, float r, float maxDiff)
    {
        float lo = float.MaxValue, hi = float.MinValue;
        for (int i = 0; i < 8; i++)
        {
            float a = i * Mathf.PI * 0.25f;
            float g = Ground(x + Mathf.Cos(a) * r, z + Mathf.Sin(a) * r);
            lo = Mathf.Min(lo, g); hi = Mathf.Max(hi, g);
        }
        return hi - lo <= maxDiff;
    }

    // Free spot in the wild: not on a field / road / village flat and clear of the roads and base.
    static bool WildSpot(Layout lay, float x, float z, float r = 0f)
    {
        if (lay.Occupied(x, z) || Blocked(x, z, r)) return false;
        return r <= 0f || !lay.Occupied(x + r, z) && !lay.Occupied(x - r, z) && !lay.Occupied(x, z + r) && !lay.Occupied(x, z - r);
    }

    // Yaw that lays the long horizontal axis of the prop along dir.
    static float LongAxisYaw(string name, Vector2 dir)
    {
        var p = Prop(name);
        bool zLong = p == null || p.size.z >= p.size.x;
        return zLong ? YawOf(dir) : Mathf.Atan2(-dir.y, dir.x) * Mathf.Rad2Deg;
    }

    // Tiles (stream, dirt path) laid end to end along dir. Stops at anything blocked.
    static int PlaceStrip(string name, Vector2 start, Vector2 dir, int count, float scale = 1f)
    {
        var p = Prop(name);
        if (p == null) return 0;
        float len = Mathf.Max(p.size.x, p.size.z) * scale;
        float yaw = LongAxisYaw(name, dir);
        int placed = 0;
        for (int i = 0; i < count; i++)
        {
            Vector2 c = start + dir * (len * (i + 0.5f));
            if (Blocked(c.x, c.y)) break;
            Place(name, c.x, c.y, yaw, scale);
            placed++;
        }
        return placed;
    }

    static Vector2 RandomDir()
    {
        float a = R(0f, Mathf.PI * 2f);
        return new Vector2(Mathf.Cos(a), Mathf.Sin(a));
    }

    // ---------- Map-wide scatter ----------

    static void PropVarietyScatter(Layout lay)
    {
        if (Prop("Pond_Small") == null) return;
        float half = lay.mapSize * 0.5f;
        float Rx() => R(-half + 80f, half - 80f);

        // Ponds with reeds and a rowboat or dock now and then. Visual only (no collider).
        int ponds = 0;
        for (int i = 0; i < N(400) && ponds < N(22); i++)
        {
            float x = Rx(), z = Rx();
            bool large = R() < 0.3f;
            float rad = large ? 11f : 6f;
            if (!WildSpot(lay, x, z, rad) || !FlatEnough(x, z, rad * 0.8f, 1.2f)) continue;
            ponds++;
            Place(large ? "Pond_Large" : "Pond_Small", x, z, R(0f, 360f));
            int reeds = rng.Next(3, 7);
            for (int k = 0; k < reeds; k++)
            {
                float a = R(0f, Mathf.PI * 2f), d = rad * R(0.85f, 1.15f);
                Place("Reeds_Clump", x + Mathf.Cos(a) * d, z + Mathf.Sin(a) * d, R(0f, 360f), R(0.8f, 1.3f));
            }
            float r = R();
            float ba = R(0f, Mathf.PI * 2f);
            if (r < 0.25f) Place("Rowboat_Wooden", x + Mathf.Cos(ba) * rad * 0.95f, z + Mathf.Sin(ba) * rad * 0.95f, R(0f, 360f), 1f, true, 0f, 0.8f);
            else if (r < 0.4f) Place("Dock_Wooden", x + Mathf.Cos(ba) * rad * 0.8f, z + Mathf.Sin(ba) * rad * 0.8f, ba * Mathf.Rad2Deg);
            if (R() < 0.5f)
            {
                float tx = x + Mathf.Cos(ba + 2.5f) * rad * 1.3f, tz = z + Mathf.Sin(ba + 2.5f) * rad * 1.3f, ts = R(0.9f, 1.2f);
                Place(Pick("Tree_Willow", "Tree_Willow", "Tree_Birch_A"), tx, tz, R(0f, 360f), ts, false, -0.1f);
                SolidPost(tx, tz, 0.4f * ts, 5f);
            }
        }

        // Streams: 3-6 tiles in a (mostly) straight line, a footbridge across the middle.
        int streams = 0;
        for (int i = 0; i < N(200) && streams < N(8); i++)
        {
            float x = Rx(), z = Rx();
            Vector2 dir = RandomDir();
            if (!WildSpot(lay, x, z, 5f)) continue;
            int n = rng.Next(3, 7);
            int placed = PlaceStrip("Stream_Straight", new Vector2(x, z), dir, n);
            if (placed < 2) continue;
            streams++;
            Vector2 mid = new Vector2(x, z) + dir * (10f * (placed * 0.5f));
            Vector2 perp = new Vector2(-dir.y, dir.x);
            if (R() < 0.6f) Place("Footbridge_Plank", mid.x, mid.y, LongAxisYaw("Footbridge_Plank", perp));
            else Place("Stepping_Stones", mid.x, mid.y, LongAxisYaw("Stepping_Stones", perp));
            // Ferns and reeds along the banks.
            for (int k = 0; k < placed * 2; k++)
            {
                Vector2 p = new Vector2(x, z) + dir * R(0f, placed * 10f) + perp * (R() < 0.5f ? -1f : 1f) * R(4.5f, 7f);
                if (!Blocked(p.x, p.y)) Place(Pick("Fern_Clump", "Reeds_Clump", "Fern_Clump"), p.x, p.y, R(0f, 360f), R(0.9f, 1.4f));
            }
        }

        // Wild undergrowth: mushrooms, ferns, flowers, leaf litter, mossy boulders, maples.
        for (int i = 0; i < N(520); i++)
        {
            float x = Rx(), z = Rx();
            if (!WildSpot(lay, x, z)) continue;
            float r = R();
            if (r < 0.22f) Place("Fern_Clump", x, z, R(0f, 360f), R(0.9f, 1.6f));
            else if (r < 0.42f) Place("Meadow_Flowers_Patch", x, z, R(0f, 360f), R(0.9f, 1.8f));
            else if (r < 0.58f) Place("Mushrooms_Cluster", x, z, R(0f, 360f), R(0.9f, 1.5f));
            else if (r < 0.74f) Place("Leaf_Litter_Patch", x, z, R(0f, 360f), R(0.9f, 1.6f));
            else if (r < 0.84f) Place("Puddles_Set", x, z, R(0f, 360f), R(0.8f, 1.4f));
            else if (r < 0.93f) Place("Rock_Mossy_Large", x, z, R(0f, 360f), R(0.8f, 1.4f), true, -0.1f, 0.75f);
            else
            {
                float s = R(0.9f, 1.3f);
                Place("Tree_Maple_Autumn", x, z, R(0f, 360f), s, false, -0.1f);
                Prism(ChunkAt(x, z).solid, new Vector3(x, Ground(x, z) - 0.2f, z), 0.45f * s, 5f, 4);
            }
        }

        // Grazing animals out on the pastures (anywhere unoccupied, tied to the same spots as flowers).
        for (int i = 0; i < N(120); i++)
        {
            float x = Rx(), z = Rx();
            if (!WildSpot(lay, x, z, 3f)) continue;
            VarietyAnimals(x, z, 1f);
        }
        // Crows over the fields.
        foreach (var f in lay.fields)
            if (SpawnAnimals && R() < 0.35f)
            {
                Quaternion q = Quaternion.Euler(0f, f.yaw, 0f);
                Vector3 w = q * new Vector3(R(-f.half.x, f.half.x) * 0.7f, 0f, R(-f.half.y, f.half.y) * 0.7f);
                if (!Blocked(f.center.x + w.x, f.center.y + w.z)) Place("Crows_Flock", f.center.x + w.x, f.center.y + w.z, R(0f, 360f));
            }
        // A combine rusting at the edge of some fields.
        foreach (var f in lay.fields)
            if (f.kind == 1 && R() < 0.2f)
            {
                Quaternion q = Quaternion.Euler(0f, f.yaw, 0f);
                Vector3 w = q * new Vector3(f.half.x * 0.5f, 0f, f.half.y + 6f);
                if (!Blocked(f.center.x + w.x, f.center.y + w.z, 4f))
                    Place("Combine_Harvester_Rusty", f.center.x + w.x, f.center.y + w.z, f.yaw + R(-20f, 20f), 1f, true, 0f, 0.9f);
            }

        // Military sites: sandbag nests, barriers, wire, tents, camps, the odd tank wreck.
        int military = 0;
        for (int i = 0; i < N(300) && military < N(14); i++)
        {
            float x = Rx(), z = Rx();
            if (!WildSpot(lay, x, z, 12f) || !FlatEnough(x, z, 8f, 2f)) continue;
            military++;
            float yaw = R(0f, 360f);
            Quaternion q = Quaternion.Euler(0f, yaw, 0f);
            Vector2 At(float a, float b) { var o = q * new Vector3(a, 0f, b); return new Vector2(x + o.x, z + o.z); }
            var nest = At(0f, 0f);
            Place("Sandbag_Nest", nest.x, nest.y, yaw, 1f, true, 0f, 0.85f);
            for (int k = 0; k < 2; k++)
            {
                var w = At(k == 0 ? -4.5f : 4.5f, 2f);
                Place("Sandbag_Wall", w.x, w.y, yaw + R(-12f, 12f), 1f, true, 0f, 0.9f);
            }
            for (int k = 0; k < 3; k++)
            {
                var h = At(-5f + k * 5f, 8f + R(-1f, 1f));
                Place("Hedgehog_Antitank", h.x, h.y, R(0f, 360f), 1f, true, 0f, 0.8f);
            }
            var wire = At(R(-3f, 3f), 11f);
            Place("Barbed_Wire_Roll", wire.x, wire.y, yaw + 90f * (R() < 0.5f ? 0 : 1), 1f, true, 0f, 0.8f);
            if (R() < 0.7f)
            {
                var b = At(-8f, -3f);
                Place("Concrete_Barriers", b.x, b.y, yaw + R(-20f, 20f), 1f, true, 0f, 0.9f);
            }
            if (R() < 0.6f)
            {
                var t = At(6f, -6f);
                Place("Tent_Military", t.x, t.y, yaw + R(-30f, 30f), 1f, true, 0f, 0.85f);
                var c = At(2f, -8f);
                Place("Campfire_Logs", c.x, c.y, R(0f, 360f));
                var a1 = At(9f, -2f);
                Place("Ammo_Crates_Stack", a1.x, a1.y, R(0f, 360f), 1f, true, 0f, 0.9f);
                var a2 = At(9.5f, -4.5f);
                Place("Jerrycans_Group", a2.x, a2.y, R(0f, 360f), 1f, true, 0f, 0.85f);
            }
            if (R() < 0.3f)
            {
                var w = At(-12f, 4f);
                Place("Tank_Wreck", w.x, w.y, R(0f, 360f), 1f, true, 0f, 0.9f);
            }
        }

        // Dumps: junk heaps near the roads and at the village edges' wild side.
        int dumps = 0;
        for (int i = 0; i < N(300) && dumps < N(16); i++)
        {
            float x = Rx(), z = Rx();
            if (!WildSpot(lay, x, z, 6f) || !FlatEnough(x, z, 5f, 2f)) continue;
            dumps++;
            Place("Scrap_Heap", x, z, R(0f, 360f), R(0.9f, 1.4f), true, 0f, 0.8f);
            int items = rng.Next(3, 8);
            for (int k = 0; k < items; k++)
            {
                float a = R(0f, Mathf.PI * 2f), d = R(2.5f, 6f);
                float px = x + Mathf.Cos(a) * d, pz = z + Mathf.Sin(a) * d;
                if (Blocked(px, pz)) continue;
                string item = Pick("Fridge_Abandoned", "Washing_Machine_Old", "Sofa_Old", "Bed_Frame_Rusty", "Bathtub_Old", "Gas_Cylinders", "Wheelbarrow_Rusty", "Pipe_Stack", "Cable_Drum");
                Place(item, px, pz, R(0f, 360f), 1f, true, 0f, 0.85f);
            }
        }

        // Landmarks out in the open: radio masts, water towers, silos, substations, billboards.
        int landmarks = 0;
        for (int i = 0; i < N(300) && landmarks < N(20); i++)
        {
            float x = Rx(), z = Rx();
            if (!WildSpot(lay, x, z, 8f) || !FlatEnough(x, z, 6f, 2.5f)) continue;
            landmarks++;
            float r = R();
            string name = r < 0.18f ? "Radio_Mast" : r < 0.38f ? "Water_Tower" : r < 0.55f ? "Silo_Concrete" : r < 0.7f ? "Transformer_Substation" : r < 0.82f ? "Fuel_Tank_Horizontal" : r < 0.9f ? "Monument_Obelisk_Star" : "Graveyard_Crosses";
            var pd = Prop(name);
            Place(name, x, z, R(0f, 360f), 1f, pd != null && pd.size.y > 1.5f, 0f, 0.7f);
        }

        // Billboards along the main roads.
        foreach (var road in lay.roads)
        {
            if (!road.main) continue;
            float next = R(150f, 350f);
            for (int i = 0; i + 1 < road.points.Count; i++)
            {
                Vector2 a = road.points[i], b = road.points[i + 1];
                float len = Vector2.Distance(a, b);
                Vector2 dir = (b - a) / Mathf.Max(len, 0.01f), nrm = new Vector2(dir.y, -dir.x);
                for (float t = next; t < len; t = next)
                {
                    next += R(350f, 700f);
                    int sd = R() < 0.5f ? -1 : 1;
                    Vector2 p = a + dir * t + nrm * (sd * (road.halfWidth + 5f));
                    if (!Blocked(p.x, p.y)) Place("Billboard_Rusty", p.x, p.y, YawOf(-nrm * sd) + R(-8f, 8f), 1f, true, 0f, 0.6f);
                }
                next -= len;
            }
        }
    }

    // Off-road tracks: puddles and weeds along them, and a small site where every wild trail stops.
    static void PropTracks(Layout lay)
    {
        foreach (var road in lay.roads)
        {
            if (!road.track) continue;
            float next = R(30f, 80f);
            for (int i = 0; i + 1 < road.points.Count; i++)
            {
                Vector2 a = road.points[i], b = road.points[i + 1];
                float len = Vector2.Distance(a, b);
                Vector2 dir = (b - a) / Mathf.Max(len, 0.01f), nrm = new Vector2(dir.y, -dir.x);
                for (float t = next; t < len; t = next)
                {
                    next += R(60f, 140f);
                    Vector2 p = a + dir * t + nrm * R(-0.8f, 0.8f);
                    float r = R();
                    if (r < 0.5f) Place("Puddles_Set", p.x, p.y, R(0f, 360f), R(0.7f, 1.1f));
                    else if (r < 0.8f) { p += nrm * (road.halfWidth + 1.5f) * (R() < 0.5f ? 1f : -1f); if (!Blocked(p.x, p.y)) Place(Pick("Weeds_Burdock", "Grass_Tuft", "Fern_Clump"), p.x, p.y, R(0f, 360f), R(0.9f, 1.4f)); }
                }
                next -= len;
            }
        }
        foreach (var end in lay.trackEnds)
        {
            if (Blocked(end.x, end.y, 3f)) continue;
            Quaternion q = Quaternion.Euler(0f, R(0f, 360f), 0f);
            Vector2 At(float a, float b) { var o = q * new Vector3(a, 0f, b); return new Vector2(end.x + o.x, end.y + o.z); }
            float r = R();
            if (r < 0.25f)
            {
                // Hunters' camp.
                var t = At(0f, 3f); var c = At(0f, -1f);
                Place("Tent_Military", t.x, t.y, R(0f, 360f), 1f, true, 0f, 0.85f);
                Place("Campfire_Logs", c.x, c.y, R(0f, 360f), 1f, true, 0f, 0.7f);
                var s1 = At(2.5f, -1.5f); var s2 = At(-2.5f, -1.5f);
                Place("Stump", s1.x, s1.y, R(0f, 360f)); Place("Stump", s2.x, s2.y, R(0f, 360f));
                SolidPost(s1.x, s1.y, 0.35f, 0.6f); SolidPost(s2.x, s2.y, 0.35f, 0.6f);
            }
            else if (r < 0.5f)
            {
                // Logging site.
                var l = At(0f, 0f);
                Place("Log_Pile_Fallen", l.x, l.y, R(0f, 360f), 1.2f, true, 0f, 0.8f);
                for (int k = 0; k < 3; k++) { var s = At(R(-6f, 6f), R(-6f, 6f)); Place("Stump", s.x, s.y, R(0f, 360f)); SolidPost(s.x, s.y, 0.35f, 0.6f); }
                var tr = At(7f, 2f);
                Place(Pick("Tractor_Old", "Trailer_Farm", "Cart_Horse_Wooden"), tr.x, tr.y, R(0f, 360f), 1f, true, 0f, 0.9f);
            }
            else if (r < 0.7f)
            {
                // Hay for the winter, never collected.
                Haystack(end.x, end.y);
                var h2 = At(7f, 3f);
                if (!Blocked(h2.x, h2.y, 2f)) Haystack(h2.x, h2.y);
                if (R() < 0.5f) VarietyAnimals(At(-8f, -4f).x, At(-8f, -4f).y, 0.7f);
            }
            else if (r < 0.88f)
            {
                // Abandoned vehicle with its junk.
                Place(Pick("Car_Wreck_Rusty", "Car_VAZ2101_Rusty", "Van_UAZ452_Wreck", "Car_ZAZ965_Rusty"), end.x, end.y, R(0f, 360f), 1f, true, 0f, 0.95f);
                var b1 = At(4f, 1f);
                Place(Pick("Tires_Stack", "Barrels_Rusty", "Crates_Stack"), b1.x, b1.y, R(0f, 360f), 1f, true, 0f, 0.85f);
            }
            else
            {
                // Shrine of the road: a lone cross among birches.
                Place("Graveyard_Crosses", end.x, end.y, R(0f, 360f), 1f, true, 0f, 0.6f);
                for (int k = 0; k < 3; k++) { var tp = At(R(-9f, 9f), R(-9f, 9f)); if (!Blocked(tp.x, tp.y)) Tree(tp.x, tp.y, TreeKind.Birch); }
            }
        }
    }

    // The static animal props (cows, horses, sheep, goats, geese, hens, dogs, crows) are switched off:
    // they only stood around. Set to true and rebuild the scene to bring them back.
    const bool SpawnAnimals = false;

    // A small herd / flock of animals around (x, z).
    static void VarietyAnimals(float x, float z, float spread)
    {
        if (!SpawnAnimals) return;
        float r = R();
        string kind = r < 0.2f ? "Cow" : r < 0.34f ? "Horse_Bay" : r < 0.52f ? "Sheep_Flock" : r < 0.64f ? "Goat_Pair" : r < 0.76f ? "Geese_Group" : r < 0.88f ? "Hens_Group" : "Dog_Stray";
        if (kind == "Cow")
        {
            int n = rng.Next(1, 4);
            for (int k = 0; k < n; k++)
            {
                float px = x + R(-4f, 4f) * spread, pz = z + R(-4f, 4f) * spread;
                if (!Blocked(px, pz)) Place(R() < 0.55f ? "Cow_Brown" : "Cow_Spotted", px, pz, R(0f, 360f));
            }
            return;
        }
        if (!Blocked(x, z)) Place(kind, x, z, R(0f, 360f));
        if (kind == "Sheep_Flock" && R() < 0.5f && !Blocked(x + 6f, z + 2f)) Place("Sheep_Flock", x + 6f, z + 2f, R(0f, 360f));
    }

    // ---------- Villages ----------

    // Everyday village spots, memorials and farm industry on top of the base set from PropVillage.
    static void PropVarietyVillage(Village v, int index, Vector2 dir, Vector2 normal, float half)
    {
        if (Prop("Pump_Kolonka") == null) return;
        // Square in the middle: pump or monument, kiosk, phone booth, market stall.
        Vector2 sq = v.center + normal * 5.4f * (index % 2 == 0 ? 1 : -1);
        if (index % 4 == 0 && !Blocked(sq.x, sq.y)) Place(index % 8 == 0 ? "Monument_Obelisk_Star" : "Monument_Soldier", sq.x, sq.y, YawOf(normal), 1f, true, 0f, 0.7f);
        else if (!Blocked(sq.x, sq.y)) Place("Pump_Kolonka", sq.x, sq.y, R(0f, 360f), 1f, true, 0f, 0.7f);
        string[] spots = { "Kiosk_Soviet", "Phone_Booth", "Market_Stall", "Bicycle_Rusty", "Rain_Barrel", "Swing_Set", "Sandbox_Slide", "Compost_Heap" };
        for (int k = 0; k < 3; k++)
        {
            Vector2 p = v.center + dir * R(-half, half) + normal * (R() < 0.5f ? -1f : 1f) * R(5.6f, 6.4f);
            string name = spots[rng.Next(spots.Length)];
            var pd = Prop(name);
            if (pd != null && !Blocked(p.x, p.y, 1f)) Place(name, p.x, p.y, YawOf(normal) + R(-25f, 25f), 1f, pd.size.y > 1.2f, 0f, 0.8f);
        }
        // Behind the houses: laundry, greenhouse, banya, compost, animals in the yard.
        for (int k = 0; k < 4; k++)
        {
            int sd = k % 2 == 0 ? 1 : -1;
            Vector2 p = v.center + dir * R(-half, half) + normal * (sd * R(14f, 20f));
            string name = Pick("Clothesline_Laundry", "Greenhouse_Film", "Banya_Bathhouse", "Compost_Heap", "Rain_Barrel", "Bicycle_Rusty");
            var pd = Prop(name);
            if (pd == null || Blocked(p.x, p.y, 1f)) continue;
            Place(name, p.x, p.y, YawOf(dir) + (R() < 0.5f ? 0f : 90f), 1f, pd.size.y > 1.5f, 0f, 0.8f);
        }
        for (int k = 0; k < 3; k++)
        {
            Vector2 p = v.center + dir * R(-half - 10f, half + 10f) + normal * (R() < 0.5f ? -1f : 1f) * R(12f, 22f);
            if (!Blocked(p.x, p.y, 1f)) VarietyAnimals(p.x, p.y, 0.5f);
        }
        // A dirt path leaving the village, and some wildflowers along it.
        if (index % 2 == 1)
        {
            Vector2 start = v.center + dir * (half + 18f) - normal * 3f;
            PlaceStrip("Path_Dirt_Straight", start, dir, rng.Next(3, 7));
        }
        // Graveyard on the hill behind some villages.
        if (index % 5 == 2)
        {
            Vector2 p = v.center + normal * (R() < 0.5f ? -1f : 1f) * R(34f, 44f) + dir * R(-10f, 10f);
            if (!Blocked(p.x, p.y, 3f)) Place("Graveyard_Crosses", p.x, p.y, YawOf(dir), 1f, true, 0f, 0.6f);
        }
        // Collective farm industry: water tower, silo, substation, fuel tank.
        if (index % 3 == 1)
        {
            int sd = index % 2 == 0 ? 1 : -1;
            Vector2 farm = v.center + normal * (sd * R(62f, 78f)) + dir * R(-20f, 20f);
            string[] big = { "Water_Tower", "Silo_Concrete", "Transformer_Substation", "Fuel_Tank_Horizontal" };
            for (int k = 0; k < 2; k++)
            {
                Vector2 p = farm + dir * (28f + k * 12f) + normal * R(-6f, 6f);
                string name = big[rng.Next(big.Length)];
                if (!Blocked(p.x, p.y, 3f)) Place(name, p.x, p.y, R(0f, 360f), 1f, true, 0f, 0.7f);
            }
            Vector2 c = farm - dir * 20f;
            if (!Blocked(c.x, c.y, 4f)) Place("Combine_Harvester_Rusty", c.x, c.y, YawOf(dir) + R(-20f, 20f), 1f, true, 0f, 0.9f);
        }
        // Billboard at the village entrance on the main road side.
        if (index % 3 == 0)
        {
            Vector2 p = v.center + dir * (half + 24f) + normal * 7f;
            if (!Blocked(p.x, p.y, 2f)) Place("Billboard_Rusty", p.x, p.y, YawOf(-normal), 1f, true, 0f, 0.6f);
        }
        // A junk pile at the back of some villages.
        if (index % 4 == 3)
        {
            Vector2 p = v.center + normal * (R() < 0.5f ? -1f : 1f) * R(26f, 34f) + dir * R(-half, half);
            if (!Blocked(p.x, p.y, 3f))
            {
                Place("Scrap_Heap", p.x, p.y, R(0f, 360f), 1f, true, 0f, 0.8f);
                Vector2 q = p + new Vector2(3.5f, 1f);
                if (!Blocked(q.x, q.y)) Place(Pick("Fridge_Abandoned", "Washing_Machine_Old", "Sofa_Old", "Bathtub_Old"), q.x, q.y, R(0f, 360f), 1f, true, 0f, 0.85f);
            }
        }
    }
}
