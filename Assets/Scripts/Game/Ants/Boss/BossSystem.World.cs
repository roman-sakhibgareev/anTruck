using System.Collections.Generic;
using UnityEngine;

public partial class BossSystem
{
    // Keep the old arena path available for migration/debugging; normal play uses this path.
    public static bool WorldMode = true;
    public const int UnlockTier = 1, WorldCap = 6, RaidCost = 24;
    public const float StartingKeepOut = 450f;
    readonly List<ColonyBossSave> creatures = new List<ColonyBossSave>();
    readonly List<BossActor> worldActors = new List<BossActor>();
    public IReadOnlyList<ColonyBossSave> Creatures => creatures;
    public IReadOnlyList<BossActor> Actors => worldActors;
    public static bool Unlocked => WorldMode && !Disabled && Evolution.Tier >= UnlockTier;

    public static BossDef WorldDef(BossKind kind, int tier)
    {
        var def = BossDefs.Scaled(BossDefs.Get(kind), Mathf.Max(UnlockTier, tier), capTruckDamage: false);
        def.coreHp = 1600f * Evolution.HpMult(def.tier);
        def.escortBase = 0;
        def.pillars = 0;
        def.ramDamage *= 0.65f;
        def.structureDamage = 35f * Evolution.DamageMult(def.tier);
        var attacks = new List<BossAttack>();
        foreach (var attack in def.attacks)
        {
            if (attack.shape == AtkShape.Summon) continue; // retain food-paid colony production
            attack.damage *= 0.65f;
            attacks.Add(attack);
        }
        def.attacks = attacks.ToArray();
        return def;
    }

    public static BossKind KindFor(int colonyId)
    {
        uint value = unchecked((uint)(colonyId ^ (AnthillSystem.Instance != null ? AnthillSystem.Instance.Seed : 0)));
        value ^= value >> 16;
        value *= 0x7feb352du;
        value ^= value >> 15;
        return (BossKind)(value % BossDefs.Count);
    }

    ColonyBossSave[] CaptureWorld()
    {
        foreach (var actor in worldActors)
            if (actor != null && !actor.Dead && actor.WorldState != null) actor.CaptureWorldState();
        return creatures.ToArray();
    }

    void RestoreWorld(BossSave save)
    {
        ClearWorldActors();
        creatures.Clear();
        if (save != null && save.colonyCreatures != null)
            foreach (var state in save.colonyCreatures)
                if (state != null && state.colonyId > 0 && state.kind >= 0 && state.kind < BossDefs.Count
                    && !creatures.Exists(c => c.colonyId == state.colonyId)) creatures.Add(state);
        checkTimer = 0f;
    }

    void ClearWorldActors()
    {
        foreach (var actor in worldActors) if (actor != null) Destroy(actor.gameObject);
        worldActors.Clear();
        Active = null;
        BossHud.Instance?.Bind(null);
    }

    void RegisterWorldActor(BossActor actor, Vector3 at)
    {
        actor.ConfigureWorld(null, at);
        worldActors.Add(actor);
    }

    void TickWorld()
    {
        checkTimer -= Time.deltaTime;
        if (checkTimer > 0f) return;
        checkTimer = 1.5f;
        var system = AnthillSystem.Instance;
        if (system == null) return;
        // GameManager restores BossSave before the anthills/raids; resolve them here, afterwards.
        foreach (var state in creatures)
        {
            if (state.dead || worldActors.Exists(a => a != null && a.WorldState == state)) continue;
            var actor = Spawn(WorldDef((BossKind)state.kind, state.tier), state.position, false);
            actor.ConfigureWorld(state, state.home);
            actor.RestoreWorldState();
        }
        if (Unlocked && !TestPolygon.Contains(GameManager.Instance.localTruck.transform.position)) PopulateColonies(system);
        UpdateNearestWorld();
    }

    void PopulateColonies(AnthillSystem system)
    {
        if (!Unlocked) return;
        int living = 0;
        foreach (var state in creatures) if (!state.dead) living++;
        foreach (var colony in system.Colonies)
        {
            if (living >= WorldCap) break;
            if (!colony.Alive || (colony.hills < 2 && colony.hive == null)
                || FlatDistance(colony.center, system.BaseCenter) < StartingKeepOut
                || creatures.Exists(c => c.colonyId == colony.id)) continue;
            var kind = KindFor(colony.id);
            float angle = ((int)kind + 1) * Mathf.PI / 3f;
            Vector3 home = colony.center + new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * 55f;
            home.y = GameManager.Instance.ants.GroundHeight(home);
            var def = WorldDef(kind, Evolution.Tier);
            var state = new ColonyBossSave { colonyId = colony.id, kind = (int)kind,
                tier = def.tier, home = home, position = home, health = def.coreHp };
            creatures.Add(state);
            var actor = Spawn(def, home, false);
            actor.ConfigureWorld(state, home);
            living++;
        }
    }

