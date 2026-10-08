using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

// Builds the ant / anthill assets from the fromBlender models (Assets/Models/Ants):
//  * AntAnimator.controller: one controller for every ant. Locomotion blend trees on "Gait"
//    (healthy Idle 0 > Walk 1 > Run 2 > Sprint 3; Locomotion_Hurt / _Dying Idle 0 > Crawl 1;
//    Carry Carry_Idle > Carry_Walk > Carry_Run > Carry_Sprint), Turn_L, Turn_R, Attack /
//    Attack_Hurt / Attack_Dying, Alert, Grab, Drop, Death and the hopper's Jump_Windup / Jump_Air / Jump_Land / Leap_Attack. The
//    code picks the state (CrossFade) and sets Gait / MoveSpeed / TurnSpeed; no root motion.
//  * AntAnimator_<Role>.overrideController: the same graph with that model's own clips.
//  * Ant_<Role>.prefab: the model with its Animator and AntLimbRig (limbs flying off);
//    Anthill_L<n>.prefab: the hill with the collider meshes hidden (MeshCollider, convex)
//    and only the Intact state shown.
public static class AntAssetBuilder
{
    public const string Folder = "Assets/Prototype/Ants";
    const string ModelFolder = "Assets/Models/Ants/";

    public static readonly string[] RoleModels = { "A01_Worker", "A02_Soldier", "A03_Queen", "A05_Hopper" };
    public static readonly string[] RoleNames = { "Worker", "Soldier", "Queen", "Hopper" };
    public static readonly string[] AnthillModels = { "H01_Anthill_L1", "H02_Anthill_L2", "H03_Anthill_L3", "H04_Anthill_L4" };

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
            if (AssetDatabase.LoadAssetAtPath<GameObject>(ModelFolder + rigModel + ".fbx") == null)
                AssetDatabase.CopyAsset(ModelFolder + RoleModels[i] + ".fbx", ModelFolder + rigModel + ".fbx");
            AssetDatabase.ImportAsset(ModelFolder + rigModel + ".fbx", ImportAssetOptions.ForceUpdate);
            BuildAntPrefab(rigModel, RoleNames[i] + "_Rig", overrides, RoleModels[i]);
        }
        for (int i = 0; i < AnthillModels.Length; i++) BuildAnthillPrefab(AnthillModels[i], i + 1);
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
        float[] heights = { 5f, 9f, 14f, 21f };
        float[] diameters = { 13f, 24f, 40f, 59f };
        // One-time move to the supply economy (anthill health, caps, supplies, bigger hills).
        bool migrate = !settings.suppliesMigrated;
        if (settings.levels[0].workerCap <= 0) migrate = true;
        for (int i = 0; i < settings.levels.Length; i++)
        {
            var l = settings.levels[i];
            if (migrate) l = defaults[i];
            l.modelScale = 1f;
            l.prefab = AnthillPrefab(i + 1);
            l.color = defaults[i].color;
            l.diameter = diameters[i];
            l.height = heights[i];
            settings.levels[i] = l;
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
        public float scale, center, hitRadius, hitHalf, collision, walk, run, sprint, turn, deathRest;
        public Vector3 size;
        public Color cube;
        public float health, dmgUnits, dmgStructures, bite, reach;
        public float targetWalk, targetRun;
        public int xp, biomass;
    }

    // Sizes / native speeds from Check Ant Models and the README; balance values only on
    // creation, so tuning in the inspector survives rebuilds. The Blender models are built at
    // ant_scale 0.5 (worker 1.3 m tall): the role scale is 1 (the queen 0.7 = 8 m long).
    public static AntRole[] BuildRoles()
    {
        var specs = new[]
        {
            new RoleSpec { type = AntRoleType.Worker, name = "Строитель", scale = 1f, size = new Vector3(3.1f, 1.4f, 3.4f), center = 0.65f,
                hitRadius = 0.38f, hitHalf = 1.05f, collision = 1.05f, walk = 1.6f, run = 3.5f, sprint = 9.45f, turn = 61f, deathRest = 0.12f,
                cube = new Color(0.75f, 0.45f, 0.2f), health = 25f, dmgUnits = 3f, dmgStructures = 12f, bite = 1f, reach = 0.5f, xp = 1, biomass = 1,
                targetWalk = 2.2f, targetRun = 4.6f },
            new RoleSpec { type = AntRoleType.Soldier, name = "Солдат", scale = 1f, size = new Vector3(4.4f, 2.1f, 5.5f), center = 1f,
                hitRadius = 0.6f, hitHalf = 1.65f, collision = 1.7f, walk = 1.6f, run = 4f, sprint = 10.95f, turn = 49f, deathRest = 0.03f,
                cube = new Color(0.55f, 0.1f, 0.1f), health = 90f, dmgUnits = 10f, dmgStructures = 5f, bite = 1.2f, reach = 0.7f, xp = 3, biomass = 2,
                targetWalk = 2.4f, targetRun = 5.2f },
            new RoleSpec { type = AntRoleType.Queen, name = "Королева", scale = 0.7f, size = new Vector3(8.2f, 3.5f, 11.5f), center = 1.7f,
                hitRadius = 1.2f, hitHalf = 3.9f, collision = 3.65f, walk = 1.7f, run = 3.85f, sprint = 9.5f, turn = 37f, deathRest = 0.37f,
                cube = new Color(0.6f, 0.2f, 0.7f), health = 200f, dmgUnits = 2f, dmgStructures = 0f, bite = 2f, reach = 0.5f, xp = 60, biomass = 40,
                targetWalk = 1.6f, targetRun = 3.2f },
            new RoleSpec { type = AntRoleType.Hopper, name = "Прыгун", scale = 1f, size = new Vector3(3.3f, 1.9f, 4.2f), center = 0.9f,
                hitRadius = 0.5f, hitHalf = 1.3f, collision = 1.3f, walk = 1.5f, run = 3.75f, sprint = 12.3f, turn = 71f, deathRest = 0.02f,
                cube = new Color(0.3f, 0.7f, 0.2f), health = 70f, dmgUnits = 8f, dmgStructures = 4f, bite = 1.1f, reach = 0.6f, xp = 3, biomass = 2,
                targetWalk = 2.6f, targetRun = 6f },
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
                AssetDatabase.CreateAsset(role, path);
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
            var alert = Clip(RoleModels[i], "Alert", false);
            role.alertLength = alert != null ? alert.length : 0f;
            role.nativeTurnSpeed = sp.turn;
            role.deathRestHeight = sp.deathRest;
            EditorUtility.SetDirty(role);
            roles[i] = role;
        }
        return roles;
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

    static AnimationClip Clip(string model, string name, bool required = true)
    {
        foreach (var o in AssetDatabase.LoadAllAssetsAtPath(ModelFolder + model + ".fbx"))
            if (o is AnimationClip c && c.name == name) return c;
        if (required) Debug.LogError($"{model}: clip {name} not found");
        return null;
    }

    // Every default clip comes from the worker, the hopper leaps from the hopper; the other
    // roles override what their own model has (the soldier never carries, the worker never leaps).
    static AnimationClip DefaultClip(string name) => Clip(name.StartsWith("Jump_") || name == "Leap_Attack" ? "A05_Hopper" : "A01_Worker", name);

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
        Object.DestroyImmediate(go);
    }

    static void BuildAnthillPrefab(string model, int level)
    {
        var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(ModelFolder + model + ".fbx");
        var go = (GameObject)PrefabUtility.InstantiatePrefab(fbx);
        go.name = "Anthill_L" + level;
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
        }
        PrefabUtility.SaveAsPrefabAsset(go, $"{Folder}/Anthill_L{level}.prefab");
        Object.DestroyImmediate(go);
    }
}
