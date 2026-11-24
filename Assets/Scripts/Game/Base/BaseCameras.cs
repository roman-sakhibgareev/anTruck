using UnityEngine;
using UnityEngine.InputSystem;

// Base security cameras (Docs/Design/BASE_CAMERAS.md). A purchasable upgrade with two tiers: poles with camera heads
// around the walls. P switches the MAIN camera from the truck to the next base camera (no picture-in-picture: a second
// render of the world would cost a full extra frame); after the last one P returns to the truck. In a camera the mouse
// pans a little around the mounted direction, the wheel zooms. CameraFollow calls Step from LateUpdate while Active.
// Purchases go through WorldActions.TryUpgradeCameras; the tier is saved in BaseState.cameraTier.
public class BaseCameras : MonoBehaviour
{
    public static BaseCameras Instance { get; private set; }
    public static bool Active { get; private set; }

    public static bool TryGetViewpoint(out Vector3 position)
    {
        var self = Instance;
        if (Active && self != null && self.Count > 0)
        {
            position = self.EyePosition(self.Installed(index));
            return true;
        }
        position = default;
        return false;
    }

    struct Mount
    {
        public string name;
        public int minTier;
        public Vector2 local;       // base-local x (east), z (north)
        public float yaw;           // degrees, 0 = north (+z), clockwise
    }

    const float PoleHeight = 16f;
    const float Inset = 1f;         // metres inside the inner wall face

    const float MountPitch = 40f;   // look down at attackers along the wall foot

    // Cycle order runs round the base. Tier 1 = the four corners, tier 2 adds the gates and the middle of the long sides.
    Mount[] mounts;
    BaseDefense defense;
    GameObject root;
    Renderer[] lamps = new Renderer[0];
    Transform[] heads = new Transform[0];       // same order as Installed(i); the active one is hidden so it does not block the view
    Material steel, dark, redLamp;

    public int Tier { get; private set; }
    public int Count { get; private set; }          // cameras installed at the current tier
    static int index;                                // index among the installed cameras
    static float panYaw, panPitch, zoomFov = 62f;

    public static string Name(int tier) => tier <= 0 ? "Нет" : tier == 1 ? "Камеры по углам" : "Камеры по периметру";
    public static string CurrentName => Instance != null && Active ? Instance.Installed(index).name : "";

    public void Init(BaseDefense owner)
    {
        defense = owner;
        Instance = this;
        float h = owner.baseController != null ? owner.baseController.innerHalfSize.x : 64f;
        float c = h - Inset, g = 9f;
        mounts = new[]
        {
            new Mount { name = "Камера СВ", minTier = 1, local = new Vector2(c, c), yaw = 45f },
            new Mount { name = "Ворота С", minTier = 2, local = new Vector2(g, c), yaw = 0f },
            new Mount { name = "Камера СЗ", minTier = 1, local = new Vector2(-c, c), yaw = -45f },
            new Mount { name = "Запад", minTier = 2, local = new Vector2(-c, 0f), yaw = -90f },
            new Mount { name = "Камера ЮЗ", minTier = 1, local = new Vector2(-c, -c), yaw = -135f },
            new Mount { name = "Ворота Ю", minTier = 2, local = new Vector2(-g, -c), yaw = 180f },
            new Mount { name = "Камера ЮВ", minTier = 1, local = new Vector2(c, -c), yaw = 135f },
            new Mount { name = "Восток", minTier = 2, local = new Vector2(c, 0f), yaw = 90f },
        };
    }

    void OnDestroy()
    {
        if (Instance == this) { Instance = null; Active = false; }
    }

    // ---------- State ----------

    public void SetTier(int tier)
    {
        tier = Mathf.Clamp(tier, 0, BaseUpgrades.MaxCameras);
        if (tier == Tier && (tier == 0) == (root == null)) return;
        Tier = tier;
        if (tier > 0) BuildModel(); else DestroyModel();
        if (Active) Stop();
    }

