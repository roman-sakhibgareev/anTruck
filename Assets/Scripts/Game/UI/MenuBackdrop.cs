using System.Collections.Generic;
using UnityEngine;

// Living background of the main menu: foragers walk in from off screen, pick up supplies lying at random
// spots (a few big ones up front, a crowd in the middle by the village) and carry them away; far away
// in the fog stand stage 2 abomination hives while a colossal giant ant slowly crosses the
// horizon. A separate diorama high above the map, seen by its own camera; the real world (paused
// behind the menu) is not touched, only the fog / ambient / sun are borrowed and restored in
// Hide(). Everything runs on unscaled time (the game is paused while the menu is up).
[DefaultExecutionOrder(300)]
public partial class MenuBackdrop : MonoBehaviour
{
    // ---- Tuning ----
    const float RootHeight = 4000f;                    // above the map: the real world is never in view
    // Foragers walk in from off screen (left or right), pick up supplies lying at a random spot in view and
    // carry them off screen on the other side. Bands are distance from the camera (m); the camera looks
    // ~22 deg right of +Z and sees about -20..65 deg (the menu buttons cover the left part).
    const float ViewYawMin = 8f, ViewYawMax = 58f, OffYawLeft = -55f, OffYawRight = 100f;
    const float FrontDistMin = 14f, FrontDistMax = 24f, MidDistMin = 52f, MidDistMax = 78f;
    const float WorkerScale = 1.8f;                    // bigger than in the game: the menu is a close-up
    const float FarWorkerScale = 1.4f;
    const float GiantScale = 3.2f;                     // twice as far as before, twice as big: same size on screen
    const float GiantZ = 660f, GiantRange = 760f;
    static readonly Color FogColor = new Color(0.40f, 0.30f, 0.34f);
    const float FogDensity = 0.0022f;
    const float MenuPs1FogEnd = 1100f;                 // linear range of the PS1 shader fog (it has no exponential mode)
    // Hives: x, z, extra scale. The hive models are ~190 m wide; they stand twice as far as the
    // first version (and are scaled up a bit so they still read through the fog).
    static readonly Vector3[] HiveSpots = { new Vector3(110f, 700f, 1.7f), new Vector3(420f, 800f, 1.8f), new Vector3(800f, 830f, 1.6f) };

    // Same clip timings as AntManager's forager carry.
    const float GrabLength = 1.2f, GrabAttachAt = 0.6f, DropLength = 1f, DropReleaseAt = 0.27f;

    static readonly int LocomotionHash = Animator.StringToHash("Locomotion");
    static readonly int CarryHash = Animator.StringToHash("Carry");
    static readonly int GrabHash = Animator.StringToHash("Grab");
    static readonly int DropHash = Animator.StringToHash("Drop");
    static readonly int AlertHash = Animator.StringToHash("Alert");
    static readonly int GaitParam = Animator.StringToHash("Gait");
    static readonly int MoveSpeedParam = Animator.StringToHash("MoveSpeed");
    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    class Worker
    {
        public Transform t;
        public Animator anim;
        public AntLimbRig limbs;
        public GameObject loot;         // carried (in the carry socket)
        public GameObject groundLoot;   // waiting at the pick-up spot
        public Vector3 lootFrom;        // socket-local pose of the item at pick-up, blended to the socket
        public Quaternion lootFromRot;
        public float lootBlend = 1f;
        public int phase;               // 0 to the spot, 1 grabbing, 2 carrying off screen
        public float timer, wait;
        public Vector3 target, exit;
        public float scale;
        public float distMin, distMax;  // the band of the scene this forager works in
    }

    class Fading
    {
        public GameObject go;
        public Vector3 scale;
        public float t;
    }

    AntManager ants;
    AnthillSettings settings;
    Camera cam, mainCam;
    Transform root;
    Light ownLight;
    Material groundMat;
    readonly List<Worker> workers = new List<Worker>();
    readonly List<Fading> fading = new List<Fading>();
    Transform giant;
    Animator giantAnim;
    float giantSpeed, giantWait, giantAlert;
    float time;
    System.Random rng;
    bool shown;

    // Borrowed scene state.
    bool oldFog, hadSun;
    FogMode oldFogMode;
    Color oldFogColor, oldAmbient, oldSunColor;
    float oldFogDensity, oldSunIntensity;
    UnityEngine.Rendering.AmbientMode oldAmbientMode;
    Light sun;
    Quaternion oldSunRotation;

