using UnityEngine;

// Placeholder models of the POI gameplay (TOWNS.md, Blender requests in Docs/Blender/REQUESTS.md): primitives
// with the shared PS1 materials. Every piece is built in code so no asset is needed until the Blender kit arrives.
public static class TownProps
{
    static Material M(string name, Color c, float smooth = 0.1f) => PoiMaterials.Get(name, c, smooth);

    static GameObject Prim(PrimitiveType type, Transform parent, Vector3 localPos, Vector3 scale, Material mat, bool keepCollider = false, string name = null)
    {
        var go = Ps1Style.Primitive(type);
        if (name != null) go.name = name;
        if (!keepCollider) Object.Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = mat;
        return go;
    }

    // Ant dirt mound against a wall (infested POI).
    public static void Mound(Transform parent, Vector3 world, float size, System.Random rng)
    {
        var root = new GameObject("Mound").transform;
        root.SetParent(parent, false);
        root.position = world;
        root.rotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);
        if (KitModel.Spawn(rng.Next(2) == 0 ? "TWN_Mound_A" : "TWN_Mound_B", root, Vector3.zero, Quaternion.identity, size * 0.7f) != null) return;
        var dirt = M("Mat_Town_Dirt", new Color(0.30f, 0.21f, 0.13f));
        var resin = M("Mat_Town_Resin", new Color(0.16f, 0.11f, 0.07f), 0.5f);
        Prim(PrimitiveType.Sphere, root, new Vector3(0f, 0f, 0f), new Vector3(size * 1.4f, size * 0.7f, size), dirt);
        Prim(PrimitiveType.Sphere, root, new Vector3(size * 0.35f, size * 0.12f, size * 0.1f), new Vector3(size * 0.7f, size * 0.5f, size * 0.6f), dirt);
        // tunnel mouth
        Prim(PrimitiveType.Cylinder, root, new Vector3(0f, size * 0.22f, size * 0.42f), new Vector3(size * 0.45f, 0.05f, size * 0.45f), resin)
            .transform.localRotation = Quaternion.Euler(70f, 0f, 0f);
    }

    // Fuel pump with a small tank (one collider on the scenery layer so shots and the truck hit it).
    public static GameObject Pump(Transform parent, Vector3 world, float yaw)
    {
        var root = new GameObject("FuelPump");
        root.layer = MapLayers.Scenery;
        root.transform.SetParent(parent, false);
        root.transform.SetPositionAndRotation(world, Quaternion.Euler(0f, yaw, 0f));
        bool kit = KitModel.Spawn("TWN_Pump", root.transform, Vector3.zero, Quaternion.identity) != null;
        var red = M("Mat_Town_PumpRed", new Color(0.62f, 0.12f, 0.08f));
        var white = M("Mat_Town_PumpWhite", new Color(0.85f, 0.83f, 0.76f));
        var tank = M("Mat_Town_Tank", new Color(0.40f, 0.44f, 0.36f));
        var dark = M("Mat_Poi_Dark_Metal", new Color(0.20f, 0.19f, 0.18f), 0.2f);
        if (!kit)
        {
        Prim(PrimitiveType.Cube, root.transform, new Vector3(0f, 0.15f, 0f), new Vector3(3.2f, 0.3f, 1.6f), dark);
        Prim(PrimitiveType.Cube, root.transform, new Vector3(-0.7f, 1.2f, 0f), new Vector3(0.8f, 1.9f, 0.6f), red);
        Prim(PrimitiveType.Cube, root.transform, new Vector3(-0.7f, 2.0f, 0.31f), new Vector3(0.6f, 0.35f, 0.02f), white);
        var t = Prim(PrimitiveType.Cylinder, root.transform, new Vector3(0.8f, 1.0f, 0f), new Vector3(1.1f, 0.9f, 1.1f), tank);
        Prim(PrimitiveType.Cylinder, root.transform, new Vector3(0.8f, 1.95f, 0f), new Vector3(0.3f, 0.08f, 0.3f), dark);
        }
        var box = root.AddComponent<BoxCollider>();
        box.center = new Vector3(0f, 1.1f, 0f);
        box.size = new Vector3(3.2f, 2.2f, 1.6f);
        return root;
    }

    public static GameObject RecorderWreck(Transform parent, Vector3 world)
    {
        var root = new GameObject("RecorderWreck");
        root.transform.SetParent(parent, false);
        root.transform.position = world;
        root.transform.rotation = Quaternion.Euler(0f, 27f, 0f);
        var metal = M("Mat_Poi_Dark_Metal", new Color(0.2f, 0.19f, 0.18f), 0.2f);
        Prim(PrimitiveType.Cube, root.transform, new Vector3(0f, 0.45f, 0f), new Vector3(2.1f, 0.8f, 4.4f), metal);
        Prim(PrimitiveType.Cube, root.transform, new Vector3(0f, 1.12f, -0.45f), new Vector3(1.7f, 0.8f, 2f), metal)
            .transform.localRotation = Quaternion.Euler(0f, 0f, 12f);
        foreach (float x in new[] { -0.95f, 0.95f })
            foreach (float z in new[] { -1.4f, 1.4f })
                Prim(PrimitiveType.Cylinder, root.transform, new Vector3(x, 0.32f, z), new Vector3(0.7f, 0.2f, 0.7f), metal)
                    .transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
        return root;
    }

    public static GameObject PumpWreck(Transform parent, Vector3 world, float yaw)
    {
        var root = new GameObject("FuelPumpWreck");
        root.transform.SetParent(parent, false);
        root.transform.SetPositionAndRotation(world, Quaternion.Euler(0f, yaw, 0f));
        if (KitModel.Spawn("TWN_PumpWreck", root.transform, Vector3.zero, Quaternion.identity) != null) return root;
        var burnt = M("Mat_Town_Burnt", new Color(0.10f, 0.09f, 0.08f));
        Prim(PrimitiveType.Cube, root.transform, new Vector3(0f, 0.15f, 0f), new Vector3(3.2f, 0.3f, 1.6f), burnt);
        Prim(PrimitiveType.Cube, root.transform, new Vector3(-0.8f, 0.45f, 0.2f), new Vector3(0.8f, 0.6f, 0.6f), burnt).transform.localRotation = Quaternion.Euler(0f, 20f, 70f);
        Prim(PrimitiveType.Cylinder, root.transform, new Vector3(0.9f, 0.5f, 0f), new Vector3(1.1f, 0.5f, 1.1f), burnt).transform.localRotation = Quaternion.Euler(80f, 0f, 0f);
        return root;
    }

    // Both chests retain neutral hardware beside the rarity-painted panels.
    public static GameObject Crate(Transform parent, Vector3 world, float yaw, bool truckUpgrade, CardTier tier)
    {
        var root = new GameObject(truckUpgrade ? "TruckBlueprintChest" : "WeaponBlueprintChest");
        root.transform.SetParent(parent, false);
        root.transform.SetPositionAndRotation(world, Quaternion.Euler(0f, yaw, 0f));

        Color color = Cards.TierColor(tier);
        var paint = M($"Mat_Town_Blueprint_{tier}", color * new Color(0.66f, 0.66f, 0.66f));
        string kitName = truckUpgrade ? "TWN_UpgradeChest" : "TWN_Crate";
        string panel = truckUpgrade ? "Mat_K_UpgradePaint" : "Mat_K_Olive";
        var kit = KitModel.Spawn(kitName, root.transform, Vector3.zero, Quaternion.identity);
        if (kit != null)
        {
            foreach (var renderer in kit.GetComponentsInChildren<Renderer>())
            {
                var mats = renderer.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                    if (mats[i] != null && mats[i].name.StartsWith(panel, System.StringComparison.Ordinal)) mats[i] = paint;
                renderer.sharedMaterials = mats;
            }
        }
        else
        {
            var metal = M("Mat_Poi_Dark_Metal", new Color(0.20f, 0.19f, 0.18f), 0.2f);
            var size = truckUpgrade ? new Vector3(1.5f, 0.82f, 1.15f) : new Vector3(2.6f, 0.65f, 0.85f);
            Prim(PrimitiveType.Cube, root.transform, Vector3.up * (size.y * 0.5f), size, paint);
            Prim(PrimitiveType.Cube, root.transform, Vector3.up * size.y, new Vector3(size.x + 0.08f, 0.16f, size.z + 0.08f), metal);
            if (truckUpgrade)
                Prim(PrimitiveType.Cube, root.transform, Vector3.up * 1.0f, new Vector3(0.49f, 0.1f, 0.15f), metal);
        }
        var glow = new GameObject("Glow").AddComponent<Light>();
        glow.transform.SetParent(root.transform, false);
        glow.transform.localPosition = new Vector3(0f, 2.2f, 0f);
        glow.type = LightType.Point;
        glow.color = color;
        glow.range = 7f;
        glow.intensity = 1.5f;
        CacheSmoke.Attach(root.transform, new Vector3(0f, 1.4f, 0f), 2f);
        return root;
    }

    // Survivors on a roof: a launcher, seated figures, persistent roof light and repeated signal rockets
    // (SignalFlareFx), hangs red in the sky and slowly sinks. Returns the root (destroy it to end the signal).
    public static GameObject Flare(Transform parent, Vector3 roof, float halfW, float halfD, int count, Vector3 edgeDir, float edgeDist, bool roadside = false)
    {
        var root = new GameObject("SurvivorFlare");
        root.transform.SetParent(parent, false);
        root.transform.position = roof;
        if (KitModel.Spawn("TWN_Flare", root.transform, new Vector3(0.9f, 0f, 0.9f), Quaternion.identity) == null)
        Prim(PrimitiveType.Cylinder, root.transform, new Vector3(0.9f, 0.4f, 0.9f), new Vector3(0.12f, 0.4f, 0.12f), M("Mat_Poi_Dark_Metal", new Color(0.2f, 0.19f, 0.18f), 0.2f), false, "Launcher");
        float rx = Mathf.Clamp(halfW * 0.5f, 0.8f, 3f), rz = Mathf.Clamp(halfD * 0.5f, 0.8f, 3f);
        Vector3[] spots = { new Vector3(-rx, 0f, -rz * 0.3f), new Vector3(rx * 0.1f, 0f, rz), new Vector3(-rx * 0.2f, 0f, -rz), new Vector3(rx * 0.7f, 0f, -rz * 0.5f), new Vector3(rx * 0.8f, 0f, rz * 0.6f) };
        count = Mathf.Clamp(count, 1, spots.Length);
        for (int i = 0; i < count; i++)
            Survivor(root.transform, spots[i], 40f * i + 15f, i);
        root.AddComponent<SignalFlareFx>().Init(M("Mat_Town_Flare", new Color(1f, 0.25f, 0.15f), 0.9f));
        if (!roadside) root.AddComponent<SurvivorRescueFx>().Setup(edgeDir, edgeDist);
        // Keep the rescue roof lit for the full event, between sky flares.
        var beacon = new GameObject("RescueRoofLight").AddComponent<Light>();
        beacon.transform.SetParent(root.transform, false);
        beacon.transform.localPosition = Vector3.up * 3f;
        beacon.type = LightType.Point;
        beacon.color = new Color(1f, 0.16f, 0.06f);
        beacon.range = 40f;
        beacon.intensity = 4f;
        beacon.shadows = LightShadows.None;
        return root;
    }

    // Instantiates the Blender figure (pose "Sit" or "Rope") under root, recoloured with the game materials. False = no model file.
    public static bool AttachModel(Transform root, int variant, string pose, Material coat, Material skin)
    {
        var model = Resources.Load<GameObject>("Survivors/Survivor_" + "ABCD"[variant & 3] + "_" + pose);
        if (model == null) return false;
        var fig = Object.Instantiate(model, root, false);
        fig.name = "Model_" + pose;
        var mdark = M("Mat_Survivor_Dark", new Color(0.14f, 0.13f, 0.12f), 0.1f);
        var mhair = M("Mat_Survivor_Hair", new Color(0.2f, 0.14f, 0.1f), 0.1f);
        foreach (var r in fig.GetComponentsInChildren<Renderer>())
        {
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                string n = mats[i] != null ? mats[i].name : "";
                mats[i] = n.Contains("Coat") ? coat : n.Contains("Skin") ? skin : n.Contains("Hair") ? mhair : mdark;
            }
            r.sharedMaterials = mats;
            foreach (var m in mats) if (m != null && m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f);   // the figures are open shells: draw both sides
        }
        return true;
    }

    // A seated survivor (placeholder primitives): body + head + arms, sitting on a truck roof. Local frame: feet at 0.
    public static GameObject Survivor(Transform parent, Vector3 localPos, float yaw, int variant)
    {
        var root = new GameObject("Survivor");
        root.transform.SetParent(parent, false);
        root.transform.localPosition = localPos;
        root.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        Color[] coats = { new Color(0.35f, 0.4f, 0.3f), new Color(0.5f, 0.32f, 0.2f), new Color(0.25f, 0.3f, 0.45f), new Color(0.45f, 0.45f, 0.4f) };
        var coat = M("Mat_Survivor_Coat" + (variant & 3), coats[variant & 3], 0.1f);
        var skin = M("Mat_Survivor_Skin", new Color(0.8f, 0.62f, 0.5f), 0.1f);
        // Blender figure (Assets/Resources/Survivors, REQUESTS row 55); the primitives below are the fallback.
        root.AddComponent<SurvivorTag>().variant = variant;
        if (AttachModel(root.transform, variant, "Sit", coat, skin)) return root;
        Prim(PrimitiveType.Cube, root.transform, new Vector3(0f, 0.15f, 0f), new Vector3(0.45f, 0.25f, 0.5f), coat);        // legs, crossed
        Prim(PrimitiveType.Cube, root.transform, new Vector3(0f, 0.55f, -0.05f), new Vector3(0.42f, 0.5f, 0.28f), coat);    // torso
        Prim(PrimitiveType.Sphere, root.transform, new Vector3(0f, 0.97f, -0.02f), Vector3.one * 0.26f, skin);              // head
        Prim(PrimitiveType.Cube, root.transform, new Vector3(-0.27f, 0.5f, 0.08f), new Vector3(0.1f, 0.12f, 0.4f), coat);   // arms hold the rail
        Prim(PrimitiveType.Cube, root.transform, new Vector3(0.27f, 0.5f, 0.08f), new Vector3(0.1f, 0.12f, 0.4f), coat);
        // Detail pass (item 19): hands, boots, a hat or hood, a backpack. Variants differ by headgear and pack.
        var dark = M("Mat_Survivor_Dark", new Color(0.14f, 0.13f, 0.12f), 0.1f);
        Prim(PrimitiveType.Sphere, root.transform, new Vector3(-0.27f, 0.5f, 0.3f), Vector3.one * 0.11f, skin);               // hands on the rail
        Prim(PrimitiveType.Sphere, root.transform, new Vector3(0.27f, 0.5f, 0.3f), Vector3.one * 0.11f, skin);
        Prim(PrimitiveType.Cube, root.transform, new Vector3(-0.12f, 0.06f, 0.3f), new Vector3(0.15f, 0.12f, 0.24f), dark);    // boots
        Prim(PrimitiveType.Cube, root.transform, new Vector3(0.12f, 0.06f, 0.3f), new Vector3(0.15f, 0.12f, 0.24f), dark);
        Prim(PrimitiveType.Cube, root.transform, new Vector3(0f, 0.5f, -0.28f), new Vector3(0.34f, 0.4f, 0.16f), (variant & 1) == 0 ? dark : coat); // backpack
        Prim(PrimitiveType.Cube, root.transform, new Vector3(0f, 0.34f, 0.08f), new Vector3(0.44f, 0.05f, 0.3f), dark);        // belt
        if ((variant & 2) == 0)
        {
            Prim(PrimitiveType.Cylinder, root.transform, new Vector3(0f, 1.1f, -0.02f), new Vector3(0.3f, 0.025f, 0.3f), dark);    // hat brim
            Prim(PrimitiveType.Cylinder, root.transform, new Vector3(0f, 1.14f, -0.02f), new Vector3(0.22f, 0.05f, 0.22f), dark);   // hat crown
        }
        else
            Prim(PrimitiveType.Sphere, root.transform, new Vector3(0f, 1.02f, -0.04f), new Vector3(0.3f, 0.26f, 0.3f), coat);      // hood
        return root;
    }

    // ---- Outpost compound (placeholder primitives until Blender kit row 42 arrives) ----
    // Local frame: +Z faces the POI, a 24 x 24 m yard. Truck gate (striped barrier) at the back (-Z), an open
    // front (+Z) closed only by tank hedgehogs. Nothing here has a collider, so the truck never snags.

    // Height of the ground under a local point, relative to the root (keeps walls on slopes).
    static float Gy(Transform root, Vector3 local)
    {
        Vector3 w = root.TransformPoint(local);
        return PoiSystem.Height(new Vector2(w.x, w.z)) - root.position.y;
    }

    static GameObject Piece(PrimitiveType type, Transform root, Vector3 local, Vector3 scale, Material mat)
    {
        local.y += Gy(root, new Vector3(local.x, 0f, local.z));
        return Prim(type, root, local, scale, mat);
    }

    // Three courses of sandbags between a and b (local XZ), segments jittered a little.
    static void SandWall(Transform root, Vector2 a, Vector2 b, Material sandA, Material sandB, System.Random rng)
    {
        Vector2 d = b - a;
        float len = d.magnitude;
        int n = Mathf.Max(1, Mathf.CeilToInt(len / 3f));
        float yaw = Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg;
        for (int k = 0; k < n; k++)
        {
            Vector2 c = a + d * ((k + 0.5f) / n);
            float seg = len / n;
            var bag = KitModel.Spawn("TWN_Sandbag", root, new Vector3(c.x, Gy(root, new Vector3(c.x, 0f, c.y)), c.y),
                Quaternion.Euler(0f, yaw + 90f + ((float)rng.NextDouble() - 0.5f) * 4f, 0f), 1f);
            if (bag != null) { var ls = bag.transform.localScale; bag.transform.localScale = new Vector3(seg * 0.5f, ls.y, ls.z); continue; }
            for (int row = 0; row < 3; row++)
            {
                var go = Piece(PrimitiveType.Cube, root, new Vector3(c.x, 0.32f + row * 0.56f, c.y),
                    new Vector3(1.5f - row * 0.2f, 0.58f, seg * 0.97f), (row & 1) == 0 ? sandA : sandB);
                go.transform.localRotation = Quaternion.Euler(0f, yaw + ((float)rng.NextDouble() - 0.5f) * 5f, 0f);
            }
        }
    }

    static void Hedgehog(Transform root, Vector3 pos, Material mat)
    {
        var h = new GameObject("Hedgehog").transform;
        h.SetParent(root, false);
        pos.y += Gy(root, pos);
        h.localPosition = pos;
        Prim(PrimitiveType.Cube, h, new Vector3(0f, 0.85f, 0f), new Vector3(0.18f, 2.2f, 0.18f), mat).transform.localRotation = Quaternion.Euler(40f, 0f, 0f);
        Prim(PrimitiveType.Cube, h, new Vector3(0f, 0.85f, 0f), new Vector3(0.18f, 2.2f, 0.18f), mat).transform.localRotation = Quaternion.Euler(0f, 60f, 40f);
        Prim(PrimitiveType.Cube, h, new Vector3(0f, 0.85f, 0f), new Vector3(0.18f, 2.2f, 0.18f), mat).transform.localRotation = Quaternion.Euler(0f, 120f, -40f);
    }

    static void LampPost(Transform root, Vector3 pos, Material wood, Material bulb)
    {
        if (KitModel.Spawn("TWN_Lamp", root, new Vector3(pos.x, Gy(root, new Vector3(pos.x, 0f, pos.z)), pos.z), Quaternion.identity) != null) return;
        Piece(PrimitiveType.Cube, root, new Vector3(pos.x, 1.9f, pos.z), new Vector3(0.3f, 3.8f, 0.3f), wood);
        Piece(PrimitiveType.Cube, root, new Vector3(pos.x, 3.9f, pos.z), new Vector3(0.7f, 0.12f, 0.7f), wood);
        Piece(PrimitiveType.Sphere, root, new Vector3(pos.x, 3.6f, pos.z), Vector3.one * 0.4f, bulb);
    }

    // Outpost: sandbag-walled yard with a gate and booth, command tent, camo canopy over crates and barrels,
    // tank hedgehogs, a flag and corner lamps.
    public static GameObject Outpost(Transform parent, Vector3 world, float yaw)
    {
        var root = new GameObject("Outpost");
        root.transform.SetParent(parent, false);
        root.transform.SetPositionAndRotation(world, Quaternion.Euler(0f, yaw, 0f));
        var t = root.transform;
        var rng = new System.Random(7);
        var sandA = M("Mat_Town_Sandbag", new Color(0.55f, 0.50f, 0.36f));
        var sandB = M("Mat_Town_Sandbag2", new Color(0.48f, 0.43f, 0.30f));
        var dark = M("Mat_Poi_Dark_Metal", new Color(0.20f, 0.19f, 0.18f), 0.2f);
        var red = M("Mat_Town_PumpRed", new Color(0.62f, 0.12f, 0.08f));
        var white = M("Mat_Town_PumpWhite", new Color(0.85f, 0.83f, 0.76f));
        var wood = M("Mat_Town_Logs", new Color(0.36f, 0.26f, 0.17f));
        var olive = M("Mat_Town_Olive", new Color(0.30f, 0.34f, 0.20f));
        var canvas = M("Mat_Town_Canvas", new Color(0.34f, 0.38f, 0.24f));
        var net = M("Mat_Town_CamoNet", new Color(0.22f, 0.28f, 0.16f));
        var yellow = M("Mat_Town_Star", new Color(0.9f, 0.75f, 0.15f));
        var bulb = M("Mat_Town_LampBulb", new Color(1f, 0.85f, 0.55f), 0.9f);
        var blue = M("Mat_Town_BarrelBlue", new Color(0.18f, 0.28f, 0.42f));

        // Perimeter: back wall with a 7 m gate, side walls, front wall with a 9 m opening.
        const float H = 12f;
        SandWall(t, new Vector2(-H, -H), new Vector2(-3.5f, -H), sandA, sandB, rng);
        SandWall(t, new Vector2(3.5f, -H), new Vector2(H, -H), sandA, sandB, rng);
        SandWall(t, new Vector2(-H, H), new Vector2(-4.5f, H), sandA, sandB, rng);
        SandWall(t, new Vector2(4.5f, H), new Vector2(H, H), sandA, sandB, rng);
        SandWall(t, new Vector2(-H, -H), new Vector2(-H, H), sandA, sandB, rng);
        SandWall(t, new Vector2(H, -H), new Vector2(H, H), sandA, sandB, rng);

        // Gate: two posts, a raised red/white barrier, a sign and the guard booth.
        Piece(PrimitiveType.Cube, t, new Vector3(-3.5f, 0.9f, -H), new Vector3(0.45f, 1.8f, 0.45f), dark);
        Piece(PrimitiveType.Cube, t, new Vector3(3.5f, 0.9f, -H), new Vector3(0.45f, 1.8f, 0.45f), dark);
        var pivot = new GameObject("Barrier").transform;
        pivot.SetParent(t, false);
        pivot.localPosition = new Vector3(-3.5f, 1.4f + Gy(t, new Vector3(-3.5f, 0f, -H)), -H);
        pivot.localRotation = Quaternion.Euler(0f, 0f, 38f);
        for (int k = 0; k < 7; k++)
            Prim(PrimitiveType.Cube, pivot, new Vector3(0.5f + k, 0f, 0f), new Vector3(1f, 0.2f, 0.2f), (k & 1) == 0 ? red : white);
        Piece(PrimitiveType.Cube, t, new Vector3(5.5f, 1.2f, -H - 1.2f), new Vector3(0.18f, 2.4f, 0.18f), wood);
        Piece(PrimitiveType.Cube, t, new Vector3(5.5f, 2.2f, -H - 1.3f), new Vector3(2.6f, 1f, 0.1f), red);
        Piece(PrimitiveType.Cube, t, new Vector3(5.5f, 2.2f, -H - 1.37f), new Vector3(2.2f, 0.14f, 0.06f), white);
        Piece(PrimitiveType.Cube, t, new Vector3(-6.5f, 1.3f, -H + 2f), new Vector3(2.6f, 2.6f, 2.4f), wood);
        Piece(PrimitiveType.Cube, t, new Vector3(-6.5f, 2.75f, -H + 2f), new Vector3(3.3f, 0.22f, 3.1f), dark);
        Piece(PrimitiveType.Cube, t, new Vector3(-5.18f, 1.7f, -H + 2f), new Vector3(0.05f, 0.8f, 1.2f), dark);

        // Command tent (west side): box walls and two canvas roof panels.
        Piece(PrimitiveType.Cube, t, new Vector3(-7.5f, 0.55f, -1.5f), new Vector3(5.2f, 1.1f, 4f), canvas);
        Piece(PrimitiveType.Cube, t, new Vector3(-7.5f, 1.95f, -2.5f), new Vector3(5.4f, 0.1f, 2.7f), canvas).transform.localRotation = Quaternion.Euler(-38f, 0f, 0f);
        Piece(PrimitiveType.Cube, t, new Vector3(-7.5f, 1.95f, -0.5f), new Vector3(5.4f, 0.1f, 2.7f), canvas).transform.localRotation = Quaternion.Euler(38f, 0f, 0f);
        Piece(PrimitiveType.Cube, t, new Vector3(-7.5f, 0.35f, 0.9f), new Vector3(2.2f, 0.7f, 0.7f), wood);   // bench
        Piece(PrimitiveType.Cube, t, new Vector3(-10.4f, 0.75f, -1.5f), new Vector3(0.6f, 1.5f, 1.2f), olive);   // radio set

        // Camo canopy over ammo crates and barrels (east side).
        foreach (var sx in new[] { -3f, 3f })
            foreach (var sz in new[] { -2.5f, 2.5f })
                Piece(PrimitiveType.Cube, t, new Vector3(7.5f + sx, 1.7f, -5f + sz), new Vector3(0.22f, 3.4f, 0.22f), wood);
        Piece(PrimitiveType.Cube, t, new Vector3(7.5f, 3.45f, -5f), new Vector3(7f, 0.1f, 5.8f), net);
        for (int i = 0; i < 6; i++)
        {
            var c = Piece(PrimitiveType.Cube, t, new Vector3(5.5f + (i % 3) * 1.4f, 0.4f + (i / 3) * 0.8f, -6.4f), new Vector3(1.3f, 0.78f, 0.9f), olive);
            c.transform.localRotation = Quaternion.Euler(0f, ((float)rng.NextDouble() - 0.5f) * 14f, 0f);
        }
        for (int i = 0; i < 5; i++)
            Piece(PrimitiveType.Cylinder, t, new Vector3(6.2f + (i % 3) * 1.1f, 0.55f, -3.2f + (i / 3) * 1.1f), new Vector3(0.9f, 0.55f, 0.9f), i == 2 ? blue : red);

        // Tank hedgehogs in the front opening, lamp posts at the corners.
        Hedgehog(t, new Vector3(-6.5f, 0f, H + 1.5f), dark);
        Hedgehog(t, new Vector3(6.5f, 0f, H + 1.5f), dark);
        Hedgehog(t, new Vector3(-9f, 0f, H + 3f), dark);
        foreach (var cx in new[] { -H, H })
            foreach (var cz in new[] { -H, H })
                LampPost(t, new Vector3(cx, 0f, cz), wood, bulb);

        // Flag on a tall pole with a star.
        if (KitModel.Spawn("TWN_Flag", t, new Vector3(0f, Gy(t, new Vector3(0f, 0f, 6f)), 6f), Quaternion.identity) == null)
        {
        Piece(PrimitiveType.Cylinder, t, new Vector3(0f, 4.5f, 6f), new Vector3(0.14f, 4.5f, 0.14f), dark);
        Piece(PrimitiveType.Cube, t, new Vector3(1.2f, 8.1f, 6f), new Vector3(2.4f, 1.4f, 0.04f), red);
        Piece(PrimitiveType.Cube, t, new Vector3(0.8f, 8.1f, 5.97f), new Vector3(0.45f, 0.45f, 0.03f), yellow).transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
        Piece(PrimitiveType.Cube, t, new Vector3(0f, 0.3f, 6f), new Vector3(1.4f, 0.6f, 1.4f), sandA);
        }

        var lamp = new GameObject("Lamp").AddComponent<Light>();
        lamp.transform.SetParent(t, false);
        lamp.transform.localPosition = new Vector3(0f, 6f, 0f);
        lamp.type = LightType.Point;
        lamp.color = new Color(1f, 0.85f, 0.6f);
        lamp.range = 32f;
        lamp.intensity = 2f;
        return root;
    }

    // Outpost gun tower: braced log legs, a railed deck with a roof, a ladder and a turning gun mount
    // (the returned turret transform yaws; the muzzle is its child, forward +Z).
    public static Transform Tower(Transform parent, Vector3 local, out Transform muzzle)
    {
        var root = new GameObject("OutpostTower").transform;
        root.SetParent(parent, false);
        root.localPosition = local;
        var wood = M("Mat_Town_Logs", new Color(0.36f, 0.26f, 0.17f));
        var plank = M("Mat_Town_Planks", new Color(0.45f, 0.35f, 0.22f));
        var dark = M("Mat_Poi_Dark_Metal", new Color(0.20f, 0.19f, 0.18f), 0.2f);
        var olive = M("Mat_Town_Olive", new Color(0.30f, 0.34f, 0.20f));
        var sand = M("Mat_Town_Sandbag", new Color(0.55f, 0.50f, 0.36f));
        // Legs lean in towards the deck; X-braces on each face.
        for (int i = 0; i < 4; i++)
        {
            float sx = (i & 1) == 0 ? -1f : 1f, sz = (i & 2) == 0 ? -1f : 1f;
            var leg = Prim(PrimitiveType.Cube, root, new Vector3(sx * 1.55f, 2.05f, sz * 1.55f), new Vector3(0.34f, 4.2f, 0.34f), wood);
            leg.transform.localRotation = Quaternion.Euler(-sz * 3.2f, 0f, sx * 3.2f);
        }
        for (int lvl = 0; lvl < 2; lvl++)
        {
            float y = 1.2f + lvl * 1.7f;
            Prim(PrimitiveType.Cube, root, new Vector3(0f, y, -1.5f + lvl * 0.08f), new Vector3(3.0f, 0.2f, 0.2f), wood);
            Prim(PrimitiveType.Cube, root, new Vector3(0f, y, 1.5f - lvl * 0.08f), new Vector3(3.0f, 0.2f, 0.2f), wood);
            Prim(PrimitiveType.Cube, root, new Vector3(-1.5f + lvl * 0.08f, y, 0f), new Vector3(0.2f, 0.2f, 3.0f), wood);
            Prim(PrimitiveType.Cube, root, new Vector3(1.5f - lvl * 0.08f, y, 0f), new Vector3(0.2f, 0.2f, 3.0f), wood);
        }
        foreach (var yaw in new[] { 0f, 90f, 180f, 270f })
        {
            var face = new GameObject("Brace").transform;
            face.SetParent(root, false);
            face.localRotation = Quaternion.Euler(0f, yaw, 0f);
            Prim(PrimitiveType.Cube, face, new Vector3(0f, 2.1f, 1.62f), new Vector3(0.14f, 4.3f, 0.14f), wood).transform.localRotation = Quaternion.Euler(0f, 0f, 36f);
            Prim(PrimitiveType.Cube, face, new Vector3(0f, 2.1f, 1.62f), new Vector3(0.14f, 4.3f, 0.14f), wood).transform.localRotation = Quaternion.Euler(0f, 0f, -36f);
        }
        // Deck, plank rails with sandbag fill at the front, corner posts and a flat roof.
        Prim(PrimitiveType.Cube, root, new Vector3(0f, 4.25f, 0f), new Vector3(3.8f, 0.25f, 3.8f), plank);
        for (int side = 0; side < 4; side++)
        {
            var rail = new GameObject("Rail").transform;
            rail.SetParent(root, false);
            rail.localRotation = Quaternion.Euler(0f, side * 90f, 0f);
            bool front = side == 0;
            Prim(PrimitiveType.Cube, rail, new Vector3(0f, 4.9f, 1.82f), new Vector3(3.8f, front ? 1.0f : 0.9f, 0.14f), front ? sand : plank);
        }
        for (int i = 0; i < 4; i++)
            Prim(PrimitiveType.Cube, root, new Vector3((i & 1) == 0 ? -1.85f : 1.85f, 5.6f, (i & 2) == 0 ? -1.85f : 1.85f), new Vector3(0.2f, 2.2f, 0.2f), wood);
        Prim(PrimitiveType.Cube, root, new Vector3(0f, 6.75f, 0f), new Vector3(4.4f, 0.18f, 4.4f), olive);
        Prim(PrimitiveType.Cube, root, new Vector3(0f, 6.9f, 0f), new Vector3(3.2f, 0.14f, 3.2f), dark);
        // Ladder on the back.
        Prim(PrimitiveType.Cube, root, new Vector3(-0.4f, 2.1f, -1.85f), new Vector3(0.1f, 4.3f, 0.1f), wood);
        Prim(PrimitiveType.Cube, root, new Vector3(0.4f, 2.1f, -1.85f), new Vector3(0.1f, 4.3f, 0.1f), wood);
        for (int i = 0; i < 8; i++)
            Prim(PrimitiveType.Cube, root, new Vector3(0f, 0.4f + i * 0.5f, -1.85f), new Vector3(0.8f, 0.07f, 0.1f), wood);
        // Gun mount: pedestal, shielded gun with a barrel and an ammo box.
        var turret = new GameObject("Turret").transform;
        turret.SetParent(root, false);
        turret.localPosition = new Vector3(0f, 4.4f, 0f);
        Prim(PrimitiveType.Cylinder, turret, new Vector3(0f, 0.35f, 0f), new Vector3(0.5f, 0.35f, 0.5f), dark);
        Prim(PrimitiveType.Cube, turret, new Vector3(0f, 1.0f, 0.1f), new Vector3(0.7f, 0.5f, 1.1f), olive);
        Prim(PrimitiveType.Cube, turret, new Vector3(0f, 1.1f, 0.85f), new Vector3(1.3f, 0.95f, 0.08f), olive);            // gun shield
        Prim(PrimitiveType.Cylinder, turret, new Vector3(0f, 1.05f, 1.55f), new Vector3(0.12f, 0.9f, 0.12f), dark).transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        Prim(PrimitiveType.Cylinder, turret, new Vector3(0f, 1.05f, 2.2f), new Vector3(0.2f, 0.12f, 0.2f), dark).transform.localRotation = Quaternion.Euler(90f, 0f, 0f);   // muzzle brake
        Prim(PrimitiveType.Cube, turret, new Vector3(0.55f, 0.85f, 0.05f), new Vector3(0.35f, 0.35f, 0.5f), olive);         // ammo box
        muzzle = new GameObject("Muzzle").transform;
        muzzle.SetParent(turret, false);
        muzzle.localPosition = new Vector3(0f, 1.05f, 2.4f);
        return turret;
    }
}