    void UpdateNearestWorld()
    {
        var truck = GameManager.Instance.localTruck;
        BossActor nearest = null;
        float distance = 140f * 140f;
        for (int i = worldActors.Count - 1; i >= 0; i--)
        {
            var actor = worldActors[i];
            if (actor == null) { worldActors.RemoveAt(i); continue; }
            if (actor.Dead || truck == null) continue;
            float d = (actor.Pos - truck.transform.position).sqrMagnitude;
            if (d < distance) { distance = d; nearest = actor; }
        }
        Active = nearest;
        BossHud.Instance?.Bind(nearest);
    }

    static float FlatDistance(Vector3 a, Vector3 b) { a.y = b.y; return Vector3.Distance(a, b); }

    public static int ColonyOf(AntGroup group)
    {
        if (group is Anthill hill) return hill.colonyId;
        if (group is Expedition expedition) return expedition.colonyId;
        int source = group is Raid raid ? raid.sourceId : group is Forager forager ? forager.sourceId : 0;
        var home = AnthillSystem.Instance != null ? AnthillSystem.Instance.FindAnthill(source) : null;
        return home != null ? home.colonyId : 0;
    }

    public static BossGuardDef BroodFor(AntManager.Ant ant, AntGroup group)
    {
        if (!Unlocked || ant == null || ant.role.IsGiant || ant.affixes != EliteAffix.None || ant.id % 4 != 0) return null;
        int colony = ColonyOf(group);
        if (colony == 0) return null;
        var type = ant.role.type == AntRoleType.Light ? AntRoleType.Soldier : ant.role.type;
        foreach (var guard in BossDefs.Guards(KindFor(colony))) if (guard.role == type) return guard;
        return null;
    }

    public BossActor ReserveRaid(Anthill hill, ref int soldiers)
    {
        if (!Unlocked || hill == null || hill.giants || hill.abomination || soldiers < RaidCost + 12) return null;
        foreach (var actor in worldActors)
            if (actor != null && !actor.Dead && actor.WorldState != null && actor.WorldState.raidId != 0) return null;
        foreach (var actor in worldActors)
        {
            if (actor == null || actor.Dead || actor.WorldState == null || actor.WorldState.colonyId != hill.colonyId
                || actor.def.kind == BossKind.Matron || actor.CombatReady || FlatDistance(actor.Pos, hill.position) > 220f) continue;
            soldiers -= RaidCost;
            return actor;
        }
        return null;
    }

    public void JoinRaid(BossActor actor, Raid raid)
    {
        if (actor == null || actor.WorldState == null) return;
        actor.WorldState.raidId = raid.id;
        actor.WorldRaid = raid;
        SessionLog.Event("creature_raid", "colony", actor.WorldState.colonyId, "raid", raid.id, "weight", RaidCost);
    }

    public static int RaidWeight(Raid raid)
    {
        if (Instance == null || raid == null || raid.removed || raid.tactic == AntTactic.Retreat) return 0;
        foreach (var state in Instance.creatures) if (!state.dead && state.raidId == raid.id) return RaidCost;
        return 0;
    }

    public void TransferRaid(Raid from, Raid into)
    {
        foreach (var actor in worldActors)
        {
            if (actor == null || actor.Dead || actor.WorldState == null || actor.WorldState.raidId != from.id) continue;
            actor.WorldState.raidId = into.id;
            actor.WorldRaid = into;
        }
    }

    void OnWorldCreatureKilled(BossActor actor, int killerId)
    {
        if (actor.WorldState != null) { actor.WorldState.dead = true; actor.WorldState.raidId = 0; }
        defeatedMask |= 1 << (int)actor.def.kind;
        var game = GameManager.Instance;
        game.Stats.bossesKilled++;
        int bio = Mathf.RoundToInt(120f * Evolution.RewardMult(actor.def.tier));
        int xp = Mathf.RoundToInt(180f * Evolution.XpMult(actor.def.tier));
        for (int i = 0; i < 12; i++)
        {
            float angle = i * Mathf.PI / 6f;
            Vector3 p = actor.Pos + new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * Random.Range(3f, 8f);
            game.biomass.Drop(p, Mathf.Max(1, bio / 12));
            game.biomass.DropXp(p, Mathf.Max(1, xp / 12));
        }
        SessionLog.Event("creature_kill", SessionLog.At(actor.Pos, "kind", actor.def.kind.ToString(), "killer", killerId));
        BossKilled?.Invoke(actor);
        if (Active == actor) { Active = null; BossHud.Instance?.Bind(null); }
    }

    BossActor DebugSpawnWorld(int index, float distance)
    {
        var truck = GameManager.Instance.localTruck.transform;
        return Spawn(WorldDef((BossKind)Mathf.Clamp(index, 0, BossDefs.Count - 1), Mathf.Max(UnlockTier, Evolution.Tier)),
            truck.position + truck.forward * distance, false);
    }
}
