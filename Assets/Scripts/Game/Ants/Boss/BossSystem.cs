using System.Collections.Generic;
using UnityEngine;

[System.Serializable]
public class BossSave
{
    public int defeatedMask;      // bit N: boss N was killed
    public int usedMask;          // bit N: boss N was already picked for an evolution tier
    public int handledTier;       // highest evolution tier that got its boss
    public int pendingKind = -1;  // picked but not yet killed (gestation restarts on load)
    public ColonyBossSave[] colonyCreatures;
}

// Spawns a boss when the global evolution reaches its tier (Docs/Design/BOSSES.md), runs the fight hooks (world freeze, evolution hold),
// pays the kill and offers the reward choice. One per scene (added by GameManager).
public partial class BossSystem : MonoBehaviour
{
    public static BossSystem Instance { get; private set; }
    public static bool Disabled;                 // debug suppression
    public static bool FightActive => !WorldMode && Instance != null && Instance.fightActors > 0;

    public BossActor Active { get; private set; }
    public int defeatedMask;
    int usedMask;                            // kinds already picked this session (pool exclusion)
    int handledTier;                         // highest evolution tier that already got a boss
    int pendingKind = -1;                    // picked, not yet defeated
    int fightActors;
    float checkTimer = 2f;
    bool subscribed;
    static readonly List<BossFx.Zone> zones = new List<BossFx.Zone>();
    public static void RegisterZone(BossFx.Zone z) { if (!zones.Contains(z)) zones.Add(z); }
    public static void UnregisterZone(BossFx.Zone z) => zones.Remove(z);

    public event System.Action<BossActor> BossSpawned, BossKilled;

    void Awake() { Instance = this; zones.Clear(); }
    void CancelGestation()
    {
        if (gest == null) return;
        if (gest.hill != null && AnthillSystem.Instance != null) AnthillSystem.Instance.AnthillDestroyed -= OnHillDestroyed;
        if (gest.cocoon != null) Destroy(gest.cocoon.gameObject);
        gest = null;
    }

    void OnDestroy() { if (Instance == this) { Instance = null; AntManager.BossFreeze = false; } }

    public BossSave Capture() => new BossSave { defeatedMask = defeatedMask, usedMask = usedMask, handledTier = handledTier, pendingKind = pendingKind, colonyCreatures = CaptureWorld() };

    public void Restore(BossSave s)
    {
        RestoreWorld(s);
        defeatedMask = s != null ? s.defeatedMask : 0;
        usedMask = s != null ? (s.usedMask | defeatedMask) : 0;
        handledTier = s != null ? s.handledTier : 0;
        pendingKind = s != null ? s.pendingKind : -1;
        if (s != null && s.handledTier == 0 && s.usedMask == 0)   // old save: only the kill mask existed
            for (int m = defeatedMask; m != 0; m &= m - 1) handledTier++;
        if (pendingKind >= 0 && (defeatedMask & (1 << pendingKind)) != 0) pendingKind = -1;
        CancelGestation();
        resumePending = pendingKind >= 0;
    }

    bool resumePending;

    public bool Defeated(BossKind k) => (defeatedMask & (1 << (int)k)) != 0;

    void Update()
    {
        var game = GameManager.Instance;
        if (game == null || !game.IsStarted || game.IsDefeated || game.ants == null) return;
        if (!subscribed) { game.ants.AntKilled += OnAntKilled; subscribed = true; }
        if (Disabled) return;
        if (WorldMode) { TickWorld(); return; }
        if (gest != null) TickGestation();
        if (Disabled || TestPolygon.Contains(game.localTruck.transform.position)) return;
        checkTimer -= Time.deltaTime;
        if (checkTimer > 0f) return;
        checkTimer = 1.5f;
        if (Active != null && !Active.Dead) return;
        if (gest != null) return;
        if (resumePending)
        {
            resumePending = false;
            BeginGestation(BossDefs.Scaled(BossDefs.All[pendingKind], Mathf.Max(1, handledTier)));
            return;
        }
        if (handledTier >= Mathf.Min(Evolution.Tier, BossDefs.Count)) return;
        handledTier++;
        var kind = PickKind();
        pendingKind = kind;
        usedMask |= 1 << kind;
        BeginGestation(BossDefs.Scaled(BossDefs.All[kind], handledTier));
    }

    // Random boss not yet used this session (every tier takes one; 6 tiers, 6 bosses).
    int PickKind()
    {
        var pool = new List<int>();
        for (int k = 0; k < BossDefs.Count; k++) if ((usedMask & (1 << k)) == 0) pool.Add(k);
        if (pool.Count == 0) { usedMask = 0; for (int k = 0; k < BossDefs.Count; k++) pool.Add(k); }
        return pool[Random.Range(0, pool.Count)];
    }

