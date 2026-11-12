using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Builds the prototype level in the open scene: hilly terrain, walled base with a gate,
// map boundary, the GAZ-AA truck with its weapon mount and the game systems. Safe to run again — it replaces
// what it created before. Menu: Tools > Truck Prototype > Build Scene.
public static class PrototypeSceneBuilder
{
    const string Root = "Assets/Prototype";
    const float MapSize = 6400f;
    const float MapHeight = 30f;
    const float BaseLevel = 13f;      // terrain height (m) that ends up at world y = 0
    // The base is a 1:2 rectangle (BASE_LAYOUT.md): gates in the short (north / south) ends.
    const float BaseInnerX = 128f;    // inner width across the gates
    const float BaseInnerZ = 128f;    // inner length
    const float FlatMarginX = 11f, FlatMarginZ = 11f;   // terrain is flat this far past the inner rectangle (blends over 40 m)
    // Hangar (the garage): drive-through in the middle of the base, doors north and south in line with the gates.
    static readonly Vector3 HangarCenter = Vector3.zero;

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

        foreach (var name in new[] { "Ground", "Obstacles", "Terrain", "Scenery", "Base", "MapBounds", "HiddenTrucks", "GameSystems", "EventSystem" })
        {
            var old = GameObject.Find(name);
            if (old != null) Object.DestroyImmediate(old);
        }
        foreach (var name in new[] { "Turret", "ArmorLight", "ArmorHeavy", "ArmorRoot" })
        {
            var old = car.transform.Find(name);
            if (old != null) Object.DestroyImmediate(old.gameObject);
        }

        // Ant models left over in the scene root by editor tests would stand around the base as ghosts.
        foreach (var root in EditorSceneManager.GetActiveScene().GetRootGameObjects())
            if (root.name.StartsWith("Ant_") && root.GetComponent<AntLimbRig>() != null) Object.DestroyImmediate(root);

        var wallMat = Mat("Wall", new Color(0.55f, 0.55f, 0.52f));
        var padMat = Mat("BasePad", new Color(0.42f, 0.42f, 0.42f));
        var gateMat = Mat("Gate", new Color(0.5f, 0.42f, 0.28f));
        var boundsMat = Mat("MapBounds", new Color(0.3f, 0.28f, 0.26f));
        var armorMat = Mat("Armor", new Color(0.32f, 0.36f, 0.3f));
        var antMat = Mat("Ant", new Color(0.45f, 0.18f, 0.55f));
        var antHitMat = Mat("AntHit", Color.white);
        var projectileMat = Mat("Projectile", new Color(1f, 0.85f, 0.3f), new Color(1f, 0.6f, 0.1f) * 1.5f);
        var flashMat = Mat("MuzzleFlash", new Color(1f, 0.85f, 0.45f), null, "Universal Render Pipeline/Unlit");
        var burstMat = Mat("ShellBurst", new Color(1f, 0.55f, 0.15f), null, "Universal Render Pipeline/Unlit");
        var biomassMat = Mat("Biomass", new Color(0.35f, 1f, 0.45f), new Color(0.2f, 1f, 0.3f) * 1.5f);
        var rangeMat = Mat("RangeRing", new Color(1f, 0.9f, 0.4f), null, "Universal Render Pipeline/Unlit");

        var anthillSettings = LoadOrCreate<AnthillSettings>("AnthillSettings");
        if (!anthillSettings.mapV2Migrated)
        {
            // The map doubled (3200 m): more anthills, ants visible from further away.
            anthillSettings.mapV2Migrated = true;
            anthillSettings.materializeRadius = 280f;
            anthillSettings.enragedRadius = 150f;
            anthillSettings.maxMaterializedAnts = 800;
            anthillSettings.initialAnthills = 14;
            anthillSettings.maxAnthills = 60;
            anthillSettings.initialAnthillSpacing = 300f;
            anthillSettings.baseExclusionRadius = 330f;
            EditorUtility.SetDirty(anthillSettings);
        }
        if (!anthillSettings.mapV3Migrated)
        {
            // The map doubled again (6400 m): more starting towns spread over the whole map, some near the centre.
            anthillSettings.mapV3Migrated = true;
            anthillSettings.initialColonies = 11;
            anthillSettings.nearColonies = 2;
            anthillSettings.colonyNearDistance = new Vector2(520f, 1100f);
            anthillSettings.colonyStartDistance = 1700f;
            anthillSettings.initialHillsPerColony = new Vector2Int(2, 3);
            anthillSettings.nearColonyHills = new Vector2Int(1, 2);
            anthillSettings.maxAnthills = 90;
            EditorUtility.SetDirty(anthillSettings);
        }
        if (!anthillSettings.antsV4Migrated)
        {
            // More ants on the map, bigger and tougher roaming groups (Docs/Design/RUINED_TOWNS_AND_MOUNDS.md).
            anthillSettings.antsV4Migrated = true;
            anthillSettings.initialColonies = 18;
            anthillSettings.nearColonies = 3;
            anthillSettings.initialHillsPerColony = new Vector2Int(3, 4);
            anthillSettings.nearColonyHills = new Vector2Int(1, 3);
            anthillSettings.maxAnthills = 150;
            anthillSettings.startWorkers = new Vector2Int(20, 30);
            anthillSettings.startSoldiers = new Vector2Int(16, 26);
            int[] soldierCap = { 32, 50, 75, 105 }, raidSoldiers = { 18, 25, 35, 50 };
            for (int i = 0; i < anthillSettings.levels.Length && i < 4; i++)
            {
                anthillSettings.levels[i].soldierCap = soldierCap[i];
                anthillSettings.levels[i].raidSoldiers = raidSoldiers[i];
            }
            anthillSettings.workersPerEscort = 2;
            anthillSettings.escortSoldiers = 9;
            anthillSettings.hunterMax = new[] { 3, 4, 6, 8 };
            anthillSettings.maxElites = 20;
            anthillSettings.raidEliteFactor = 2.5f;
            EditorUtility.SetDirty(anthillSettings);
        }
        if (!anthillSettings.ringV5Migrated)
        {
            // Encirclement + scattered single hills (Docs/Design/ANT_ENCIRCLEMENT.md): towns also start closer in, room for the extra hills.
            anthillSettings.ringV5Migrated = true;
            anthillSettings.colonyStartDistance = 1100f;
            anthillSettings.maxAnthills = 220;
            anthillSettings.scatteredHills = 24;
            anthillSettings.scatterMinDistance = 700f;
            EditorUtility.SetDirty(anthillSettings);
        }
        // Dirt heap models of the ants' walls (Blender W01_Mound_*), if they are in the project.
        {
            var mounds = new System.Collections.Generic.List<GameObject>();
            foreach (var n in new[] { "A", "B", "C" })
            {
                var m = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Models/Props/Mounds/W01_Mound_{n}.fbx");
                if (m != null) mounds.Add(m);
            }
            anthillSettings.moundModels = mounds.ToArray();
            anthillSettings.moundWornModel = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/Props/Mounds/W01_Mound_Worn.fbx");
            EditorUtility.SetDirty(anthillSettings);
        }
        if (!anthillSettings.shieldV2Migrated)
        {
            // Shield ants: one big pyramid, a bigger quota per level.
            anthillSettings.shieldV2Migrated = true;
            anthillSettings.shieldQuota = new[] { 0, 6, 15, 28 };
            EditorUtility.SetDirty(anthillSettings);
        }
        var truckDefinition = LoadOrCreate<TruckDefinition>("TruckDefinition");
        var economy = LoadOrCreate<EconomySettings>("EconomySettings");
        var spacerCatalog = BuildSpacerCatalog();
        var catalog = BuildPartCatalog(BuildWeapons());

        var barBgMat = Mat("HealthBarBg", new Color(0.05f, 0.05f, 0.05f), null, "Universal Render Pipeline/Unlit");
        var barFillMat = Mat("HealthBarFill", new Color(0.9f, 0.15f, 0.15f), null, "Universal Render Pipeline/Unlit");

        var terrain = BuildTerrain();
        var defenseSettings = LoadOrCreate<BaseDefenseSettings>("BaseDefenseSettings");
        SetupTowers(defenseSettings);
        var rubbleMat = Mat("Rubble", new Color(0.38f, 0.36f, 0.33f));
        var baseController = BuildBase(padMat, defenseSettings, wallMat, gateMat, rubbleMat);
        BuildMapBounds(boundsMat);
        HiddenTruckBuilder.Build(terrain, CountrysideBuilder.LastLayout);
        // Where the villages are: the ants loot them and settle in them.
        var villageSites = new System.Collections.Generic.List<AnthillSettings.VillageSite>();
        foreach (var v in CountrysideBuilder.LastLayout.villages)
            villageSites.Add(new AnthillSettings.VillageSite { center = v.center, radius = v.length * 0.5f + 40f, houses = v.houses, kind = v.kind });
        anthillSettings.villages = villageSites.ToArray();
        // Points of interest (MAP_POI.md): PoiSystem builds their buildings at runtime from these sites.
        anthillSettings.pois = CountrysideBuilder.PoiSites(CountrysideBuilder.LastLayout);
        EditorUtility.SetDirty(anthillSettings);

        // Truck: start on the hangar turntable facing the door.
        var hangarSpot = baseController.hangar.transform.TransformPoint(baseController.hangar.spotLocal);
        car.transform.SetPositionAndRotation(hangarSpot + Vector3.up * 0.3f, Quaternion.identity);
        var carBody = car.GetComponent<Rigidbody>();
        var entity = BuildTruckModel(car);
        var stats = GetOrAdd<TruckStats>(car);
        stats.definition = truckDefinition;
        var health = GetOrAdd<TruckHealth>(car);
        health.stats = stats;
        var cargo = GetOrAdd<TruckCargo>(car);
        cargo.stats = stats;
        GetOrAdd<TruckFuel>(car);
        var visuals = GetOrAdd<TruckVisuals>(car);
        var weapons = GetOrAdd<TruckWeapons>(car);
        weapons.stats = stats;
        weapons.definition = truckDefinition;
        weapons.spacerCatalog = spacerCatalog;
        var chassis = car.GetComponent<TruckChassis>();
        var start = chassis.variants[0];
        weapons.mountSets = start.mountSets;
        weapons.mounts = start.mountSets[0].mounts;
        weapons.collidersRoot = start.collidersRoot;
        weapons.cabRoofHeight = start.cabRoofHeight;
        var loadout = GetOrAdd<TruckLoadout>(car);
        loadout.catalog = catalog;
        loadout.stats = stats;
        loadout.visuals = visuals;
        loadout.weapons = weapons;
        GetOrAdd<Experience>(car);
        var upgradeVisuals = GetOrAdd<TruckUpgradeVisuals>(car);
        upgradeVisuals.material = Mat("UpgradePlaceholder", Color.white);
        upgradeVisuals.pieceModels = LoadUpgradeModels();
        BuildArmor(car.transform, visuals, armorMat, chassis);
        var tankVisuals = GetOrAdd<FuelTankVisuals>(car);
        tankVisuals.material = upgradeVisuals.material;
        tankVisuals.models = LoadModels("Assets/Models/Trucks/FuelTanks", "FT_");
        GetOrAdd<CarrotRod>(car);
        var ammoVisuals = GetOrAdd<AmmoPackVisuals>(car);
        ammoVisuals.material = upgradeVisuals.material;
        ammoVisuals.models = LoadModels("Assets/Models/Trucks/AmmoPacks", "AP_");

