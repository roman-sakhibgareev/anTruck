using UnityEngine;

// Base radar (Docs/Design/MAP_INTEL.md), Factorio-style: a purchasable building with two tiers. It keeps a disc
// around the base live on the maps (LiveRadius) and sweeps the land further out (ScanRadius) one sector at a time:
// the scanned sector is visible for a moment, so it is explored and its map memory refreshed. Unexplored sectors go
// first (nearest first), then the one scanned longest ago. Placeholder primitives (lattice mast, turning dish).
// Purchases go through WorldActions.TryUpgradeRadar; the tier is saved in BaseState.radarTier.
public class BaseRadar : MonoBehaviour
{
    public static BaseRadar Instance { get; private set; }

    // Base-local metres (x east, z north): north-west quarter, clear of the hangar, the command center and the silo.
    static readonly Vector3 RadarLocal = new Vector3(-24f, 0f, 46f);
    public const int SectorCells = 8;                 // 8 x 32 m = 256 m sectors
    const float ScanHold = 1.2f;                      // seconds a scanned sector stays visible

    BaseDefense defense;
    GameObject root;
    Transform dish;
    Renderer beacon;
    Material steel, dark, redLamp;

    public int Tier { get; private set; }
    public Vector3 Position => defense != null ? defense.transform.TransformPoint(RadarLocal) : transform.position;
    public float LiveRadius => BaseUpgrades.RadarLiveRadius(Tier);
    public float ScanRadius => BaseUpgrades.RadarScanRadius(Tier);
    public float ScanInterval => BaseUpgrades.RadarScanInterval(Tier);

    // Sweep state (not saved: after a load the sweep simply starts again).
    float[] lastScan;
    int sectorsX;
    float scanTimer;
    int scanSector = -1;
    float scanShownUntil = -1f;
    public int ScansDone { get; private set; }

    // Tier 2 "survey": the whole map is live for SurveyHold seconds (memory takes a full snapshot), then reloads.
    public const float SurveyCooldown = 600f, SurveyHold = 10f;
    public float SurveyReload { get; private set; }
    public float SurveyLeft { get; private set; }
    public bool SurveyReady => Tier >= 2 && SurveyReload <= 0f && SurveyLeft <= 0f;

    public bool TrySurvey()
    {
        if (!SurveyReady) return false;
        SurveyLeft = SurveyHold;
        SurveyReload = SurveyCooldown;
        GameManager.Instance?.ui?.ShowToast("РАДАР: обзор всей карты", 4f);
        return true;
    }

    // Raid early warning: base raids gather at the hills (muster phase 0), then move out to stage around the base
    // (phase 1) before storming. Tier 2 reports a gathering raid within its scan reach; tier 1 only reports it once
    // it is on the move and inside its reach. Reported raids get a pulsing marker on the maps (MapIntel.Gather).
    public struct Alert { public Raid raid; public bool moving; }
    public readonly System.Collections.Generic.List<Alert> Alerts = new System.Collections.Generic.List<Alert>();
    float alertTimer;
    public int AlertsSent { get; private set; }

