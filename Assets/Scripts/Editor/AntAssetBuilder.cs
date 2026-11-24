using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

// Builds the ant / anthill assets from the blenderAgentDirectory models (Assets/Models/Ants):
//  * AntAnimator.controller: one controller for every ant. Locomotion blend trees on "Gait"
//    (healthy Idle 0 > Walk 1 > Run 2 > Sprint 3; Locomotion_Hurt / _Dying Idle 0 > Crawl 1;
//    Carry Carry_Idle > Carry_Walk > Carry_Run > Carry_Sprint), Turn_L, Turn_R, Attack /
//    Attack_Hurt / Attack_Dying, Alert, Grab, Drop, Death and the hopper's Jump_Windup / Jump_Air / Jump_Land / Leap_Attack. The
//    code picks the state (CrossFade) and sets Gait / MoveSpeed / TurnSpeed; no root motion.
//  * AntAnimator_<Role>.overrideController: the same graph with that model's own clips.
//    Cripple_NoLeg_L / _NoLeg_R / _NoFront / _NoHind (Idle_Hurt 0 > Crawl_No* 1): a hurt
//    ant walks the one that fits the legs it lost.
//  * Ant_<Role>.prefab: the model with its Animator and AntLimbRig (limbs flying off); the
//    giants (A06 Brute, A07 Titan, A08 Horror) are roles like the others.
//    Anthill_L<n>.prefab / Abomination_<A|B|C>.prefab: the hill with the collider meshes
//    hidden (MeshCollider, convex) and only the Intact state shown (the hives: LODGroup).
public static class AntAssetBuilder
{
    public const string Folder = "Assets/Prototype/Ants";
    const string ModelFolder = "Assets/Models/Ants/";

    // Index = AntRoleType.
    public static readonly string[] RoleModels = { "A01_Worker", "A02_Soldier", "A03_Queen", "A05_Hopper",
        "A06_Giant_Brute", "A07_Giant_Titan", "A08_Giant_Horror" };
    public static readonly string[] RoleNames = { "Worker", "Soldier", "Queen", "Hopper", "Giant", "GiantTitan", "GiantHorror" };
    // The shield ant (door-head wall defender) has its own model; role index AntRoleType.Shield.
    public const string ShieldModel = "A09_Shield", ShieldName = "Shield";
    // The light soldier: a thin, fragile soldier with its own model (A10_SoldierLight); role index AntRoleType.Light.
    public const string LightModel = "A10_SoldierLight", LightName = "SoldierLight";
    public static readonly string[] AnthillModels = { "H01_Anthill_L1", "H02_Anthill_L2", "H03_Anthill_L3", "H04_Anthill_L4",
        "H06_Anthill_L5", "H07_Anthill_L6", "H08_Anthill_L7", "H09_Anthill_L8", "H10_Anthill_L9" };
    // Abomination hives A / B / C (their giants: Brute / Titan / Horror); size from abominations_manifest.json.
    public static readonly string[] HiveModels = { "H05_Abomination_A", "H05_Abomination_B", "H05_Abomination_C" };
    static readonly float[] HiveDiameters = { 190.4f, 164.9f, 204f };
    static readonly float[] HiveHeights = { 94.4f, 106.1f, 130f };

    [MenuItem("Tools/Truck Prototype/Build Ant Assets")]
    public static void BuildMenu() => Build();