        var systems = new GameObject("GameSystems");
        var ants = systems.AddComponent<AntManager>();
        var game = systems.AddComponent<GameManager>();
        var input = systems.AddComponent<LocalTruckInput>();
        input.game = game;
        var hidden = systems.AddComponent<HiddenTruckSystem>();
        hidden.game = game;
        hidden.baseController = baseController;
        hidden.towBars = HiddenTruckBuilder.LoadTowBars();
        game.hiddenTrucks = hidden;
        var ui = systems.AddComponent<GameUI>();
        var upgrades = systems.AddComponent<UpgradeSystem>();
        var anthills = systems.AddComponent<AnthillSystem>();
        var biomass = systems.AddComponent<BiomassSystem>();
        var minimap = systems.AddComponent<MinimapUI>();
        var bigMap = systems.AddComponent<MinimapUI>();
        var intents = systems.AddComponent<GroupIntentsView>();
        var menu = systems.AddComponent<MenuUI>();
        var garage = systems.AddComponent<GarageUI>();
        var overlay = systems.AddComponent<DebugOverlay>();
        var debugOptions = systems.AddComponent<DebugOptions>();
        var projectiles = systems.AddComponent<ProjectileSystem>();
        projectiles.ants = ants;
        projectiles.anthills = anthills;
        projectiles.tracerMaterial = projectileMat;
        projectiles.flashMaterial = flashMat;
        projectiles.explosionMaterial = burstMat;
        var weaponDebug = systems.AddComponent<WeaponDebugView>();
        weaponDebug.lineMaterial = Mat("DebugLines", Color.white, null, "Sprites/Default");
        debugOptions.game = game;
        var perf = systems.AddComponent<PerfTest>();
        perf.options = debugOptions;
        overlay.perf = perf;
        // Frame timings (CPU main / render thread, GPU) for PerfTest.
        PlayerSettings.enableFrameTimingStats = true;

        ants.settings = anthillSettings;
        ants.terrain = terrain;
        ants.defense = baseController.defense;
        AntAssetBuilder.Build();
        AntAssetBuilder.SetupAnthillLevels(anthillSettings);
        ants.roles = AntAssetBuilder.BuildRoles();
        ants.lootPrefabs = AntAssetBuilder.LootPrefabs();
        ants.cubeMaterial = antMat;
        ants.cubeHitMaterial = antHitMat;

        anthills.settings = anthillSettings;
        anthills.ants = ants;
        anthills.terrain = terrain;
        anthills.baseController = baseController;

        baseController.economy = economy;

        biomass.economy = economy;
        biomass.material = biomassMat;

        var ringGo = new GameObject("RangeIndicator", typeof(LineRenderer));
        ringGo.transform.SetParent(systems.transform, false);
        var line = ringGo.GetComponent<LineRenderer>();
        line.sharedMaterial = rangeMat;
        line.widthMultiplier = 0.25f;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        var ring = ringGo.AddComponent<RangeIndicator>();
        ring.weapons = weapons;
        ring.stats = stats;