// Fires a red signal flare from the roof: a bright streak going up, then a white-hot spark with a red halo that
// hangs, flickers and sinks under a smoke trail, then fades. Repeats every 45 s until the rescue ends.
public class SignalFlareFx : MonoBehaviour
{
    const float RiseT = 2.5f, BurnT = 19f, FadeT = 3.75f;   // fired once; the fade is 1.5x slower than before
    const float Apex = 95f, SinkSpeed = 2.8f;
    Transform head, core, halo;
    SpriteRenderer coreR, haloR;
    TrailRenderer streak, smoke;
    Light light;
    float t;
    static Sprite glowSprite;

    // Soft round glow (alpha falls off from the centre), shared by all flares.
    static Sprite GlowSprite()
    {
        if (glowSprite != null) return glowSprite;
        const int n = 64;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "FlareGlow" };
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), new Vector2(n * 0.5f - 0.5f, n * 0.5f - 0.5f)) / (n * 0.5f);
                float a = Mathf.Clamp01(1f - d);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a * a * a));
            }
        tex.Apply();
        glowSprite = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), n);
        return glowSprite;
    }

    static TrailRenderer MakeTrail(Transform parent, string name, Color start, Color end, float width, float time)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var tr = go.AddComponent<TrailRenderer>();
        tr.sharedMaterial = new Material(Shader.Find("Sprites/Default"));
        tr.time = time;
        tr.widthMultiplier = width;
        tr.minVertexDistance = 0.3f;
        tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        tr.colorGradient = new Gradient
        {
            colorKeys = new[] { new GradientColorKey(start, 0f), new GradientColorKey(end, 1f) },
            alphaKeys = new[] { new GradientAlphaKey(start.a, 0f), new GradientAlphaKey(0f, 1f) }
        };
        tr.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0.15f));
        return tr;
    }

    public void Init(Material mat)
    {
        head = new GameObject("SignalRocket").transform;
        head.SetParent(transform, false);
        halo = new GameObject("Halo").transform;
        halo.SetParent(head, false);
        haloR = halo.gameObject.AddComponent<SpriteRenderer>();
        haloR.sprite = GlowSprite();
        haloR.color = new Color(1f, 0.18f, 0.08f, 0.75f);
        core = new GameObject("Core").transform;
        core.SetParent(head, false);
        coreR = core.gameObject.AddComponent<SpriteRenderer>();
        coreR.sprite = GlowSprite();
        coreR.color = new Color(1f, 0.9f, 0.75f, 1f);
        foreach (var r in new[] { haloR, coreR }) { r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.sharedMaterial = new Material(Shader.Find("Sprites/Default")); r.color = r.color; }
        coreR.sortingOrder = 1;
        streak = MakeTrail(head, "Streak", new Color(1f, 0.85f, 0.5f, 1f), new Color(1f, 0.2f, 0.05f, 0f), 1.4f, 1.2f);
        smoke = MakeTrail(head, "Smoke", new Color(0.7f, 0.62f, 0.58f, 0.55f), new Color(0.45f, 0.42f, 0.4f, 0f), 2.2f, 7f);
        light = new GameObject("Light").AddComponent<Light>();
        light.transform.SetParent(head, false);
        light.type = LightType.Point;
        light.color = new Color(1f, 0.25f, 0.15f);
        light.shadows = LightShadows.None;
        t = 0f;   // the first flare goes up at once
    }

    void Update()
    {
        t += Time.deltaTime;
        if (t < RiseT)
        {
            float k = t / RiseT;
            Place(Apex * (1f - (1f - k) * (1f - k)), 0.5f, 2.5f, 90f, 1f, true);
        }
        else if (t < RiseT + BurnT)
        {
            float b = t - RiseT;
            float flick = 0.8f + 0.4f * Mathf.PerlinNoise(Time.time * 11f, 0.3f);
            Place(Apex - SinkSpeed * b, 1.0f * flick, 6f * flick, 150f, 1f, false);
        }
        else if (t < RiseT + BurnT + FadeT)
        {
            float f = 1f - (t - RiseT - BurnT) / FadeT;
            Place(Apex - SinkSpeed * BurnT, 1.0f * f + 0.1f, 6f * f, 150f, f, false);
        }
        else
        {
            if (head.gameObject.activeSelf) head.gameObject.SetActive(false);
            if (t >= 45f) t = 0f;   // relaunch while the rescue event remains active
        }
    }

    void Place(float y, float size, float intensity, float range, float alpha, bool rising)
    {
        if (!head.gameObject.activeSelf)
        {
            head.gameObject.SetActive(true);
            streak.Clear();
            smoke.Clear();
        }
        head.position = transform.position + Vector3.up * y;
        // grows with the camera distance so the flare stays a readable spark from across the map
        var cam = Camera.main;
        float far = cam != null ? Vector3.Distance(cam.transform.position, head.position) * 0.012f : 0f;
        float s = Mathf.Max(size, far);
        if (cam != null) head.rotation = cam.transform.rotation;   // billboard
        core.localScale = Vector3.one * s * 1.3f;
        halo.localScale = Vector3.one * s * 5f;
        var hc = haloR.color; hc.a = 0.75f * alpha; haloR.color = hc;
        var cc = coreR.color; cc.a = alpha; coreR.color = cc;
        streak.emitting = rising;
        smoke.emitting = !rising && alpha > 0.5f;
        light.intensity = intensity;
        light.range = range;
    }
}

