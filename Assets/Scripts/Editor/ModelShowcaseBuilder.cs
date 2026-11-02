using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Tools > Truck Prototype > Build Model Showcase: a scene (Assets/Scenes/ModelShowcase.unity) that lays out every
// model the game build uses (build scenes + Resources dependencies) in labelled rows (one row per Assets/Models folder, rows wrap), for checking looks and scale.
// Docs/Design/MODEL_SHOWCASE.md. Re-run after adding models; the scene is generated, never hand-edited.
public static class ModelShowcaseBuilder
{
    const string ScenePath = "Assets/Scenes/ModelShowcase.unity";
    const float RowWidth = 220f;   // a group wraps to a new row past this width
    const float Gap = 3f;

    [MenuItem("Tools/Truck Prototype/Build Model Showcase")]
    public static void Build()
    {
        string previous = SceneManager_ActivePath();
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        var sun = new GameObject("Sun").AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.intensity = 1.2f;
        sun.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.55f, 0.58f, 0.6f);

        var groups = Collect();
        var root = new GameObject("Showcase").transform;
        float z = 0f, maxX = 0f;
        int count = 0;
        foreach (var g in groups)
        {
            var shown = new List<Shown>();
            foreach (var path in g.items)
                shown.Add(new Shown { prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path), scale = 1f, label = Path.GetFileNameWithoutExtension(path) });
            if (g.name == InGameGroup) shown = InGameScaled();
            if (g.poi != null) shown = g.poi;
            var header = Label(root, g.name.ToUpperInvariant() + "  (" + shown.Count + ")", new Vector3(0f, 0.1f, z + 4f), 6f);
            header.name = "Group_" + g.name;
            z += 12f;
            float x = 0f, rowDepth = 0f;
            foreach (var item in shown)
            {
                var prefab = item.prefab;
                if (prefab == null && item.make == null) continue;
                var go = item.make != null ? item.make() : (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                go.transform.SetParent(root, false);
                go.transform.localScale = Vector3.one * item.scale;
                var b = Bounds(go);
                float w = Mathf.Max(1.5f, b.size.x), d = Mathf.Max(1.5f, b.size.z);
                if (x > 0f && x + w > RowWidth) { x = 0f; z += rowDepth + 5f; rowDepth = 0f; }
                // Stand the model on y = 0 with its footprint corner at (x, z).
                go.transform.position += new Vector3(x - b.min.x, -b.min.y, z - b.min.z);
                Label(root, item.label, new Vector3(x + w * 0.5f, 0.05f, z - 1.2f), Mathf.Clamp(w * 0.12f, 0.5f, 2.5f));
                x += w + Gap;
                maxX = Mathf.Max(maxX, x);
                rowDepth = Mathf.Max(rowDepth, d);
                count++;
            }
            z += rowDepth + 14f;
        }

