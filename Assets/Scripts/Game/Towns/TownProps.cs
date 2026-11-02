using UnityEngine;

// Placeholder models of the POI gameplay (TOWNS.md, Blender requests in Docs/Blender/REQUESTS.md): primitives
// with the shared PS1 materials. Every piece is built in code so no asset is needed until the Blender kit arrives.
public static class TownProps
{
    static Material M(string name, Color c, float smooth = 0.1f) => PoiMaterials.Get(name, c, smooth);

    static GameObject Prim(PrimitiveType type, Transform parent, Vector3 localPos, Vector3 scale, Material mat, bool keepCollider = false, string name = null)
    {
        var go = GameObject.CreatePrimitive(type);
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
        var red = M("Mat_Town_PumpRed", new Color(0.62f, 0.12f, 0.08f));
        var white = M("Mat_Town_PumpWhite", new Color(0.85f, 0.83f, 0.76f));
        var tank = M("Mat_Town_Tank", new Color(0.40f, 0.44f, 0.36f));
        var dark = M("Mat_Poi_Dark_Metal", new Color(0.20f, 0.19f, 0.18f), 0.2f);
        Prim(PrimitiveType.Cube, root.transform, new Vector3(0f, 0.15f, 0f), new Vector3(3.2f, 0.3f, 1.6f), dark);
        Prim(PrimitiveType.Cube, root.transform, new Vector3(-0.7f, 1.2f, 0f), new Vector3(0.8f, 1.9f, 0.6f), red);
        Prim(PrimitiveType.Cube, root.transform, new Vector3(-0.7f, 2.0f, 0.31f), new Vector3(0.6f, 0.35f, 0.02f), white);
        var t = Prim(PrimitiveType.Cylinder, root.transform, new Vector3(0.8f, 1.0f, 0f), new Vector3(1.1f, 0.9f, 1.1f), tank);
        Prim(PrimitiveType.Cylinder, root.transform, new Vector3(0.8f, 1.95f, 0f), new Vector3(0.3f, 0.08f, 0.3f), dark);
        var box = root.AddComponent<BoxCollider>();
        box.center = new Vector3(0f, 1.1f, 0f);
        box.size = new Vector3(3.2f, 2.2f, 1.6f);
        return root;
    }

    public static GameObject PumpWreck(Transform parent, Vector3 world, float yaw)
    {
        var root = new GameObject("FuelPumpWreck");
        root.transform.SetParent(parent, false);
        root.transform.SetPositionAndRotation(world, Quaternion.Euler(0f, yaw, 0f));
        var burnt = M("Mat_Town_Burnt", new Color(0.10f, 0.09f, 0.08f));
        Prim(PrimitiveType.Cube, root.transform, new Vector3(0f, 0.15f, 0f), new Vector3(3.2f, 0.3f, 1.6f), burnt);
        Prim(PrimitiveType.Cube, root.transform, new Vector3(-0.8f, 0.45f, 0.2f), new Vector3(0.8f, 0.6f, 0.6f), burnt).transform.localRotation = Quaternion.Euler(0f, 20f, 70f);
        Prim(PrimitiveType.Cylinder, root.transform, new Vector3(0.9f, 0.5f, 0f), new Vector3(1.1f, 0.5f, 1.1f), burnt).transform.localRotation = Quaternion.Euler(80f, 0f, 0f);
        return root;
    }

    // Weapon cache: an olive crate with a red star stencil band.
    public static GameObject Crate(Transform parent, Vector3 world, float yaw)
    {
        var root = new GameObject("RocketCache");
        root.transform.SetParent(parent, false);
        root.transform.SetPositionAndRotation(world, Quaternion.Euler(0f, yaw, 0f));
        var olive = M("Mat_Town_Olive", new Color(0.30f, 0.34f, 0.20f));
        var red = M("Mat_Town_PumpRed", new Color(0.62f, 0.12f, 0.08f));
        Prim(PrimitiveType.Cube, root.transform, new Vector3(0f, 0.45f, 0f), new Vector3(2.6f, 0.9f, 0.9f), olive);
        Prim(PrimitiveType.Cube, root.transform, new Vector3(0f, 0.45f, 0f), new Vector3(0.25f, 0.92f, 0.92f), red);
        Prim(PrimitiveType.Cube, root.transform, new Vector3(0.2f, 1.15f, 0.1f), new Vector3(1.8f, 0.5f, 0.7f), olive).transform.localRotation = Quaternion.Euler(0f, 12f, 0f);
        var glow = new GameObject("Glow").AddComponent<Light>();
        glow.transform.SetParent(root.transform, false);
        glow.transform.localPosition = new Vector3(0f, 2.2f, 0f);
        glow.type = LightType.Point;
        glow.color = new Color(1f, 0.75f, 0.3f);
        glow.range = 7f;
        glow.intensity = 1.5f;
        return root;
    }