    public static MenuBackdrop Create(Transform parent, AntManager ants, AnthillSettings settings)
    {
        var go = new GameObject("MenuBackdrop");
        go.transform.SetParent(parent, false);
        var b = go.AddComponent<MenuBackdrop>();
        b.ants = ants;
        b.settings = settings;
        return b;
    }

    public void Show()
    {
        if (shown) return;
        shown = true;
        if (root == null) Build();
        root.gameObject.SetActive(true);

        mainCam = Camera.main;
        if (mainCam != null) mainCam.enabled = false;
        BorrowLighting();
        cam.enabled = true;
    }

    public void Hide()
    {
        if (!shown) return;
        shown = false;
        if (mainCam != null) mainCam.enabled = true;
        cam.enabled = false;
        RestoreLighting();
        // The diorama is not needed any more in this scene.
        Destroy(root.gameObject);
        root = null;
        DestroyFoliage();
        workers.Clear();
        fading.Clear();
        giant = null;
    }

    void OnDestroy()
    {
        if (shown) RestoreLighting();
    }

    // ---------- Lighting ----------

    void BorrowLighting()
    {
        oldFog = RenderSettings.fog;
        oldFogMode = RenderSettings.fogMode;
        oldFogColor = RenderSettings.fogColor;
        oldFogDensity = RenderSettings.fogDensity;
        oldAmbientMode = RenderSettings.ambientMode;
        oldAmbient = RenderSettings.ambientLight;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Exponential;
        RenderSettings.fogColor = FogColor;
        RenderSettings.fogDensity = FogDensity;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.50f, 0.50f, 0.56f) * Ps1Style.AmbMul;