        var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ground.name = "Ground";
        ground.transform.position = new Vector3(maxX * 0.5f, -0.02f, z * 0.5f);
        ground.transform.localScale = new Vector3(maxX / 10f + 4f, 1f, z / 10f + 4f);
        var gm = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = new Color(0.32f, 0.35f, 0.3f) };
        ground.GetComponent<MeshRenderer>().sharedMaterial = gm;

        var cam = new GameObject("Main Camera").AddComponent<Camera>();
        cam.tag = "MainCamera";
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.5f, 0.65f, 0.8f);
        cam.farClipPlane = 3000f;
        cam.transform.position = new Vector3(60f, 70f, -50f);
        cam.transform.rotation = Quaternion.Euler(50f, 0f, 0f);

        EditorSceneManager.SaveScene(scene, ScenePath);
        Debug.Log("ModelShowcase: " + count + " models in " + groups.Count + " groups -> " + ScenePath);
        if (!string.IsNullOrEmpty(previous) && File.Exists(previous)) EditorSceneManager.OpenScene(previous, OpenSceneMode.Single);
    }

    static string SceneManager_ActivePath() => UnityEngine.SceneManagement.SceneManager.GetActiveScene().path;

    class Group { public string name; public List<string> items = new List<string>(); public List<Shown> poi; }
    class Shown { public GameObject prefab; public System.Func<GameObject> make; public float scale; public string label; }

    // POI buildings (Docs/Design/MAP_POI.md) have no model files: PoiGeometry builds them, PoiShowcaseModel rebuilds
    // them in the scene. One group per site kind with each distinct building once, plus one group of damage stages.
    static readonly PoiKind[] PoiKinds = { PoiKind.Town, PoiKind.Sanatorium, PoiKind.Factory, PoiKind.Institute };

    static Shown PoiItem(PoiBuildingSpec spec, int seed, int stage, string label) => new Shown
    {
        scale = 1f,
        label = label,
        make = () =>
        {
            var go = new GameObject("Poi_" + spec.role + "_" + stage);
            var m = go.AddComponent<PoiShowcaseModel>();
            m.spec = spec;
            m.seed = seed;
            m.stage = stage;
            m.Rebuild();
            return go;
        },
    };

    static void AddPoiGroups(SortedDictionary<string, Group> map)
    {
        var stages = new List<Shown>();
        foreach (var kind in PoiKinds)
        {
            var site = new PoiSite { kind = kind, center = Vector2.zero, dir = Vector2.up, seed = 1234 + (int)kind, name = kind.ToString() };
            var plan = PoiPlanner.Plan(site);
            var items = new List<Shown>();
            var seen = new HashSet<string>();
            int big = -1;
            float bigVol = 0f;
            for (int bi = 0; bi < plan.buildings.Count; bi++)
            {
                var s = plan.buildings[bi];
                s.pos = Vector2.zero;
                s.yaw = 0f;
                float vol = s.width * s.depth * s.Height;
                if (s.role != PoiRole.Chimney && s.role != PoiRole.WaterTower && vol > bigVol) { bigVol = vol; big = bi; }
                string key = s.role + "|" + s.style + "|" + s.roof + "|" + s.floors + "|" + s.portico + "|" + s.name;
                if (!seen.Add(key)) continue;
                items.Add(PoiItem(s, site.seed * 131 + bi * 7919, 0, s.name + " (" + s.role + ", " + s.style + ", " + s.floors + ")"));
            }
            // Damage stages 0-3 and rubble of the biggest building of each kind.
            if (big >= 0)
            {
                var s = plan.buildings[big];
                s.pos = Vector2.zero;
                s.yaw = 0f;
                for (int st = 0; st <= 4; st++)
                    stages.Add(PoiItem(s, site.seed * 131 + big * 7919, st, kind + ": " + s.name + (st == 4 ? " - rubble" : " - stage " + st)));
            }
            map["POI_" + kind] = new Group { name = "POI_" + kind, poi = items };
        }
        map["POI_Stages"] = new Group { name = "POI_Stages", poi = stages };
    }

    // Models at the size the game shows them: the hives by mega tier (AnthillSettings.Hive) and the giant ants by role scale.
    const string InGameGroup = "InGameScale";
    static List<Shown> InGameScaled()
    {
        var list = new List<Shown>();
        var settings = AssetDatabase.LoadAssetAtPath<AnthillSettings>("Assets/Prototype/AnthillSettings.asset");
        if (settings != null)
            for (int i = 0; i < settings.HiveVariants; i++)
            {
                var hive = settings.Hive(i);
                if (hive.prefab != null) list.Add(new Shown { prefab = hive.prefab, scale = hive.Scale, label = "Hive tier " + (i + 1) + " x" + hive.Scale.ToString("0.##") });
            }
        foreach (var guid in AssetDatabase.FindAssets("t:AntRole", new[] { "Assets/Prototype/Ants" }))
        {
            var role = AssetDatabase.LoadAssetAtPath<AntRole>(AssetDatabase.GUIDToAssetPath(guid));
            if (role != null && role.IsGiant && role.prefab != null)
                list.Add(new Shown { prefab = role.prefab, scale = role.scale, label = role.type + " x" + role.scale.ToString("0.##") });
        }
        return list;
    }

    // Asset paths that end up in the game build: everything the build scenes and Resources folders depend on.
    static HashSet<string> UsedInGame()
    {
        var roots = new List<string>();
        foreach (var s in EditorBuildSettings.scenes) if (s.enabled) roots.Add(s.path);
        foreach (var guid in AssetDatabase.FindAssets("", new[] { "Assets/Resources" }))
        {
            string p = AssetDatabase.GUIDToAssetPath(guid);
            if (!AssetDatabase.IsValidFolder(p)) roots.Add(p);
        }
        return new HashSet<string>(AssetDatabase.GetDependencies(roots.ToArray(), true));
    }

    // Only models the game uses (UsedInGame). One group per Assets/Models subfolder (Props split by its own
    // subfolders), Resources_<folder> for runtime-loaded ones, plus the weapon / prefab folders.
    static List<Group> Collect()
    {
        var used = UsedInGame();
        var map = new SortedDictionary<string, Group>();
        int skipped = 0;
        void Add(string key, string path)
        {
            if (!used.Contains(path)) { skipped++; return; }
            if (!map.TryGetValue(key, out var g)) map[key] = g = new Group { name = key };
            g.items.Add(path);
        }
        foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { "Assets" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (!path.EndsWith(".fbx", System.StringComparison.OrdinalIgnoreCase)) continue;
            string[] parts = path.Split('/');   // Assets / <top> / [<area> / [<sub> /]] file
            string key;
            if (parts[1] == "Models")
            {
                key = parts.Length <= 3 ? "Misc" : parts[2];
                if (parts[2] == "Props" && parts.Length > 4) key = "Props_" + parts[3];
            }
            else if (parts[1] == "Resources") key = parts.Length <= 3 ? "Resources" : "Resources_" + parts[2];
            else key = parts.Length <= 2 ? "Misc" : parts[1];
            Add(key, path);
        }
        foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prototype/WeaponModels", "Assets/Prefabs" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            Add(path.StartsWith("Assets/Prefabs") ? "Prefabs" : "WeaponPrefabs", path);
        }
        Debug.Log("ModelShowcase: skipped " + skipped + " models not used by the game build");
        map[InGameGroup] = new Group { name = InGameGroup };
        AddPoiGroups(map);
        var list = new List<Group>(map.Values);
        foreach (var g in list) g.items.Sort();
        return list;
    }

    static Bounds Bounds(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.one);
        var b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    // A flat label lying on the ground, readable from above.
    static Transform Label(Transform parent, string text, Vector3 position, float size)
    {
        var go = new GameObject("Label_" + text);
        go.transform.SetParent(parent, false);
        go.transform.position = position;
        go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        var tm = go.AddComponent<TextMesh>();
        tm.text = text;
        tm.anchor = TextAnchor.UpperCenter;
        tm.alignment = TextAlignment.Center;
        tm.characterSize = size * 0.35f;
        tm.fontSize = 48;
        tm.color = Color.white;
        var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        tm.font = font;
        go.GetComponent<MeshRenderer>().sharedMaterial = font.material;
        return go.transform;
    }
}