// The rescue scene on the flare root. While the truck waits (progress 0..1) the survivors walk to the roof edge facing the truck,
// one rope drops down the outside of the wall and they climb down it one by one, in step with the progress. Each one that lands
// runs to the truck and boards (vanishes). On completion the scene detaches from the town and cleans itself up.
public class SurvivorRescueFx : MonoBehaviour
{
    const float WalkSpeed = 1.6f, RunSpeed = 3.4f, UnrollSpeed = 6f, MaxRate = 1.5f, MaxLife = 60f, RescueSeconds = 25f;

    class Figure { public Transform t; public Vector3 spot, wait; public bool rope, landed, gone; public float phase; }
    readonly System.Collections.Generic.List<Figure> figures = new System.Collections.Generic.List<Figure>();
    Vector3 edgeDir; float edgeDist;
    Vector3 ropeTop, ropeBase;      // world: where the rope hangs from, where it touches the ground
    Transform rope;
    float unrolled, shown, target, finishedAge;
    bool built, released;
    Transform truck;

    public void Setup(Vector3 dir, float dist) { edgeDir = dir; edgeDist = dist; }

    // Called by the town every tick: progress 0..1 and the truck the survivors run to.
    public void SetProgress(float p01, Transform truckT) { target = Mathf.Clamp01(p01); truck = truckT; }

