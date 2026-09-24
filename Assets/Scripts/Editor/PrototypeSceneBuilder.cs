using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Builds the prototype level in the open scene: hilly terrain, walled base with a gate,
// map boundary, turret on the truck and the game systems. Safe to run again — it replaces
// what it created before. Menu: Tools > Truck Prototype > Build Scene.
public static class PrototypeSceneBuilder
{
    const string Root = "Assets/Prototype";
    const float MapSize = 1600f;
    const float MapHeight = 30f;
    const float BaseLevel = 13f;      // terrain height (m) that ends up at world y = 0
    const float BaseInner = 34f;      // inner size of the square base
    const float WallHeight = 3f;
    const float WallThickness = 1f;
    const float GateWidth = 10f;
    const float FlatRadius = 28f;     // terrain is flat inside this (square) distance from the base

    [MenuItem("Tools/Truck Prototype/Build Scene")]
    public static void Build()
    {
        EnsureFolder("Assets", "Prototype");
        EnsureFolder(Root, "Materials");
        EnsureFolder(Root, "Terrain");
        EnsureFolder(Root, "Parts");

        var car = GameObject.Find("CarRoot");
        if (car == null)
        {
            Debug.LogError("CarRoot not found in the open scene.");
            return;
        }

        foreach (var name in new[] { "Ground", "Obstacles", "Terrain", "Base", "MapBounds", "GameSystems", "EventSystem" })
        {
            var old = GameObject.Find(name);
            if (old != null) Object.DestroyImmediate(old);
        }
        foreach (var name in new[] { "Turret", "ArmorLight", "ArmorHeavy" })
        {
            var old = car.transform.Find(name);
            if (old != null) Object.DestroyImmediate(old.gameObject);
        }

        var wallMat = Mat("Wall", new Color(0.55f, 0.55f, 0.52f));
        var padMat = Mat("BasePad", new Color(0.42f, 0.42f, 0.42f));
        var gateMat = Mat("Gate", new Color(0.5f, 0.42f, 0.28f));
        var garageMat = Mat("GaragePad", new Color(0.85f, 0.7f, 0.2f));
        var boundsMat = Mat("MapBounds", new Color(0.3f, 0.28f, 0.26f));
        var turretMat = Mat("Turret", new Color(0.22f, 0.25f, 0.2f));
        var barrelMat = Mat("Barrel", new Color(0.12f, 0.12f, 0.12f));
        var armorMat = Mat("Armor", new Color(0.32f, 0.36f, 0.3f));
        var bugMat = Mat("Bug", new Color(0.45f, 0.18f, 0.55f));
        var bugHitMat = Mat("BugHit", Color.white);
        var bugEyeMat = Mat("BugEye", new Color(1f, 0.85f, 0.1f), new Color(1f, 0.7f, 0f));
        var projectileMat = Mat("Projectile", new Color(1f, 0.85f, 0.3f), new Color(1f, 0.6f, 0.1f) * 1.5f);
        var biomassMat = Mat("Biomass", new Color(0.35f, 1f, 0.45f), new Color(0.2f, 1f, 0.3f) * 1.5f);
        var rangeMat = Mat("RangeRing", new Color(1f, 0.9f, 0.4f), null, "Universal Render Pipeline/Unlit");

        var hiveSettings = LoadOrCreate<HiveSettings>("HiveSettings");
        var truckDefinition = LoadOrCreate<TruckDefinition>("TruckDefinition");
        var economy = LoadOrCreate<EconomySettings>("EconomySettings");
        var catalog = BuildPartCatalog();

        var hiveMats = new Material[hiveSettings.levels.Length];
        for (int i = 0; i < hiveMats.Length; i++) hiveMats[i] = Mat($"HiveLevel{i + 1}", hiveSettings.levels[i].color);
        var siteMat = Mat("ConstructionSite", new Color(0.9f, 0.75f, 0.2f, 0.35f), null, "Universal Render Pipeline/Lit", true);
        var siteProgressMat = Mat("ConstructionProgress", new Color(0.55f, 0.3f, 0.6f, 0.8f), null, "Universal Render Pipeline/Lit", true);
        var barBgMat = Mat("HealthBarBg", new Color(0.05f, 0.05f, 0.05f), null, "Universal Render Pipeline/Unlit");
        var barFillMat = Mat("HealthBarFill", new Color(0.9f, 0.15f, 0.15f), null, "Universal Render Pipeline/Unlit");

        var terrain = BuildTerrain();
        var baseController = BuildBase(wallMat, padMat, gateMat, garageMat);
        BuildMapBounds(boundsMat);

        // Truck: start in the middle of the base facing the gate.
        car.transform.SetPositionAndRotation(new Vector3(0f, 0.3f, 0f), Quaternion.identity);
        var carBody = car.GetComponent<Rigidbody>();
        var entity = BuildTruckModel(car);
        var stats = GetOrAdd<TruckStats>(car);
        stats.definition = truckDefinition;
        var health = GetOrAdd<TruckHealth>(car);
        health.stats = stats;
        var cargo = GetOrAdd<TruckCargo>(car);
        cargo.stats = stats;
        var visuals = GetOrAdd<TruckVisuals>(car);
        var loadout = GetOrAdd<TruckLoadout>(car);
        loadout.catalog = catalog;
        loadout.stats = stats;
        loadout.visuals = visuals;
        var turret = BuildTurret(car.transform, stats, visuals, turretMat, barrelMat, projectileMat);
        BuildArmor(car.transform, visuals, armorMat);

        var systems = new GameObject("GameSystems");
        var bugs = systems.AddComponent<BugManager>();
        var experience = systems.AddComponent<Experience>();
        var game = systems.AddComponent<GameManager>();
        var ui = systems.AddComponent<GameUI>();
        var upgrades = systems.AddComponent<UpgradeSystem>();
        var hives = systems.AddComponent<HiveSystem>();
        var biomass = systems.AddComponent<BiomassSystem>();
        var minimap = systems.AddComponent<MinimapUI>();
        var menu = systems.AddComponent<MenuUI>();
        var garage = systems.AddComponent<GarageUI>();
        var overlay = systems.AddComponent<DebugOverlay>();
        var debugOptions = systems.AddComponent<DebugOptions>();
        debugOptions.truckBody = carBody;

        bugs.settings = hiveSettings;
        bugs.player = car.transform;
        bugs.playerBody = entity;
        bugs.playerHealth = health;
        bugs.terrain = terrain;
        bugs.bugMaterial = bugMat;
        bugs.bugHitMaterial = bugHitMat;
        bugs.bugEyeMaterial = bugEyeMat;

        hives.settings = hiveSettings;
        hives.bugs = bugs;
        hives.player = car.transform;
        hives.terrain = terrain;
        hives.hiveMaterials = hiveMats;
        hives.siteMaterial = siteMat;
        hives.siteProgressMaterial = siteProgressMat;
        hives.healthBarBackground = barBgMat;
        hives.healthBarFill = barFillMat;

        baseController.economy = economy;
        baseController.truck = car.transform;
        baseController.truckEntity = entity;
        baseController.truckHealth = health;
        baseController.cargo = cargo;

        biomass.economy = economy;
        biomass.truck = car.transform;
        biomass.cargo = cargo;
        biomass.truckHealth = health;
        biomass.material = biomassMat;

        var ringGo = new GameObject("RangeIndicator", typeof(LineRenderer));
        ringGo.transform.SetParent(systems.transform, false);
        var line = ringGo.GetComponent<LineRenderer>();
        line.sharedMaterial = rangeMat;
        line.widthMultiplier = 0.25f;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        var ring = ringGo.AddComponent<RangeIndicator>();
        ring.center = turret.transform;
        ring.stats = stats;

        // Camera: higher and further back so the swarm around the truck is visible.
        CameraFollow follow = null;
        var cam = Camera.main;
        if (cam != null)
        {
            cam.farClipPlane = 1500f;
            follow = cam.GetComponent<CameraFollow>();
            if (follow != null)
            {
                follow.target = car.transform;
                follow.distance = 28f;
                follow.pitch = 50f;
                follow.maxDistance = 80f;
            }
            cam.transform.position = car.transform.position + new Vector3(0f, 22f, -18f);
            cam.transform.LookAt(car.transform);
        }

        game.truck = car.GetComponent<CarController>();
        game.truckHealth = health;
        game.truckStats = stats;
        game.loadout = loadout;
        game.cargo = cargo;
        game.turret = turret;
        game.rangeIndicator = ringGo;
        game.experience = experience;
        game.upgrades = upgrades;
        game.bugs = bugs;
        game.hives = hives;
        game.biomass = biomass;
        game.baseController = baseController;
        game.economy = economy;
        game.hiveSettings = hiveSettings;
        game.ui = ui;
        game.menu = menu;
        game.garage = garage;
        game.cameraFollow = follow;

        ui.game = game;
        ui.health = health;
        ui.experience = experience;
        ui.stats = stats;
        ui.cargo = cargo;
        ui.baseController = baseController;
        ui.bugs = bugs;

        menu.game = game;

        garage.game = game;
        garage.baseController = baseController;
        garage.loadout = loadout;
        garage.stats = stats;
        garage.catalog = catalog;

        upgrades.stats = stats;
        upgrades.experience = experience;
        upgrades.ui = ui;

        minimap.player = car.transform;
        minimap.terrain = terrain;
        minimap.hives = hives;
        minimap.settings = hiveSettings;

        overlay.game = game;
        overlay.bugs = bugs;
        overlay.hives = hives;
        overlay.settings = hiveSettings;
        overlay.options = debugOptions;

        var scene = EditorSceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        Debug.Log("Truck prototype scene built.");
    }