        // Camera: higher and further back so the swarm around the truck is visible.
        CameraFollow follow = null;
        var cam = Camera.main;
        if (cam != null)
        {
            cam.farClipPlane = 2200f;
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

        game.localTruck = entity;
        game.rangeIndicator = ringGo;
        game.upgrades = upgrades;
        game.ants = ants;
        game.anthills = anthills;
        game.biomass = biomass;
        game.baseController = baseController;
        game.economy = economy;
        game.anthillSettings = anthillSettings;
        game.ui = ui;
        game.menu = menu;
        game.garage = garage;
        game.cameraFollow = follow;

        ui.game = game;
        ui.baseController = baseController;
        ui.ants = ants;

        menu.game = game;

        garage.game = game;
        garage.baseController = baseController;
        garage.catalog = catalog;

        upgrades.game = game;
        upgrades.ui = ui;

        bigMap.game = game;
        bigMap.terrain = terrain;
        bigMap.anthills = anthills;
        bigMap.settings = anthillSettings;
        bigMap.fullMap = true;
        bigMap.size = 900f;
        intents.anthills = anthills;
        intents.lineMaterial = weaponDebug.lineMaterial;

        minimap.game = game;
        minimap.terrain = terrain;
        minimap.anthills = anthills;
        minimap.settings = anthillSettings;

        overlay.game = game;
        overlay.ants = ants;
        overlay.anthills = anthills;
        overlay.settings = anthillSettings;
        overlay.options = debugOptions;

        // The splat maps (roads, fields) are written once more at the very end: this is what survives the save.
        terrain.terrainData.SetAlphamaps(0, 0, lastAlphamaps);
        terrain.terrainData.SyncTexture(TerrainData.AlphamapTextureName);
        FoliageBaker.Bake(terrain.terrainData);   // grass/crop/bush prototypes as assets: the only kind a player draws
        EditorUtility.SetDirty(terrain.terrainData);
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

    // ---------- Weapons (blenderAgentDirectory/weapons_mounts_spec.json + balance from the design doc) ----------

    struct WeaponSpec
    {
        public string id, name, model, spacerClass, projectile;
        public float reach, damage, rate, range, spread, turn, speed, tracer, width, flash, recoil;
        public int pellets;
        public float falloffStart, falloffEnd, falloffMin, splash, piercing, knockback;
        public int pierceTargets;       // WeaponDefinition.pierceTargets (cannonballs)
        public string twinModel;       // null = no twin version exists (no model)
        public string twinClass;        // spacer class of the twin when it differs from the single's
        public string quadModel, quadClass;   // x4 launcher (RPG-7, Fagot, Kornet): 2x2 tubes, fired together
        public bool podTwin;            // multi-tube pod: the x2 is a second pod (model <name>_x2), the two fire in turn at double rate instead of as a salvo
        public float minMass;           // WeaponDefinition.minChassisMassKg
        public int blockAmmo;           // WeaponDefinition.ammoBlockMask
        // Rocket weapons (HEAVY_ROCKET_WEAPONS.md): the model is a generated prefab (RocketWeaponModels), not an FBX.
        public bool generated, rocket;
        public WeaponDefinition.Guidance guidance;
        public float turnRate, cone, reload, spin, caliber;
        public int mag;
        public bool salvo;
        public float yawDeg, pitchDeg;   // turret rotation, degrees per second (0 = old turn multiplier)
        public float coaxDamage, coaxRate; public int coaxCount, coaxMag; public float coaxReload;   // ZU-23: coaxial 7.62 PKT per barrel (GUN_FAMILIES.md)
    }

    // Rockets burst on impact, so explosive / piercing packs are refused (like shells).
    const int RocketBlock = (1 << (int)AmmoType.Explosive) | (1 << (int)AmmoType.Piercing);


    struct Fam
    {
        public string id, name, prefix, projectile, cls;
        public int baseBarrels;      // 2 for the Maxim (no single), else 1
        public int mag;              // magazine of the base tier
        public float reload, rate, damage, range, spread, speed, tracer, width, flash, recoil, reach, caliber, splash, piercing, yaw, pitch;
        public bool coax;
        public int pellets;   // 0 = 1 (shotgun families)
        public float falloffStart, falloffEnd, falloffMin, knockback;
    }

    // Second pod beside the first: both fire in turn, so the rate and the magazine double (no salvo of 2 x 16 rockets).
    static WeaponSpec PodTwin(WeaponSpec single)
    {
        var twin = single;
        twin.id = single.id + "_twin";
        twin.name = single.name + " сдвоенный";
        twin.model = single.twinModel;
        twin.spacerClass = single.twinClass;
        twin.rate = single.rate * 2f;
        twin.mag = single.mag * 2;
        twin.spread = single.spread * 1.15f;
        twin.turn = single.turn * 0.9f;
        twin.recoil = single.recoil * 1.2f;
        return twin;
    }

    static string UpClass(string c) => c == "S" ? "M" : c == "M" ? "L" : "XL";

    static System.Collections.Generic.IEnumerable<WeaponSpec> GunFamilies()
    {
        int blk = (1 << (int)AmmoType.Explosive) | (1 << (int)AmmoType.Piercing);
        var fams = new[]
        {
            // Pump shotgun: cheap tier (the old SPAS price). Slower than the SPAS (pump delay), tighter cone, longer range and later damage cut-off (longer barrel).
            new Fam { id = "pump12", name = "Помповое ружьё 12 к.", prefix = "G11_Pump", projectile = "P01_Pellet", cls = "S", baseBarrels = 1, mag = 8, reload = 2.8f, rate = 1.25f, damage = 3.6f, pellets = 8, range = 46f, spread = 7f, speed = 70f, tracer = 0.5f, width = 0.05f, flash = 0.8f, recoil = 0.2f, reach = 1.05f, caliber = 8f, yaw = 60f, pitch = 45f, falloffStart = 8f, falloffEnd = 40f, falloffMin = 0.3f, knockback = 0.8f },
            new Fam { id = "maxim", name = "Пулемёт «Максим» 7,62 мм", prefix = "G01_Maxim", projectile = "P03_Bullet_Minigun", cls = "S", baseBarrels = 2, mag = 250, reload = 5f, rate = 10f, damage = 2f, range = 30f, spread = 4f, speed = 120f, tracer = 1.2f, width = 0.06f, flash = 0.35f, recoil = 0.04f, reach = 0.95f, caliber = 7.62f, yaw = 60f, pitch = 45f },
            new Fam { id = "dshk", name = "ДШК 12,7 мм", prefix = "G02_DShK", projectile = "P02_Bullet_HMG", cls = "S", baseBarrels = 1, mag = 50, reload = 4f, rate = 10f, damage = 6f, range = 30f, spread = 4.5f, speed = 120f, tracer = 1.6f, width = 0.08f, flash = 0.45f, recoil = 0.06f, reach = 1.3f, caliber = 12.7f, yaw = 60f, pitch = 45f },
            new Fam { id = "gun72k", name = "Пушка 72-К 25 мм", prefix = "G03_72K", projectile = "P04_Shell_20mm", cls = "M", baseBarrels = 1, mag = 15, reload = 3f, rate = 4f, damage = 18f, range = 35f, spread = 3f, speed = 110f, tracer = 1.8f, width = 0.16f, flash = 0.7f, recoil = 0.18f, reach = 1.8f, caliber = 25f, piercing = 0.2f, yaw = 45f, pitch = 34f },
            new Fam { id = "kpvt", name = "КПВТ 14,5 мм", prefix = "G04_KPVT", projectile = "P02_Bullet_HMG", cls = "M", baseBarrels = 1, mag = 150, reload = 5f, rate = 10f, damage = 9f, range = 32f, spread = 4f, speed = 125f, tracer = 1.8f, width = 0.09f, flash = 0.55f, recoil = 0.08f, reach = 1.5f, caliber = 14.5f, yaw = 45f, pitch = 34f },
            new Fam { id = "gun61k", name = "Пушка 61-К 37 мм", prefix = "G05_61K", projectile = "P05_Shell_30mm", cls = "L", baseBarrels = 1, mag = 10, reload = 2.5f, rate = 160f / 60f, damage = 34f, range = 40f, spread = 2.2f, speed = 95f, tracer = 2.2f, width = 0.24f, flash = 1.2f, recoil = 0.35f, reach = 2.3f, caliber = 37f, splash = 2.5f, yaw = 35f, pitch = 26f },
            new Fam { id = "zu23", name = "ЗУ-23 23 мм + ПКТ", prefix = "G06_ZU23", projectile = "P04_Shell_20mm", cls = "M", baseBarrels = 1, mag = 50, reload = 6f, rate = 800f / 60f, damage = 12f, range = 35f, spread = 3.2f, speed = 115f, tracer = 1.8f, width = 0.15f, flash = 0.7f, recoil = 0.15f, reach = 1.7f, caliber = 23f, piercing = 0.2f, yaw = 45f, pitch = 34f, coax = true },
            new Fam { id = "zk453", name = "Пушка ЗК453 30 мм", prefix = "G07_ZK453", projectile = "P05_Shell_30mm", cls = "M", baseBarrels = 1, mag = 50, reload = 5f, rate = 450f / 60f, damage = 22f, range = 40f, spread = 2.4f, speed = 100f, tracer = 2f, width = 0.2f, flash = 1f, recoil = 0.28f, reach = 2.0f, caliber = 30f, splash = 2f, yaw = 45f, pitch = 34f },
            new Fam { id = "s68", name = "Пушка С-68 57 мм", prefix = "G08_S68", projectile = "P06_Shell_50mm", cls = "L", baseBarrels = 1, mag = 12, reload = 4f, rate = 2f, damage = 100f, range = 40f, spread = 1.8f, speed = 100f, tracer = 2.4f, width = 0.28f, flash = 1.4f, recoil = 0.45f, reach = 3.4f, caliber = 57f, splash = 3.5f, yaw = 35f, pitch = 26f },
            new Fam { id = "azp23", name = "АЗП-23 23 мм", prefix = "G09_AZP23", projectile = "P04_Shell_20mm", cls = "M", baseBarrels = 1, mag = 500, reload = 8f, rate = 850f / 60f, damage = 12f, range = 35f, spread = 3.4f, speed = 115f, tracer = 1.8f, width = 0.15f, flash = 0.7f, recoil = 0.14f, reach = 1.6f, caliber = 23f, piercing = 0.2f, yaw = 49f, pitch = 42f },
            new Fam { id = "gun2a11", name = "Пушка 2А11 37 мм", prefix = "G10_2A11", projectile = "P05_Shell_30mm", cls = "L", baseBarrels = 1, mag = 270, reload = 8f, rate = 500f / 60f, damage = 28f, range = 40f, spread = 2.6f, speed = 95f, tracer = 2.2f, width = 0.24f, flash = 1.2f, recoil = 0.3f, reach = 2.1f, caliber = 37f, splash = 2.5f, yaw = 42f, pitch = 28f },
        };
        foreach (var f in fams)
        {
            int[] counts = f.baseBarrels == 2 ? new[] { 2, 4 } : new[] { 1, 2, 4 };
            foreach (int n in counts)
            {
                string suffix = n == f.baseBarrels ? "" : n == 2 ? "_twin" : "_quad";
                float tier = f.baseBarrels == 2 ? n / 2f : n;   // magazine multiplier vs the base tier
                var w = new WeaponSpec
                {
                    id = f.id + suffix, name = f.name + (n == 2 && f.baseBarrels == 1 ? " ×2" : n == 4 ? " ×4" : ""), model = $"{f.prefix}_x{n}", generated = true, projectile = f.projectile,
                    spacerClass = n == 4 ? UpClass(f.cls) : f.cls, reach = f.reach, damage = f.damage, pellets = Mathf.Max(1, f.pellets), falloffStart = f.falloffStart, falloffEnd = f.falloffEnd, falloffMin = f.falloffMin, knockback = f.knockback, rate = f.rate, salvo = n > 1, range = f.range, spread = f.spread * (n == 1 ? 1f : 1.1f),
                    turn = 1f, yawDeg = f.yaw, pitchDeg = f.pitch, speed = f.speed, tracer = f.tracer, width = f.width, flash = f.flash, recoil = f.recoil * (n == 1 ? 1f : 1.2f),
                    splash = f.splash, piercing = f.piercing, caliber = f.caliber, mag = Mathf.RoundToInt(f.mag * tier), reload = f.reload * (n == 4 ? 1.3f : n == 2 && f.baseBarrels == 1 ? 1.15f : 1f),
                    blockAmmo = f.splash > 0f ? blk : 0,
                };
                if (f.coax) { w.coaxCount = n; w.coaxDamage = 2.4f; w.coaxRate = 700f / 60f; w.coaxMag = 250 * n; w.coaxReload = 6f; }
                yield return w;
            }
        }
    }

    static WeaponDefinition[] BuildWeapons()
    {
        EnsureFolder(Root, "Weapons");
        RocketWeaponModels.BuildAll();
        GunBaseBuilder.BuildAll();
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);   // prefabs saved above still point at the meshes that were just re-created
        var specs = new[]
        {
            new WeaponSpec { id = "spas12", mag = 12, reload = 2.5f, name = "SPAS-12", projectile = "P01_Pellet", model = "W01_SPAS12", twinModel = "W02_SPAS12_Twin", quadModel = "W21_SPAS12_Quad", spacerClass = "S", reach = 0.87f,
                damage = 2.4f, pellets = 8, rate = 2.5f, range = 40f, spread = 10f, turn = 1.5f, speed = 70f, tracer = 0.5f, width = 0.05f, flash = 0.8f, recoil = 0.15f,
                falloffStart = 6f, falloffEnd = 35f, falloffMin = 0.3f, knockback = 0.7f },
            // ---- Guns from Docs/Design/NEW_GUNS.md (damage x rate = DPS: minigun 72, 50 mm 108, canister 144 at point blank, 80 mm 144, 122 mm 176, 152 mm 240;
            // the shells add a burst, heavy ones are slow to turn). Spread = hand-set base x1.5 (the non-SPAS rule).
            new WeaponSpec { id = "minigun", mag = 500, reload = 4.0f, name = "Миниган", projectile = "P03_Bullet_Minigun", model = "W05_Minigun", twinModel = "W06_Minigun_Twin", spacerClass = "S", reach = 0.62f,
                damage = 2f, pellets = 1, rate = 50f, range = 30f, spread = 6f, turn = 0.9f, speed = 130f, tracer = 1.4f, width = 0.07f, flash = 0.4f, recoil = 0.04f },
            // Ship cannon (Docs/Design/SHIP_CANNON.md): a slow iron ball that rams through a crowd and throws it back; no splash.
            new WeaponSpec { id = "shipcannon", mag = 4, reload = 4f, name = "Корабельная пушка", projectile = "P11_Cannonball", model = "W13_Naval_Canister", twinModel = "W24_Naval_Canister_Twin", quadModel = "W25_Naval_Canister_Quad", quadClass = "XL", spacerClass = "L", reach = 1.27f,
                damage = 190f, pellets = 1, rate = 0.7f, range = 40f, spread = 1.5f, turn = 0.6f, speed = 55f, tracer = 0.5f, width = 0.36f, flash = 1.5f, recoil = 0.6f,
                knockback = 14f, pierceTargets = 8, caliber = 100f, minMass = 6000f },
            new WeaponSpec { id = "gun80", mag = 12, reload = 3.5f, name = "Орудие 80 мм", projectile = "P08_Shell_80mm", model = "W14_Gun_80mm", twinModel = "W15_Gun_80mm_Twin", quadModel = "W20_Gun_80mm_Quad", quadClass = "XL", spacerClass = "L", reach = 3.3f,
                damage = 120f, pellets = 1, rate = 1.6f, range = 40f, spread = 1.5f, turn = 0.4f, speed = 95f, tracer = 2.6f, width = 0.32f, flash = 1.6f, recoil = 0.6f,
                splash = 4f, minMass = 6000f, blockAmmo = (1 << (int)AmmoType.Explosive) | (1 << (int)AmmoType.Piercing) },
            new WeaponSpec { id = "howitzer122", mag = 8, reload = 4.5f, name = "Гаубица 122 мм", projectile = "P09_Shell_122mm", model = "W16_Howitzer_122mm", twinModel = "W17_Howitzer_122mm_Twin", quadModel = "W22_Howitzer_122mm_Quad", spacerClass = "XL", reach = 4.28f,
                damage = 320f, pellets = 1, rate = 0.8f, range = 40f, spread = 1.2f, turn = 0.28f, speed = 85f, tracer = 3f, width = 0.4f, flash = 2.2f, recoil = 0.9f,
                splash = 5f, minMass = 7000f, blockAmmo = (1 << (int)AmmoType.Explosive) | (1 << (int)AmmoType.Piercing) },
            new WeaponSpec { id = "howitzer152", mag = 5, reload = 5.5f, name = "Гаубица 152 мм", projectile = "P10_Shell_152mm", model = "W18_Howitzer_152mm", twinModel = "W19_Howitzer_152mm_Twin", quadModel = "W23_Howitzer_152mm_Quad", spacerClass = "XL", reach = 5.17f,
                damage = 700f, pellets = 1, rate = 0.5f, range = 40f, spread = 1.2f, turn = 0.21f, speed = 80f, tracer = 3.4f, width = 0.5f, flash = 2.8f, recoil = 1.2f,
                splash = 7f, minMass = 10000f, blockAmmo = (1 << (int)AmmoType.Explosive) | (1 << (int)AmmoType.Piercing) },
            // ---- Rocket pods, launchers, guided missiles and the rotary cannon (Docs/Design/HEAVY_ROCKET_WEAPONS.md).
            // 'rate' = shots (tubes) per second while the magazine lasts, then 'reload' seconds pause.
            new WeaponSpec { id = "rocket_pod_5", name = "Блок «УБ-16» (С-5)", projectile = "PR_Rocket_S", model = "R01_Pod_RK5", generated = true, spacerClass = "S", reach = 1.0f,
                damage = 26f, pellets = 1, rate = 8f, range = 60f, spread = 5f, turn = 0.8f, speed = 85f, tracer = 0.5f, width = 0.1f, flash = 0.5f, recoil = 0.05f,
                splash = 2.6f, minMass = 3000f, blockAmmo = RocketBlock, rocket = true, caliber = 57f, mag = 16, reload = 4.5f , podTwin = true },   // UB-16-57: 16 x S-5
            new WeaponSpec { id = "rpg_single", name = "РПГ-7", projectile = "PR_Grenade", model = "R02_Launcher_Bur", twinModel = "R20_Twin_RPG7", twinClass = "M", quadModel = "R21_Quad_RPG7", quadClass = "L", generated = true, spacerClass = "S", reach = 1.3f,
                damage = 160f, pellets = 1, rate = 5f, range = 60f, spread = 1.5f, turn = 0.9f, speed = 75f, tracer = 0.8f, width = 0.12f, flash = 1.0f, recoil = 0.35f,
                splash = 4.5f, minMass = 3000f, blockAmmo = RocketBlock, rocket = true, caliber = 85f, mag = 1, reload = 1.2f },
            new WeaponSpec { id = "rocket_pod_8", name = "Блок «С-8» (20)", projectile = "PR_Rocket_M", model = "R03_Pod_RK8", generated = true, spacerClass = "M", reach = 1.4f,
                damage = 65f, pellets = 1, rate = 6f, range = 60f, spread = 4f, turn = 0.7f, speed = 90f, tracer = 0.9f, width = 0.14f, flash = 0.8f, recoil = 0.1f,
                splash = 4.2f, minMass = 4000f, blockAmmo = RocketBlock, rocket = true, caliber = 80f, mag = 20, reload = 5.4f , podTwin = true },
            new WeaponSpec { id = "rocket_pod_13", name = "Блок «С-13» (5)", projectile = "PR_Rocket_L", model = "R05_Pod_RK13", generated = true, spacerClass = "M", reach = 1.9f,
                damage = 340f, pellets = 1, rate = 2.5f, range = 60f, spread = 3f, turn = 0.6f, speed = 95f, tracer = 1.2f, width = 0.18f, flash = 1.2f, recoil = 0.2f,
                splash = 6.3f, minMass = 6000f, blockAmmo = RocketBlock, rocket = true, caliber = 130f, mag = 5, reload = 6.3f , podTwin = true },
            new WeaponSpec { id = "rocket_block_16", name = "9М120 «Атака»", projectile = "PR_Missile", model = "R06_Block_UR16", generated = true, spacerClass = "L", reach = 1.5f,
                damage = 170f, pellets = 1, rate = 4f, range = 60f, spread = 2f, turn = 0.6f, speed = 95f, tracer = 1.2f, width = 0.16f, flash = 1.0f, recoil = 0.15f,
                splash = 5f, minMass = 7000f, blockAmmo = RocketBlock, rocket = true, caliber = 130f, guidance = WeaponDefinition.Guidance.Homing, turnRate = 42f, cone = 35f, mag = 8, reload = 6.5f , podTwin = true },
            new WeaponSpec { id = "atgm_topattack", name = "9К127 «Вихрь»", projectile = "PR_Missile", model = "R07_Launcher_Garpiya", generated = true, spacerClass = "M", reach = 1.3f,
                damage = 240f, pellets = 1, rate = 4f, range = 60f, spread = 1f, turn = 0.65f, speed = 65f, tracer = 1.2f, width = 0.16f, flash = 1.2f, recoil = 0.25f,
                splash = 4.5f, minMass = 6000f, blockAmmo = RocketBlock, rocket = true, caliber = 130f, mag = 8, reload = 7.2f, guidance = WeaponDefinition.Guidance.Homing, turnRate = 55f, cone = 45f, podTwin = true },
            new WeaponSpec { id = "rail_missiles", name = "9К135 «Корнет»", projectile = "PR_Missile", model = "R08_Rails_Yastreb", twinModel = "R18_Twin_Kornet", twinClass = "L", quadModel = "R23_Quad_Kornet", quadClass = "XL", generated = true, spacerClass = "M", reach = 1.3f,
                damage = 580f, pellets = 1, rate = 1f, range = 60f, spread = 1f, turn = 0.6f, speed = 100f, tracer = 1.4f, width = 0.18f, flash = 1.4f, recoil = 0.3f,
                splash = 6f, minMass = 6000f, blockAmmo = RocketBlock, rocket = true, caliber = 152f, guidance = WeaponDefinition.Guidance.Homing, turnRate = 50f, cone = 35f, mag = 1, reload = 1.3f },
            new WeaponSpec { id = "atgm_fagot", name = "9К111 «Фагот»", projectile = "PR_Missile", model = "R17_Launcher_Fagot", twinModel = "R19_Twin_Fagot", twinClass = "M", quadModel = "R22_Quad_Fagot", quadClass = "L", generated = true, spacerClass = "S", reach = 1.1f,
                damage = 330f, pellets = 1, rate = 1f, range = 60f, spread = 1f, turn = 0.7f, speed = 85f, tracer = 1.0f, width = 0.14f, flash = 1.0f, recoil = 0.2f,
                splash = 4.5f, minMass = 3000f, blockAmmo = RocketBlock, rocket = true, caliber = 120f, guidance = WeaponDefinition.Guidance.Homing, turnRate = 50f, cone = 35f, mag = 1, reload = 1.8f },
            new WeaponSpec { id = "rocket_pod_24", name = "Блок «С-24» (2)", projectile = "PR_Rocket_XL", model = "R10_Pod_RK24", generated = true, spacerClass = "XL", reach = 2.6f,
                damage = 720f, pellets = 1, rate = 0.8f, range = 60f, spread = 2.5f, turn = 0.42f, speed = 90f, tracer = 2f, width = 0.3f, flash = 2f, recoil = 0.7f,
                splash = 9.5f, minMass = 8000f, blockAmmo = RocketBlock, rocket = true, caliber = 240f, mag = 2, reload = 4.5f , podTwin = true },
            new WeaponSpec { id = "rocket_block_12", name = "9К58 «Смерч»", projectile = "PR_Rocket_Smerch", model = "R09_Block_Smerch12", generated = true, spacerClass = "XL", reach = 4.3f,
                damage = 650f, pellets = 1, rate = 1.5f, range = 60f, spread = 5f, turn = 0.34f, speed = 105f, tracer = 2.2f, width = 0.3f, flash = 2f, recoil = 0.8f,
                splash = 15f, minMass = 12000f, blockAmmo = RocketBlock, rocket = true, caliber = 300f, mag = 12, reload = 12.5f },
            // Light many-rocket pod (S-5/UB-32 class) for any truck, and the MLRS family (BM-13, BM-21, TOS-1A, 9K57 Uragan, 9K58 Smerch).
            new WeaponSpec { id = "rocket_pod_32", name = "Блок «УБ-32» (С-5)", projectile = "PR_Rocket_S", model = "R12_Pod_UB32", generated = true, spacerClass = "S", reach = 0.6f,
                damage = 12f, pellets = 1, rate = 12f, range = 60f, spread = 7f, turn = 0.9f, speed = 80f, tracer = 0.4f, width = 0.08f, flash = 0.4f, recoil = 0.03f,
                splash = 2f, minMass = 0f, blockAmmo = RocketBlock, rocket = true, caliber = 57f, mag = 32, reload = 4.5f , podTwin = true },
            new WeaponSpec { id = "mlrs_bm13", name = "БМ-13 «Катюша»", projectile = "PR_Rocket_Kat", model = "R13_Rails_BM13", generated = true, spacerClass = "L", reach = 3.4f,
                damage = 165f, pellets = 1, rate = 4f, range = 60f, spread = 5f, turn = 0.5f, speed = 90f, tracer = 1.2f, width = 0.16f, flash = 1.2f, recoil = 0.2f,
                splash = 6.3f, minMass = 6000f, blockAmmo = RocketBlock, rocket = true, caliber = 132f, mag = 16, reload = 9f },
            new WeaponSpec { id = "mlrs_bm21", name = "БМ-21 «Град»", projectile = "PR_Rocket_Grad", model = "R14_Pod_BM21", generated = true, spacerClass = "L", reach = 2.5f,
                damage = 95f, pellets = 1, rate = 8f, range = 60f, spread = 6f, turn = 0.45f, speed = 90f, tracer = 0.9f, width = 0.14f, flash = 0.9f, recoil = 0.12f,
                splash = 5f, minMass = 7000f, blockAmmo = RocketBlock, rocket = true, caliber = 122f, mag = 40, reload = 11.5f },
            new WeaponSpec { id = "mlrs_tos1a", name = "ТОС-1А «Буратино»", projectile = "PR_Rocket_TOS", model = "R15_Block_TOS1A", generated = true, spacerClass = "XL", reach = 2.8f,
                damage = 450f, pellets = 1, rate = 2.5f, range = 60f, spread = 3f, turn = 0.4f, speed = 85f, tracer = 1.8f, width = 0.26f, flash = 1.8f, recoil = 0.5f,
                splash = 11.5f, minMass = 10000f, blockAmmo = RocketBlock, rocket = true, caliber = 220f, mag = 24, reload = 13.5f },
            new WeaponSpec { id = "mlrs_uragan", name = "9К57 «Ураган»", projectile = "PR_Rocket_Uragan", model = "R16_Pod_Uragan", generated = true, spacerClass = "XL", reach = 3.7f,
                damage = 360f, pellets = 1, rate = 3f, range = 60f, spread = 4f, turn = 0.38f, speed = 95f, tracer = 1.8f, width = 0.26f, flash = 1.8f, recoil = 0.6f,
                splash = 10.5f, minMass = 11000f, blockAmmo = RocketBlock, rocket = true, caliber = 220f, mag = 16, reload = 9f },
            // Endgame: rotary 20 mm, 60 rounds/s = 540 DPS point blank (strongest single-target gun), KrAZ-class chassis only.
            new WeaponSpec { id = "rotary_burya", mag = 600, reload = 5.0f, name = "Шестиствол «Буря-6»", projectile = "P04_Shell_20mm", model = "R11_Rotary_Burya6", generated = true, spacerClass = "XL", reach = 1.9f,
                damage = 9f, pellets = 1, rate = 60f, range = 40f, spread = 4f, turn = 0.6f, speed = 140f, tracer = 2f, width = 0.14f, flash = 0.9f, recoil = 0.05f,
                minMass = 10000f, caliber = 25f, spin = 1800f },
        };

        // ---- Gun families G01-G10 (Docs/Design/GUN_FAMILIES.md): x1 / x2 / x4 of one gun share a turret and ammo type.
        // rate is the shots/s of the whole gun; x2/x4 fire every barrel together (WeaponDefinition.salvo), so they use n rounds per shot and the magazine scales with n. Maxim starts doubled (x2 = base).
        var famList = new System.Collections.Generic.List<WeaponSpec>(specs);
        famList.AddRange(GunFamilies());
        specs = famList.ToArray();
        // Twin versions: same mount, two barrels firing alternately, so the fire rate is doubled.
        var all = new System.Collections.Generic.List<WeaponSpec>(specs);
        foreach (var single in specs)
        {
            if (single.quadModel != null)
            {
                var quad = single;
                quad.id = single.id + "_quad";
                quad.name = single.name + " счетверённый";
                quad.model = single.quadModel;
                quad.spacerClass = single.quadClass ?? UpClass(single.twinClass ?? single.spacerClass);
                quad.salvo = true;
                quad.mag = single.mag * 4;
                quad.spread = single.spread * 1.3f;
                quad.turn = single.turn * 0.8f;
                quad.recoil = single.recoil * 1.5f;
                all.Add(quad);
            }
            if (single.twinModel == null && single.podTwin)
            {
                var t = single; t.twinModel = single.model + "_x2"; t.twinClass = UpClass(single.spacerClass); all.Add(PodTwin(t));
                var q = single; q.id = single.id + "_quad"; q.name = single.name + " счетверённый"; q.model = single.model + "_x4";
                q.spacerClass = UpClass(t.twinClass); q.rate = single.rate * 4f; q.mag = single.mag * 4; q.spread = single.spread * 1.3f; q.turn = single.turn * 0.8f; q.recoil = single.recoil * 1.5f;
                all.Add(q); continue;
            }
            if (single.twinModel == null) continue;
            var twin = single;
            twin.id = single.id + "_twin";
            twin.name = single.name + " сдвоенный";
            twin.model = single.twinModel;
            if (single.twinClass != null) twin.spacerClass = single.twinClass;
            twin.rate = single.rate;   // a twin is one extra barrel firing together (salvo), not a faster gun
            twin.salvo = true;
            twin.mag = single.mag * 2;
            twin.spread = single.spread * 1.15f;
            twin.turn = single.turn * 0.9f;
            twin.recoil = single.recoil * 1.2f;
            all.Add(twin);
        }
        specs = all.ToArray();
        // Only rockets carry the explosive trait; every other gun is plain (blast and piercing come from ammo packs).
        for (int i = 0; i < specs.Length; i++)
            if (!specs[i].rocket) { specs[i].splash = 0f; specs[i].piercing = 0f; specs[i].blockAmmo = 0; }
        var result = new WeaponDefinition[specs.Length];
        for (int i = 0; i < specs.Length; i++)
        {
            var w = specs[i];
            string path = $"{Root}/Weapons/{w.id}.asset";
            var def = AssetDatabase.LoadAssetAtPath<WeaponDefinition>(path);
            if (def == null)
            {
                // Balance values only on creation, so tuning in the inspector survives rebuilds.
                def = ScriptableObject.CreateInstance<WeaponDefinition>();
                def.damage = w.damage;
                def.pellets = w.pellets;
                def.fireRate = w.rate;
                def.range = w.range;
                def.spread = w.spread;
                def.turnSpeedMultiplier = w.turn;
                def.projectileSpeed = w.speed;
                def.tracerLength = w.tracer;
                def.tracerWidth = w.width;
                def.muzzleFlashSize = w.flash;
                def.recoil = w.recoil;
                def.falloffStart = w.falloffStart;
                def.falloffEnd = w.falloffEnd;
                def.falloffMinFactor = w.falloffEnd > 0f ? w.falloffMin : 1f;
                def.splashRadius = w.splash;
                def.knockback = w.knockback;
                AssetDatabase.CreateAsset(def, path);
            }
            // Model and mounting data always follow the spec.
            def.minChassisMassKg = w.minMass;
            def.ammoBlockMask = w.blockAmmo;
            def.piercingChance = w.piercing;   // always follows the spec (assets built before this field existed get it too)
            def.pierceTargets = w.pierceTargets;
            if (!w.rocket) def.splashRadius = 0f;   // no innate blast outside rockets
            else if (w.caliber > 0f) def.splashRadius = Mathf.Round(w.caliber * 0.032f * 10f) / 10f;   // rocket blast radius = 0.032 m per mm of caliber (ROCKET_BLAST.md)
            def.id = w.id;
            def.displayName = w.name;
            def.model = AssetDatabase.LoadAssetAtPath<GameObject>(w.generated ? $"{RocketWeaponModels.Dir}/{w.model}.prefab" : $"Assets/Models/Weapons/{w.model}.fbx");
            var gunPrefab = w.generated ? null : AssetDatabase.LoadAssetAtPath<GameObject>(GunBaseBuilder.PrefabPath(w.model));   // Blender gun with its own base
            if (gunPrefab != null) def.model = gunPrefab;
            def.projectileModel = AssetDatabase.LoadAssetAtPath<GameObject>(w.projectile.StartsWith("PR_") ? $"{RocketWeaponModels.Dir}/{w.projectile}.prefab" : $"Assets/Models/Projectiles/{w.projectile}.fbx");
            // Rocket fields always follow the spec; caliber only fills an empty value so inspector tuning survives.
            def.rocket = w.rocket;
            def.guidance = w.guidance;
            def.guideTurnRate = w.turnRate > 0f ? w.turnRate : def.guideTurnRate;
            def.guideCone = w.cone > 0f ? w.cone : def.guideCone;
            def.magazine = w.mag;
            def.reloadTime = w.reload > 0f ? w.reload : def.reloadTime;
            def.spinSpeed = w.spin;
            def.salvo = w.salvo;
            if (w.rocket) def.turnSpeedMultiplier = w.turn;   // rocket turret speed always follows the spec (2026-11-10 retune)
            if (w.yawDeg > 0f)   // explicit turret rotation (GUN_FAMILIES.md); follows the spec on every rebuild
            {
                def.fireRate = w.rate; def.baseTurnSpeed = w.yawDeg; def.turnSpeedMultiplier = 1f; def.pitchSpeedFactor = w.pitchDeg / w.yawDeg;
                def.coaxCount = w.coaxCount; def.coaxDamage = w.coaxDamage; def.coaxRate = w.coaxRate; def.coaxMagazine = w.coaxMag; def.coaxReload = w.coaxReload;
                def.minElevation = -25f; def.maxElevation = 85f;
            }
            if (w.caliber > 0f && def.caliberMm <= 0f) def.caliberMm = w.caliber;
            def.spacerClass = w.spacerClass;
            def.barrelReach = w.reach;
            FillMountData(def, w.model);
            EditorUtility.SetDirty(def);
            result[i] = def;
        }
        return result;
    }

