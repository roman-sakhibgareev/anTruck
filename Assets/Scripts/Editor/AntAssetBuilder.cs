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