    // Settings assets are created once and then kept, so tuning done in the inspector
    // survives rebuilds.
    static T LoadOrCreate<T>(string name) where T : ScriptableObject
    {
        string path = $"{Root}/{name}.asset";
        var asset = AssetDatabase.LoadAssetAtPath<T>(path);
        if (asset != null) return asset;
        asset = ScriptableObject.CreateInstance<T>();
        AssetDatabase.CreateAsset(asset, path);
        return asset;
    }

    // ---------- Garage parts ----------

    static PartCatalog BuildPartCatalog()
    {
        var parts = new[]
        {
            Part("wheels_basic", PartSlot.Wheels, "Базовые колёса", 0, true, PartVisual.None),
            Part("wheels_reinforced", PartSlot.Wheels, "Усиленные колёса", 40, false, PartVisual.None,
                new StatModifier(StatType.Speed, ModifierKind.Percent, 0.25f)),
            Part("wheels_offroad", PartSlot.Wheels, "Внедорожные колёса", 120, false, PartVisual.None,
                new StatModifier(StatType.Speed, ModifierKind.Percent, 0.5f),
                new StatModifier(StatType.Grip, ModifierKind.Percent, 0.5f)),

            Part("weapon_cannon", PartSlot.Weapon, "Пушка", 0, true, PartVisual.Cannon),
            Part("weapon_machinegun", PartSlot.Weapon, "Пулемёт", 80, false, PartVisual.MachineGun,
                new StatModifier(StatType.Damage, ModifierKind.Multiply, 0.3f),
                new StatModifier(StatType.FireRate, ModifierKind.Multiply, 4f),
                new StatModifier(StatType.Range, ModifierKind.Multiply, 0.8f)),

            Part("armor_none", PartSlot.Armor, "Без брони", 0, true, PartVisual.None),
            Part("armor_light", PartSlot.Armor, "Лёгкая броня", 50, false, PartVisual.LightArmor,
                new StatModifier(StatType.MaxHealth, ModifierKind.Percent, 0.5f)),
            Part("armor_heavy", PartSlot.Armor, "Тяжёлая броня", 150, false, PartVisual.HeavyArmor,
                new StatModifier(StatType.MaxHealth, ModifierKind.Percent, 1f),
                new StatModifier(StatType.Speed, ModifierKind.Percent, -0.1f)),

            Part("cargo_basic", PartSlot.Cargo, "Стартовый кузов", 0, true, PartVisual.None),
            Part("cargo_large", PartSlot.Cargo, "Увеличенный кузов", 60, false, PartVisual.None,
                new StatModifier(StatType.Capacity, ModifierKind.Flat, 50f)),
            Part("cargo_huge", PartSlot.Cargo, "Большой кузов", 150, false, PartVisual.None,
                new StatModifier(StatType.Capacity, ModifierKind.Flat, 150f)),
        };
        var catalog = LoadOrCreate<PartCatalog>("PartCatalog");
        catalog.parts = parts;
        EditorUtility.SetDirty(catalog);
        return catalog;
    }