        sun = RenderSettings.sun;
        if (sun == null)
            foreach (var l in FindObjectsByType<Light>())
                if (l.type == LightType.Directional && l != ownLight) { sun = l; break; }
        hadSun = sun != null;
        if (hadSun)
        {
            oldSunColor = sun.color;
            oldSunIntensity = sun.intensity;
            oldSunRotation = sun.transform.rotation;
            sun.color = new Color(1f, 0.88f, 0.72f);
            sun.intensity = 1.3f * Ps1Style.SunMul;
            sun.transform.rotation = Quaternion.Euler(34f, 150f, 0f);
        }
    }

    void RestoreLighting()
    {
        RenderSettings.fog = oldFog;
        RenderSettings.fogMode = oldFogMode;
        RenderSettings.fogColor = oldFogColor;
        RenderSettings.fogDensity = oldFogDensity;
        RenderSettings.ambientMode = oldAmbientMode;
        RenderSettings.ambientLight = oldAmbient;
        if (hadSun && sun != null)
        {
            sun.color = oldSunColor;
            sun.intensity = oldSunIntensity;
            sun.transform.rotation = oldSunRotation;
        }
    }

    // ---------- Building the diorama ----------

    Material Mat(Color color, float smooth = 0.05f)
    {
        var m = new Material(groundMat.shader);
        m.SetColor(BaseColorId, color);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
        return m;
    }

    void Build()
    {
        rng = new System.Random(7);
        var workerRole = ants.roles[(int)AntRoleType.Worker];
        // The shader of the ants' own materials (URP Lit): known to work in this project.
        var shaderSource = workerRole.prefab.GetComponentInChildren<Renderer>(true).sharedMaterial;
        groundMat = new Material(shaderSource);

        root = new GameObject("MenuDiorama").transform;
        root.SetParent(transform, false);
        root.position = new Vector3(0f, RootHeight, 0f);

        var camGo = new GameObject("MenuCamera");
        camGo.transform.SetParent(transform, false);
        cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = FogColor;
        cam.fieldOfView = 55f;
        cam.nearClipPlane = 0.1f;
        cam.farClipPlane = 2600f;
        cam.depth = 100f;
        cam.allowHDR = false;
        cam.enabled = false;

        BuildGround();
        BuildSky();
        BuildScenery();
        BuildHives();
        BuildGiant();
        BuildWorkers(workerRole, rng.Next(2, 5), WorkerScale, FrontDistMin, FrontDistMax);
        BuildWorkers(workerRole, rng.Next(8, 13), FarWorkerScale, MidDistMin, MidDistMax);
        UpdateCamera();
    }

    void BuildGround()
    {
        var ground = Ps1Style.Primitive(PrimitiveType.Plane);
        ground.name = "Ground";
        Destroy(ground.GetComponent<Collider>());
        ground.transform.SetParent(root, false);
        ground.transform.localScale = new Vector3(GroundHalf / 5f, 1f, GroundHalf / 5f);
        ground.GetComponent<Renderer>().sharedMaterial = MakeGroundMaterial();
        var nearMat = MakeNearGroundMaterial();
        if (nearMat != null)
        {
            // The old flat plane stays as the far ground, sunk 0.15 m so it never z-fights the detailed patch.
            ground.transform.localPosition = new Vector3(0f, -0.15f, 0f);
            var near = Ps1Style.Primitive(PrimitiveType.Plane);
            near.name = "GroundNear";
            Destroy(near.GetComponent<Collider>());
            near.transform.SetParent(root, false);
            near.transform.localPosition = new Vector3(0f, 0f, (NearMinZ + NearMaxZ) * 0.5f);
            near.transform.localScale = new Vector3(NearHalfX * 2f / 10f, 1f, (NearMaxZ - NearMinZ) / 10f);
            near.GetComponent<Renderer>().sharedMaterial = nearMat;
        }
        // Plants (grass, crops, hedges, pebbles): MenuBackdrop.Foliage, same meshes as in the game.
        BuildFoliage();
    }

    GameObject RandomLoot()
    {
        var all = ants.lootPrefabs;
        if (all == null) return null;
        for (int tries = 0; tries < 6; tries++)
        {
            var p = all.Length > 0 ? all[rng.Next(all.Length)] : null;
            if (p != null) return p;
        }
        return null;
    }

    static void StripColliders(GameObject go)
    {
        foreach (var c in go.GetComponentsInChildren<Collider>(true)) Destroy(c);
    }

    void BuildHives()
    {
        var red = new Color(0.9f, 0.18f, 0.2f);
        for (int i = 0; i < HiveSpots.Length; i++)
        {
            var spot = HiveSpots[i];
            var level = settings.Hive(i % settings.HiveVariants);
            if (level.prefab == null) continue;
            var model = Instantiate(level.prefab, root, false);
            model.name = "Hive_" + i;
            model.transform.localPosition = new Vector3(spot.x, 0f, spot.y);
            model.transform.localRotation = Quaternion.Euler(0f, Rand(0f, 360f), 0f);
            model.transform.localScale = Vector3.one * level.Scale * spot.z;
            StripColliders(model);
            // Only the intact hill: not the damaged / ruined states.
            foreach (Transform c in model.transform)
                if (c.name.EndsWith("_Damaged") || c.name.EndsWith("_Ruins") || c.name.Contains("_Collider")) c.gameObject.SetActive(false);
            // Sickly dark tint, like the hives in the game.
            var block = new MaterialPropertyBlock();
            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            {
                r.GetPropertyBlock(block);
                Color baseColor = r.sharedMaterial != null && r.sharedMaterial.HasProperty(BaseColorId) ? r.sharedMaterial.GetColor(BaseColorId) : Color.white;
                block.SetColor(BaseColorId, baseColor * new Color(0.62f, 0.5f, 0.58f));
                r.SetPropertyBlock(block);
            }
            // A dull red glow from inside.
            var glow = new GameObject("Glow").AddComponent<Light>();
            glow.transform.SetParent(model.transform.parent, false);
            glow.transform.localPosition = new Vector3(spot.x, level.Height * spot.z * 0.3f, spot.y - level.Diameter * spot.z * 0.55f);
            glow.type = LightType.Point;
            glow.color = red;
            glow.intensity = 4f;
            glow.range = level.Diameter * spot.z * 0.9f;
            glow.shadows = LightShadows.None;
        }
    }

    void BuildGiant()
    {
        var role = ants.roles[(int)AntRoleType.GiantHorror];
        if (role == null || role.prefab == null) role = ants.roles[(int)AntRoleType.Giant];
        if (role == null || role.prefab == null) return;
        var go = Instantiate(role.prefab, root, false);
        go.name = "MenuGiant";
        StripColliders(go);
        giant = go.transform;
        giant.localScale = Vector3.one * role.scale * GiantScale;
        giantAnim = go.GetComponent<Animator>();
        if (giantAnim != null)
        {
            giantAnim.updateMode = AnimatorUpdateMode.UnscaledTime;
            giantAnim.SetFloat(GaitParam, 1f);
            giantAnim.SetFloat(MoveSpeedParam, 1f);
        }
        giantSpeed = role.NativeWalk * GiantScale;
        giantWait = 4f;
        giantAlert = 20f;
        ParkGiant();
        // Dark silhouette: the fog does the rest.
        var block = new MaterialPropertyBlock();
        foreach (var r in go.GetComponentsInChildren<Renderer>(true))
        {
            r.GetPropertyBlock(block);
            Color baseColor = r.sharedMaterial != null && r.sharedMaterial.HasProperty(BaseColorId) ? r.sharedMaterial.GetColor(BaseColorId) : Color.white;
            block.SetColor(BaseColorId, baseColor * new Color(0.5f, 0.45f, 0.5f));
            r.SetPropertyBlock(block);
        }
    }

    // Off to the right of the view, facing left.
    void ParkGiant()
    {
        giant.localPosition = new Vector3(GiantRange, 0f, GiantZ);
        giant.localRotation = Quaternion.Euler(0f, -90f, 0f);
    }

    void BuildWorkers(AntRole role, int count, float scale, float distMin, float distMax)
    {
        for (int i = 0; i < count; i++)
        {
            var go = Instantiate(role.prefab, root, false);
            go.name = "MenuWorker";
            StripColliders(go);
            go.transform.localScale = Vector3.one * role.scale * scale;
            var w = new Worker
            {
                t = go.transform,
                anim = go.GetComponent<Animator>(),
                limbs = go.GetComponent<AntLimbRig>(),
                scale = scale,
                distMin = distMin,
                distMax = distMax,
            };
            if (w.anim != null)
            {
                w.anim.updateMode = AnimatorUpdateMode.UnscaledTime;
                w.anim.SetFloat(MoveSpeedParam, 1f);
            }
            workers.Add(w);
            NewTrip(w);
            // The first ones are already on their way when the menu opens; the rest trickle in.
            if (i < Mathf.Max(1, count / 2))
            {
                Vector3 from = w.t.localPosition;
                w.t.localPosition = Vector3.Lerp(from, w.target, Rand(0.25f, 0.8f));
                w.t.localRotation = Quaternion.LookRotation(w.target - from);
                w.wait = 0f;
            }
            else w.wait = Rand(1f, 14f);
            if (w.anim != null) w.anim.Play(LocomotionHash, 0, Rand(0f, 1f));
        }
    }

    // Point in the diorama at a distance from the camera and a yaw (deg) around +Z.
    static Vector3 AtView(float dist, float yaw)
    {
        float a = yaw * Mathf.Deg2Rad;
        return new Vector3(Mathf.Sin(a) * dist, 0f, -2.5f + Mathf.Cos(a) * dist);
    }

    // A new errand: appear off screen on one side, supplies wait at a random spot in view, leave on the other side.
    void NewTrip(Worker w)
    {
        bool fromLeft = rng.NextDouble() < 0.5;
        Vector3 start = AtView(Rand(w.distMin, w.distMax), fromLeft ? OffYawLeft : OffYawRight);
        w.exit = AtView(Rand(w.distMin, w.distMax), fromLeft ? OffYawRight : OffYawLeft);
        Vector3 item = AtView(Rand(w.distMin, w.distMax), Rand(ViewYawMin, ViewYawMax));
        Vector3 dir = item - start;
        dir.y = 0f;
        dir.Normalize();
        w.t.localPosition = start;
        w.t.localRotation = Quaternion.LookRotation(dir);
        // Stop short by the jaws' reach (carry socket ahead of the body centre), so the jaws end up over the item.
        float reach = 0f;
        if (w.limbs != null && w.limbs.CarrySocket != null)
            reach = Mathf.Max(0f, Vector3.Dot(w.limbs.CarrySocket.position - w.t.position, w.t.forward));
        // -0.55 m: WalkTo stops within 0.4 m of the target and the grab pose reaches a bit further (measured).
        w.target = item - dir * Mathf.Max(0f, reach - 0.55f);
        w.phase = 0;
        if (w.loot != null) { Destroy(w.loot); w.loot = null; }
        if (w.groundLoot != null) Destroy(w.groundLoot);
        w.groundLoot = null;
        var prefab = RandomLoot();
        if (prefab != null)
        {
            var go = Instantiate(prefab, root, false);
            StripColliders(go);
            go.name = "MenuSupply";
            go.transform.localPosition = item;
            go.transform.localRotation = Quaternion.Euler(0f, Rand(0f, 360f), 0f);
            // Same size as when carried: the carry socket's scale.
            float s = w.limbs != null && w.limbs.CarrySocket != null ? w.limbs.CarrySocket.lossyScale.x : w.scale;
            go.transform.localScale = go.transform.localScale * s;
            w.groundLoot = go;
        }
    }

    // ---------- Update ----------

    // Ps1Atmosphere (order 200) rewrites the PS1 override fog and RenderSettings fog every frame with the in-game
    // day/night murk (night: near black, 70-150 m). Run after it and put the menu's own fog back, otherwise the
    // hives and the giant at 700+ m fade to black instead of into the horizon colour of the menu sky.
    void LateUpdate()
    {
        if (!shown) return;
        PushFoliageGlobals();
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Exponential;
        RenderSettings.fogColor = FogColor;
        RenderSettings.fogDensity = FogDensity;
        if (Ps1Style.Enabled)
        {
            Ps1Style.OverrideFog = true;
            Ps1Style.FogStart = 20f; Ps1Style.FogEnd = MenuPs1FogEnd;
            Ps1Style.FogColor = FogColor;
        }
    }

    void Update()
    {
        if (!shown) return;
        float dt = Time.unscaledDeltaTime;
        time += dt;
        UpdateCamera();
        UpdateSky();
        DrawFoliage();
        for (int i = 0; i < workers.Count; i++) UpdateWorker(workers[i], dt);
        Separate();
        UpdateGiant(dt);
        for (int i = fading.Count - 1; i >= 0; i--)
        {
            var f = fading[i];
            f.t += dt;
            if (f.go == null || f.t >= 1.2f)
            {
                if (f.go != null) Destroy(f.go);
                fading.RemoveAt(i);
            }
            else f.go.transform.localScale = f.scale * (1f - f.t / 1.2f);
        }
    }

    // The ants are puppets without physics: keep them from walking through each other by
    // pushing overlapping pairs apart (flat, on the ground).
    void Separate()
    {
        for (int i = 0; i < workers.Count; i++)
            for (int j = i + 1; j < workers.Count; j++)
            {
                var a = workers[i];
                var b = workers[j];
                float min = (a.scale + b.scale) * 1.15f;
                Vector3 d = a.t.localPosition - b.t.localPosition;
                d.y = 0f;
                float dist = d.magnitude;
                if (dist >= min) continue;
                Vector3 dir = dist > 0.001f ? d / dist : Vector3.right;
                float overlap = min - dist;
                // Ants that stand still (grabbing / dropping) give way less than walkers.
                float wa = a.phase == 1 || a.phase == 3 ? 0.3f : 1f;
                float wb = b.phase == 1 || b.phase == 3 ? 0.3f : 1f;
                float sum = wa + wb;
                a.t.localPosition += dir * overlap * wb / sum;
                b.t.localPosition -= dir * overlap * wa / sum;
            }
    }

    // Slow drift so the picture is alive even when nothing is in front of the lens.
    void UpdateCamera()
    {
        Vector3 pos = root.position + new Vector3(Mathf.Sin(time * 0.11f) * 1.2f, 6f + Mathf.Sin(time * 0.17f) * 0.1f, -2.5f);
        cam.transform.position = pos;
        cam.transform.rotation = Quaternion.Euler(8f, 22f + Mathf.Sin(time * 0.07f) * 2.5f, 0f);
    }

    void UpdateWorker(Worker w, float dt)
    {
        if (w.wait > 0f) { w.wait -= dt; return; }
        var role = ants.roles[(int)AntRoleType.Worker];
        if (w.loot != null && w.lootBlend < 1f)
        {
            w.lootBlend = Mathf.Min(1f, w.lootBlend + dt / 0.25f);
            float k = Mathf.SmoothStep(0f, 1f, w.lootBlend);
            w.loot.transform.localPosition = Vector3.Lerp(w.lootFrom, Vector3.zero, k);
            w.loot.transform.localRotation = Quaternion.Slerp(w.lootFromRot, Quaternion.identity, k);
        }
        switch (w.phase)
        {
            case 0:
                if (WalkTo(w, role, dt))
                {
                    w.timer = GrabLength;
                    w.phase = 1;
                    Cross(w, GrabHash);
                    SetGait(w, 0f);
                }
                break;
            case 1:
                w.timer -= dt;
                if (w.loot == null && w.timer <= GrabLength - GrabAttachAt) AttachLoot(w);
                if (w.timer <= 0f)
                {
                    w.phase = 2;
                    w.target = w.exit;
                    Cross(w, CarryHash);
                }
                break;
            case 2:
                // Off screen with the load: wait a while, then the next errand.
                if (WalkTo(w, role, dt))
                {
                    NewTrip(w);
                    w.wait = Rand(3f, 10f);
                    SetGait(w, 0f);
                    Cross(w, LocomotionHash);
                }
                break;
        }
    }

    // Turns on the spot until facing the target, then walks at the clip's native speed.
    bool WalkTo(Worker w, AntRole role, float dt)
    {
        Vector3 pos = w.t.localPosition;
        Vector3 to = w.target - pos;
        to.y = 0f;
        float dist = to.magnitude;
        if (dist < 0.4f) return true;
        var want = Quaternion.LookRotation(to / dist);
        w.t.localRotation = Quaternion.RotateTowards(w.t.localRotation, want, 150f * dt);
        float angle = Quaternion.Angle(w.t.localRotation, want);
        if (angle > 20f) { SetGait(w, 0f); return false; }
        SetGait(w, 1f);
        float step = Mathf.Min(dist, role.NativeWalk * w.scale * dt);
        w.t.localPosition = pos + w.t.localRotation * Vector3.forward * step;
        w.t.localPosition = new Vector3(w.t.localPosition.x, 0f, w.t.localPosition.z);
        return false;
    }

    // The supplies lying at the spot go into the jaws.
    void AttachLoot(Worker w)
    {
        if (w.limbs == null || w.limbs.CarrySocket == null)
        {
            if (w.groundLoot != null) Destroy(w.groundLoot);
            w.groundLoot = null;
            return;
        }
        var go = w.groundLoot;
        w.groundLoot = null;
        if (go == null)
        {
            var prefab = RandomLoot();
            if (prefab == null) return;
            go = Instantiate(prefab);
            StripColliders(go);
        }
        go.transform.SetParent(w.limbs.CarrySocket, true);   // keeps its size and pose; slides into the jaws (UpdateWorker)
        w.lootFrom = go.transform.localPosition;
        w.lootFromRot = go.transform.localRotation;
        w.lootBlend = 0f;
        w.loot = go;
    }

    void Cross(Worker w, int hash)
    {
        if (w.anim != null) w.anim.CrossFadeInFixedTime(hash, 0.15f, 0);
    }

    void SetGait(Worker w, float gait)
    {
        if (w.anim != null) w.anim.SetFloat(GaitParam, gait);
    }

    // The giant walks across the horizon, rears up now and then (Alert), and leaves the view;
    // after a pause it comes back from the right.
    void UpdateGiant(float dt)
    {
        if (giant == null) return;
        if (giantWait > 0f)
        {
            giantWait -= dt;
            if (giantAnim != null) giantAnim.SetFloat(GaitParam, 0f);
            return;
        }
        if (giantAnim != null) giantAnim.SetFloat(GaitParam, 1f);
        giantAlert -= dt;
        if (giantAlert <= 0f && giantAnim != null)
        {
            giantAlert = Rand(18f, 30f);
            giantAnim.CrossFadeInFixedTime(AlertHash, 0.3f, 0);
            giantWait = Mathf.Max(2.5f, ants.roles[(int)AntRoleType.GiantHorror] != null ? ants.roles[(int)AntRoleType.GiantHorror].alertLength : 0f);
            return;
        }
        var p = giant.localPosition;
        p.x -= giantSpeed * dt;
        giant.localPosition = p;
        if (p.x < -GiantRange)
        {
            ParkGiant();
            giantWait = Rand(8f, 20f);
        }
    }

    float Rand(float min, float max) => min + (float)rng.NextDouble() * (max - min);
}