    // Axis height, swept profile and pedestal radius from the model: the model is only the rotating cradle (y = 0 at its
    // foot), the fixed pedestal under it is WeaponStand. Also used by the gun model rebuild without a scene rebuild.
    public static void FillMountData(WeaponDefinition def, string modelName)
    {
        var root = def.model.transform;
        var yaw = TruckWeapons.FindDeep(root, modelName + "_Yaw");
        var pitch = TruckWeapons.FindDeep(root, modelName + "_Pitch");
        def.barrelAxisHeight = pitch != null ? root.InverseTransformPoint(pitch.position).y : 1.65f;
        def.baseProfile = WeaponClearance.SweptProfile(yaw.GetComponent<MeshFilter>().sharedMesh, root.worldToLocalMatrix * yaw.localToWorldMatrix);
        def.standRadius = FootRadius(yaw.GetComponent<MeshFilter>().sharedMesh, root.worldToLocalMatrix * yaw.localToWorldMatrix);
        EditorUtility.SetDirty(def);
    }

    // Widest vertex within 4 cm of the cradle's foot (its turntable disc or pintle post): the pedestal's bearing ring.
    static float FootRadius(Mesh mesh, Matrix4x4 toRoot)
    {
        var v = mesh.vertices;
        float minY = float.MaxValue, r = 0f;
        foreach (var p in v) minY = Mathf.Min(minY, toRoot.MultiplyPoint3x4(p).y);
        foreach (var p in v)
        {
            var q = toRoot.MultiplyPoint3x4(p);
            if (q.y < minY + 0.04f) r = Mathf.Max(r, new Vector2(q.x, q.z).magnitude);
        }
        return Mathf.Clamp(r, 0.08f, 1.1f);
    }