    public void Init(BaseDefense owner)
    {
        defense = owner;
        Instance = this;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    // ---------- State ----------

    public void SetTier(int tier)
    {
        tier = Mathf.Clamp(tier, 0, BaseUpgrades.MaxRadar);
        if (tier == Tier && (tier == 0) == (root == null)) return;
        Tier = tier;
        if (tier > 0) BuildModel(); else DestroyModel();
        scanTimer = 0f;
    }

    public void ResetAll()
    {
        SetTier(0);
        ResetScan();
    }

    public void ResetScan()
    {
        lastScan = null;
        scanSector = -1;
        scanShownUntil = -1f;
        scanTimer = 0f;
        ScansDone = 0;
        Alerts.Clear();
        alertTimer = 0f;
        SurveyReload = 0f;
        SurveyLeft = 0f;
    }

    void CheckRaids()
    {
        Alerts.Clear();
        var hills = AnthillSystem.Instance;
        if (hills == null) return;
        Vector3 c = Position;
        float reach = ScanRadius;
        var list = hills.Musters;
        for (int i = 0; i < list.Count; i++)
        {
            var m = list[i];
            if (m.phase >= 2) continue;
            bool moving = m.phase == 1;
            Vector3 p = m.anchor;
            int detected = 0;
            for (int j = 0; j < m.members.Count; j++)
            {
                var raid = m.members[j];
                if (raid.removed || raid.Population <= 0) continue;
                Vector3 point = raid.MapPosition;
                if (Vector2.Distance(new Vector2(point.x, point.z), new Vector2(c.x, c.z)) > reach) continue;
                if (!moving && Tier < 2) continue;
                Alerts.Add(new Alert { raid = raid, moving = moving });
                if (detected++ == 0) p = point;
            }
            if (detected == 0) continue;
            float d = Vector2.Distance(new Vector2(p.x, p.z), new Vector2(c.x, c.z));
            if (d > reach) continue;
            if (!moving && Tier < 2) continue;              // P-12 cannot tell a gathering from a normal hill
            int ants = AnthillSystem.Committed(m);
            if (!moving || ants <= 0) ants = Mathf.Max(ants, Mathf.RoundToInt(m.target));
            int level = moving ? 2 : 1;
            if (m.radarWarned >= level) continue;
            m.radarWarned = level;
            AlertsSent++;
            string where = $"{Direction(c, p)}, {d / 1000f:0.0} км";
            string text = moving
                ? $"РАДАР: налёт идёт на базу! ~{ants} {where}"
                : $"РАДАР: собирается налёт, ~{ants} {where}";
            GameManager.Instance?.ui?.ShowToast(text, 6f);
        }
    }

    // "с севера" etc.: where the raid comes from, seen from the base (world +z = north, +x = east).
    static readonly string[] Dirs = { "с севера", "с северо-востока", "с востока", "с юго-востока",
                                      "с юга", "с юго-запада", "с запада", "с северо-запада" };
    static string Direction(Vector3 from, Vector3 to)
    {
        float a = Mathf.Atan2(to.x - from.x, to.z - from.z) * Mathf.Rad2Deg;
        int k = Mathf.RoundToInt(Mathf.Repeat(a, 360f) / 45f) % 8;
        return Dirs[k];
    }

    public void Capture(BaseState state) { state.radarTier = Tier; state.radarSurveyCooldown = SurveyReload; }

    public void Restore(BaseState state)
    {
        ResetScan();
        SetTier(state.radarTier);
        SurveyReload = Mathf.Clamp(state.radarSurveyCooldown, 0f, SurveyCooldown);
    }

    // ---------- Vision (MapIntel.RebuildVision calls this between FogOfWar.BeginVision and EndVision) ----------

    public void StampVision()
    {
        if (Tier <= 0) return;
        FogOfWar.Stamp(Position, LiveRadius);
        if (SurveyLeft > 0f) FogOfWar.StampCells(0, 0, FogOfWar.N - 1, FogOfWar.N - 1);
        if (scanSector >= 0 && Time.time < scanShownUntil)
        {
            int sx = scanSector % sectorsX, sz = scanSector / sectorsX;
            FogOfWar.StampCells(sx * SectorCells, sz * SectorCells, sx * SectorCells + SectorCells - 1, sz * SectorCells + SectorCells - 1);
        }
    }

    // The sector being scanned now (the big map outlines it).
    public bool CurrentScan(out Vector3 center, out float size, out float fade)
    {
        center = default; size = 0f; fade = 0f;
        if (Tier <= 0 || scanSector < 0 || Time.time >= scanShownUntil) return false;
        float cell = FogOfWar.CellSize;
        size = cell * SectorCells;
        int sx = scanSector % sectorsX, sz = scanSector / sectorsX;
        center = new Vector3(FogOfWar.Origin.x + (sx + 0.5f) * size, 0f, FogOfWar.Origin.y + (sz + 0.5f) * size);
        fade = Mathf.Clamp01((scanShownUntil - Time.time) / ScanHold);
        return true;
    }

    void Update()
    {
        var gm = GameManager.Instance;
        if (Tier <= 0 || gm == null || !gm.IsStarted) return;
        if (dish != null) dish.Rotate(0f, (Tier >= 2 ? 60f : 36f) * Time.deltaTime, 0f, Space.Self);
        if (beacon != null) beacon.enabled = Mathf.Repeat(Time.time, 1.2f) < 0.6f;
        if (SurveyReload > 0f) SurveyReload = Mathf.Max(0f, SurveyReload - Time.deltaTime);
        if (SurveyLeft > 0f) SurveyLeft = Mathf.Max(0f, SurveyLeft - Time.deltaTime);
        var kb = UnityEngine.InputSystem.Keyboard.current;
        // Tier 2 surveys the whole map by itself every SurveyCooldown seconds (no key press).
        if (SurveyReady) TrySurvey();
        alertTimer -= Time.deltaTime;
        if (alertTimer <= 0f) { alertTimer = 1f; CheckRaids(); }
        scanTimer -= Time.deltaTime;
        if (scanTimer > 0f) return;
        scanTimer = ScanInterval;
        PickSector(gm.GameTime);
    }

    void PickSector(float now)
    {
        sectorsX = Mathf.CeilToInt(FogOfWar.N / (float)SectorCells);
        int count = sectorsX * sectorsX;
        if (lastScan == null || lastScan.Length != count) lastScan = new float[count];
        Vector3 c = Position;
        float size = FogOfWar.CellSize * SectorCells, r2 = ScanRadius * ScanRadius, live2 = LiveRadius * LiveRadius;
        int best = -1;
        bool bestUnexplored = false;
        float bestScore = float.MaxValue;
        for (int sz = 0; sz < sectorsX; sz++)
        for (int sx = 0; sx < sectorsX; sx++)
        {
            float wx = FogOfWar.Origin.x + (sx + 0.5f) * size - c.x, wz = FogOfWar.Origin.y + (sz + 0.5f) * size - c.z;
            float d2 = wx * wx + wz * wz;
            if (d2 > r2 || d2 < live2) continue;        // out of reach, or always live anyway
            int i = sz * sectorsX + sx;
            bool unexplored = !SectorExplored(sx, sz);
            // Unexplored first (nearest first), then the oldest scan (ties: nearest).
            float score = unexplored ? d2 : lastScan[i] * 1e7f + d2;
            if (unexplored && !bestUnexplored) { bestUnexplored = true; bestScore = float.MaxValue; }
            if (unexplored != bestUnexplored) continue;
            if (score < bestScore) { bestScore = score; best = i; }
        }
        if (best < 0) return;
        lastScan[best] = now;
        scanSector = best;
        scanShownUntil = Time.time + ScanHold;
        ScansDone++;
    }

    bool SectorExplored(int sx, int sz)
    {
        for (int z = sz * SectorCells; z < Mathf.Min(FogOfWar.N, (sz + 1) * SectorCells); z++)
        for (int x = sx * SectorCells; x < Mathf.Min(FogOfWar.N, (sx + 1) * SectorCells); x++)
            if (!FogOfWar.Get(x, z)) return false;
        return true;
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
        steel = Make("RadarSteel", new Color(0.42f, 0.46f, 0.42f));
        dark = Make("RadarDark", new Color(0.12f, 0.13f, 0.14f));
        redLamp = Make("RadarLamp", new Color(1f, 0.1f, 0.05f));
    }

    GameObject Prim(PrimitiveType type, string name, Transform parent, Vector3 localPos, Vector3 scale, Material m, bool collider)
    {
        var go = Ps1Style.Primitive(type);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = m;
        if (!collider) Destroy(go.GetComponent<Collider>());
        return go;
    }

    void BuildModel()
    {
        Mats();
        DestroyModel();
        // The command center has its own radar tower: reveal that one instead of a second standalone model.
        var cc = CommandCenter.Instance;
        if (cc != null && cc.HasRadarModel) { cc.SetRadarShown(true); return; }
        root = new GameObject("BaseRadar");
        root.transform.SetParent(defense.transform, false);
        root.transform.localPosition = RadarLocal;
        Vector3 w = root.transform.position;
        var ants = AntManager.Instance;
        root.transform.position = new Vector3(w.x, ants != null ? ants.GroundHeight(w) : w.y, w.z);

        bool big = Tier >= 2;
        var kitRadar = KitModel.Spawn(big ? "BS_Radar2" : "BS_Radar1", root.transform, Vector3.zero, Quaternion.identity);
        if (kitRadar != null)
        {
            dish = FindChild(kitRadar.transform, "Dish");
            var pad = root.AddComponent<BoxCollider>();   // a box on the pad; the open mast stays walkable
            pad.center = new Vector3(0f, 0.2f, 0f); pad.size = new Vector3(big ? 8.4f : 6.8f, 0.4f, big ? 8.4f : 6.8f);
            beacon = null;
            return;
        }
        float h = big ? 15f : 10f, foot = big ? 3.2f : 2.4f, top = big ? 1.4f : 1.1f;
        // Concrete pad and a lattice mast: four tapering legs with cross braces.
        Prim(PrimitiveType.Cube, "Pad", root.transform, new Vector3(0f, 0.2f, 0f), new Vector3(foot * 2f + 2f, 0.4f, foot * 2f + 2f), dark, true);
        for (int i = 0; i < 4; i++)
        {
            float sx = (i & 1) == 0 ? -1f : 1f, sz = (i & 2) == 0 ? -1f : 1f;
            Vector3 a = new Vector3(sx * foot, 0.4f, sz * foot), b = new Vector3(sx * top, h, sz * top);
            var leg = Prim(PrimitiveType.Cube, "Leg", root.transform, (a + b) * 0.5f, new Vector3(0.22f, (b - a).magnitude, 0.22f), steel, false);
            leg.transform.localRotation = Quaternion.FromToRotation(Vector3.up, b - a);
        }
        for (int k = 1; k <= (big ? 4 : 3); k++)
        {
            float t = k / (big ? 5f : 4f), y = Mathf.Lerp(0.4f, h, t), half = Mathf.Lerp(foot, top, t);
            Prim(PrimitiveType.Cube, "Brace", root.transform, new Vector3(0f, y, half), new Vector3(half * 2f, 0.14f, 0.14f), steel, false);
            Prim(PrimitiveType.Cube, "Brace", root.transform, new Vector3(0f, y, -half), new Vector3(half * 2f, 0.14f, 0.14f), steel, false);
            Prim(PrimitiveType.Cube, "Brace", root.transform, new Vector3(half, y, 0f), new Vector3(0.14f, 0.14f, half * 2f), steel, false);
            Prim(PrimitiveType.Cube, "Brace", root.transform, new Vector3(-half, y, 0f), new Vector3(0.14f, 0.14f, half * 2f), steel, false);
        }
        Prim(PrimitiveType.Cube, "Platform", root.transform, new Vector3(0f, h + 0.15f, 0f), new Vector3(top * 2.6f, 0.3f, top * 2.6f), steel, false);
        Prim(PrimitiveType.Cube, "Hut", root.transform, new Vector3(foot + 1.6f, 1.4f, 0f), new Vector3(2.4f, 2.4f, 2.8f), steel, true);

        // Turning dish with a feed arm and a counterweight.
        dish = new GameObject("RadarSpin").transform;
        dish.SetParent(root.transform, false);
        dish.localPosition = new Vector3(0f, h + 0.9f, 0f);
        float d = big ? 7f : 5f;
        var bowl = Prim(PrimitiveType.Sphere, "Dish", dish, new Vector3(0f, d * 0.22f, 0.3f), new Vector3(d, d * 0.12f, d * 0.7f), steel, false);
        bowl.transform.localRotation = Quaternion.Euler(70f, 0f, 0f);
        Prim(PrimitiveType.Cube, "Arm", dish, new Vector3(0f, d * 0.24f, -d * 0.25f), new Vector3(0.12f, 0.12f, d * 0.5f), dark, false);
        Prim(PrimitiveType.Cube, "Counterweight", dish, new Vector3(0f, 0.3f, -0.9f), new Vector3(0.9f, 0.6f, 0.6f), dark, false);
        if (big) Prim(PrimitiveType.Cylinder, "IffAntenna", dish, new Vector3(0f, d * 0.55f, -0.2f), new Vector3(d * 0.6f, 0.06f, 0.4f), steel, false);
        beacon = Prim(PrimitiveType.Sphere, "Beacon", root.transform, new Vector3(top, h + 0.6f, top), Vector3.one * 0.5f, redLamp, false).GetComponent<Renderer>();
    }

    static Transform FindChild(Transform t, string name)
    {
        foreach (var c in t.GetComponentsInChildren<Transform>(true)) if (c.name == name) return c;
        return null;
    }

    // Called by the command center when its own radar tower appears after this one built a standalone model.
    public void DropOwnModel()
    {
        if (root == null) return;
        Destroy(root);
        root = null; dish = null; beacon = null;
    }

    void DestroyModel()
    {
        if (CommandCenter.Instance != null) CommandCenter.Instance.SetRadarShown(false);
        if (root != null) Destroy(root);
        root = null;
        dish = null;
        beacon = null;
    }

    // ---------- debug ----------

    public static void DebugCycle()
    {
        var r = Instance;
        if (r == null) return;
        r.SetTier((r.Tier + 1) % (BaseUpgrades.MaxRadar + 1));
    }
}
