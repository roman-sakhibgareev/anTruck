using System.Collections.Generic;
using UnityEngine;

[System.Serializable]
public class BossSave
{
    public int defeatedMask;      // bit N: boss N was killed
}

// Spawns a boss when the global evolution reaches its tier (Docs/Design/BOSSES.md), runs the fight hooks (world freeze, evolution hold),
// pays the kill and offers the reward choice. One per scene (added by GameManager).
public class BossSystem : MonoBehaviour
{
    public static BossSystem Instance { get; private set; }
    public static bool Disabled;             // debug: no bosses spawn / no arenas
    public static bool FightActive => Instance != null && Instance.fightActors > 0;

    public BossActor Active { get; private set; }
    public int defeatedMask;
    int spawnedMask;                         // runtime only: a boss of this tier is or was alive this session
    int fightActors;
    float checkTimer = 2f;
    bool subscribed;
    static readonly List<BossFx.Zone> zones = new List<BossFx.Zone>();
    public static void RegisterZone(BossFx.Zone z) { if (!zones.Contains(z)) zones.Add(z); }
    public static void UnregisterZone(BossFx.Zone z) => zones.Remove(z);

    public event System.Action<BossActor> BossSpawned, BossKilled;

    void Awake() { Instance = this; zones.Clear(); }
    void OnDestroy() { if (Instance == this) { Instance = null; AntManager.BossFreeze = false; } }

    public BossSave Capture() => new BossSave { defeatedMask = defeatedMask };

    public void Restore(BossSave s)
    {
        defeatedMask = s != null ? s.defeatedMask : 0;
        spawnedMask = defeatedMask;
    }

    public bool Defeated(BossKind k) => (defeatedMask & (1 << (int)k)) != 0;

    void Update()
    {
        var game = GameManager.Instance;
        if (game == null || !game.IsStarted || game.IsDefeated || game.ants == null) return;
        if (!subscribed) { game.ants.AntKilled += OnAntKilled; subscribed = true; }
        if (Disabled || TestPolygon.Contains(game.localTruck.transform.position)) return;
        checkTimer -= Time.deltaTime;
        if (checkTimer > 0f) return;
        checkTimer = 1.5f;
        if (Active != null && !Active.Dead) return;
        int tier = Evolution.Tier;
        for (int t = 1; t <= BossDefs.Count && t <= tier; t++)
        {
            int bit = 1 << (t - 1);
            if ((spawnedMask & bit) != 0) continue;
            Spawn(BossDefs.ForTier(t));
            break;
        }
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

    public BossActor Spawn(BossDef def, Vector3? at = null, bool announce = true)
    {
        var game = GameManager.Instance;
        spawnedMask |= 1 << (int)def.kind;
        Vector3 p = at ?? SpawnPoint();
        Active = BossActor.Create(def, p, BossModels.Get(def.kind));
        BossHud.Instance?.Bind(Active);
        if (announce && game.ui != null) game.ui.ShowToast(def.intro, 6f);
        BossSpawned?.Invoke(Active);
        SessionLog.Event("boss_spawn", SessionLog.At(p, "kind", def.kind.ToString(), "tier", def.tier));
        return Active;
    }

    // ---------- fight hooks ----------

    public void OnFightBegan(BossActor b)
    {
        fightActors++;
        GameManager.Instance.ants.FreezeWorld(true);
        BossHud.Instance?.Bind(b);
    }

    public void OnFightEnded(BossActor b, bool victory)
    {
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
        var game = GameManager.Instance;
        defeatedMask |= 1 << (int)b.def.kind;
        game.Stats.bossesKilled++;
        Vector3 at = b.Pos;
        // Payout: spread over a ring of orbs so the magnet can reach them.
        int pieces = 14;
        for (int i = 0; i < pieces; i++)
        {
            float a = i / (float)pieces * Mathf.PI * 2f;
            Vector3 p = at + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * Random.Range(3f, 9f);
            game.biomass.Drop(p, Mathf.Max(1, b.def.bio / pieces));
            game.biomass.DropXp(p, Mathf.Max(1, b.def.xp / pieces));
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
        var game = GameManager.Instance;
        if (Active != null) { Destroy(Active.gameObject); Active = null; if (fightActors > 0) { fightActors = 0; game.ants.FreezeWorld(false); } }
        var def = BossDefs.All[Mathf.Clamp(index, 0, BossDefs.Count - 1)];
        var tr = game.localTruck.transform;
        Vector3 p = tr.position + tr.forward * distance;
        return Spawn(def, p, false);
    }

    public void DebugClear()
    {
        if (Active != null) { Destroy(Active.gameObject); Active = null; }
        if (fightActors > 0) { fightActors = 0; GameManager.Instance.ants.FreezeWorld(false); }
        spawnedMask = 0; defeatedMask = 0;
    }
}