    // Tower weapons: the 12.7 mm machine gun (tier 1) and its twin (tier 2), both able to aim steeply down
    // from the tower top. Tier 1 keeps the old level-1 handicap (fire rate x0.5, bullet damage of the truck gun,
    // radius 30 m); tier 2 is the truck's twin definition with the same handicap (so twice the rate).
    // Values only on creation, so tuning in the inspector survives rebuilds. Also wall tiers (BASE_UPGRADES.md).
    static void SetupTowers(BaseDefenseSettings settings)
    {
        // Old 12.7 mm tower assets (copies of the removed hmg127) are dropped: the towers now use the DShK family (GUN_FAMILIES.md).
        AssetDatabase.DeleteAsset($"{Root}/Weapons/tower_hmg127.asset");
        AssetDatabase.DeleteAsset($"{Root}/Weapons/tower_hmg127_twin.asset");
        var single = TowerWeapon("tower_dshk", "dshk", "Башенный пулемёт ДШК 12,7 мм");
        var twin = TowerWeapon("tower_dshk_twin", "dshk_twin", "Башенный пулемёт ДШК сдвоенный");

        if (settings.towerTiers == null || settings.towerTiers.Length != 2)
        {
            settings.towerTiers = new[]
            {
                new BaseDefenseSettings.TowerTier { price = 0, weapon = single, modifiers = new[] { new StatModifier(StatType.FireRate, ModifierKind.Multiply, 0.5f) } },
                new BaseDefenseSettings.TowerTier { price = 1350, weapon = twin, modifiers = new[] { new StatModifier(StatType.FireRate, ModifierKind.Multiply, 0.5f) } },
            };
        }
        else
        {
            settings.towerTiers[0].weapon = single;
            settings.towerTiers[1].weapon = twin;
        }
        if (settings.wallTiers == null || settings.wallTiers.Length != 4)
        {
            settings.wallTiers = new[]
            {
                new BaseDefenseSettings.WallTier { price = 0, healthMultiplier = 1f, tint = Color.white },
                new BaseDefenseSettings.WallTier { price = 1050, healthMultiplier = 2f, tint = new Color(0.62f, 0.66f, 0.72f, 1f) },
                new BaseDefenseSettings.WallTier { price = 3200, healthMultiplier = 4f, tint = new Color(0.5f, 0.56f, 0.5f, 1f) },
                new BaseDefenseSettings.WallTier { price = 8500, healthMultiplier = 8f, tint = new Color(0.3f, 0.33f, 0.38f, 1f) },
            };
        }
        EditorUtility.SetDirty(settings);
    }