    // Rescue done: let the figures finish their climb and the run, then remove everything.
    public void Release(Transform truckT)
    {
        truck = truckT; target = 1f; released = true;
        transform.SetParent(null, true);
        var fl = GetComponent<SignalFlareFx>(); if (fl != null) Destroy(fl);
        foreach (var l in GetComponentsInChildren<Light>()) l.enabled = false;
    }

    void Build()
    {
        built = true;
        foreach (Transform c in transform) if (c.name == "Survivor") figures.Add(new Figure { t = c, spot = c.position, phase = figures.Count * 1.7f });
        Vector3 roof = transform.position;
        ropeTop = roof + edgeDir * (edgeDist + 0.18f);
        float gy = PoiSystem.Height(new Vector2(ropeTop.x, ropeTop.z));
        ropeBase = new Vector3(ropeTop.x, gy, ropeTop.z);
        Vector3 side = Vector3.Cross(Vector3.up, edgeDir);
        for (int i = 0; i < figures.Count; i++)
        {
            float off = (i - (figures.Count - 1) * 0.5f) * 0.55f;
            figures[i].wait = roof + edgeDir * (edgeDist - 0.9f - (i % 2) * 0.35f) + side * off;
        }
        var go = Ps1Style.Primitive(PrimitiveType.Cube);
        Destroy(go.GetComponent<Collider>());
        go.name = "SurvivorRope";
        go.transform.SetParent(transform, true);
        go.GetComponent<Renderer>().sharedMaterial = PoiMaterials.Get("Mat_Survivor_Rope", new Color(0.55f, 0.45f, 0.3f), 0.1f);
        go.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        go.SetActive(false);
        rope = go.transform;
    }