    // Where a boss is born: far from the base and from the player, inside the map.
    Vector3 SpawnPoint()
    {
        var game = GameManager.Instance;
        Vector3 bc = AnthillSystem.Instance != null ? AnthillSystem.Instance.BaseCenter : Vector3.zero;
        var terrain = Terrain.activeTerrain;
        Vector3 lo = Vector3.negativeInfinity, hi = Vector3.positiveInfinity;
        if (terrain != null) { lo = terrain.transform.position + Vector3.one * 160f; hi = terrain.transform.position + terrain.terrainData.size - Vector3.one * 160f; }
        Vector3 best = bc + Vector3.forward * 520f;
        for (int i = 0; i < 12; i++)
        {
            float a = Random.Range(0f, 360f) * Mathf.Deg2Rad;
            Vector3 p = bc + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * Random.Range(520f, 760f);
            p.x = Mathf.Clamp(p.x, lo.x, hi.x); p.z = Mathf.Clamp(p.z, lo.z, hi.z);
            if ((p - game.localTruck.transform.position).magnitude < 250f) continue;
            best = p; break;
        }
        return best;
    }

    // ---------- gestation: the boss grows in a far hill inside a cocoon, then hatches ----------

    class Gestation
    {
        public BossDef def;
        public Anthill hill;          // null when the map has no suitable hill
        public Vector3 pos;
        public float t, duration;
        public Transform cocoon;
        public Material mat;
        public bool warned;
    }
    Gestation gest;

    void BeginGestation(BossDef def)
    {
        var game = GameManager.Instance;
        var g = new Gestation { def = def, duration = Random.Range(60f, 120f) };
        var sys = AnthillSystem.Instance;
        if (sys != null)
        {
            Vector3 bc = sys.BaseCenter;
            float bestScore = -1f;
            foreach (var h in sys.Anthills)
            {
                if (h.IsRuins || h.abomination) continue;
                float d = (h.position - bc).magnitude;
                float dt = (h.position - game.localTruck.transform.position).magnitude;
                if (d < 350f || dt < 200f) continue;
                float score = Random.value * 400f + d;
                if (score > bestScore) { bestScore = score; g.hill = h; }
            }
            if (g.hill != null) sys.AnthillDestroyed += OnHillDestroyed;
        }
        g.pos = g.hill != null ? g.hill.position : SpawnPoint();
        BuildCocoon(g);
        gest = g;
        if (game.ui != null) game.ui.ShowToast("Где-то далеко в муравейнике зреет что-то огромное...", 6f);
        SessionLog.Event("boss_gestation", SessionLog.At(g.pos, "kind", def.kind.ToString(), "tier", def.tier, "seconds", g.duration));
    }

    void BuildCocoon(Gestation g)
    {
        var go = Ps1Style.Primitive(PrimitiveType.Sphere);
        go.name = "BossCocoon";
        Destroy(go.GetComponent<Collider>());
        go.transform.position = g.pos + Vector3.up * 3f;
        go.transform.localScale = new Vector3(7f, 10f, 7f);
        g.mat = go.GetComponent<Renderer>().material;
        g.mat.color = new Color(0.45f, 0.55f, 0.3f, 1f);
        g.cocoon = go.transform;
    }

    void OnHillDestroyed(Anthill h, int killer)
    {
        if (gest != null && gest.hill == h) Hatch(0.5f);   // cut short: born early and wounded
    }

    void TickGestation()
    {
        var g = gest;
        g.t += Time.deltaTime;
        float k = g.t / g.duration;
        if (g.cocoon != null)
        {
            float pulse = 1f + 0.06f * Mathf.Sin(Time.time * (2f + 6f * k));
            g.cocoon.localScale = new Vector3(7f, 10f, 7f) * (0.6f + 0.6f * k) * pulse;
            g.cocoon.position = g.pos + Vector3.up * (g.cocoon.localScale.y * 0.3f);
        }
        if (!g.warned && k > 0.8f)
        {
            g.warned = true;
            var ui = GameManager.Instance.ui;
            if (ui != null) ui.ShowToast("Кокон трескается! Скоро вылупится " + g.def.nameRu + ".", 5f);
        }
        if (g.t >= g.duration) Hatch(1f);
    }

    void Hatch(float hpShare)
    {
        var g = gest;
        gest = null;
        if (g == null) return;
        if (g.hill != null && AnthillSystem.Instance != null) AnthillSystem.Instance.AnthillDestroyed -= OnHillDestroyed;
        if (g.cocoon != null) Destroy(g.cocoon.gameObject);
        if (g.mat != null) Destroy(g.mat);
        var b = Spawn(g.def, g.pos);
        if (hpShare < 1f && b != null && b.puppet != null) b.puppet.health *= hpShare;
    }