    static WeaponDefinition TowerWeapon(string id, string sourceId, string displayName)
    {
        string path = $"{Root}/Weapons/{id}.asset";
        var def = AssetDatabase.LoadAssetAtPath<WeaponDefinition>(path);
        var src = AssetDatabase.LoadAssetAtPath<WeaponDefinition>($"{Root}/Weapons/{sourceId}.asset");
        if (def == null)
        {
            def = Object.Instantiate(src);
            def.range = 30f;
            def.maxElevation = 60f;
            AssetDatabase.CreateAsset(def, path);
        }
        def.minElevation = -90f;    // straight down: ants at the foot of the column (BASE_TOWERS.md)
        def.id = id;
        def.displayName = displayName;
        def.model = src.model;
        def.projectileModel = src.projectileModel;
        EditorUtility.SetDirty(def);
        return def;
    }

    static SpacerCatalog BuildSpacerCatalog()
    {
        var catalog = LoadOrCreate<SpacerCatalog>("SpacerCatalog");
        var list = new System.Collections.Generic.List<SpacerCatalog.Spacer>();
        foreach (var (cls, radius) in new[] { ("S", 0.3f), ("M", 0.5f), ("L", 0.72f), ("XL", 1.2f) })
        {
            foreach (var (suffix, height) in new[] { ("025", 0.25f), ("050", 0.5f), ("100", 1f) })
            {
                string id = $"SP_{cls}_{suffix}";
                list.Add(new SpacerCatalog.Spacer
                {
                    id = id, spacerClass = cls, height = height, flangeRadius = radius,
                    model = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Models/Spacers/{id}.fbx"),
                });
            }
        }
        catalog.spacers = list.ToArray();
        EditorUtility.SetDirty(catalog);
        return catalog;
    }

    static PartCatalog BuildPartCatalog(WeaponDefinition[] weapons)
    {
        // The old placeholder cannon / machine gun are replaced by the blenderAgentDirectory weapons.
        AssetDatabase.DeleteAsset($"{Root}/Parts/weapon_cannon.asset");
        AssetDatabase.DeleteAsset($"{Root}/Parts/weapon_machinegun.asset");
        // Removed by the gun-family rework (GUN_FAMILIES.md): 12.7 mm MG, 50 mm gun, naval canister (+ twins).
        foreach (var gone in new[] { "hmg127", "hmg127_twin", "gun50", "gun50_twin", "canister", "cannon20", "cannon20_twin", "cannon30", "cannon30_twin" })
        {
            AssetDatabase.DeleteAsset($"{Root}/Parts/weapon_{gone}.asset");
            AssetDatabase.DeleteAsset($"{Root}/Weapons/{gone}.asset");
        }
        // Ladder, cheap to heavy: (single id, price, twin upgrade price; 0 = no twin model). A twin's price is the
        // upgrade price; buying it straight adds the single's price (WorldActions.WeaponCost). Docs/Design/NEW_GUNS.md.
        // Part() only seeds new assets: the live prices are in Assets/Prototype/Parts/weapon_*.asset, kept equal to this
        // table (rebalance 2026-10-31, Docs/Design/WEAPON_PLATFORMS.md).
        var ladder = new[]
        {
            ("spas12", 250, 200), ("minigun", 600, 550),
            ("shipcannon", 2300, 2000), ("gun80", 2325, 2100), ("howitzer122", 3700, 3350), ("howitzer152", 6650, 6000),
            // Rockets and the rotary (HEAVY_ROCKET_WEAPONS.md): twins only for RPG-7, Fagot and Kornet.
            ("rocket_pod_5", 625, 560), ("rpg_single", 1325, 1200), ("rocket_pod_8", 2100, 1900), ("rocket_pod_13", 2525, 2275),
            ("rocket_block_16", 3350, 3000), ("atgm_topattack", 6500, 5800), ("atgm_fagot", 2000, 1800), ("rail_missiles", 6050, 5450), ("rocket_pod_24", 6300, 5700), ("rocket_block_12", 13600, 0),
            ("rocket_pod_32", 305, 275), ("mlrs_bm13", 3250, 0), ("mlrs_bm21", 3400, 0), ("mlrs_tos1a", 15200, 0), ("mlrs_uragan", 13900, 0),
            ("rotary_burya", 7600, 0),
        };
        var byId = new System.Collections.Generic.Dictionary<string, WeaponDefinition>();
        foreach (var w in weapons) byId[w.id] = w;
        var weaponList = new System.Collections.Generic.List<TruckPart>();
        var twinList = new System.Collections.Generic.List<TruckPart>();
        var twinParts = new System.Collections.Generic.Dictionary<string, TruckPart>();
        foreach (var (id, price, twinPrice) in ladder)
        {
            var single = WeaponPart("weapon_" + id, byId[id], price, false);
            weaponList.Add(single);
            if (twinPrice <= 0) continue;
            var twin = WeaponPart("weapon_" + id + "_twin", byId[id + "_twin"], twinPrice, false);
            twin.upgradeOf = single;
            EditorUtility.SetDirty(twin);
            twinList.Add(twin);
            twinParts[id] = twin;
        }
        // x4 launchers and guns: twin -> quad (2x2 tubes / barrels; pods fire in turn at 4x rate).
        foreach (var (id, quadPrice) in new[] { ("rpg_single", 2150), ("atgm_fagot", 3300), ("rail_missiles", 9800),
            ("spas12", 450), ("shipcannon", 3700), ("gun80", 3900), ("howitzer122", 6200), ("howitzer152", 11000),
            ("rocket_pod_5", 1050), ("rocket_pod_8", 3500), ("rocket_pod_13", 4200), ("rocket_block_16", 5600), ("atgm_topattack", 11000), ("rocket_pod_24", 10500), ("rocket_pod_32", 520) })
        {
            var t4 = WeaponPart("weapon_" + id + "_quad", byId[id + "_quad"], quadPrice, false);
            t4.upgradeOf = twinParts[id]; EditorUtility.SetDirty(t4); twinList.Add(t4);
        }
        // Gun families (GUN_FAMILIES.md): single -> x2 (upgradeOf single) -> x4 (upgradeOf x2). The Maxim starts as x2.
        // (id, single price, x2 upgrade price (0 = none), x4 upgrade price)
        foreach (var (id, price, twinPrice, quadPrice) in new[]
        {
            ("maxim", 0, 0, 500), ("pump12", 115, 105, 200), ("dshk", 280, 310, 820), ("kpvt", 520, 570, 1500), ("gun72k", 470, 425, 900), ("zu23", 600, 650, 1700),
            ("zk453", 900, 900, 2300), ("gun61k", 1000, 900, 1625), ("azp23", 1500, 1500, 3800), ("gun2a11", 2600, 2600, 6000), ("s68", 2250, 2000, 3550),
        })
        {
            var root = WeaponPart("weapon_" + id, byId[id], price, id == "maxim");
            weaponList.Add(root);
            var prev = root;
            if (twinPrice > 0)
            {
                var t2 = WeaponPart("weapon_" + id + "_twin", byId[id + "_twin"], twinPrice, false);
                t2.upgradeOf = root; EditorUtility.SetDirty(t2); twinList.Add(t2); prev = t2;
            }
            var t4 = WeaponPart("weapon_" + id + "_quad", byId[id + "_quad"], quadPrice, false);
            t4.upgradeOf = prev; EditorUtility.SetDirty(t4); twinList.Add(t4);
        }
        weaponList.AddRange(twinList);
        var weaponParts = weaponList.ToArray();
        // Tire ladder (Docs/Design/TIRES.md): every step removes more of the soft-ground penalty.
        var wheelsBasic = TirePart("wheels_basic", "Базовые колёса", 0, true, null,
            new TireProfile { tier = 1 });
        var wheelsReinforced = TirePart("wheels_reinforced", "Усиленные колёса", 60, false, wheelsBasic,
            new TireProfile { tier = 2, mastery = 0.25f, slowResist = 0.25f });
        var wheelsOffroad = TirePart("wheels_offroad", "Внедорожные колёса", 150, false, wheelsReinforced,
            new TireProfile { tier = 3, mastery = 0.5f, slowResist = 0.25f, easeMul = 1.5f, fuelMul = 1.04f, massAdd = 10f });
        var wheelsMud = TirePart("wheels_mud", "Грязевые колёса", 300, false, wheelsOffroad,
            new TireProfile { tier = 4, mastery = 0.75f, slowResist = 0.5f, wetKeep = 0.7f, easeMul = 1.5f, fuelMul = 1.08f, massAdd = 25f });
        var wheelsChains = TirePart("wheels_chains", "Колёса в цепях", 715, false, wheelsMud,
            new TireProfile { tier = 5, mastery = 1f, slowResist = 0.8f, wetKeep = 0.9f, easeMul = 2f, fuelMul = 1.12f, roadSpeedMul = 0.9f, massAdd = 45f });
        // Tier 6: tank tracks (Docs/Design/TRACKED_WHEELS.md). Most expensive tire; cap ~68% top speed, torque x1.6, steer lock x0.55 + skid-steer yaw assist.
        var wheelsTracks = TirePart("wheels_tracks", "Гусеничный ход", 2700, false, wheelsChains,
            new TireProfile { tier = 6, mastery = 1f, slowResist = 0.9f, wetKeep = 1f, easeMul = 2.5f, fuelMul = 1.15f,
                topSpeedMul = 0.68f, torqueMul = 1.6f, gripMul = 1.25f, rollMul = 1.15f, steerMul = 0.55f, yawRate = 70f,
                bodyMass = 900f, markWidthMul = 1.6f, massAdd = 0f });
        var parts = new[]
        {
            wheelsBasic, wheelsReinforced, wheelsOffroad, wheelsMud, wheelsChains, wheelsTracks,

            // (weapon parts are inserted below)

            Part("armor_none", PartSlot.Armor, "Без брони", 0, true, PartVisual.None),
            // Breakable plates (ARMOR_PLATES.md): damage reduction and durability per tier live in TruckArmor; the parts
            // only carry the speed cost (totals speed 0 / -10% / -15% / -20%).
            Part("armor_light", PartSlot.Armor, "Лёгкая броня", 50, false, PartVisual.LightArmor),
            Part("armor_heavy", PartSlot.Armor, "Тяжёлая броня", 150, false, PartVisual.HeavyArmor,
                new StatModifier(StatType.Speed, ModifierKind.Percent, -0.1f)),
            Part("armor_t3", PartSlot.Armor, "Усиленная броня", 400, false, PartVisual.HeavyArmor,
                new StatModifier(StatType.Speed, ModifierKind.Percent, -0.05f)),
            Part("armor_t4", PartSlot.Armor, "Бронекорпус", 900, false, PartVisual.HeavyArmor,
                new StatModifier(StatType.Speed, ModifierKind.Percent, -0.05f)),

            // Fuel tanks: the multiplier is on the chassis' own tank (TruckSpec.fuelLiters), so a tier
            // is bigger on every truck. Steel tanks add weight in the fuel itself (TruckFuel payload).
            Part("fuel_stock", PartSlot.Fuel, "Штатный бак", 0, true, PartVisual.None),
            Part("fuel_t1", PartSlot.Fuel, "Бак увеличенный", 50, false, PartVisual.FuelTank1,
                new StatModifier(StatType.FuelCapacity, ModifierKind.Multiply, 1.4f)),
            Part("fuel_t2", PartSlot.Fuel, "Два боковых бака", 130, false, PartVisual.FuelTank2,
                new StatModifier(StatType.FuelCapacity, ModifierKind.Multiply, 1.9f)),
            Part("fuel_t3", PartSlot.Fuel, "Баки дальнего рейса", 280, false, PartVisual.FuelTank3,
                new StatModifier(StatType.FuelCapacity, ModifierKind.Multiply, 2.5f)),

            Part("cargo_basic", PartSlot.Cargo, "Стартовый кузов", 0, true, PartVisual.None),
            Part("cargo_large", PartSlot.Cargo, "Увеличенный кузов", 60, false, PartVisual.None,
                new StatModifier(StatType.Capacity, ModifierKind.Flat, 40f)),   // tiers STACK (increments): 80 -> 120
            Part("cargo_huge", PartSlot.Cargo, "Большой кузов", 150, false, PartVisual.None,
                new StatModifier(StatType.Capacity, ModifierKind.Flat, 100f)),  // -> 220 (the inspector-tuned assets differ: +50 / +150)
            Part("cargo_giant", PartSlot.Cargo, "Огромный кузов", 300, false, PartVisual.None,
                new StatModifier(StatType.Capacity, ModifierKind.Flat, 300f)),  // -> 520 (was 180; asset value patched by hand, Part() keeps existing assets)

            // "Оснащение" garage page (GARAGE_EQUIPMENT.md): orb pickup radius and survive-death charges, one tier installed.
            EquipmentPart("magnet_none", PartSlot.Magnet, "Без магнита", 0, true, 0f, 0),
            EquipmentPart("magnet_t1", PartSlot.Magnet, "Магнит сфер I", 60, false, 0.15f, 0),
            EquipmentPart("magnet_t2", PartSlot.Magnet, "Магнит сфер II", 150, false, 0.35f, 0),
            EquipmentPart("magnet_t3", PartSlot.Magnet, "Магнит сфер III", 340, false, 0.7f, 0),
            EquipmentPart("magnet_t4", PartSlot.Magnet, "Магнит сфер IV", 675, false, 1.4f, 0),
            EquipmentPart("revive_none", PartSlot.Revive, "Без запаса прочности", 0, true, 0f, 0),
            EquipmentPart("revive_t1", PartSlot.Revive, "Второе дыхание I", 300, false, 0f, 1),
            EquipmentPart("revive_t2", PartSlot.Revive, "Второе дыхание II", 1050, false, 0f, 2),
            EquipmentPart("revive_t3", PartSlot.Revive, "Второе дыхание III", 2250, false, 0f, 3),
            NvgPart("nvg_none", "Без ночного видения", 0, true, 0),
            NvgPart("nvg_t1", "Ночное видение I", 375, false, 1),
            NvgPart("nvg_t2", "Ночное видение II", 1125, false, 2),
            // Optics is per weapon now (WeaponOptics, not a garage part); PartSlot.Optics stays only as an enum value.
            // Skill amplifier: radius of frost / thunder / fire nova. One tier installed (no stacking).
            SkillAmpPart("skillamp_none", "Без усилителя", 0, true, 0f),
            SkillAmpPart("skillamp_t1", "Усилитель умений I", 400, false, 0.15f),
            SkillAmpPart("skillamp_t2", "Усилитель умений II", 1200, false, 0.30f),
            SkillAmpPart("skillamp_t3", "Усилитель умений III", 3000, false, 0.50f),
            // Dozer (DOZER.md): ram bonuses per tier live in TruckDozer; the parts carry the price and the speed cost.
            DozerPart("dozer_none", "Без отвала", 0, true, 0f),
            DozerPart("dozer_t1", "Таранные брусья", 265, false, 0f),
            DozerPart("dozer_t2", "Бульдозерный отвал", 825, false, -0.03f),
            DozerPart("dozer_t3", "Танковый отвал", 2100, false, -0.06f),
        };
        var catalog = LoadOrCreate<PartCatalog>("PartCatalog");
        var withWeapons = new System.Collections.Generic.List<TruckPart>(parts);
        withWeapons.InsertRange(6, weaponParts);   // after the six wheel parts
        catalog.parts = withWeapons.ToArray();
        EditorUtility.SetDirty(catalog);
        return catalog;
    }