    public void ResetAll() => SetTier(0);
    public void Capture(BaseState state) => state.cameraTier = Tier;
    public void Restore(BaseState state) => SetTier(state.cameraTier);

    Mount Installed(int i)
    {
        int n = 0;
        for (int k = 0; k < mounts.Length; k++)
        {
            if (mounts[k].minTier > Tier) continue;
            if (n == i) return mounts[k];
            n++;
        }
        return mounts[0];
    }

    int InstalledCount()
    {
        int n = 0;
        for (int k = 0; k < mounts.Length; k++) if (mounts[k].minTier <= Tier) n++;
        return n;
    }

    Vector3 EyePosition(Mount m)
    {
        Vector3 w = defense.transform.TransformPoint(new Vector3(m.local.x, 0f, m.local.y));
        var ants = AntManager.Instance;
        float gy = ants != null ? ants.GroundHeight(w) : w.y;
        return new Vector3(w.x, gy + PoleHeight + 0.4f, w.z);
    }

    float WorldYaw(Mount m) => m.yaw + defense.transform.eulerAngles.y;

    // ---------- Switching ----------

    public static void Stop()
    {
        Active = false;
    }

    // P: truck -> camera 1 -> ... -> last camera -> truck.
    void Cycle()
    {
        if (!Active)
        {
            Active = true;
            index = 0;
        }
        else if (++index >= InstalledCount()) { Active = false; return; }
        panYaw = 0f; panPitch = 0f; zoomFov = 62f;
    }

    void Update()
    {
        var gm = GameManager.Instance;
        bool usable = Tier > 0 && gm != null && gm.IsStarted && !gm.IsDefeated;
        if (Active && !usable) Active = false;
        for (int i = 0; i < heads.Length; i++)
            if (heads[i] != null) heads[i].gameObject.SetActive(!(Active && i == index));
        if (!usable) return;
        for (int i = 0; i < lamps.Length; i++)
            if (lamps[i] != null) lamps[i].enabled = Mathf.Repeat(Time.time + i * 0.37f, 2f) < 0.25f;
        var kb = Keyboard.current;
        if (kb == null || !kb.pKey.wasPressedThisFrame || gm.IsPaused || NukeCam.Active) return;
        Cycle();
    }

    // Mouse deltas in degrees (already scaled by sensitivity) and wheel steps from CameraFollow.
    public static void Input(float dYaw, float dPitch, float scroll)
    {
        panYaw = Mathf.Clamp(panYaw + dYaw, -80f, 80f);
        panPitch = Mathf.Clamp(panPitch + dPitch, -25f, 25f);
        if (Mathf.Abs(scroll) > 0.01f) zoomFov = Mathf.Clamp(zoomFov - Mathf.Sign(scroll) * 5f, 18f, 80f);
    }

    public static float Fov => zoomFov;

    // Places the camera. false = the camera is not ours this frame (CameraFollow does its usual job).
    public static bool Step(Transform t)
    {
        var self = Instance;
        if (!Active || self == null || self.Tier <= 0) { Active = false; return false; }
        var m = self.Installed(index);
        Vector3 p = self.EyePosition(m);
        t.position = p;
        t.rotation = Quaternion.Euler(MountPitch + panPitch, self.WorldYaw(m) + panYaw, 0f);
        return true;
    }

    void OnGUI()
    {
        if (!Active || Event.current.type != EventType.Repaint) return;
        var prev = GUI.color;
        float w = Screen.width, h = Screen.height, s = Mathf.Max(1f, h / 1080f);
        bool rec = Mathf.Repeat(Time.unscaledTime, 1.2f) < 0.7f;
        var style = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(28f * s), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        string title = (rec ? "● " : "  ") + "ЗАП  " + Installed(index).name + $"  ({index + 1}/{InstalledCount()})";
        float y = h * 0.14f;   // centred and below the top HUD row, so it does not cover the HUD
        GUI.color = new Color(0f, 0f, 0f, 0.7f);
        GUI.Label(new Rect(1f * s, y + 1f * s, w, 44f * s), title, style);
        GUI.color = new Color(1f, rec ? 0.35f : 0.9f, rec ? 0.3f : 0.85f, 1f);
        GUI.Label(new Rect(0f, y, w, 44f * s), title, style);
        GUI.color = new Color(0.9f, 0.9f, 0.85f, 0.85f);
        style.fontSize = Mathf.RoundToInt(22f * s);
        style.fontStyle = FontStyle.Normal;
        GUI.Label(new Rect(0f, y + 42f * s, w, 36f * s), "P — следующая камера, Esc — назад к грузовику", style);
        GUI.color = prev;
    }