    void SwapToRope(Figure f)
    {
        f.rope = true;
        var sit = f.t.Find("Model_Sit");
        if (sit == null) return;
        var tag = f.t.GetComponent<SurvivorTag>();
        var mats = sit.GetComponentInChildren<Renderer>().sharedMaterials;
        var tmp = new GameObject("tmp").transform;
        if (TownProps.AttachModel(tmp, tag != null ? tag.variant : 0, "Rope", mats.Length > 0 ? mats[0] : null, mats.Length > 1 ? mats[1] : null)) Destroy(sit.gameObject);
        for (int c = tmp.childCount - 1; c >= 0; c--) tmp.GetChild(c).SetParent(f.t, false);
        Destroy(tmp.gameObject);
    }

    void Update()
    {
        if (!built) Build();
        float dt = Time.deltaTime;
        int n = figures.Count;
        if (n == 0) { if (released) Destroy(gameObject); return; }
        shown = Mathf.MoveTowards(shown, target, dt / RescueSeconds * MaxRate);
        bool active = shown > 0.001f;

        // the rope drops from the roof edge down the outside of the wall
        float full = Mathf.Max(0.5f, ropeTop.y + 2.4f - ropeBase.y);
        unrolled = Mathf.MoveTowards(unrolled, active ? full : 0f, UnrollSpeed * dt);
        rope.gameObject.SetActive(unrolled > 0.05f);
        rope.position = new Vector3(ropeTop.x, ropeTop.y + 2.4f - unrolled * 0.5f, ropeTop.z);
        rope.localScale = new Vector3(0.04f, unrolled, 0.04f);

        bool anyLeft = false;
        for (int i = 0; i < n; i++)
        {
            var f = figures[i];
            if (f.gone || f.t == null) continue;
            anyLeft = true;
            Vector3 p = f.t.position;
            float d = Mathf.Clamp01(shown * n - i);          // 0 = on the roof, 1 = on the ground
            if (f.landed)
            {
                if (truck == null) { Destroy(f.t.gameObject); f.gone = true; continue; }
                Vector3 to = truck.position - p; to.y = 0f;
                if (to.magnitude < 3f) { Destroy(f.t.gameObject); f.gone = true; continue; }
                p += to.normalized * RunSpeed * dt;
                p.y = PoiSystem.Height(new Vector2(p.x, p.z));
                f.t.position = p;
                f.t.rotation = Quaternion.LookRotation(to.normalized, Vector3.up);
            }
            else if (d > 0.001f && unrolled >= full - 0.05f)
            {
                if (!f.rope) SwapToRope(f);
                Vector3 hang = new Vector3(ropeTop.x + Mathf.Sin(Time.time * 1.3f + f.phase) * 0.08f, ropeTop.y, ropeTop.z);
                Vector3 pos = Vector3.Lerp(hang, ropeBase, Mathf.SmoothStep(0f, 1f, d));
                // the first moment: step from the waiting spot onto the rope
                if (d < 0.06f) pos = Vector3.Lerp(f.wait, hang, d / 0.06f);
                f.t.position = pos;
                f.t.rotation = Quaternion.LookRotation(edgeDir, Vector3.up);
                if (d >= 0.999f) f.landed = true;
            }
            else
            {
                // walk from the sitting spot to the edge once the rescue starts, back if it falls off
                Vector3 goal = active ? f.wait : f.spot;
                f.t.position = Vector3.MoveTowards(p, goal, WalkSpeed * dt);
                Vector3 dir = goal - p; dir.y = 0f;
                if (active && dir.sqrMagnitude < 0.01f) dir = edgeDir;
                if (dir.sqrMagnitude > 0.01f) f.t.rotation = Quaternion.Slerp(f.t.rotation, Quaternion.LookRotation(dir.normalized, Vector3.up), 6f * dt);
            }
        }
        if (released)
        {
            finishedAge += dt;
            if (!anyLeft || finishedAge > MaxLife) Destroy(gameObject);
        }
    }
}

public class SurvivorTag : MonoBehaviour { public int variant; }