    // Creates a part with these starting values only if its asset doesn't exist yet, so
    // prices and values tuned in the inspector survive rebuilds.
    static TruckPart Part(string id, PartSlot slot, string displayName, int price, bool isDefault, PartVisual visual, params StatModifier[] modifiers)
    {
        string path = $"{Root}/Parts/{id}.asset";
        var part = AssetDatabase.LoadAssetAtPath<TruckPart>(path);
        if (part != null) return part;
        part = ScriptableObject.CreateInstance<TruckPart>();
        part.id = id;
        part.slot = slot;
        part.displayName = displayName;
        part.price = price;
        part.isDefault = isDefault;
        part.visual = visual;
        part.modifiers = modifiers;
        AssetDatabase.CreateAsset(part, path);
        return part;
    }


    // ---------- Terrain ----------

    static Terrain BuildTerrain()
    {
        const int res = 1025;
        string dataPath = Root + "/Terrain/MapTerrain.asset";
        AssetDatabase.DeleteAsset(dataPath);

        var data = new TerrainData { heightmapResolution = res };
        data.size = new Vector3(MapSize, MapHeight, MapSize);

        var heights = new float[res, res];
        for (int z = 0; z < res; z++)
        for (int x = 0; x < res; x++)
        {
            float wx = x / (float)(res - 1) * MapSize - MapSize * 0.5f;
            float wz = z / (float)(res - 1) * MapSize - MapSize * 0.5f;

            float h = Noise(wx, wz, 0.008f, 11.3f) * 10f     // big gentle hills and hollows
                    + Noise(wx, wz, 0.025f, 57.1f) * 2.5f    // smaller bumps
                    + Noise(wx, wz, 0.07f, 91.7f) * 0.3f;    // ground roughness

            float fromBase = Mathf.Max(Mathf.Abs(wx), Mathf.Abs(wz));
            h *= Mathf.SmoothStep(0f, 1f, (fromBase - FlatRadius) / 40f);

            heights[z, x] = Mathf.Clamp01((BaseLevel + h) / MapHeight);
        }
        data.SetHeights(0, 0, heights);

        var grass = Layer("Ground", new Color(0.52f, 0.56f, 0.34f), 0.05f);
        var dirt = Layer("Dirt", new Color(0.45f, 0.36f, 0.26f), 0.06f);
        data.terrainLayers = new[] { grass, dirt };

        // Dirt on slopes and in lowlands, grass elsewhere.
        const int alphaRes = 512;
        data.alphamapResolution = alphaRes;
        var alphas = new float[alphaRes, alphaRes, 2];
        for (int z = 0; z < alphaRes; z++)
        for (int x = 0; x < alphaRes; x++)
        {
            float nx = x / (float)(alphaRes - 1);
            float nz = z / (float)(alphaRes - 1);
            float height = data.GetInterpolatedHeight(nx, nz);
            float slope = data.GetSteepness(nx, nz);
            float w = Mathf.Max(Mathf.Clamp01((slope - 4f) / 8f), Mathf.Clamp01((BaseLevel - 2.5f - height) / 3f));
            alphas[z, x, 0] = 1f - w;
            alphas[z, x, 1] = w;
        }
        data.SetAlphamaps(0, 0, alphas);

        AssetDatabase.CreateAsset(data, dataPath);

        var go = Terrain.CreateTerrainGameObject(data);
        go.name = "Terrain";
        go.transform.position = new Vector3(-MapSize * 0.5f, -BaseLevel, -MapSize * 0.5f);
        var terrain = go.GetComponent<Terrain>();
        terrain.drawInstanced = true;
        terrain.heightmapPixelError = 3f;
        return terrain;
    }