    // ---------- Placeholder model ----------

    void Mats()
    {
        if (steel != null) return;
        Material Make(string name, Color c)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            m.SetColor("_BaseColor", c);
            return Ps1Style.Born(m);
        }
        steel = Make("CamSteel", new Color(0.42f, 0.46f, 0.42f));
        dark = Make("CamDark", new Color(0.12f, 0.13f, 0.14f));
        redLamp = Make("CamLamp", new Color(1f, 0.1f, 0.05f));
    }

    static GameObject Prim(PrimitiveType type, string name, Transform parent, Vector3 localPos, Vector3 scale, Material m)
    {
        var go = Ps1Style.Primitive(type);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = m;
        Destroy(go.GetComponent<Collider>());
        return go;
    }

    void BuildModel()
    {
        Mats();
        DestroyModel();
        root = new GameObject("BaseCameras");
        root.transform.SetParent(defense.transform, false);
        var lampList = new System.Collections.Generic.List<Renderer>();
        var headList = new System.Collections.Generic.List<Transform>();
        for (int i = 0; i < mounts.Length; i++)
        {
            var m = mounts[i];
            if (m.minTier > Tier) continue;
            Vector3 eye = EyePosition(m);
            var post = new GameObject("Cam_" + m.name).transform;
            post.SetParent(root.transform, true);
            post.position = new Vector3(eye.x, eye.y - PoleHeight - 0.4f, eye.z);
            post.rotation = Quaternion.Euler(0f, WorldYaw(m), 0f);
            Prim(PrimitiveType.Cube, "Base", post, new Vector3(0f, 0.25f, 0f), new Vector3(1.2f, 0.5f, 1.2f), dark);
            Prim(PrimitiveType.Cylinder, "Pole", post, new Vector3(0f, PoleHeight * 0.5f, 0f), new Vector3(0.22f, PoleHeight * 0.5f, 0.22f), steel);
            var head = new GameObject("Head").transform;
            head.SetParent(post, false);
            head.localPosition = new Vector3(0f, PoleHeight + 0.4f, 0f);
            head.localRotation = Quaternion.Euler(MountPitch, 0f, 0f);
            headList.Add(head);
            Prim(PrimitiveType.Cube, "Body", head, new Vector3(0f, 0f, 0.1f), new Vector3(0.55f, 0.5f, 1.1f), steel);
            Prim(PrimitiveType.Cylinder, "Lens", head, new Vector3(0f, 0f, 0.72f), new Vector3(0.36f, 0.08f, 0.36f), dark).transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            Prim(PrimitiveType.Cube, "Visor", head, new Vector3(0f, 0.32f, 0.2f), new Vector3(0.62f, 0.05f, 1.3f), dark);
            lampList.Add(Prim(PrimitiveType.Sphere, "RecLamp", head, new Vector3(0.18f, 0.2f, 0.62f), Vector3.one * 0.12f, redLamp).GetComponent<Renderer>());
        }
        lamps = lampList.ToArray();
        heads = headList.ToArray();
        Count = lamps.Length;
    }

    void DestroyModel()
    {
        if (root != null) Destroy(root);
        root = null;
        lamps = new Renderer[0];
        heads = new Transform[0];
        Count = 0;
    }

    // ---------- debug ----------

    public static void DebugCycle()
    {
        var r = Instance;
        if (r == null) return;
        r.SetTier((r.Tier + 1) % (BaseUpgrades.MaxCameras + 1));
    }
}
