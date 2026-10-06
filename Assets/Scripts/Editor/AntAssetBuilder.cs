using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

// Builds the ant / anthill assets from the fromBlender models (Assets/Models/Ants):
//  * AntAnimator.controller — one controller for every ant. States: Locomotion (1D blend
//    tree Idle 0 → Walk 1 → Run 2 on "Gait"), Turn_L, Turn_R, Attack, Death. The code picks
//    the state (CrossFade) and sets Gait / MoveSpeed / TurnSpeed; no root motion. Attack goes
//    back to Locomotion on its own, Death holds its last frame.
//  * AntAnimator_<Role>.overrideController — the same graph with that model's own clips
//    (all three adult ants share bone names, but each has its own animations).
//  * Ant_<Role>.prefab — the model with its Animator; Anthill_L<n>.prefab — the hill with
//    the collider meshes hidden (MeshCollider, convex) and only the Intact state shown.
public static class AntAssetBuilder
{
    public const string Folder = "Assets/Prototype/Ants";
    const string ModelFolder = "Assets/Models/Ants/";

    public static readonly string[] RoleModels = { "A01_Worker", "A02_Soldier", "A03_Queen" };
    public static readonly string[] RoleNames = { "Worker", "Soldier", "Queen" };
    public static readonly string[] AnthillModels = { "H01_Anthill_L1", "H02_Anthill_L2", "H03_Anthill_L3" };

    [MenuItem("Tools/Truck Prototype/Build Ant Assets")]
    public static void BuildMenu() => Build();

    public static void Build()
    {
        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/Prototype", "Ants");
        var controller = BuildController();
        for (int i = 0; i < RoleModels.Length; i++)
        {
            var overrides = BuildOverride(controller, RoleModels[i], RoleNames[i]);
            BuildAntPrefab(RoleModels[i], RoleNames[i], overrides);
        }
        for (int i = 0; i < AnthillModels.Length; i++) BuildAnthillPrefab(AnthillModels[i], i + 1);
        AssetDatabase.SaveAssets();
    }

    // Anthill levels: model and size always from the models, balance only if still empty
    // (an old settings asset), so tuning in the inspector survives rebuilds.
    public static void SetupAnthillLevels(AnthillSettings settings)
    {
        var defaults = ScriptableObject.CreateInstance<AnthillSettings>().levels;
        if (settings.levels == null || settings.levels.Length != defaults.Length) settings.levels = defaults;
        float[] heights = { 3f, 5.6f, 8.2f };
        float[] diameters = { 7.5f, 15f, 22.5f };
        // One-time move to the supply economy (anthill health, caps, supplies, bigger hills).
        bool migrate = !settings.suppliesMigrated;
        if (settings.levels[0].workerCap <= 0) migrate = true;
        for (int i = 0; i < settings.levels.Length; i++)
        {
            var l = settings.levels[i];
            if (migrate) l = defaults[i];
            if (l.modelScale <= 0f) l.modelScale = defaults[i].modelScale;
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
        public float scale, center, hitRadius, hitHalf, collision, walk, run, turn, deathRest;
        public Vector3 size;
        public Color cube;
        public float health, dmgUnits, dmgStructures, bite, reach;
        public float targetScale, targetWalk, targetRun;
        public int xp, biomass;
    }

    // Sizes / native speeds from the model check and README; balance values only on creation,
    // so tuning in the inspector survives rebuilds.
    public static AntRole[] BuildRoles()
    {
        var specs = new[]
        {
            new RoleSpec { type = AntRoleType.Worker, name = "Строитель", scale = 1f, size = new Vector3(6.04f, 2.73f, 6.64f), center = 1.35f,
                hitRadius = 0.8f, hitHalf = 2.3f, collision = 2.3f, walk = 3f, run = 6.1f, turn = 60f, deathRest = 0.25f,
                cube = new Color(0.75f, 0.45f, 0.2f), health = 25f, dmgUnits = 3f, dmgStructures = 12f, bite = 1f, reach = 1f, xp = 1, biomass = 1,
                targetScale = 0.45f, targetWalk = 2.2f, targetRun = 4.6f },
            new RoleSpec { type = AntRoleType.Soldier, name = "Солдат", scale = 1f, size = new Vector3(8.71f, 4.2f, 10.63f), center = 2.1f,
                hitRadius = 1.3f, hitHalf = 3.6f, collision = 3.7f, walk = 3f, run = 7.1f, turn = 48f, deathRest = 0.07f,
                cube = new Color(0.55f, 0.1f, 0.1f), health = 90f, dmgUnits = 10f, dmgStructures = 5f, bite = 1.2f, reach = 1.5f, xp = 3, biomass = 2,
                targetScale = 0.45f, targetWalk = 2.4f, targetRun = 5.2f },
            new RoleSpec { type = AntRoleType.Queen, name = "Королева", scale = 0.48f, size = new Vector3(16.03f, 6.79f, 22.76f), center = 3.4f,
                hitRadius = 2.6f, hitHalf = 8.5f, collision = 8f, walk = 3.2f, run = 6.7f, turn = 36f, deathRest = 0.73f,
                cube = new Color(0.6f, 0.2f, 0.7f), health = 200f, dmgUnits = 2f, dmgStructures = 0f, bite = 2f, reach = 1f, xp = 60, biomass = 40,
                targetScale = 0.32f, targetWalk = 1.6f, targetRun = 3.2f },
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
                role.scale = sp.scale;
                role.health = sp.health;
                role.damageToUnits = sp.dmgUnits;
                role.damageToStructures = sp.dmgStructures;
                role.biteInterval = sp.bite;
                role.attackReach = sp.reach;
                role.xp = sp.xp;
                role.biomass = sp.biomass;
                role.cubeColor = sp.cube;
                AssetDatabase.CreateAsset(role, path);
            }
            // One-time move to small ants (many of them): the first version had truck-sized ants.
            if (role.type == AntRoleType.Queen ? role.scale > 0.4f : role.scale > 0.6f)
            {
                role.scale = sp.targetScale;
                role.walkSpeed = sp.targetWalk;
                role.runSpeed = sp.targetRun;
                if (sp.type == AntRoleType.Queen) role.health = 200f;
            }
            // Model data always follows the models.
            role.type = sp.type;
            role.displayName = sp.name;
            role.prefab = AntPrefab(i);
            role.modelSize = sp.size;
            role.bodyCenterHeight = sp.center;
            role.hitRadius = sp.hitRadius;
            role.hitHalfLength = sp.hitHalf;
            role.collisionRadius = sp.collision;
            role.nativeWalkSpeed = sp.walk;
            role.nativeRunSpeed = sp.run;
            role.nativeTurnSpeed = sp.turn;
            role.deathRestHeight = sp.deathRest;
            EditorUtility.SetDirty(role);
            roles[i] = role;
        }
        return roles;
    }

