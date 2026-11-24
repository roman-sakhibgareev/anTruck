using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering.Universal;

// Focused model review in disposable preview scenes: no Play Mode, saves, or scene edits.
// unity command run_script --project-path "F:/unity/My project" -- --file Tools/BossModelChecks.cs --entry BossModelChecks.Review
public static class BossModelChecks
{
    static string Root => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Temp", "BossModelReview"));
    static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }

    static void Frame(Camera camera, Bounds bounds, Vector3 view)
    {
        camera.transform.position = bounds.center + view.normalized * 45f;
        camera.transform.LookAt(bounds.center);
        float size = 0f;
        for (int i = 0; i < 8; i++)
        {
            Vector3 corner = Vector3.Scale(bounds.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
            size = Mathf.Max(size, Mathf.Abs(Vector3.Dot(corner, camera.transform.up)), Mathf.Abs(Vector3.Dot(corner, camera.transform.right)) / camera.aspect);
        }
        camera.orthographicSize = size * 1.15f;
    }

    public static string ReviewBroods() => ReviewBroods(null);
    public static string ReviewWeaverBrood() => ReviewBroods(BossKind.Weaver);

    public static string CheckShieldBreak()
    {
        Require(EditorApplication.isPlaying && !string.IsNullOrEmpty(SaveSystem.TestDirectory), "Requires a fresh isolated test run.");
        DebugOptions.TestMode(true);
        var def = BossDefs.Scaled(BossDefs.Get(BossKind.Ironback), 2);
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/Bosses/B1_Ironback.fbx");
        var boss = BossActor.Create(def, TestPolygon.Centre + new Vector3(160f, 0f, 160f), prefab);
        try
        {
            boss.enabled = false;
            var shield = boss.modules.Single(m => m.def.node == "Mod_PlateFront");
            var horn = boss.modules.Single(m => m.def.node == "Mod_Horn");
            Require(horn.node.IsChildOf(shield.node), "Horn is not attached to its shield.");
            typeof(BossActor).GetMethod("DamageModule", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(boss, new object[] { shield, shield.max + 1f });
            Require(shield.broken && horn.broken && horn.hp == 0f, "Detached horn still has live module state.");
            Require(shield.node.GetComponent<Rigidbody>() != null && horn.node.GetComponent<Rigidbody>() == null, "Nested horn received its own rigidbody.");
            UnityEngine.Object.Destroy(shield.node.gameObject);
            return "Ironback shield break: horn leaves attached, becomes broken, and shares one gib rigidbody.";
        }
        finally { UnityEngine.Object.Destroy(boss.gameObject); }
    }

    static string ReviewBroods(BossKind? kind)
    {
        Require(EditorApplication.isPlaying && !string.IsNullOrEmpty(SaveSystem.TestDirectory), "Requires a fresh isolated test run.");
        DebugOptions.TestMode(true);
        var ants = AntManager.Instance;
        var swap = typeof(AntManager).GetMethod("EnsureRigged", BindingFlags.NonPublic | BindingFlags.Instance);
        var despawn = typeof(AntManager).GetMethod("Kill", BindingFlags.NonPublic | BindingFlags.Instance);
        var defs = BossDefs.All.Where(d => !kind.HasValue || d.kind == kind.Value).SelectMany(d => BossDefs.Guards(d.kind)).Distinct().ToArray();
        var roster = BossDefs.All.SelectMany(d => BossDefs.Guards(d.kind)).Distinct().ToArray();
        var report = new List<string>();
        Directory.CreateDirectory(Root);
        for (int index = 0; index < defs.Length; index++)
        {
            var def = defs[index];
            int captureIndex = Array.IndexOf(roster, def);
            var ant = ants.SpawnGuard(def, TestPolygon.Centre + new Vector3(80f, 0f, 80f), 2);
            Require(ant != null && !ant.cube && ant.visual != null, def.nameRu + " missing visual.");
            var cameraGo = new GameObject("BroodReviewCamera");
            var camera = cameraGo.AddComponent<Camera>();
            var rt = new RenderTexture(512, 512, 24);
            var pixels = new Texture2D(512, 512, TextureFormat.RGB24, false);
            var previousRt = RenderTexture.active;
            try
            {
                ant.frozen = true;
                camera.orthographic = true;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.115f, 0.13f, 0.14f);
                camera.cullingMask = 1 << 30;
                camera.targetTexture = rt;
                cameraGo.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = false;
                for (int pass = 0; pass < 2; pass++)
                {
                    if (pass == 1) swap.Invoke(ants, new object[] { ant });
                    foreach (var t in ant.visual.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 30;
                    ant.animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    ant.animator.SetFloat("Gait", 1f);
                    ant.animator.SetFloat("MoveSpeed", 1f);
                    for (int frame = 0; frame < 8; frame++)
                    {
                        ant.animator.Update(0.1f);
                        if (ant.guardParts == null) continue;
                        foreach (var group in ant.visual.GetComponentsInChildren<Transform>(true).Where(t => t.name == "HeadGroup" || t.name == "GasterGroup"))
                        {
                            if (group.childCount == 0) continue;
                            Require(ant.limbs.TryAnchor(group.name == "HeadGroup", out var bone, out var restInv), def.nameRu + " missing bone.");
                            Require(group.parent == bone && Vector3.Distance(group.localPosition, restInv.GetColumn(3)) < 0.001f,
                                def.nameRu + " attachment drift.");
                        }
                    }
                    var renderers = ant.visual.GetComponentsInChildren<Renderer>();
                    Bounds bounds = renderers[0].bounds;
                    foreach (var r in renderers) bounds.Encapsulate(r.bounds);
                    Frame(camera, bounds, new Vector3(1f, 0.6f, 1.1f));
                    camera.Render();
                    RenderTexture.active = rt;
                    pixels.ReadPixels(new Rect(0, 0, 512, 512), 0, 0);
                    pixels.Apply();
                    File.WriteAllBytes(Path.Combine(Root, "brood_" + captureIndex.ToString("00") + "_" + pass + ".png"), pixels.EncodeToPNG());
                }
                var oldGroups = ant.visual.GetComponentsInChildren<Transform>(true).Where(t => t.name == "HeadGroup" || t.name == "GasterGroup" || t.name == "GuardParts").ToArray();
                BossGuardLook.Detach(ant);
                Require(ant.guardParts == null && oldGroups.All(t => t == null || t.childCount == 0 || !t.gameObject.activeInHierarchy), def.nameRu + " pooled attachment left active.");
                BossGuardLook.Attach(ant);
                report.Add(index + ": " + def.nameRu + " animated anchors, full-rig swap and detach/reattach passed");
            }
            finally
            {
                // Test-owned visual layers must not leak into the pool.
                if (ant.visual != null) foreach (var t in ant.visual.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 0;
                despawn.Invoke(ants, new object[] { ant, false, 0 });
                RenderTexture.active = previousRt;
                UnityEngine.Object.DestroyImmediate(cameraGo);
                UnityEngine.Object.DestroyImmediate(rt);
                UnityEngine.Object.DestroyImmediate(pixels);
            }
        }
        File.WriteAllLines(Path.Combine(Root, kind.HasValue ? "brood_recheck.txt" : "broods.txt"), report);
        return defs.Length + " brood variants: animation, rig swap, detach and reattach passed; frame " + Time.frameCount;
    }

    public static string InspectBroods()
    {
        var roles = AssetDatabase.FindAssets("t:AntRole", new[] { "Assets/Prototype/Ants" })
            .Select(g => AssetDatabase.LoadAssetAtPath<AntRole>(AssetDatabase.GUIDToAssetPath(g)))
            .Where(r => r != null && r.prefab != null).ToArray();
        return string.Join("; ", roles.Where(r => r.type == AntRoleType.Soldier || r.type == AntRoleType.Hopper || r.type == AntRoleType.Leafcutter)
            .Select(r => r.name + " " + r.modelSize + ": " + string.Join(",", r.prefab.GetComponentsInChildren<Transform>(true).Select(t => t.name).Take(25))));
    }

    public static string Review()
    {
        Require(!EditorApplication.isPlayingOrWillChangePlaymode, "Stop Play Mode before model review.");
        Directory.CreateDirectory(Root);
        var random = UnityEngine.Random.state;
        var report = new List<string>();
        try
        {
            UnityEngine.Random.InitState(173);
            CheckResources();
            foreach (var def in BossDefs.All) report.Add(ReviewOne(def));
            File.WriteAllLines(Path.Combine(Root, "validation.txt"), report);
            return string.Join("; ", report) + " | Captures: " + Root;
        }
        finally { UnityEngine.Random.state = random; }
    }

    public static string CheckResources()
    {
        var models = Resources.Load<BossModels>("BossModels");
        Require(models != null && models.prefabs.Length == BossDefs.Count, "BossModels resource is incomplete.");
        for (int i = 0; i < BossDefs.Count; i++)
            Require(models.prefabs[i] == AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/Bosses/" + BossDefs.All[i].model + ".fbx"), "BossModels reference changed at " + i);
        return "All six existing BossModels resource references retained.";
    }

    static string ReviewOne(BossDef def)
    {
        var scene = EditorSceneManager.NewPreviewScene();
        RenderTexture rt = null;
        Texture2D pixels = null;
        Camera captureCamera = null;
        var previousRt = RenderTexture.active;
        try
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/Bosses/" + def.model + ".fbx");
            Require(prefab != null, def.model + " missing.");
            var model = UnityEngine.Object.Instantiate(prefab);
            SceneManager.MoveGameObjectToScene(model, scene);
            BossModelFix.Normalize(model);
            BossLook.Apply(model, 2);
            var transforms = model.GetComponentsInChildren<Transform>(true);
            var names = transforms.Select(t => t.name).ToArray();
            Require(names.Distinct().Count() == names.Length, def.model + " duplicate nodes.");
            foreach (var module in def.modules) Require(names.Contains(module.node), def.model + " missing " + module.node);
            foreach (var marker in new[] { "Body", "Head", "Mark_Core", "Mark_Mouth", "Mark_Top" })
                Require(names.Contains(marker), def.model + " missing " + marker);
            Require(transforms.All(t => Vector3.Distance(t.localScale, Vector3.one) < 0.001f && Quaternion.Angle(t.localRotation, Quaternion.identity) < 0.01f), def.model + " dirty transforms.");
            var positions = transforms.ToDictionary(t => t, t => t.localPosition);
            var rig = new BossRig();
            rig.Init(model.transform);
            var renderers = model.GetComponentsInChildren<Renderer>();
            Bounds bounds = renderers[0].bounds;
            foreach (var r in renderers) bounds.Encapsulate(r.bounds);
            Require(bounds.min.y >= -0.15f, def.model + " below-ground geometry: " + bounds.min.y);
            var cameraGo = new GameObject("ModelReviewCamera");
            SceneManager.MoveGameObjectToScene(cameraGo, scene);
            var camera = cameraGo.AddComponent<Camera>();
            captureCamera = camera;
            camera.scene = scene;
            camera.backgroundColor = new Color(0.115f, 0.13f, 0.14f);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.orthographic = true;
            camera.orthographicSize = Mathf.Max(bounds.extents.y, Mathf.Max(bounds.extents.x, bounds.extents.z) * 0.75f) * 1.35f;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 200f;
            cameraGo.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = false;
            var lightGo = new GameObject("ModelReviewLight");
            SceneManager.MoveGameObjectToScene(lightGo, scene);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 2.0f;
            lightGo.transform.rotation = Quaternion.Euler(40f, -35f, 0f);
            rt = new RenderTexture(512, 512, 24);
            pixels = new Texture2D(512, 512, TextureFormat.RGB24, false);
            camera.targetTexture = rt;
            string folder = Path.Combine(Root, def.model);
            Directory.CreateDirectory(folder);
            Action<string, Vector3> capture = (name, view) => {
                Frame(camera, bounds, view);
                camera.Render();
                RenderTexture.active = rt;
                pixels.ReadPixels(new Rect(0, 0, 512, 512), 0, 0);
                pixels.Apply();
                File.WriteAllBytes(Path.Combine(folder, name + ".png"), pixels.EncodeToPNG());
            };
            capture("rest", new Vector3(1f, 0.65f, 1.2f));
            capture("side", new Vector3(1f, 0.3f, 0f));
            capture("front", new Vector3(0f, 0.3f, 1f));
            for (int frame = 0; frame < 12; frame++)
            {
                for (int step = 0; step < 8; step++) rig.Tick(1f / 30f, def.walkSpeed, 25f, new Vector3(0.35f, 0f, 1f), 0f, 0f, 0.1f);
                capture("walk_" + frame.ToString("00"), new Vector3(1f, 0.65f, 1.2f));
            }
            foreach (var pose in def.attacks.Select(a => a.pose).Distinct())
            {
                rig.SetPose(pose);
                for (int step = 0; step < 30; step++) rig.Tick(1f / 30f, 0f, 0f, Vector3.forward, 1f, 0f, 0.2f);
                capture("pose_" + pose, new Vector3(1f, 0.65f, 1.2f));
            }
            Require(transforms.All(t => Vector3.Distance(t.localPosition, positions[t]) < (t.name == "Body" ? 5f : 0.001f)), def.model + " articulated joint translated away from its parent.");
            rig.ResetPose();
            foreach (var module in def.modules)
            {
                var node = transforms.Single(t => t.name == module.node);
                rig.Release(node);
                node.gameObject.SetActive(false);
                rig.Tick(1f / 30f, 0f, 0f, Vector3.forward, 0f, 0f, 0f);
            }
            capture("modules_removed", new Vector3(1f, 0.65f, 1.2f));
            // A fresh rig/model checks death without the intentionally detached modules.
            foreach (var t in transforms) t.gameObject.SetActive(true);
            rig.ResetPose();
            rig.Init(model.transform);
            for (int step = 0; step < 60; step++) rig.TickDeath(1f / 30f);
            capture("death", new Vector3(1f, 0.65f, 1.2f));
            int tris = model.GetComponentsInChildren<MeshFilter>().Sum(m => m.sharedMesh.triangles.Length / 3);
            return def.model + ": " + tris + " tris; " + def.modules.Length + " modules; markers, joints, poses, release and death checked";
        }
        finally
        {
            RenderTexture.active = previousRt;
            if (captureCamera != null) captureCamera.targetTexture = null;
            if (rt != null) UnityEngine.Object.DestroyImmediate(rt);
            if (pixels != null) UnityEngine.Object.DestroyImmediate(pixels);
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }
}