    // Survivors' flare on a roof: a red light and a stick (the light flickers in TownSystem).
    public static Light Flare(Transform parent, Vector3 world)
    {
        var root = new GameObject("SurvivorFlare");
        root.transform.SetParent(parent, false);
        root.transform.position = world;
        Prim(PrimitiveType.Cylinder, root.transform, new Vector3(0f, 0.5f, 0f), new Vector3(0.08f, 0.5f, 0.08f), M("Mat_Poi_Dark_Metal", new Color(0.2f, 0.19f, 0.18f), 0.2f));
        var head = Prim(PrimitiveType.Sphere, root.transform, new Vector3(0f, 1.1f, 0f), Vector3.one * 0.35f, M("Mat_Town_Flare", new Color(1f, 0.25f, 0.15f), 0.9f));
        var l = new GameObject("Light").AddComponent<Light>();
        l.transform.SetParent(head.transform, false);
        l.type = LightType.Point;
        l.color = new Color(1f, 0.3f, 0.2f);
        l.range = 40f;
        l.intensity = 4f;
        return l;
    }

    // Outpost: sandbag ring, a flag pole and a lamp.
    public static GameObject Outpost(Transform parent, Vector3 world, float yaw)
    {
        var root = new GameObject("Outpost");
        root.transform.SetParent(parent, false);
        root.transform.SetPositionAndRotation(world, Quaternion.Euler(0f, yaw, 0f));
        var sand = M("Mat_Town_Sandbag", new Color(0.55f, 0.50f, 0.36f));
        var dark = M("Mat_Poi_Dark_Metal", new Color(0.20f, 0.19f, 0.18f), 0.2f);
        var red = M("Mat_Town_PumpRed", new Color(0.62f, 0.12f, 0.08f));
        for (int i = 0; i < 10; i++)
        {
            if (i == 0) continue;   // a gap: the way in
            float a = i / 10f * Mathf.PI * 2f;
            var bag = Prim(PrimitiveType.Cube, root.transform, new Vector3(Mathf.Sin(a) * 11f, 0.5f, Mathf.Cos(a) * 11f), new Vector3(6.5f, 1f, 1.2f), sand);
            bag.transform.localRotation = Quaternion.Euler(0f, a * Mathf.Rad2Deg + 90f, 0f);
        }
        Prim(PrimitiveType.Cylinder, root.transform, new Vector3(-3f, 4f, -3f), new Vector3(0.12f, 4f, 0.12f), dark);
        Prim(PrimitiveType.Cube, root.transform, new Vector3(-2.2f, 7.3f, -3f), new Vector3(1.6f, 1f, 0.04f), red);
        var lamp = new GameObject("Lamp").AddComponent<Light>();
        lamp.transform.SetParent(root.transform, false);
        lamp.transform.localPosition = new Vector3(0f, 6f, 0f);
        lamp.type = LightType.Point;
        lamp.color = new Color(1f, 0.85f, 0.6f);
        lamp.range = 30f;
        lamp.intensity = 2f;
        return root;
    }

    // Outpost gun tower: a log platform with a turret (the turret transform turns).
    public static Transform Tower(Transform parent, Vector3 local, out Transform muzzle)
    {
        var root = new GameObject("OutpostTower").transform;
        root.SetParent(parent, false);
        root.localPosition = local;
        var wood = M("Mat_Town_Logs", new Color(0.36f, 0.26f, 0.17f));
        var dark = M("Mat_Poi_Dark_Metal", new Color(0.20f, 0.19f, 0.18f), 0.2f);
        var olive = M("Mat_Town_Olive", new Color(0.30f, 0.34f, 0.20f));
        for (int i = 0; i < 4; i++)
            Prim(PrimitiveType.Cube, root, new Vector3((i & 1) == 0 ? -1.2f : 1.2f, 2f, (i & 2) == 0 ? -1.2f : 1.2f), new Vector3(0.3f, 4f, 0.3f), wood);
        Prim(PrimitiveType.Cube, root, new Vector3(0f, 4.1f, 0f), new Vector3(3.2f, 0.25f, 3.2f), wood);
        var turret = new GameObject("Turret").transform;
        turret.SetParent(root, false);
        turret.localPosition = new Vector3(0f, 4.6f, 0f);
        Prim(PrimitiveType.Cube, turret, Vector3.zero, new Vector3(1.1f, 0.7f, 1.3f), olive);
        Prim(PrimitiveType.Cylinder, turret, new Vector3(0f, 0.1f, 1.3f), new Vector3(0.14f, 0.8f, 0.14f), dark).transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        muzzle = new GameObject("Muzzle").transform;
        muzzle.SetParent(turret, false);
        muzzle.localPosition = new Vector3(0f, 0.1f, 2.2f);
        return turret;
    }
}