    public static GameObject AntPrefab(int role) => AssetDatabase.LoadAssetAtPath<GameObject>($"{Folder}/Ant_{RoleNames[role]}.prefab");
    public static GameObject AnthillPrefab(int level) => AssetDatabase.LoadAssetAtPath<GameObject>($"{Folder}/Anthill_L{level}.prefab");

    static AnimationClip Clip(string model, string name)
    {
        foreach (var o in AssetDatabase.LoadAllAssetsAtPath(ModelFolder + model + ".fbx"))
            if (o is AnimationClip c && c.name == name) return c;
        Debug.LogError($"{model}: clip {name} not found");
        return null;
    }

    static AnimatorController BuildController()
    {
        string path = $"{Folder}/AntAnimator.controller";
        AssetDatabase.DeleteAsset(path);
        var ctrl = AnimatorController.CreateAnimatorControllerAtPath(path);
        ctrl.AddParameter(new AnimatorControllerParameter { name = "Gait", type = AnimatorControllerParameterType.Float, defaultFloat = 0f });
        ctrl.AddParameter(new AnimatorControllerParameter { name = "MoveSpeed", type = AnimatorControllerParameterType.Float, defaultFloat = 1f });
        ctrl.AddParameter(new AnimatorControllerParameter { name = "TurnSpeed", type = AnimatorControllerParameterType.Float, defaultFloat = 1f });

        var sm = ctrl.layers[0].stateMachine;
        const string model = "A01_Worker";

        var tree = new BlendTree
        {
            name = "Locomotion",
            blendType = BlendTreeType.Simple1D,
            blendParameter = "Gait",
            useAutomaticThresholds = false,
            hideFlags = HideFlags.HideInHierarchy,
        };
        AssetDatabase.AddObjectToAsset(tree, ctrl);
        tree.AddChild(Clip(model, "Idle"), 0f);
        tree.AddChild(Clip(model, "Walk"), 1f);
        tree.AddChild(Clip(model, "Run"), 2f);

        var loco = sm.AddState("Locomotion", new Vector3(300f, 0f));
        loco.motion = tree;
        loco.speedParameterActive = true;
        loco.speedParameter = "MoveSpeed";
        sm.defaultState = loco;

        foreach (var name in new[] { "Turn_L", "Turn_R" })
        {
            var s = sm.AddState(name, new Vector3(name == "Turn_L" ? 50f : 550f, 120f));
            s.motion = Clip(model, name);
            s.speedParameterActive = true;
            s.speedParameter = "TurnSpeed";
        }

        var attack = sm.AddState("Attack", new Vector3(300f, 200f));
        attack.motion = Clip(model, "Attack");
        var back = attack.AddTransition(loco);
        back.hasExitTime = true;
        back.exitTime = 0.95f;
        back.duration = 0.1f;

        var death = sm.AddState("Death", new Vector3(300f, 320f));
        death.motion = Clip(model, "Death");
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
            pairs[i] = new System.Collections.Generic.KeyValuePair<AnimationClip, AnimationClip>(pairs[i].Key, Clip(model, pairs[i].Key.name));
        ovr.ApplyOverrides(pairs);
        EditorUtility.SetDirty(ovr);
        return ovr;
    }

    static void BuildAntPrefab(string model, string role, RuntimeAnimatorController controller)
    {
        var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(ModelFolder + model + ".fbx");
        var go = (GameObject)PrefabUtility.InstantiatePrefab(fbx);
        go.name = "Ant_" + role;
        var animator = go.GetComponent<Animator>();
        if (animator == null) animator = go.AddComponent<Animator>();
        animator.runtimeAnimatorController = controller;
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.CullCompletely;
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
