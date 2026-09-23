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

        var car = GameObject.Find("CarRoot");
        if (car == null)
        {
            Debug.LogError("CarRoot not found in the open scene.");
            return;
        }

        foreach (var name in new[] { "Ground", "Obstacles", "Terrain", "Base", "MapBounds", "GameSystems" })
        {
            var old = GameObject.Find(name);
            if (old != null) Object.DestroyImmediate(old);
        }

        var wallMat = Mat("Wall", new Color(0.55f, 0.55f, 0.52f));
        var padMat = Mat("BasePad", new Color(0.42f, 0.42f, 0.42f));
        var boundsMat = Mat("MapBounds", new Color(0.3f, 0.28f, 0.26f));
        var turretMat = Mat("Turret", new Color(0.22f, 0.25f, 0.2f));
        var barrelMat = Mat("Barrel", new Color(0.12f, 0.12f, 0.12f));
        var bugMat = Mat("Bug", new Color(0.45f, 0.18f, 0.55f));
        var bugHitMat = Mat("BugHit", Color.white);
        var bugEyeMat = Mat("BugEye", new Color(1f, 0.85f, 0.1f), new Color(1f, 0.7f, 0f));
        var projectileMat = Mat("Projectile", new Color(1f, 0.85f, 0.3f), new Color(1f, 0.6f, 0.1f) * 1.5f);
        var rangeMat = Mat("RangeRing", new Color(1f, 0.9f, 0.4f), null, "Universal Render Pipeline/Unlit");

        var hiveSettings = LoadOrCreateHiveSettings();
        var hiveMats = new Material[hiveSettings.levels.Length];
        for (int i = 0; i < hiveMats.Length; i++) hiveMats[i] = Mat($"HiveLevel{i + 1}", hiveSettings.levels[i].color);
        var siteMat = Mat("ConstructionSite", new Color(0.9f, 0.75f, 0.2f, 0.35f), null, "Universal Render Pipeline/Lit", true);
        var siteProgressMat = Mat("ConstructionProgress", new Color(0.55f, 0.3f, 0.6f, 0.8f), null, "Universal Render Pipeline/Lit", true);
        var barBgMat = Mat("HealthBarBg", new Color(0.05f, 0.05f, 0.05f), null, "Universal Render Pipeline/Unlit");
        var barFillMat = Mat("HealthBarFill", new Color(0.9f, 0.15f, 0.15f), null, "Universal Render Pipeline/Unlit");

        var terrain = BuildTerrain();
        BuildBase(wallMat, padMat);
        BuildMapBounds(boundsMat);

        // Truck: start in the middle of the base facing the gate.
        car.transform.SetPositionAndRotation(new Vector3(0f, 0.3f, 0f), Quaternion.identity);
        var stats = GetOrAdd<TruckStats>(car);
        var health = GetOrAdd<TruckHealth>(car);
        health.stats = stats;
        var turret = BuildTurret(car.transform, stats, turretMat, barrelMat, projectileMat);

        var systems = new GameObject("GameSystems");
        var bugs = systems.AddComponent<BugManager>();
        var experience = systems.AddComponent<Experience>();
        var game = systems.AddComponent<GameManager>();
        var ui = systems.AddComponent<GameUI>();
        var upgrades = systems.AddComponent<UpgradeSystem>();
        var hives = systems.AddComponent<HiveSystem>();
        var minimap = systems.AddComponent<MinimapUI>();
        var overlay = systems.AddComponent<DebugOverlay>();
        var debugOptions = systems.AddComponent<DebugOptions>();
        debugOptions.truckBody = car.GetComponent<Rigidbody>();

        bugs.settings = hiveSettings;
        bugs.player = car.transform;
        bugs.playerBody = car.GetComponent<BoxCollider>();
        bugs.playerHealth = health;
        bugs.terrain = terrain;
        bugs.bugMaterial = bugMat;
        bugs.bugHitMaterial = bugHitMat;
        bugs.bugEyeMaterial = bugEyeMat;

        game.truck = car.GetComponent<CarController>();
        game.truckHealth = health;
        game.experience = experience;
        game.bugs = bugs;
        game.hives = hives;
        game.ui = ui;

        hives.settings = hiveSettings;
        hives.bugs = bugs;
        hives.player = car.transform;
        hives.terrain = terrain;
        hives.hiveMaterials = hiveMats;
        hives.siteMaterial = siteMat;
        hives.siteProgressMaterial = siteProgressMat;
        hives.healthBarBackground = barBgMat;
        hives.healthBarFill = barFillMat;

        minimap.player = car.transform;
        minimap.terrain = terrain;
        minimap.hives = hives;
        minimap.settings = hiveSettings;

        overlay.game = game;
        overlay.bugs = bugs;
        overlay.hives = hives;
        overlay.settings = hiveSettings;
        overlay.options = debugOptions;

        ui.game = game;
        ui.health = health;
        ui.experience = experience;
        ui.stats = stats;
        ui.bugs = bugs;

        upgrades.stats = stats;
        upgrades.experience = experience;
        upgrades.ui = ui;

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
        var cam = Camera.main;
        if (cam != null)
        {
            cam.farClipPlane = 1500f;
            var follow = cam.GetComponent<CameraFollow>();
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

        var scene = EditorSceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        Debug.Log("Truck prototype scene built.");
    }

    // Kept between rebuilds so tuning done in the inspector survives.
    static HiveSettings LoadOrCreateHiveSettings()
    {
        string path = Root + "/HiveSettings.asset";
        var settings = AssetDatabase.LoadAssetAtPath<HiveSettings>(path);
        if (settings != null) return settings;
        settings = ScriptableObject.CreateInstance<HiveSettings>();
        AssetDatabase.CreateAsset(settings, path);
        return settings;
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

    static void BuildBase(Material wallMat, Material padMat)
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

    static Turret BuildTurret(Transform car, TruckStats stats, Material bodyMat, Material barrelMat, Material projectileMat)
    {
        var old = car.Find("Turret");
        if (old != null) Object.DestroyImmediate(old.gameObject);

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

        var barrel = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        barrel.name = "Barrel";
        Object.DestroyImmediate(barrel.GetComponent<Collider>());
        barrel.transform.SetParent(pitch, false);
        barrel.transform.localPosition = new Vector3(0f, 0f, 0.75f);
        barrel.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        barrel.transform.localScale = new Vector3(0.2f, 0.75f, 0.2f);
        barrel.GetComponent<Renderer>().sharedMaterial = barrelMat;

        var muzzle = new GameObject("Muzzle").transform;
        muzzle.SetParent(pitch, false);
        muzzle.localPosition = new Vector3(0f, 0f, 1.55f);

        var turret = root.gameObject.AddComponent<Turret>();
        turret.stats = stats;
        turret.yawPivot = yaw;
        turret.barrelPivot = pitch;
        turret.barrel = barrel.transform;
        turret.muzzle = muzzle;
        turret.projectileMaterial = projectileMat;
        return turret;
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