    public static void Build()
    {
        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/Prototype", "Ants");
        var controller = BuildController();
        for (int i = 0; i < RoleModels.Length; i++)
        {
            var overrides = BuildOverride(controller, RoleModels[i], RoleNames[i]);
            BuildAntPrefab(RoleModels[i], RoleNames[i], overrides, RoleModels[i]);
            // The same ant with the full skeleton (AntManager swaps to it when a limb is lost).
            string rigModel = RoleModels[i] + "_Rig";
            string src = ModelFolder + RoleModels[i] + ".fbx", dst = ModelFolder + rigModel + ".fbx";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(dst) == null) AssetDatabase.CopyAsset(src, dst);
            // A re-exported model: the copy follows it (same .meta, so the prefabs keep their links).
            else if (System.IO.File.GetLastWriteTimeUtc(src) > System.IO.File.GetLastWriteTimeUtc(dst)) System.IO.File.Copy(src, dst, true);
            AssetDatabase.ImportAsset(dst, ImportAssetOptions.ForceUpdate);
            BuildAntPrefab(rigModel, RoleNames[i] + "_Rig", overrides, RoleModels[i]);
        }
        if (AssetDatabase.LoadAssetAtPath<GameObject>(ModelFolder + ShieldModel + ".fbx") != null)
        {
            var overrides = BuildOverride(controller, ShieldModel, ShieldName);
            BuildAntPrefab(ShieldModel, ShieldName, overrides, ShieldModel);
            string rigModel = ShieldModel + "_Rig";
            string src = ModelFolder + ShieldModel + ".fbx", dst = ModelFolder + rigModel + ".fbx";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(dst) == null) AssetDatabase.CopyAsset(src, dst);
            else if (System.IO.File.GetLastWriteTimeUtc(src) > System.IO.File.GetLastWriteTimeUtc(dst)) System.IO.File.Copy(src, dst, true);
            AssetDatabase.ImportAsset(dst, ImportAssetOptions.ForceUpdate);
            BuildAntPrefab(rigModel, ShieldName + "_Rig", overrides, ShieldModel);
        }
        if (AssetDatabase.LoadAssetAtPath<GameObject>(ModelFolder + LightModel + ".fbx") != null)
        {
            var overrides = BuildOverride(controller, LightModel, LightName);
            BuildAntPrefab(LightModel, LightName, overrides, LightModel);
            string rigModel = LightModel + "_Rig";
            string src = ModelFolder + LightModel + ".fbx", dst = ModelFolder + rigModel + ".fbx";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(dst) == null) AssetDatabase.CopyAsset(src, dst);
            else if (System.IO.File.GetLastWriteTimeUtc(src) > System.IO.File.GetLastWriteTimeUtc(dst)) System.IO.File.Copy(src, dst, true);
            AssetDatabase.ImportAsset(dst, ImportAssetOptions.ForceUpdate);
            BuildAntPrefab(rigModel, LightName + "_Rig", overrides, LightModel);
        }
        for (int i = 0; i < AnthillModels.Length; i++)
        {
            // Levels 5-9 (H06..H10) may be missing: SetupAnthillLevels then falls back to the scaled L4 model.
            if (AssetDatabase.LoadAssetAtPath<GameObject>(ModelFolder + AnthillModels[i] + ".fbx") == null) continue;
            BuildAnthillPrefab(AnthillModels[i], "Anthill_L" + (i + 1));
        }
        for (int i = 0; i < HiveModels.Length; i++) BuildAnthillPrefab(HiveModels[i], HivePrefabName(i));
        AssetDatabase.SaveAssets();
    }

    // Anthill levels: model and size always from the models, balance only if still empty
    // (an old settings asset), so tuning in the inspector survives rebuilds.
    public static void SetupAnthillLevels(AnthillSettings settings)
    {
        var defaults = ScriptableObject.CreateInstance<AnthillSettings>().levels;
        // Four hills (Blender models H01..H04): one-time reset of the level table.
        if (!settings.levelsV2 || settings.levels == null || settings.levels.Length != defaults.Length)
        {
            settings.levels = defaults;
            settings.levelsV2 = true;
        }
        // Dome sizes (collider) x ~1.1: the skirt of the Intact model is wider than the dome.
        // Levels 5-9 have their own models H06..H10 (diameter/height below, scale 1); when a model or
        // its prefab is missing they fall back to the L4 model scaled up (defaults[i].modelScale).
        float[] heights = { 5f, 9f, 14f, 21f, 25f, 29f, 34f, 38f, 42f };
        float[] diameters = { 13f, 24f, 40f, 59f, 71f, 83f, 94f, 106f, 118f };
        // One-time move to the supply economy (anthill health, caps, supplies, bigger hills).
        bool migrate = !settings.suppliesMigrated;
        if (settings.levels[0].workerCap <= 0) migrate = true;
        for (int i = 0; i < settings.levels.Length; i++)
        {
            var l = settings.levels[i];
            if (migrate) l = defaults[i];
            var own = i < diameters.Length ? AnthillPrefab(i + 1) : null;
            if (own != null)
            {
                l.modelScale = 1f;
                l.prefab = own;
                l.diameter = diameters[i];
                l.height = heights[i];
            }
            else
            {
                int m = Mathf.Min(i, 3);   // fallback: the L4 model scaled
                l.modelScale = i < 4 ? 1f : defaults[i].modelScale;
                l.prefab = AnthillPrefab(m + 1);
                l.diameter = diameters[m];
                l.height = heights[m];
            }
            l.color = defaults[i].color;
            settings.levels[i] = l;
        }
        // The abomination hives: their own models A / B / C at scale 1 (balance values stay as tuned).
        settings.hiveModels = new AnthillSettings.HiveModel[HiveModels.Length];
        for (int i = 0; i < HiveModels.Length; i++)
            settings.hiveModels[i] = new AnthillSettings.HiveModel
            {
                prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{Folder}/{HivePrefabName(i)}.prefab"),
                diameter = HiveDiameters[i],
                height = HiveHeights[i],
            };
        settings.abomination.prefab = settings.hiveModels[0].prefab;
        settings.abomination.diameter = HiveDiameters[0];
        settings.abomination.height = HiveHeights[0];
        if (!settings.hiveModelsV1)
        {
            // The placeholder was the L4 hill x1.6.
            settings.abomination.modelScale = 1f;
            settings.hiveModelsV1 = true;
        }
        if (migrate)
        {
            var d = ScriptableObject.CreateInstance<AnthillSettings>();
            settings.initialAnthills = d.initialAnthills;
            settings.expeditionMinLevel = d.expeditionMinLevel;
            settings.escortWorkers = d.escortWorkers;
            settings.escortSoldiers = d.escortSoldiers;
            settings.expeditionMinBaseDistance = d.expeditionMinBaseDistance;
            settings.buildRatePerWorker = d.buildRatePerWorker;
            settings.guardRadius = d.guardRadius;
            settings.formationRadius = d.formationRadius;
            settings.maxMaterializedAnts = d.maxMaterializedAnts;
            settings.initialAnthillSpacing = 300f;
            settings.suppliesMigrated = true;
        }
        EditorUtility.SetDirty(settings);
    }

    // ---------- Roles ----------

    struct RoleSpec
    {
        public AntRoleType type;
        public string name;
        public float scale, center, hitRadius, hitHalf, collision, walk, run, sprint, turn, deathRest, cripple;
        public Vector3 size;
        public Color cube;
        public float health, dmgUnits, dmgStructures, bite, reach;
        public float targetWalk, targetRun;
        public int xp, biomass;
    }

    // Sizes / native speeds from Check Ant Models and the README; balance values only on
    // creation, so tuning in the inspector survives rebuilds. The Blender models are built at
    // ant_scale 0.5 (worker 1.3 m tall): the role scale is 1 (the queen 0.7 = 8 m long). The
    // giants are built at their final size (Brute 35 m long): scale 1 too.
    public static AntRole[] BuildRoles()
    {
        var specs = new[]
        {
            new RoleSpec { type = AntRoleType.Worker, name = "Строитель", scale = 1f, size = new Vector3(3.1f, 1.4f, 3.4f), center = 0.65f,
                hitRadius = 0.38f, hitHalf = 1.05f, collision = 1.05f, walk = 1.6f, run = 3.5f, sprint = 9.45f, turn = 61f, deathRest = 0.12f, cripple = 0.9f,
                cube = new Color(0.75f, 0.45f, 0.2f), health = 25f, dmgUnits = 3f, dmgStructures = 12f, bite = 1f, reach = 0.5f, xp = 1, biomass = 1,
                targetWalk = 2.2f, targetRun = 4.6f },
            new RoleSpec { type = AntRoleType.Soldier, name = "Солдат", scale = 1f, size = new Vector3(4.4f, 2.1f, 5.5f), center = 1f,
                hitRadius = 0.6f, hitHalf = 1.65f, collision = 1.7f, walk = 1.6f, run = 4f, sprint = 10.95f, turn = 49f, deathRest = 0.03f, cripple = 0.91f,
                cube = new Color(0.55f, 0.1f, 0.1f), health = 90f, dmgUnits = 10f, dmgStructures = 5f, bite = 1.2f, reach = 0.7f, xp = 6, biomass = 4,
                targetWalk = 2.4f, targetRun = 5.2f },
            new RoleSpec { type = AntRoleType.Queen, name = "Королева", scale = 0.7f, size = new Vector3(8.2f, 3.5f, 11.5f), center = 1.7f,
                hitRadius = 1.2f, hitHalf = 3.9f, collision = 3.65f, walk = 1.7f, run = 3.85f, sprint = 9.5f, turn = 37f, deathRest = 0.37f, cripple = 0.96f,
                cube = new Color(0.6f, 0.2f, 0.7f), health = 200f, dmgUnits = 2f, dmgStructures = 0f, bite = 2f, reach = 0.5f, xp = 60, biomass = 40,
                targetWalk = 1.6f, targetRun = 3.2f },
            new RoleSpec { type = AntRoleType.Hopper, name = "Прыгун", scale = 1f, size = new Vector3(3.3f, 1.9f, 4.2f), center = 0.9f,
                hitRadius = 0.5f, hitHalf = 1.3f, collision = 1.3f, walk = 1.5f, run = 3.75f, sprint = 12.3f, turn = 71f, deathRest = 0.02f, cripple = 1.09f,
                cube = new Color(0.3f, 0.7f, 0.2f), health = 25.2f, dmgUnits = 5f, dmgStructures = 2.5f, bite = 1.2f, reach = 0.6f, xp = 3, biomass = 2,
                targetWalk = 2.6f, targetRun = 6f },
            new RoleSpec { type = AntRoleType.Giant, name = "Гигант-громила", scale = 1f, size = new Vector3(25.8f, 13f, 35.2f), center = 6f,
                hitRadius = 3.8f, hitHalf = 10.5f, collision = 10.5f, walk = 3.58f, run = 7.81f, sprint = 12f, turn = 20.6f, deathRest = 0.76f, cripple = 2.14f,
                cube = new Color(0.2f, 0.45f, 0.15f), health = 26000f, dmgUnits = 40f, dmgStructures = 90f, bite = 1.8f, reach = 4f, xp = 80, biomass = 50,
                targetWalk = 3.5f, targetRun = 8f },
            new RoleSpec { type = AntRoleType.GiantTitan, name = "Гигант-титан", scale = 1.6f, size = new Vector3(21.7f, 14f, 22.6f), center = 7.5f,
                hitRadius = 4f, hitHalf = 6.5f, collision = 9.5f, walk = 2.91f, run = 6.73f, sprint = 14f, turn = 22.5f, deathRest = 0.76f, cripple = 1.74f,
                cube = new Color(0.35f, 0.25f, 0.45f), health = 55000f, dmgUnits = 35f, dmgStructures = 200f, bite = 2f, reach = 3.5f, xp = 140, biomass = 85,
                targetWalk = 3f, targetRun = 7f },
            new RoleSpec { type = AntRoleType.GiantHorror, name = "Гигант-ужас", scale = 2.2f, size = new Vector3(23.5f, 10.6f, 33.2f), center = 5f,
                hitRadius = 3.6f, hitHalf = 10f, collision = 10f, walk = 3.78f, run = 8.28f, sprint = 11f, turn = 25.7f, deathRest = 0.55f, cripple = 2.27f,
                cube = new Color(0.55f, 0.15f, 0.12f), health = 100000f, dmgUnits = 80f, dmgStructures = 160f, bite = 1.4f, reach = 4f, xp = 220, biomass = 130,
                targetWalk = 3.8f, targetRun = 8.5f },
        };
        var roles = new AntRole[specs.Length];
        for (int i = 0; i < specs.Length; i++)
        {
            var sp = specs[i];
            string path = $"{Folder}/Role_{RoleNames[i]}.asset";
            var role = AssetDatabase.LoadAssetAtPath<AntRole>(path);
            if (role == null)
            {
                role = ScriptableObject.CreateInstance<AntRole>();
                role.health = sp.health;
                role.damageToUnits = sp.dmgUnits;
                role.damageToStructures = sp.dmgStructures;
                role.biteInterval = sp.bite;
                role.attackReach = sp.reach;
                role.xp = sp.xp;
                role.biomass = sp.biomass;
                role.cubeColor = sp.cube;
                role.walkSpeed = sp.targetWalk;
                role.runSpeed = sp.targetRun;
                role.giantModel = true;
                AssetDatabase.CreateAsset(role, path);
            }
            // One-time move of the giant to its own model (it was the soldier x2.8).
            if (AntRole.IsGiantType(sp.type) && !role.giantModel)
            {
                role.giantModel = true;
                role.scale = sp.scale;
                role.attackReach = sp.reach;
            }
            // One-time move to the second set of models (built small in Blender, ant_scale 0.5):
            // the sizes below are for scale 1; the movement speeds stay as tuned.
            if (!role.modelV2)
            {
                role.modelV2 = true;
                role.scale = sp.scale;
                role.attackReach = sp.reach;
                if (role.walkSpeed <= 0f) role.walkSpeed = sp.targetWalk;
                if (role.runSpeed <= 0f) role.runSpeed = sp.targetRun;
            }
            // Model data always follows the models.
            role.type = sp.type;
            role.displayName = sp.name;
            role.prefab = AntPrefab(i);
            role.limbsPrefab = LimbsModel(i);
            role.rigPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{Folder}/Ant_{RoleNames[i]}_Rig.prefab");
            role.modelSize = sp.size;
            role.bodyCenterHeight = sp.center;
            role.hitRadius = sp.hitRadius;
            role.hitHalfLength = sp.hitHalf;
            role.collisionRadius = sp.collision;
            role.nativeWalkSpeed = sp.walk;
            role.nativeRunSpeed = sp.run;
            role.nativeSprintSpeed = sp.sprint;
            role.nativeCrippleSpeed = Clip(RoleModels[i], "Crawl_NoFront", false) != null ? sp.cripple : 0f;
            var alert = Clip(RoleModels[i], "Alert", false);
            role.alertLength = alert != null ? alert.length : 0f;
            role.nativeTurnSpeed = sp.turn;
            role.deathRestHeight = sp.deathRest;
            EditorUtility.SetDirty(role);
            roles[i] = role;
        }
        // The exploding ant is the worker model, tinted at runtime.
        var all = new AntRole[AntRole.Count];
        roles.CopyTo(all, 0);
        all[(int)AntRoleType.Exploder] = BuildExploderRole(roles[(int)AntRoleType.Worker]);
        all[(int)AntRoleType.Leafcutter] = BuildLeafcutterRole(roles[(int)AntRoleType.Soldier]);
        all[(int)AntRoleType.Burrower] = BuildBurrowerRole(roles[(int)AntRoleType.Soldier]);
        all[(int)AntRoleType.Spitter] = BuildSpitterRole(roles[(int)AntRoleType.Worker]);
        all[(int)AntRoleType.Shield] = BuildShieldRole();
        all[(int)AntRoleType.Light] = BuildLightRole(roles[(int)AntRoleType.Soldier]);
        return all;
    }

    // Variant roles (exploding ant, leafcutter, burrower) reuse another role's model, tinted at
    // runtime. Model data always follows the source role; balance values only on creation.
    static AntRole BuildVariantRole(string file, AntRoleType type, string display, AntRole source, Color cube,
        float health, float dmgUnits, float dmgStructures, float bite, float reach, float walk, float run, int xp, int biomass)
    {
        string path = $"{Folder}/Role_{file}.asset";
        var role = AssetDatabase.LoadAssetAtPath<AntRole>(path);
        if (role == null)
        {
            role = ScriptableObject.CreateInstance<AntRole>();
            role.scale = 1f;
            role.health = health;
            role.damageToUnits = dmgUnits;
            role.damageToStructures = dmgStructures;
            role.biteInterval = bite;
            role.attackReach = reach;
            role.walkSpeed = walk;
            role.runSpeed = run;
            role.xp = xp;
            role.biomass = biomass;
            role.cubeColor = cube;
            AssetDatabase.CreateAsset(role, path);
        }
        role.type = type;
        role.displayName = display;
        role.modelV2 = true;
        role.prefab = source.prefab;
        role.limbsPrefab = source.limbsPrefab;
        role.rigPrefab = source.rigPrefab;
        role.modelSize = source.modelSize;
        role.bodyCenterHeight = source.bodyCenterHeight;
        role.hitRadius = source.hitRadius;
        role.hitHalfLength = source.hitHalfLength;
        role.collisionRadius = source.collisionRadius;
        role.nativeWalkSpeed = source.nativeWalkSpeed;
        role.nativeRunSpeed = source.nativeRunSpeed;
        role.nativeSprintSpeed = source.nativeSprintSpeed;
        role.nativeCrippleSpeed = source.nativeCrippleSpeed;
        role.nativeTurnSpeed = source.nativeTurnSpeed;
        role.alertLength = source.alertLength;
        role.deathRestHeight = source.deathRestHeight;
        EditorUtility.SetDirty(role);
        return role;
    }

    // Exploding ant: a fast, fragile worker that bursts on a truck.
    static AntRole BuildExploderRole(AntRole worker) =>
        BuildVariantRole("Exploder", AntRoleType.Exploder, "Взрывник", worker, new Color(1f, 0.55f, 0.1f),
            30f, 0f, 0f, 1f, 0.5f, 3f, 7f, 2, 1);

    // Leafcutter: an armoured thief on the soldier model (bigger and green at runtime).
    static AntRole BuildLeafcutterRole(AntRole soldier) =>
        BuildVariantRole("Leafcutter", AntRoleType.Leafcutter, "Листорез", soldier, new Color(0.4f, 0.8f, 0.3f),
            160f, 6f, 4f, 1.2f, 0.7f, 3.4f, 7f, 6, 4);

    // Acid spitter: a fragile worker that lobs acid from a distance (lime at runtime).
    static AntRole BuildSpitterRole(AntRole worker) =>
        BuildVariantRole("Spitter", AntRoleType.Spitter, "Плевальщик", worker, new Color(0.7f, 1f, 0.2f),
            40f, 4f, 2f, 1.2f, 0.5f, 3f, 6f, 3, 2);

    // Burrower: dives underground and comes up beside the truck (soldier model, brown at runtime).
    static AntRole BuildBurrowerRole(AntRole soldier) =>
        BuildVariantRole("Burrower", AntRoleType.Burrower, "Землерой", soldier, new Color(0.7f, 0.5f, 0.3f),
            120f, 9f, 4f, 1.1f, 0.7f, 3.2f, 7f, 5, 3);

    // Light soldier tuning against the old soldier (Docs/Design/LIGHT_SOLDIER.md). Balance values are written
    // when the role asset is created; change them on Role_SoldierLight.asset afterwards (or delete it to reset).
    struct LightTuning
    {
        public float hp, speed, damage, biteInterval;
        public int xp, biomass;
    }
    static readonly LightTuning LightVsSoldier = new LightTuning { hp = 0.28f, speed = 1.75f, damage = 0.5f, biteInterval = 1f, xp = 1, biomass = 1 };

    // Light soldier (A10_SoldierLight): the soldier's skeleton and clips on a thin, small-headed body. Model data
    // follows the files; the soldier's values are only the starting point of the balance table above.
    static AntRole BuildLightRole(AntRole soldier)
    {
        string path = $"{Folder}/Role_{LightName}.asset";
        var role = AssetDatabase.LoadAssetAtPath<AntRole>(path);
        var t = LightVsSoldier;
        if (role == null)
        {
            role = ScriptableObject.CreateInstance<AntRole>();
            role.scale = 1f;
            role.health = Mathf.Round(soldier.health * t.hp);
            role.damageToUnits = Mathf.Round(soldier.damageToUnits * t.damage * 10f) / 10f;
            role.damageToStructures = Mathf.Round(soldier.damageToStructures * t.damage * 10f) / 10f;
            role.biteInterval = soldier.biteInterval * t.biteInterval;
            role.attackReach = soldier.attackReach;
            role.walkSpeed = Mathf.Round(soldier.WalkSpeed * t.speed * 100f) / 100f;
            role.runSpeed = Mathf.Round(soldier.RunSpeed * t.speed * 100f) / 100f;
            role.xp = t.xp;
            role.biomass = t.biomass;
            role.cubeColor = new Color(0.8f, 0.45f, 0.2f);
            AssetDatabase.CreateAsset(role, path);
        }
        role.type = AntRoleType.Light;
        role.displayName = "Лёгкий солдат";
        role.modelV2 = true;
        role.prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{Folder}/Ant_{LightName}.prefab");
        role.limbsPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelFolder}{LightModel}_Limbs.fbx");
        role.rigPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{Folder}/Ant_{LightName}_Rig.prefab");
        // Same skeleton and clips as the soldier (the legs only got thinner): native speeds and turn rate carry over.
        role.modelSize = new Vector3(4.4f, 2.1f, 5.4f);
        role.bodyCenterHeight = 0.95f;
        role.hitRadius = 0.42f;
        role.hitHalfLength = 1.55f;
        role.collisionRadius = 1.45f;
        role.nativeWalkSpeed = soldier.nativeWalkSpeed;
        role.nativeRunSpeed = soldier.nativeRunSpeed;
        role.nativeSprintSpeed = soldier.nativeSprintSpeed;
        role.nativeCrippleSpeed = soldier.nativeCrippleSpeed;
        role.nativeTurnSpeed = soldier.nativeTurnSpeed * 1.15f;
        role.deathRestHeight = soldier.deathRestHeight;
        var alert = Clip(LightModel, "Alert", false);
        role.alertLength = alert != null ? alert.length : 0f;
        EditorUtility.SetDirty(role);
        return role;
    }

    // Shield ant (A09_Shield): a soldier with a 3.5 m flat disc for a head. Sizes from shield_manifest.json
    // (Idle bbox 3.44 x 3.83 x 4.61 m, hold 1.6 m disc centre); balance values only on creation.
    static AntRole BuildShieldRole()
    {
        string path = $"{Folder}/Role_{ShieldName}.asset";
        var role = AssetDatabase.LoadAssetAtPath<AntRole>(path);
        if (role == null)
        {
            role = ScriptableObject.CreateInstance<AntRole>();
            role.scale = 1f;
            role.health = 140f;
            role.damageToUnits = 4f;
            role.damageToStructures = 3f;
            role.biteInterval = 1.5f;
            role.attackReach = 0.5f;
            role.walkSpeed = 1.5f;
            role.runSpeed = 3.4f;
            role.xp = 7;
            role.biomass = 5;
            role.cubeColor = new Color(0.6f, 0.55f, 0.45f);
            AssetDatabase.CreateAsset(role, path);
        }
        role.type = AntRoleType.Shield;
        role.displayName = "Щитоносец";
        role.modelV2 = true;
        role.prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{Folder}/Ant_{ShieldName}.prefab");
        role.limbsPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelFolder}{ShieldModel}_Limbs.fbx");
        role.rigPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{Folder}/Ant_{ShieldName}_Rig.prefab");
        role.modelSize = new Vector3(3.5f, 3.83f, 4.6f);
        role.bodyCenterHeight = 1.4f;
        role.hitRadius = 1f;
        role.hitHalfLength = 1.7f;
        role.collisionRadius = 1.5f;
        role.nativeWalkSpeed = 1.14f;
        role.nativeRunSpeed = 2.33f;
        role.nativeSprintSpeed = 8f;
        role.nativeCrippleSpeed = 0.68f;
        role.nativeTurnSpeed = 45f;
        role.deathRestHeight = 0.05f;
        var alert = Clip(ShieldModel, "Alert", false);
        role.alertLength = alert != null ? alert.length : 0f;
        EditorUtility.SetDirty(role);
        return role;
    }

    static GameObject LimbsModel(int role) => AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelFolder}{RoleModels[role]}_Limbs.fbx");

    // The 18 loot models L01..L18 (the last three are the fun items), in name order.
    public static GameObject[] LootPrefabs()
    {
        var list = new System.Collections.Generic.List<GameObject>();
        foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { "Assets/Models/Loot" }))
            list.Add(AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid)));
        list.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
        return list.ToArray();
    }

    public static GameObject AntPrefab(int role) => AssetDatabase.LoadAssetAtPath<GameObject>($"{Folder}/Ant_{RoleNames[role]}.prefab");
    public static GameObject AnthillPrefab(int level) => AssetDatabase.LoadAssetAtPath<GameObject>($"{Folder}/Anthill_L{level}.prefab");
    static string HivePrefabName(int variant) => "Abomination_" + (char)('A' + variant);

    static AnimationClip Clip(string model, string name, bool required = true)
    {
        foreach (var o in AssetDatabase.LoadAllAssetsAtPath(ModelFolder + model + ".fbx"))
            if (o is AnimationClip c && c.name == name) return c;
        if (required) Debug.LogError($"{model}: clip {name} not found");
        return null;
    }

    // Every default clip comes from the worker, the hopper leaps from the hopper; the other
    // roles override what their own model has (the soldier never carries, the worker never leaps).
    static AnimationClip DefaultClip(string name) => Clip(name.StartsWith("Jump_") || name == "Leap_Attack" ? "A05_Hopper"
        : name.StartsWith("Shield_") || name.StartsWith("Climb_") ? ShieldModel : "A01_Worker", name);

    static AnimatorController BuildController()
    {
        string path = $"{Folder}/AntAnimator.controller";
        AssetDatabase.DeleteAsset(path);
        var ctrl = AnimatorController.CreateAnimatorControllerAtPath(path);
        ctrl.AddParameter(new AnimatorControllerParameter { name = "Gait", type = AnimatorControllerParameterType.Float, defaultFloat = 0f });
        ctrl.AddParameter(new AnimatorControllerParameter { name = "MoveSpeed", type = AnimatorControllerParameterType.Float, defaultFloat = 1f });
        ctrl.AddParameter(new AnimatorControllerParameter { name = "TurnSpeed", type = AnimatorControllerParameterType.Float, defaultFloat = 1f });

        var sm = ctrl.layers[0].stateMachine;
        float row = 0f;

        AnimatorState Locomotion(string stateName, params string[] clips)
        {
            var tree = new BlendTree
            {
                name = stateName,
                blendType = BlendTreeType.Simple1D,
                blendParameter = "Gait",
                useAutomaticThresholds = false,
                hideFlags = HideFlags.HideInHierarchy,
            };
            AssetDatabase.AddObjectToAsset(tree, ctrl);
            for (int i = 0; i < clips.Length; i++) tree.AddChild(DefaultClip(clips[i]), i);
            var st = sm.AddState(stateName, new Vector3(300f, row));
            row += 60f;
            st.motion = tree;
            st.speedParameterActive = true;
            st.speedParameter = "MoveSpeed";
            return st;
        }

        AnimatorState Single(string name, AnimatorState exitTo, float exitTime = 0.95f)
        {
            var st = sm.AddState(name, new Vector3(550f, row));
            row += 60f;
            st.motion = DefaultClip(name);
            if (exitTo != null)
            {
                var back = st.AddTransition(exitTo);
                back.hasExitTime = true;
                back.exitTime = exitTime;
                back.duration = 0.1f;
            }
            return st;
        }

        var loco = Locomotion("Locomotion", "Idle", "Walk", "Run", "Sprint");
        sm.defaultState = loco;
        var hurt = Locomotion("Locomotion_Hurt", "Idle_Hurt", "Crawl_Hurt");
        var dying = Locomotion("Locomotion_Dying", "Idle_Dying", "Crawl_Dying");
        var carry = Locomotion("Carry", "Carry_Idle", "Carry_Walk", "Carry_Run", "Carry_Sprint");

        foreach (var name in new[] { "Turn_L", "Turn_R" })
        {
            var s2 = Single(name, null);
            s2.speedParameterActive = true;
            s2.speedParameter = "TurnSpeed";
        }
        foreach (var cripple in new[] { "NoLeg_L", "NoLeg_R", "NoFront", "NoHind" })
            Locomotion("Cripple_" + cripple, "Idle_Hurt", "Crawl_" + cripple);
        Single("Attack", loco);
        Single("Alert", loco);
        Single("Attack_Hurt", hurt);
        Single("Attack_Dying", dying);
        Single("Grab", carry);
        Single("Drop", loco);
        Single("Death", null);
        Single("Jump_Windup", null);
        Single("Jump_Air", null);
        Single("Jump_Land", loco);
        Single("Leap_Attack", loco);
        // Shield ant: raise the disc into the wall (Hold_Low / Hold_High loop until code lowers it again).
        var holdLow = Single("Shield_Hold_Low", null);
        var holdHigh = Single("Shield_Hold_High", null);
        Single("Shield_Raise", holdLow);
        Single("Shield_Lower", loco);
        Single("Climb_Up", holdHigh);
        Single("Climb_Down", loco);
        Single("Shield_Break", loco);
        EditorUtility.SetDirty(ctrl);
        return ctrl;
    }

    static AnimatorOverrideController BuildOverride(AnimatorController ctrl, string model, string role)
    {
        string path = $"{Folder}/AntAnimator_{role}.overrideController";
        var ovr = AssetDatabase.LoadAssetAtPath<AnimatorOverrideController>(path);
        if (ovr == null)
        {
            ovr = new AnimatorOverrideController(ctrl);
            AssetDatabase.CreateAsset(ovr, path);
        }
        ovr.runtimeAnimatorController = ctrl;
        var pairs = new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<AnimationClip, AnimationClip>>();
        ovr.GetOverrides(pairs);
        for (int i = 0; i < pairs.Count; i++)
            pairs[i] = new System.Collections.Generic.KeyValuePair<AnimationClip, AnimationClip>(pairs[i].Key, Clip(model, pairs[i].Key.name, false));
        ovr.ApplyOverrides(pairs);
        EditorUtility.SetDirty(ovr);
        return ovr;
    }

    static void BuildAntPrefab(string model, string role, RuntimeAnimatorController controller, string limbsOf)
    {
        var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(ModelFolder + model + ".fbx");
        var go = (GameObject)PrefabUtility.InstantiatePrefab(fbx);
        go.name = "Ant_" + role;
        try
        {
            var animator = go.GetComponent<Animator>();
            if (animator == null) animator = go.AddComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.CullCompletely;
            var rig = go.GetComponent<AntLimbRig>();
            if (rig == null) rig = go.AddComponent<AntLimbRig>();
            rig.limbsPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelFolder}{limbsOf}_Limbs.fbx");
            foreach (var r in go.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                r.updateWhenOffscreen = false;
            }
            PrefabUtility.SaveAsPrefabAsset(go, $"{Folder}/Ant_{role}.prefab");
        }
        finally
        {
            Object.DestroyImmediate(go);   // never leave the model standing in the open scene
        }
    }

    static void BuildAnthillPrefab(string model, string prefabName)
    {
        var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(ModelFolder + model + ".fbx");
        var go = (GameObject)PrefabUtility.InstantiatePrefab(fbx);
        go.name = prefabName;
        Renderer[] lods = new Renderer[3];
        foreach (Transform c in go.transform)
        {
            string n = c.name;
            if (n.Contains("_Collider"))
            {
                // Collision only (README): hidden dome, convex MeshCollider.
                var r = c.GetComponent<MeshRenderer>();
                if (r != null) r.enabled = false;
                var mc = c.GetComponent<MeshCollider>();
                if (mc == null) mc = c.gameObject.AddComponent<MeshCollider>();
                mc.sharedMesh = c.GetComponent<MeshFilter>().sharedMesh;
                mc.convex = true;
                c.gameObject.SetActive(!n.EndsWith("_Ruins"));
            }
            else if (n.EndsWith("_Damaged") || n.EndsWith("_Ruins"))
            {
                c.gameObject.SetActive(false);
            }
            else if (n.EndsWith("_Intact")) lods[0] = c.GetComponent<Renderer>();
            else if (n.EndsWith("_Intact_LOD1")) lods[1] = c.GetComponent<Renderer>();
            else if (n.EndsWith("_Intact_LOD2")) lods[2] = c.GetComponent<Renderer>();
        }
        // The hives' Intact state has LOD1 / LOD2 (they are toggled with it, AnthillView).
        if (lods[1] != null && lods[2] != null)
        {
            var group = go.GetComponent<LODGroup>();
            if (group == null) group = go.AddComponent<LODGroup>();
            group.SetLODs(new[]
            {
                new LOD(0.35f, new[] { lods[0] }),
                new LOD(0.12f, new[] { lods[1] }),
                new LOD(0.005f, new[] { lods[2] }),
            });
            group.RecalculateBounds();
        }
        PrefabUtility.SaveAsPrefabAsset(go, $"{Folder}/{prefabName}.prefab");
        Object.DestroyImmediate(go);
    }
}