    // Tire parts are re-seeded on every rebuild (name, price, profile, no flat stat modifiers): the ladder is
    // design data, unlike the inspector-tuned prices of the other parts.
    static TruckPart TirePart(string id, string displayName, int price, bool isDefault, TruckPart upgradeOf, TireProfile tire)
    {
        var part = Part(id, PartSlot.Wheels, displayName, price, isDefault, PartVisual.None);
        part.displayName = displayName;
        part.price = price;
        part.isDefault = isDefault;
        part.upgradeOf = null; // weapon-only gating in the garage; any tier can be bought directly
        part.modifiers = new StatModifier[0];
        part.tire = tire;
        EditorUtility.SetDirty(part);
        return part;
    }

    // Equipment parts are re-seeded on every rebuild, like the tires (design data from GARAGE_EQUIPMENT.md).
    static TruckPart EquipmentPart(string id, PartSlot slot, string displayName, int price, bool isDefault, float orbRadiusBonus, int reviveCharges)
    {
        var part = Part(id, slot, displayName, price, isDefault, PartVisual.None);
        part.displayName = displayName;
        part.price = price;
        part.isDefault = isDefault;
        part.orbRadiusBonus = orbRadiusBonus;
        part.reviveCharges = reviveCharges;
        EditorUtility.SetDirty(part);
        return part;
    }

    // Night-vision parts (NVG.md): level 1 green single tube, level 2 green-blue four tubes.
    static TruckPart NvgPart(string id, string displayName, int price, bool isDefault, int level)
    {
        var part = EquipmentPart(id, PartSlot.NightVision, displayName, price, isDefault, 0f, 0);
        part.nvgLevel = level;
        EditorUtility.SetDirty(part);
        return part;
    }

    // Skill amplifier parts are re-seeded on every rebuild: area skill radius bonus (not a stat modifier).
    static TruckPart SkillAmpPart(string id, string displayName, int price, bool isDefault, float radiusBonus)
    {
        var part = EquipmentPart(id, PartSlot.SkillAmp, displayName, price, isDefault, 0f, 0);
        part.skillRadiusBonus = radiusBonus;
        EditorUtility.SetDirty(part);
        return part;
    }

    // Dozer parts are re-seeded on every rebuild; one tier installed (no stacking), speed cost as a Percent modifier.
    static TruckPart DozerPart(string id, string displayName, int price, bool isDefault, float speed)
    {
        var part = EquipmentPart(id, PartSlot.Dozer, displayName, price, isDefault, 0f, 0);
        part.modifiers = speed < 0f
            ? new[] { new StatModifier(StatType.Speed, ModifierKind.Percent, speed) }
            : new StatModifier[0];
        EditorUtility.SetDirty(part);
        return part;
    }