    static float Noise(float x, float z, float frequency, float seed)
    {
        return (Mathf.PerlinNoise(x * frequency + seed, z * frequency + seed * 1.7f) - 0.5f) * 2f;
    }

    // Flat color with a faint grain so movement over the ground is readable.
    static TerrainLayer Layer(string name, Color color, float grain)
    {
        string texPath = $"{Root}/Terrain/{name}Tex.asset";
        string layerPath = $"{Root}/Terrain/{name}.terrainlayer";
        AssetDatabase.DeleteAsset(texPath);
        AssetDatabase.DeleteAsset(layerPath);

        const int size = 64;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = name + "Tex", wrapMode = TextureWrapMode.Repeat };
        var rnd = new System.Random(name.GetHashCode());
        var pixels = new Color[size * size];
        for (int i = 0; i < pixels.Length; i++)
        {
            float k = 1f + ((float)rnd.NextDouble() - 0.5f) * 2f * grain;
            // Alpha is read as smoothness by the URP terrain shader: keep the ground matte.
            pixels[i] = new Color(color.r * k, color.g * k, color.b * k, 0f);
        }
        tex.SetPixels(pixels);
        tex.Apply();
        AssetDatabase.CreateAsset(tex, texPath);

        var layer = new TerrainLayer { diffuseTexture = tex, tileSize = new Vector2(6f, 6f) };
        AssetDatabase.CreateAsset(layer, layerPath);
        return layer;
    }

    // ---------- Level geometry ----------

    static BaseController BuildBase(Material wallMat, Material padMat, Material gateMat, Material garageMat)
    {
        var root = new GameObject("Base").transform;
        float half = BaseInner * 0.5f;
        float wallCenter = half + WallThickness * 0.5f;
        float outer = BaseInner + WallThickness * 2f;
        float y = WallHeight * 0.5f;

        var pad = Box("Pad", root, new Vector3(0f, 0.03f, 0f), new Vector3(BaseInner, 0.06f, BaseInner), padMat);
        Object.DestroyImmediate(pad.GetComponent<Collider>());

        Box("Wall_South", root, new Vector3(0f, y, -wallCenter), new Vector3(outer, WallHeight, WallThickness), wallMat);
        Box("Wall_West", root, new Vector3(-wallCenter, y, 0f), new Vector3(WallThickness, WallHeight, BaseInner), wallMat);
        Box("Wall_East", root, new Vector3(wallCenter, y, 0f), new Vector3(WallThickness, WallHeight, BaseInner), wallMat);

        // North wall has the gate the truck drives out through.
        float segment = (outer - GateWidth) * 0.5f;
        float segmentX = GateWidth * 0.5f + segment * 0.5f;
        Box("Wall_North_L", root, new Vector3(-segmentX, y, wallCenter), new Vector3(segment, WallHeight, WallThickness), wallMat);
        Box("Wall_North_R", root, new Vector3(segmentX, y, wallCenter), new Vector3(segment, WallHeight, WallThickness), wallMat);

        // Gate fills the opening and sinks into the ground to open (moved by BaseController).
        var gate = Box("Gate", root, new Vector3(0f, y, wallCenter), new Vector3(GateWidth, WallHeight, WallThickness * 0.8f), gateMat);
        var gateBody = gate.AddComponent<Rigidbody>();
        gateBody.isKinematic = true;
        gateBody.interpolation = RigidbodyInterpolation.Interpolate;

        // Garage pad marking (no collider).
        var garageCenter = new Vector2(-9f, -8f);
        var garageSize = new Vector2(10f, 12f);
        var garage = Box("GaragePad", root, new Vector3(garageCenter.x, 0.07f, garageCenter.y), new Vector3(garageSize.x, 0.04f, garageSize.y), garageMat);
        Object.DestroyImmediate(garage.GetComponent<Collider>());

        var spawn = new GameObject("SpawnPoint").transform;
        spawn.SetParent(root, false);
        spawn.localPosition = new Vector3(0f, 0.3f, 0f);

        var controller = root.gameObject.AddComponent<BaseController>();
        controller.gate = gate.transform;
        controller.spawnPoint = spawn;
        controller.innerHalfSize = new Vector2(half, half);
        controller.garageCenter = garageCenter;
        controller.garageSize = garageSize;
        return controller;
    }

    static void BuildMapBounds(Material mat)
    {
        var root = new GameObject("MapBounds").transform;
        float edge = MapSize * 0.5f - 5f;
        const float height = 30f;
        const float thickness = 2f;
        Box("Bound_N", root, new Vector3(0f, 0f, edge), new Vector3(MapSize, height, thickness), mat);
        Box("Bound_S", root, new Vector3(0f, 0f, -edge), new Vector3(MapSize, height, thickness), mat);
        Box("Bound_E", root, new Vector3(edge, 0f, 0f), new Vector3(thickness, height, MapSize), mat);
        Box("Bound_W", root, new Vector3(-edge, 0f, 0f), new Vector3(thickness, height, MapSize), mat);
    }

    // ---------- Truck model (GAZ-AA from fromBlender) ----------

    const string TruckModelPath = "Assets/Models/Trucks/01_GAZ_AA.fbx";
    // Suspension top sits this far above the wheel centre (keeps the old ride height offset).
    const float WheelColliderLift = 0.15f;

    // Replaces the truck visuals with the GAZ-AA model, moves the wheel colliders onto its
    // wheels and fits simple box colliders to cab, hood, bed and frame. Rigidbody, suspension,
    // friction and CarController tuning are left as they were.
    static TruckEntity BuildTruckModel(GameObject car)
    {
        foreach (var name in new[] { "TruckBody", "FL_WheelPivot", "FR_WheelPivot", "RL_WheelPivot", "RR_WheelPivot", "Model", "Colliders" })
        {
            var old = car.transform.Find(name);
            if (old != null) Object.DestroyImmediate(old.gameObject);
        }
        var rootBox = car.GetComponent<BoxCollider>();
        if (rootBox != null) Object.DestroyImmediate(rootBox);

        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(TruckModelPath);
        var model = (GameObject)PrefabUtility.InstantiatePrefab(prefab, car.transform);
        model.name = "Model";
        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = Quaternion.identity;
        // Only the single-platform mount set is used for now.
        foreach (var rack in new[] { "GAZ_AA_Rack_2", "GAZ_AA_Rack_3", "GAZ_AA_Rack_4" })
            model.transform.Find(rack).gameObject.SetActive(false);

        // Wheels are separate objects in the model; map them by position (model front is +Z).
        var controller = car.GetComponent<CarController>();
        Transform FindWheel(bool front, bool left)
        {
            foreach (Transform t in model.transform)
            {
                if (!t.name.StartsWith("GAZ_AA_Wheel_")) continue;
                if ((t.localPosition.z > 0f) == front && (t.localPosition.x < 0f) == left) return t;
            }
            return null;
        }
        controller.frontLeftMesh = SetupWheel(controller.frontLeft, FindWheel(true, true));
        controller.frontRightMesh = SetupWheel(controller.frontRight, FindWheel(true, false));
        controller.rearLeftMesh = SetupWheel(controller.rearLeft, FindWheel(false, true));
        controller.rearRightMesh = SetupWheel(controller.rearRight, FindWheel(false, false));
        controller.meshAxisCorrectionEuler = Vector3.zero;

        var colliders = new GameObject("Colliders").transform;
        colliders.SetParent(car.transform, false);
        ColliderBox(colliders, "Cab", new Vector3(0f, 1.25f, 0.15f), new Vector3(1.8f, 1.4f, 1.2f));
        ColliderBox(colliders, "Hood", new Vector3(0f, 0.95f, 1.5f), new Vector3(1.8f, 0.8f, 1.5f));
        ColliderBox(colliders, "Bed", new Vector3(0f, 1.07f, -1.68f), new Vector3(2f, 0.8f, 2.54f));
        ColliderBox(colliders, "Frame", new Vector3(0f, 0.62f, -0.35f), new Vector3(1.2f, 0.3f, 5.2f));

        var entity = GetOrAdd<TruckEntity>(car);
        entity.hullCenter = new Vector3(0f, 1.25f, -0.35f);
        entity.hullSize = new Vector3(2f, 1.4f, 5.2f);
        return entity;
    }

    static Transform SetupWheel(WheelCollider col, Transform wheel)
    {
        var mesh = wheel.GetComponent<MeshFilter>().sharedMesh;
        col.radius = mesh.bounds.extents.y;
        col.transform.localPosition = wheel.localPosition + Vector3.up * WheelColliderLift;
        return wheel;
    }

    static void ColliderBox(Transform parent, string name, Vector3 center, Vector3 size)
    {
        var go = new GameObject(name, typeof(BoxCollider));
        go.transform.SetParent(parent, false);
        var box = go.GetComponent<BoxCollider>();
        box.center = center;
        box.size = size;
    }

    static Turret BuildTurret(Transform car, TruckStats stats, TruckVisuals visuals, Material bodyMat, Material barrelMat, Material projectileMat)
    {
        var root = new GameObject("Turret").transform;
        root.SetParent(car, false);
        root.localPosition = new Vector3(0f, 1.8f, -1.4f);

        var yaw = new GameObject("YawPivot").transform;
        yaw.SetParent(root, false);
        var body = Box("TurretBody", yaw, new Vector3(0f, 0.25f, 0f), new Vector3(1.1f, 0.5f, 1.1f), bodyMat);
        Object.DestroyImmediate(body.GetComponent<Collider>());

        var pitch = new GameObject("BarrelPivot").transform;
        pitch.SetParent(yaw, false);
        pitch.localPosition = new Vector3(0f, 0.3f, 0.2f);

        // Cannon: one thick barrel.
        var cannon = new GameObject("Cannon").transform;
        cannon.SetParent(pitch, false);
        Barrel(cannon, "Barrel", new Vector3(0f, 0f, 0.75f), 0.2f, 1.5f, barrelMat);
        var cannonMuzzle = Muzzle(cannon, new Vector3(0f, 0f, 1.55f));

        // Machine gun: two thin, longer barrels (shots alternate between them).
        var machineGun = new GameObject("MachineGun").transform;
        machineGun.SetParent(pitch, false);
        Barrel(machineGun, "BarrelL", new Vector3(-0.14f, 0f, 1f), 0.09f, 2f, barrelMat);
        Barrel(machineGun, "BarrelR", new Vector3(0.14f, 0f, 1f), 0.09f, 2f, barrelMat);
        var mgMuzzleL = Muzzle(machineGun, new Vector3(-0.14f, 0f, 2.05f));
        var mgMuzzleR = Muzzle(machineGun, new Vector3(0.14f, 0f, 2.05f));
        machineGun.gameObject.SetActive(false);

        var turret = root.gameObject.AddComponent<Turret>();
        turret.stats = stats;
        turret.yawPivot = yaw;
        turret.barrelPivot = pitch;
        turret.barrel = cannon;
        turret.muzzles = new[] { cannonMuzzle };
        turret.projectileMaterial = projectileMat;

        visuals.turret = turret;
        visuals.cannon = cannon.gameObject;
        visuals.cannonMuzzles = new[] { cannonMuzzle };
        visuals.machineGun = machineGun.gameObject;
        visuals.machineGunMuzzles = new[] { mgMuzzleL, mgMuzzleR };
        return turret;
    }

    static void Barrel(Transform parent, string name, Vector3 center, float thickness, float length, Material mat)
    {
        var barrel = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        barrel.name = name;
        Object.DestroyImmediate(barrel.GetComponent<Collider>());
        barrel.transform.SetParent(parent, false);
        barrel.transform.localPosition = center;
        barrel.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        barrel.transform.localScale = new Vector3(thickness, length * 0.5f, thickness);
        barrel.GetComponent<Renderer>().sharedMaterial = mat;
    }

    static Transform Muzzle(Transform parent, Vector3 localPos)
    {
        var muzzle = new GameObject("Muzzle").transform;
        muzzle.SetParent(parent, false);
        muzzle.localPosition = localPos;
        return muzzle;
    }

    // Armor plates hugging the cab and the bed; TruckVisuals enables the set matching the part.
    static void BuildArmor(Transform car, TruckVisuals visuals, Material mat)
    {
        var light = new GameObject("ArmorLight").transform;
        light.SetParent(car, false);
        foreach (float side in new[] { -1f, 1f })
        {
            Plate(light, new Vector3(0.95f * side, 1.2f, 0.15f), new Vector3(0.08f, 0.8f, 1.1f), mat);
            Plate(light, new Vector3(1.04f * side, 1.1f, -1.68f), new Vector3(0.08f, 0.5f, 2.4f), mat);
        }

        var heavy = new GameObject("ArmorHeavy").transform;
        heavy.SetParent(car, false);
        foreach (float side in new[] { -1f, 1f })
        {
            Plate(heavy, new Vector3(0.98f * side, 1.2f, 0.15f), new Vector3(0.16f, 1.0f, 1.2f), mat);
            Plate(heavy, new Vector3(1.07f * side, 1.1f, -1.68f), new Vector3(0.16f, 0.7f, 2.5f), mat);
            Plate(heavy, new Vector3(0.93f * side, 0.95f, 1.5f), new Vector3(0.12f, 0.6f, 1.3f), mat);
        }
        Plate(heavy, new Vector3(0f, 0.9f, 2.3f), new Vector3(1.7f, 0.7f, 0.14f), mat);

        light.gameObject.SetActive(false);
        heavy.gameObject.SetActive(false);
        visuals.lightArmor = light.gameObject;
        visuals.heavyArmor = heavy.gameObject;
    }

    static void Plate(Transform parent, Vector3 localPos, Vector3 size, Material mat)
    {
        var plate = Box("Plate", parent, localPos, size, mat);
        Object.DestroyImmediate(plate.GetComponent<Collider>());
    }

    // ---------- Helpers ----------

    static GameObject Box(string name, Transform parent, Vector3 localPos, Vector3 size, Material mat)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = size;
        go.GetComponent<Renderer>().sharedMaterial = mat;
        return go;
    }

    static Material Mat(string name, Color color, Color? emission = null, string shader = "Universal Render Pipeline/Lit", bool transparent = false)
    {
        string path = $"{Root}/Materials/{name}.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(Shader.Find(shader));
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.shader = Shader.Find(shader);
        mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.15f);
        if (emission.HasValue)
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", emission.Value);
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        }
        else
        {
            mat.DisableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", Color.black);
        }
        if (transparent)
        {
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        }
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static T GetOrAdd<T>(GameObject go) where T : Component
    {
        var c = go.GetComponent<T>();
        return c != null ? c : go.AddComponent<T>();
    }

    static void EnsureFolder(string parent, string name)
    {
        if (!AssetDatabase.IsValidFolder($"{parent}/{name}")) AssetDatabase.CreateFolder(parent, name);
    }
}