    // Map symbols: the cocoon (pulsing) and the roaming boss.
    public static void CollectMapMarks(System.Action<Vector3, float, Color, MapIcon> add)
    {
        var s = Instance;
        if (s == null) return;
        if (WorldMode)
        {
            foreach (var actor in s.worldActors)
                if (actor != null && !actor.Dead) add(actor.Pos, 22f, new Color(1f, 0.25f, 0.1f), MapIcon.Boss);
            return;
        }
        float pulse = 0.6f + 0.4f * Mathf.Sin(Time.unscaledTime * 5f);
        if (s.gest != null) add(s.gest.pos, 18f + 8f * s.gest.t / s.gest.duration, new Color(1f, 0.3f, 0.2f, pulse), MapIcon.Boss);
        if (s.Active != null && !s.Active.Dead) add(s.Active.Pos, 22f, new Color(1f, 0.15f, 0.1f, 1f), MapIcon.Boss);
    }

    public BossActor Spawn(BossDef def, Vector3? at = null, bool announce = true)
    {
        var game = GameManager.Instance;
        Vector3 p = at ?? SpawnPoint();
        Active = BossActor.Create(def, p, BossModels.Get(def.kind));
        if (WorldMode) RegisterWorldActor(Active, p);
        BossHud.Instance?.Bind(Active);
        if (announce && game.ui != null) game.ui.ShowToast(def.intro, 6f);
        BossSpawned?.Invoke(Active);
        SessionLog.Event("boss_spawn", SessionLog.At(p, "kind", def.kind.ToString(), "tier", def.tier));
        return Active;
    }

    // ---------- fight hooks ----------

    public void OnFightBegan(BossActor b)
    {
        if (WorldMode) return;
        fightActors++;
        GameManager.Instance.ants.FreezeWorld(true);
        BossHud.Instance?.Bind(b);
    }

    public void OnFightEnded(BossActor b, bool victory)
    {
        if (WorldMode) return;
        fightActors = Mathf.Max(0, fightActors - 1);
        if (fightActors == 0)
        {
            GameManager.Instance.ants.FreezeWorld(false);
        }
    }

    public void OnModuleBroken(BossActor b, BossActor.Module m) { }

    void OnAntKilled(AntManager.Ant ant, int killerId)
    {
        if (ant.boss != null) ant.boss.OnPuppetKilled(killerId);
    }

    public void OnBossKilled(BossActor b, int killerId)
    {
        if (b.WorldCreature) { OnWorldCreatureKilled(b, killerId); return; }
        var game = GameManager.Instance;
        defeatedMask |= 1 << (int)b.def.kind;
        if (pendingKind == (int)b.def.kind) pendingKind = -1;
        game.Stats.bossesKilled++;
        Vector3 at = b.Pos;
        // Payout: spread over a ring of orbs so the magnet can reach them.
        int pieces = 14;
        int bioTotal, xpTotal;
        BossDefs.Payout(b.def.tier, game.localTruck, out bioTotal, out xpTotal);
        for (int i = 0; i < pieces; i++)
        {
            float a = i / (float)pieces * Mathf.PI * 2f;
            Vector3 p = at + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * Random.Range(3f, 9f);
            game.biomass.Drop(p, Mathf.Max(1, bioTotal / pieces));
            game.biomass.DropXp(p, Mathf.Max(1, xpTotal / pieces));
        }
        SessionLog.Event("boss_kill", SessionLog.At(at, "kind", b.def.kind.ToString(), "killer", killerId));
        BossKilled?.Invoke(b);
        if (Active == b) Active = null;
        var offers = BossRewards.Roll(b.def, game.localTruck);
        BossHud.Instance?.ShowRewards(b.def, offers);
    }

    // Debug: summon boss N (0-based) in front of the local truck, ready to fight.
    public BossActor DebugSpawn(int index, float distance = 120f)
    {
        if (WorldMode) return DebugSpawnWorld(index, distance);
        var game = GameManager.Instance;
        if (Active != null) { Destroy(Active.gameObject); Active = null; if (fightActors > 0) { fightActors = 0; game.ants.FreezeWorld(false); } }
        var def = BossDefs.Scaled(BossDefs.All[Mathf.Clamp(index, 0, BossDefs.Count - 1)], Mathf.Max(1, Evolution.Tier));
        var tr = game.localTruck.transform;
        Vector3 p = tr.position + tr.forward * distance;
        return Spawn(def, p, false);
    }

    public void DebugClear()
    {
        ClearWorldActors();
        creatures.Clear();
        CancelGestation();
        if (Active != null) { Destroy(Active.gameObject); Active = null; }
        if (fightActors > 0) { fightActors = 0; GameManager.Instance.ants.FreezeWorld(false); }
        usedMask = 0; defeatedMask = 0; handledTier = 0; pendingKind = -1; resumePending = false;
    }
}