    static TruckPart WeaponPart(string id, WeaponDefinition weapon, int price, bool isDefault)
    {
        var part = Part(id, PartSlot.Weapon, weapon.displayName, price, isDefault, PartVisual.None);
        part.weapon = weapon;
        part.displayName = weapon.displayName;
        EditorUtility.SetDirty(part);
        return part;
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

    static float[,,] lastAlphamaps;

    static Terrain BuildTerrain()
    {
        const int res = 2049;
        string dataPath = Root + "/Terrain/MapTerrain.asset";
        AssetDatabase.DeleteAsset(dataPath);
        CountrysideBuilder.PrepareFolder();
        const int ScenerySeed = 20260607;
        var layout = CountrysideBuilder.Generate(MapSize, ScenerySeed);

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

            // Distance past the flat rectangle (inner base + margin), same blend as the old square.
            float fromBase = Mathf.Max(Mathf.Abs(wx) - (BaseInnerX * 0.5f + FlatMarginX), Mathf.Abs(wz) - (BaseInnerZ * 0.5f + FlatMarginZ));
            h *= Mathf.SmoothStep(0f, 1f, fromBase / 40f);
            // Villages, roads and fields lie on much gentler ground.
            h *= 1f - 0.93f * Mathf.SmoothStep(0f, 1f, layout.FlatAt(wx, wz));
            // POI sites (MAP_POI.md) are fully level: the runtime buildings stand on the base level.
            h *= 1f - CountrysideBuilder.PoiLevel(layout, wx, wz);

            heights[z, x] = Mathf.Clamp01((BaseLevel + h) / MapHeight);
        }
        data.SetHeights(0, 0, heights);

        var grass = Layer("Ground", new Color(0.52f, 0.56f, 0.34f), 0.05f);
        var dirt = Layer("Dirt", new Color(0.45f, 0.36f, 0.26f), 0.06f);
        var roadLayer = Layer("Road", new Color(0.68f, 0.62f, 0.5f), 0.08f);
        var wheat = Layer("Wheat", new Color(0.78f, 0.64f, 0.24f), 0.06f, true);
        var sunflower = Layer("Sunflower", new Color(0.8f, 0.66f, 0.1f), 0.18f, true);
        data.terrainLayers = new[] { grass, dirt, roadLayer, wheat, sunflower };   // order matters: MapLayers.RoadLayer

        // Dirt on slopes and in lowlands, grass elsewhere; roads and fields from the layout.
        data.alphamapResolution = CountrysideBuilder.Grid;
        var alphamaps = CountrysideBuilder.PaintAlphamaps(data, layout, BaseLevel);
        lastAlphamaps = alphamaps;
        data.SetAlphamaps(0, 0, alphamaps);
        { var chk = data.GetAlphamaps(0, 0, 64, 64); Debug.Log($"Alphamap readback: layers {data.alphamapLayers} res {data.alphamapResolution} [{chk[10, 10, 0]:0.00},{chk[10, 10, 1]:0.00}]"); }



        AssetDatabase.CreateAsset(data, dataPath);
        // The splat maps only survive the asset save when written once more after it exists.
        data.SetAlphamaps(0, 0, alphamaps);
        data.SyncTexture(TerrainData.AlphamapTextureName);
        EditorUtility.SetDirty(data);
        AssetDatabase.SaveAssets();

        var go = Terrain.CreateTerrainGameObject(data);
        go.name = "Terrain";
        go.transform.position = new Vector3(-MapSize * 0.5f, -BaseLevel, -MapSize * 0.5f);
        var terrain = go.GetComponent<Terrain>();
        terrain.drawInstanced = true;
        terrain.heightmapPixelError = 3f;
        CountrysideBuilder.Build(terrain, layout, ScenerySeed);
        return terrain;
    }

    static float Noise(float x, float z, float frequency, float seed)
    {
        return (Mathf.PerlinNoise(x * frequency + seed, z * frequency + seed * 1.7f) - 0.5f) * 2f;
    }

    // Flat color with a faint grain so movement over the ground is readable.
    static TerrainLayer Layer(string name, Color color, float grain, bool rows = false)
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
            if (rows) k *= (i % size) / 6 % 2 == 0 ? 0.88f : 1.08f;   // crop rows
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

    // Pad, hangar (garage), spawn point and the controllers. Walls, gates and the garage target are built at
    // runtime by BaseDefense from BaseDefenseSettings (their health and breaches live there),
    // the hangar by Hangar; both use the Blender models in Assets/Models/Base when present.
    static BaseController BuildBase(Material padMat, BaseDefenseSettings defenseSettings,
        Material wallMat, Material gateMat, Material rubbleMat)
    {
        var root = new GameObject("Base").transform;
        // Visual only (no collider, the wheels ride the terrain): top 1.5 cm above it, PS1 depth offset does the rest.
        var pad = Box("Pad", root, new Vector3(0f, 0.0075f, 0f), new Vector3(BaseInnerX, 0.015f, BaseInnerZ), padMat);
        Object.DestroyImmediate(pad.GetComponent<Collider>());

        if (!defenseSettings.layoutV3Migrated)
        {
            // Rectangle base, two gates (same 10 m gate); the garage replaces the HQ as the objective.
            defenseSettings.layoutV3Migrated = true;
            defenseSettings.garageHealth = 8000f;
            EditorUtility.SetDirty(defenseSettings);
        }
        if (!defenseSettings.layoutV2Migrated)
        {
            // Bigger base (80 m), wider gate for the big trucks.
            defenseSettings.layoutV2Migrated = true;
            defenseSettings.gateWidth = 10f;
            EditorUtility.SetDirty(defenseSettings);
        }

        var hangarGo = new GameObject("Hangar");
        hangarGo.transform.SetParent(root, false);
        hangarGo.transform.localPosition = HangarCenter;
        var hangar = hangarGo.AddComponent<Hangar>();
        // Set explicitly: the scene serializes these, so changed code defaults would not apply.
        hangar.outerSize = new Vector3(28f, 10f, 38f);
        hangar.doorWidth = 14f;
        hangar.spotLocal = new Vector3(0f, 0.12f, 0f);
        hangar.models = LoadModels("Assets/Models/Base/Hangar", "Hangar");
        hangar.wallMaterial = Mat("HangarWall", new Color(0.46f, 0.5f, 0.42f));
        hangar.floorMaterial = Mat("HangarFloor", new Color(0.36f, 0.36f, 0.35f));
        hangar.roofMaterial = Mat("HangarRoof", new Color(0.4f, 0.4f, 0.4f));
        hangar.doorMaterial = Mat("HangarDoor", new Color(0.3f, 0.4f, 0.28f));
        hangar.accentMaterial = Mat("HangarAccent", new Color(0.85f, 0.68f, 0.15f));
        hangar.lampMaterial = Mat("HangarLamp", new Color(1f, 0.95f, 0.8f), new Color(1f, 0.9f, 0.7f) * 2f);

        // Fallback spawn (the hangar turntable is used while the hangar exists).
        var spawn = new GameObject("SpawnPoint").transform;
        spawn.SetParent(root, false);
        spawn.localPosition = new Vector3(0f, 0f, 30f);

        var controller = root.gameObject.AddComponent<BaseController>();
        controller.spawnPoint = spawn;
        controller.hangar = hangar;
        controller.innerHalfSize = new Vector2(BaseInnerX * 0.5f, BaseInnerZ * 0.5f);

        // (The fuel station was removed 2026-10-22: trucks refuel inside the hangar, BaseController.ServiceInHangar.)

        var towers = root.gameObject.AddComponent<BaseTowers>();
        towers.settings = defenseSettings;
        towers.columnMaterial = wallMat;
        var defense = root.gameObject.AddComponent<BaseDefense>();
        defense.settings = defenseSettings;
        defense.baseController = controller;
        defense.wallMaterial = wallMat;
        defense.gateMaterial = gateMat;
        defense.rubbleMaterial = rubbleMat;
        AssignWallModels(defense, towers);
        controller.defense = defense;
        return controller;
    }

    // Blender base kit (Assets/Models/Base/{Walls,Gate,Towers}); boxes stay for missing ones. The HQ models are no longer used.
    static void AssignWallModels(BaseDefense defense, BaseTowers towers)
    {
        GameObject M(string path) => AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Models/Base/{path}.fbx");
        defense.wallIntact = M("Walls/Wall_Segment_Intact");
        defense.wallIntactB = M("Walls/Wall_Segment_Intact_B");
        defense.wallDamaged = M("Walls/Wall_Segment_Damaged");
        defense.wallRubble = M("Walls/Wall_Segment_Rubble");
        defense.gateIntact = M("Gate/Gate_Leaf_Intact");
        defense.gateDamaged = M("Gate/Gate_Leaf_Damaged");
        defense.gateRubble = M("Gate/Gate_Leaf_Rubble");
        defense.gateFrame = M("Gate/Gate_Frame");
        towers.towerIntact = M("Towers/Tower_Intact");
        towers.towerDamaged = M("Towers/Tower_Damaged");
        towers.towerRubble = M("Towers/Tower_Rubble");
    }

    // Every model in a folder whose name starts with 'prefix'.
    static GameObject[] LoadModels(string folder, string prefix)
    {
        var list = new System.Collections.Generic.List<GameObject>();
        if (AssetDatabase.IsValidFolder(folder))
            foreach (var guid in AssetDatabase.FindAssets("t:GameObject " + prefix, new[] { folder }))
            {
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
                if (go != null && go.name.StartsWith(prefix)) list.Add(go);
            }
        return list.ToArray();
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

    // ---------- Truck models (blenderAgentDirectory trucks, one chassis variant each) ----------

    // Chassis variants of every Blender truck under CarRoot (TruckChassisBuilder); the GAZ-AA is
    // active. Rigidbody, suspension, friction and CarController tuning are left as they were.
    static TruckEntity BuildTruckModel(GameObject car)
    {
        var entity = GetOrAdd<TruckEntity>(car);
        TruckChassisBuilder.Build(car);
        return entity;
    }

    // Armor plates hugging the cab and the bed; TruckVisuals enables the set matching the part.
    // Blender upgrade kit (UP_*.fbx); TruckUpgradeVisuals draws placeholders for the missing pieces.
    static GameObject[] LoadUpgradeModels()
    {
        const string folder = "Assets/Models/Upgrades";
        var list = new System.Collections.Generic.List<GameObject>();
        if (AssetDatabase.IsValidFolder(folder))
            foreach (var guid in AssetDatabase.FindAssets("t:GameObject UP_", new[] { folder }))
            {
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
                if (go != null && go.name.StartsWith("UP_")) list.Add(go);
            }
        return list.ToArray();
    }

    static void BuildArmor(Transform car, TruckVisuals visuals, Material mat, TruckChassis chassis)
    {
        var armorRoot = new GameObject("ArmorRoot").transform;
        armorRoot.SetParent(car, false);
        chassis.armorRoot = armorRoot;
        var light = new GameObject("ArmorLight").transform;
        light.SetParent(armorRoot, false);
        foreach (float side in new[] { -1f, 1f })
        {
            Plate(light, new Vector3(0.95f * side, 1.2f, 0.15f), new Vector3(0.08f, 0.8f, 1.1f), mat);
            Plate(light, new Vector3(1.04f * side, 1.1f, -1.68f), new Vector3(0.08f, 0.5f, 2.4f), mat);
        }

        var heavy = new GameObject("ArmorHeavy").transform;
        heavy.SetParent(armorRoot, false);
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
