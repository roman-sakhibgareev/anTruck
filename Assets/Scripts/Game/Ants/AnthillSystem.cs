using System;
using System.Collections.Generic;
using UnityEngine;

// Simulation side of the ant world. Anthills (and later the groups they send out) are plain
// data (AntGroup) simulated across the whole map every simTickInterval, without ant
// GameObjects. Every frame the materializer compares each group with the positions of all
// players' trucks and asks AntManager to spawn/despawn real ants so that groups near any
// player are represented by pooled ants (closest groups first, up to maxMaterializedAnts).
//
// An anthill has its own hit points (AnthillLevel.health): damaged below damagedThreshold, at 0
// it falls to Ruins (production stops, the remaining ants attack everything as an enraged raid,
// the ruins disappear after ruinsLifetime). The queen is an ordinary ant with a small amount of
// health who sits on (or next to) the hill; without her nothing is laid and no young queen is born.
//
// Economy: worker columns (Forager groups, with escort soldiers) walk to random spots of the
// anthill's foraging area (where it is the nearest anthill, so nobody forages under another
// hill's nose, and the areas together cover the map), pick up supplies and bring them home. Every
// delivery fills the level bar (at levelUpSupplies the hill grows a level: a bigger model, a
// tougher hill, higher population caps) and the young-queen bar. The queen lays workers and
// soldiers up to the level's caps. The guard (soldiers) stays home; the rest escort columns or
// form raids.
//
// Raids: once an anthill has gathered its level's raid (raidSoldiers + raidWorkers beyond the
// guard) they leave as a group. A raid roams the map in legs of raidStep with a drift towards
// the player's base (raidBaseBias), attacks a truck it meets at a run and gives it up when the
// truck gets raidLeashRadius away. Close enough to the base (siegeRadius) and big enough
// (siegeMinSize) it storms the base — never during the grace period at the start of a game,
// when raids keep graceKeepOut away. Roaming raids that meet merge.
//
// Storming with no player near (the raid is not materialized) is computed here, by numbers:
// the towers in range of the raid deal their damage per second to it (workers die first,
// they are the ones at the walls), the raid's bites per second go to the nearest wall / gate
// segment (workers ×3 by their role values, soldiers bite a tower in reach first); once
// through, soldiers bite the towers and workers the garage. The walls, towers and garage take the
// damage for real (BaseDefense), so a player arriving later finds the base as it is and the
// raid materializes with its current numbers where it stands (inside, if it got through).
//
// Expeditions: when the young-queen bar is full and escortWorkers workers + escortSoldiers
// soldiers can be spared, she leaves with them for a free site where the workers build the new
// anthill: in her own town, at the front line or the town's abomination hive
// (AnthillSystem.Colonies).
// Groups have stable entity ids; randomness comes from a System.Random seeded with the world seed.
public partial class AnthillSystem : MonoBehaviour
{
    public static AnthillSystem Instance { get; private set; }

    public AnthillSettings settings;
    public AntManager ants;
    public Terrain terrain;
    public BaseController baseController;

    readonly List<AntGroup> groups = new List<AntGroup>();
    readonly List<Anthill> anthills = new List<Anthill>();
    readonly List<Raid> raids = new List<Raid>();
    readonly List<Expedition> expeditions = new List<Expedition>();
    readonly List<Forager> foragers = new List<Forager>();
    readonly List<AntGroup> candidates = new List<AntGroup>();

    Vector2 mapMin, mapMax;
    float simTimer;
    Transform viewRoot;
    System.Random rng = new System.Random(1);

    // (group whose queen died, id of the entity that killed her)
    public event Action<AntGroup, int> QueenKilled;
    // (anthill that fell, id of the entity that destroyed it)
    public event Action<Anthill, int> AnthillDestroyed;
    // (anthill, new level)
    public event Action<Anthill, int> AnthillLeveledUp;

    public IReadOnlyList<AntGroup> Groups => groups;
    public IReadOnlyList<Anthill> Anthills => anthills;
    public IReadOnlyList<Raid> Raids => raids;
    public IReadOnlyList<Expedition> Expeditions => expeditions;
    public IReadOnlyList<Forager> Foragers => foragers;
    public int SuppliesDelivered { get; private set; }
    public float YoungQueenSpeed => ants.Role(AntRoleType.Queen).WalkSpeed;
    // Debug switch: the grace period is over right away.
    public bool GraceSkipped { get; set; }
    // Hardcore: a timer. Standard / Very easy: no base assaults until the player provokes the ants
    // (director, ANT_DIRECTOR.md); GraceLeft is then 1 while not provoked.
    public float GraceLeft => GraceSkipped ? 0f
        : Difficulty.Directed ? (Provoked ? 0f : 1f)
        : Mathf.Max(0f, GraceSeconds - GameTime);
    float GraceSeconds => settings.gracePeriod * Difficulty.GraceMul;
    public bool GraceActive => GraceLeft > 0f;
    static float GameTime => GameManager.Instance != null ? GameManager.Instance.GameTime : 0f;
    public int RaidsLaunched { get; private set; }
    public bool Active => settings != null;
    public int AnthillsDestroyed { get; private set; }
    public int AnthillsBuilt { get; private set; }
    public int ExpansionsCancelled { get; private set; }
    public int Seed { get; private set; }
    public float QueenWidth => ants.Role(AntRoleType.Queen).modelSize.x * ants.Role(AntRoleType.Queen).scale;

    public int TotalPopulation
    {
        get
        {
            int sum = 0;
            for (int i = 0; i < groups.Count; i++) sum += groups[i].Population + (groups[i].hasQueen ? 1 : 0);
            return sum;
        }
    }

    void Awake()
    {
        Instance = this;
        viewRoot = new GameObject("AnthillViews").transform;
        Vector3 p = terrain.transform.position;
        Vector3 s = terrain.terrainData.size;
        const float margin = 30f;
        mapMin = new Vector2(p.x + margin, p.z + margin);
        mapMax = new Vector2(p.x + s.x - margin, p.z + s.z - margin);
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        if (BossSystem.FightActive) return;   // boss fight: raids, evolution, hill work and spawning stand still (BOSSES.md)

        using (MkTactics.Auto()) UpdateTactics(dt);
        using (MkWalls.Auto()) UpdateWalls(dt);
        UpdateBurning(dt);
        UpdateQueenTrails();
        using (MkMove.Auto()) MoveGroups(dt);

        simTimer += dt;
        while (simTimer >= settings.simTickInterval)
        {
            simTimer -= settings.simTickInterval;
            using (MkSim.Auto()) SimTick(settings.simTickInterval);
        }

        using (MkMaterialize.Auto()) Materialize();
    }

    static readonly Unity.Profiling.ProfilerMarker MkTactics = new Unity.Profiling.ProfilerMarker("Ant.Hill.Tactics"),
        MkWalls = new Unity.Profiling.ProfilerMarker("Ant.Hill.Walls"), MkMove = new Unity.Profiling.ProfilerMarker("Ant.Hill.MoveGroups"),
        MkSim = new Unity.Profiling.ProfilerMarker("Ant.Hill.SimTick"), MkMaterialize = new Unity.Profiling.ProfilerMarker("Ant.Hill.Materialize");

    // ---------- Map start ----------

    // New game: initial anthills from the seed. The world is empty until this (or RestoreState).
    public void Initialize(int seed)
    {
        Seed = seed;
        rng = new System.Random(seed ^ 0x51ED27);
        Clear();
        GenerateColonies(seed);
        UpdateColonies();
    }

    // Removes every group (starting a new world in the same scene).
    void Clear()
    {
        for (int i = groups.Count - 1; i >= 0; i--) RemoveGroup(groups[i]);
        colonies.Clear();
        ResetMusters();
        ResetVillages();
        hunterTimer = settings != null ? Range(settings.hunterRespawn.x, settings.hunterRespawn.y) * 0.3f : 30f;
        AnthillsBuilt = AnthillsDestroyed = ExpansionsCancelled = RaidsLaunched = SuppliesDelivered = HivesBuilt = 0;
        GraceSkipped = false;
        simTimer = 0f;
        ResetRing();
        ResetBands();
        ResetDirector();
        ResetMega();
    }

    float Range(float min, float max) => min + (float)rng.NextDouble() * (max - min);

    Vector3 RandomOffset(float radius)
    {
        float a = (float)rng.NextDouble() * Mathf.PI * 2f;
        float r = Mathf.Sqrt((float)rng.NextDouble()) * radius;
        return new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
    }

    // ---------- Simulation tick ----------

    void SimTick(float t)
    {
        UpdateColonies();
        // Existing hills still raid during extermination; their budget and recovery must keep updating.
        UpdateDirector(t);
        if (!Extermination)   // "Kill them" quest: the colony no longer renews itself
        {
            UpdateRing(t);
            UpdateBands(t);
            UpdateMega(t);
            UpdateHunters(t);
        }
        UpdateTotals();
        UpdateRaids();
        UpdateMusters(t);
        SimulateSieges(t);
        UpdateExpeditions(t);
        UpdateForagers(t);
        for (int i = anthills.Count - 1; i >= 0; i--)
        {
            Anthill h = anthills[i];
            if (h.IsRuins)
            {
                UpdateQueenFlight(h);   // a queen who got out of the ruins can still get away
                SyncMounds(h);
                h.ruinsTimer -= t;
                // A queen still running for her life keeps the ruins registered: removing the group
                // would despawn her in front of the player (BROOD_WAVES.md).
                if (h.ruinsTimer <= 0f && !(h.hasQueen && h.queenFleeing))
                {
                    // Whoever is still around keeps fighting on its own; the rest is gone.
                    for (int k = h.ants.Count - 1; k >= 0; k--) ants.MakeFeral(h.ants[k]);
                    RemoveGroup(h);
                }
                continue;
            }
            UpdateLastStand(h);
            UpdateQueen(h, t);
            Produce(h, t);
            UpdateMounds(h, t);
            UpdateShieldReplace(h, t);
            if (!TryExpedition(h, t))
            {
                TryLaunchRaid(h);
                TryDispatchForager(h, t);
            }
        }
    }

    // ---------- Expeditions ----------

    // The young-queen bar is full: she leaves with the escort as soon as it can be spared
    // (workers beyond none, soldiers beyond the guard). Returns true on the tick she leaves.
    bool TryExpedition(Anthill h, float t)
    {
        if (Extermination || !h.hasQueen || !h.queenReady || h.abomination || h.level < settings.expeditionMinLevel) return false;
        // The map is full — but a hive is always worth a young queen.
        if (anthills.Count + expeditions.Count >= settings.maxAnthills && !CanBuildHive(FindColony(h.colonyId)))
        {
            // No room on the map: the supplies of this birth are wasted.
            h.queenReady = false;
            h.queenProgress = 0f;
            return false;
        }
        h.expeditionTimer -= t;
        if (h.expeditionTimer > 0f) return false;
        if (SpareSoldiers(h) < settings.EscortSoldiers || h.Workers < settings.EscortWorkers) return false;
        if (!PlanExpedition(h, out Vector3 spot, out int colonyId, out bool hive))
        {
            h.expeditionTimer = settings.expeditionRetry;
            return false;
        }

        var e = CreateExpedition(h.position + RandomOffset(h.radius + 6f), spot, h.id, settings.EscortSoldiers, settings.EscortWorkers,
            settings.GetLevel(1).health, 0, colonyId, hive, hive ? "young-queen-hive" : "young-queen");
        h.counts[(int)AntRoleType.Soldier] -= settings.EscortSoldiers;
        h.counts[(int)AntRoleType.Worker] -= settings.EscortWorkers;
        MoveExcess(h, e);
        h.queenReady = false;
        h.queenProgress = 0f;
        return true;
    }

    Expedition CreateExpedition(Vector3 pos, Vector3 target, int parentId, int soldiers, int workers, float queenHealth, int id = 0,
        int colonyId = 0, bool hive = false, string why = "young-queen")
    {
        pos.y = ants.GroundHeight(pos);
        target.y = ants.GroundHeight(target);
        var e = new Expedition
        {
            reason = why,
            position = pos,
            target = target,
            parentId = parentId,
            colonyId = colonyId,
            abomination = hive,
            hasQueen = true,
            queenMaxHealth = settings.GetLevel(1).health,
            queenHealth = queenHealth,
            queenYaw = Range(0f, 360f),
            radius = (hive ? settings.Hive(settings.HiveVariantAt(target)).Diameter : settings.GetLevel(1).Diameter) * 0.5f,
        };
        e.counts[(int)AntRoleType.Soldier] = soldiers;
        e.counts[(int)AntRoleType.Worker] = workers;
        expeditions.Add(e);
        AddGroup(e, id);
        if (id == 0)    // a restored one was logged when it left
            SessionLog.Event("exp_start", SessionLog.At(target, "why", why, "parent", parentId, "hive", hive, "colony", colonyId,
                "fromX", Mathf.Round(pos.x), "fromZ", Mathf.Round(pos.z), "soldiers", soldiers, "workers", workers));
        return e;
    }

    // Every expedition that does not end in a hill: why, and where it stood.
    void LogExpeditionEnd(Expedition e, string how)
    {
        SessionLog.Event("exp_fail", SessionLog.At(e.target, "how", how, "why", e.reason ?? "?", "parent", e.parentId, "progress", e.progress));
    }

    void StartBuilding(Expedition e)
    {
        e.state = ExpeditionState.Build;
        e.position = e.target;
        e.progress = 0f;
        e.view = AnthillView.Create(viewRoot, SunkViewPosition(e.target, e.abomination ? 22f : 5f), Range(0f, 360f));
        e.view.SetLevel(e.abomination ? settings.Hive(settings.HiveVariantAt(e.target)) : settings.GetLevel(1));
        if (e.abomination) e.view.SetAbomination(true);
        e.view.SetRise(0f);
        e.view.ShowSite(e.target);
        // The escort now guards the site instead of walking in formation.
        for (int i = 0; i < e.ants.Count; i++) e.ants[i].offset = SpawnOffset(e);
    }

    void UpdateExpeditions(float t)
    {
        for (int i = expeditions.Count - 1; i >= 0; i--)
        {
            var e = expeditions[i];
            if (!e.Building) continue;
            int workers = e.Workers;
            if (workers > 0)
            {
                e.state = ExpeditionState.Build;
                e.reinforcementSent = false;
                e.progress += workers * settings.buildRatePerWorker * (e.abomination ? settings.abominationBuildFactor : 1f) * t;
                e.view.SetRise(e.progress);
                if (e.progress >= 1f) CompleteExpedition(e);
                continue;
            }
            // No builders left: ask the parent for workers, wait, give up after the timeout.
            if (e.state != ExpeditionState.Stalled)
            {
                e.state = ExpeditionState.Stalled;
                e.stallTimer = settings.stallTimeout;
            }
            if (!e.reinforcementSent) e.reinforcementSent = SendWorkers(e);
            e.stallTimer -= t;
            if (e.stallTimer <= 0f) DisbandExpedition(e);
        }
    }

    // The parent anthill sends up to escortWorkers workers to a stalled construction site.
    bool SendWorkers(Expedition e)
    {
        var parent = anthills.Find(h => h.id == e.parentId);
        if (parent == null || parent.IsRuins || parent.Workers <= 0) return false;
        int n = Mathf.Min(settings.EscortWorkers, parent.Workers);
        var r = CreateRaid(parent.position + RandomOffset(parent.radius + 6f), 0, n, parent.id);
        r.destination = e;
        parent.counts[(int)AntRoleType.Worker] -= n;
        MoveExcess(parent, r);
        return true;
    }

    // Built: an L1 anthill with this queen; the soldiers are its guard, workers its raiders.
    void CompleteExpedition(Expedition e)
    {
        if (e.abomination)
        {
            CompleteHive(e);
            return;
        }
        var h = CreateAnthill(e.target, 1, 0, e.queenHealth, false, -1, e.reason ?? "expedition", e.parentId);
        h.colonyId = e.colonyId;
        h.queenYaw = e.queenYaw;
        h.counts[(int)AntRoleType.Soldier] = e.Soldiers;
        h.counts[(int)AntRoleType.Worker] = e.Workers;
        h.guardSoldiers = Mathf.Min(e.Soldiers, settings.GetLevel(1).guardLimit);
        e.counts[0] = e.counts[1] = 0;
        for (int i = e.ants.Count - 1; i >= 0; i--)
            ants.AssignGroup(e.ants[i], h, e.ants[i].position - h.position);
        if (e.queenAnt != null)
        {
            var queen = e.queenAnt;
            e.queenAnt = null;
            ants.AssignGroup(queen, h, Vector3.zero);
            h.queenAnt = queen;
            // The new hill is finished: she goes inside.
            h.queenReturning = true;
        }
        e.hasQueen = false;
        RemoveGroup(e);
        AnthillsBuilt++;
    }

    // Queen killed: the expedition is off, the escort goes on as a raid.
    void CancelExpedition(Expedition e, int sourceId)
    {
        ExpansionsCancelled++;
        LogExpeditionEnd(e, sourceId != 0 ? "killed-by-player" : "killed");
        if (e.view != null) StructureViews.Burst(e.target, e.radius * 0.6f, e.view.RuinsMaterial(), 12);
        EscortToRaid(e, sourceId);
    }

    // No builders for too long: the young queen is gone, the escort roams on as a raid.
    void DisbandExpedition(Expedition e)
    {
        ExpansionsCancelled++;
        if (e.state == ExpeditionState.Stalled) LogExpeditionEnd(e, "stalled");
        if (e.queenAnt != null) ants.Despawn(e.queenAnt);
        e.hasQueen = false;
        EscortToRaid(e, 0);
    }

    void EscortToRaid(Expedition e, int sourceId)
    {
        if (e.Population > 0)
        {
            var r = CreateRaid(e.position, e.Soldiers, e.Workers, e.parentId);
            e.counts[0] = e.counts[1] = 0;
            MoveExcess(e, r);
            var killer = TruckEntity.Find(sourceId);
            if (killer != null && !killer.IgnoredByAnts)
            {
                r.aggro = true;
                r.targetTruckId = killer.Id;
                r.state = RaidState.Chase;
            }
        }
        RemoveGroup(e);
    }

    // Debug: an expedition from 'pos' founding a town one step closer to the base.
    public Expedition DebugSpawnExpedition(Vector3 pos)
    {
        pos.y = ants.GroundHeight(pos);
        if (!FindFrontSpot(pos, out Vector3 spot))
        {
            Vector3 toBase = BaseCenter - pos;
            toBase.y = 0f;
            spot = pos + toBase.normalized * Mathf.Min(120f, toBase.magnitude * 0.5f);
        }
        return CreateExpedition(pos, spot, 0, settings.EscortSoldiers, settings.EscortWorkers, settings.GetLevel(1).health, 0,
            CreateColony(spot).id, false, "debug");
    }

    // ---------- Foraging ----------

    // Columns out per anthill (they still belong to it: the population caps count them).
    void UpdateTotals()
    {
        for (int i = 0; i < anthills.Count; i++) anthills[i].outWorkers = anthills[i].outSoldiers = 0;
        for (int i = 0; i < foragers.Count; i++)
        {
            var home = FindAnthill(foragers[i].sourceId);
            if (home == null) continue;
            home.outWorkers += foragers[i].Workers;
            home.outSoldiers += foragers[i].Soldiers;
        }
        // A hive's giants out raiding still count against its cap: killing them is what lets
        // it lay new ones.
        for (int i = 0; i < raids.Count; i++)
        {
            if (!raids[i].giants) continue;
            var home = FindAnthill(raids[i].sourceId);
            if (home != null && home.abomination) home.outSoldiers += raids[i].Soldiers;
        }
    }

    public Anthill FindAnthill(int id)
    {
        for (int i = 0; i < anthills.Count; i++) if (anthills[i].id == id) return anthills[i];
        return null;
    }

    // Foraging columns are this many times smaller and leave this many times more often (debug menu).
    public static float ForageSplit = 3f;

    // A column leaves when enough workers (and at least one soldier beyond the guard) are at home.
    void TryDispatchForager(Anthill h, float t)
    {
        // The hive is fed by its town: its giants don't escort columns.
        if (!h.hasQueen || h.abomination) return;
        h.forageTimer -= t;
        // A waiting young queen keeps everybody at home until her escort is complete.
        if (h.forageTimer > 0f || h.queenReady) return;
        if (!NightMods.ForagingAllowed(settings)) return;   // night: the columns stay home (those already out come back)
        float split = Mathf.Max(1f, ForageSplit);
        int workers = Mathf.Min(h.Workers, Mathf.Max(2, Mathf.RoundToInt(settings.ScaleWorkers(settings.squadWorkers) / split)));
        int spare = SpareSoldiers(h);
        if (workers < Mathf.Max(2, Mathf.RoundToInt(settings.squadMinWorkers / split)) || spare < 1) return;
        int escorts = Mathf.Min(spare, Mathf.Max(1, Mathf.CeilToInt(workers / (float)Mathf.Max(1, settings.workersPerEscort))));
        h.forageTimer = settings.forageRest / split;
        if (!PickForageSpot(h, out Vector3 spot)) return;

        var f = CreateForager(h.position + RandomOffset(h.radius + 6f), spot, h.id, workers, escorts);
        h.counts[(int)AntRoleType.Worker] -= workers;
        h.counts[(int)AntRoleType.Soldier] -= escorts;
        h.outWorkers += workers;
        h.outSoldiers += escorts;
        MoveExcess(h, f);
    }

    Forager CreateForager(Vector3 pos, Vector3 target, int sourceId, int workers, int soldiers, int id = 0)
    {
        pos.y = ants.GroundHeight(pos);
        target.y = ants.GroundHeight(target);
        var f = new Forager { position = pos, target = target, sourceId = sourceId };
        f.counts[(int)AntRoleType.Worker] = workers;
        f.counts[(int)AntRoleType.Soldier] = soldiers;
        Vector3 to = target - pos;
        to.y = 0f;
        if (to.sqrMagnitude > 0.01f) f.heading = to.normalized;
        foragers.Add(f);
        AddGroup(f, id);
        var home = FindAnthill(sourceId);
        if (home != null) f.tier = home.tier;
        return f;
    }

    // Random spot in the anthill's own foraging area: within forageMaxRadius, on the map, away
    // from the player's base, and only where this anthill is the nearest one (so the areas of
    // neighbours never overlap, and together they cover the whole map).
    bool PickForageSpot(Anthill h, out Vector3 spot)
    {
        // Now and then: an abandoned village (rich loot, see AnthillSystem.Villages).
        if (HasVillages && Range(0f, 1f) < settings.villageForageChance && PickVillageForageSpot(h, out spot)) return true;
        for (int k = 0; k < 24; k++)
        {
            float a = Range(0f, Mathf.PI * 2f);
            float r = Mathf.Lerp(settings.forageMinRadius, settings.forageMaxRadius, Mathf.Pow(Range(0f, 1f), settings.forageDistanceBias));
            Vector3 p = h.position + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r;
            if (p.x < mapMin.x || p.x > mapMax.x || p.z < mapMin.y || p.z > mapMax.y) continue;
            if (FlatDistance(p, BaseCenter) < settings.forageBaseKeepOut) continue;
            if (NearestLiveAnthill(p) != h) continue;
            p.y = ants.GroundHeight(p);
            spot = p;
            return true;
        }
        spot = default;
        return false;
    }

    Anthill NearestLiveAnthill(Vector3 pos)
    {
        Anthill best = null;
        float bestDist = float.MaxValue;
        for (int i = 0; i < anthills.Count; i++)
        {
            if (anthills[i].IsRuins) continue;
            float d = FlatDistance(pos, anthills[i].position);
            if (d < bestDist)
            {
                bestDist = d;
                best = anthills[i];
            }
        }
        return best;
    }

    // Timers and bookkeeping of the columns (movement is in MoveGroups).
    void UpdateForagers(float t)
    {
        for (int i = foragers.Count - 1; i >= 0; i--)
        {
            var f = foragers[i];
            if (f.Population <= 0 && f.Materialized == 0)
            {
                RemoveGroup(f);
                continue;
            }
            var home = FindAnthill(f.sourceId);
            if (home == null || home.IsRuins)
            {
                // Nowhere to bring it: the column turns into a roaming enraged raid.
                var r = CreateRaid(f.position, f.Soldiers, f.Workers, 0);
                r.enraged = true;
                f.counts[0] = f.counts[1] = 0;
                MoveExcess(f, r);
                RemoveGroup(f);
                continue;
            }
            // No carriers left: the escort goes home.
            if (f.Workers == 0 && f.state != ForagerState.Return) f.state = ForagerState.Return;
            if (f.state == ForagerState.Gather)
            {
                f.gatherTimer -= t;
                if (f.gatherTimer <= 0f)
                {
                    f.carrying = true;
                    f.state = ForagerState.Return;
                }
            }
        }
    }

    void MoveForager(Forager f, float dt)
    {
        // Goes on while the escort fights (AntTactics: Escort / Retreat).
        if (f.state == ForagerState.Gather) return;
        Vector3 goal;
        if (f.state == ForagerState.Out) goal = f.target;
        else
        {
            var home = FindAnthill(f.sourceId);
            if (home == null) return;
            goal = home.position;
            if (FlatDistance(f.position, goal) <= home.radius + 4f)
            {
                DeliverForager(f, home);
                return;
            }
        }
        Vector3 to = goal - f.position;
        to.y = 0f;
        if (to.sqrMagnitude > 0.01f) f.heading = to.normalized;
        if (MoveTowards(f, goal, f.TravelSpeed * dt) && f.state == ForagerState.Out)
        {
            f.state = ForagerState.Gather;
            f.gatherTimer = settings.forageGatherTime;
        }
    }

    // Home: the ants rejoin the anthill and the supplies fill its bars.
    void DeliverForager(Forager f, Anthill h)
    {
        float supplies = f.carrying ? f.Workers * settings.carryPerWorker * LootMultAt(f.target) : 0f;
        h.counts[(int)AntRoleType.Worker] += f.Workers;
        h.counts[(int)AntRoleType.Soldier] += f.Soldiers;
        f.counts[0] = f.counts[1] = 0;
        for (int i = f.ants.Count - 1; i >= 0; i--)
            ants.AssignGroup(f.ants[i], h, f.ants[i].position - h.position);
        RemoveGroup(f);
        AddSupplies(h, supplies);
    }

    // Supplies for the next young queen: the level's amount, up to three times more as the map fills
    // up with anthills (they compete for the same food), so the number of hills levels off.
    public float QueenNeed(Anthill h)
    {
        float crowd = Mathf.Clamp01((anthills.Count + expeditions.Count) / (float)Mathf.Max(1, settings.maxAnthills));
        return LevelOf(h).queenSupplies * (1f + 2f * crowd);
    }

    // Supplies fill the level bar and the young-queen bar. Nothing is stored for a queenless hill.
    public void AddSupplies(Anthill h, float amount)
    {
        if (amount <= 0f || h.IsRuins || !h.hasQueen) return;
        h.totalSupplies += amount;
        SuppliesDelivered += Mathf.RoundToInt(amount);
        // The food store fills alongside the bars (it does not take from them): it pays for laying ants.
        h.food = Mathf.Min(h.food + amount, FoodCap(h));
        // The hive neither grows nor raises young queens.
        if (h.abomination) return;
        if (h.level < settings.MaxLevel)
        {
            h.levelProgress += amount * 0.5f;
            while (h.level < settings.MaxLevel && h.levelProgress >= settings.GetLevel(h.level).levelUpSupplies)
            {
                // Levels above the planned size only grow where there is room (the bar waits full).
                if (!CanGrow(h, h.level + 1)) { h.levelProgress = settings.GetLevel(h.level).levelUpSupplies; break; }
                h.levelProgress -= settings.GetLevel(h.level).levelUpSupplies;
                SetAnthillLevel(h, h.level + 1);
                AnthillLeveledUp?.Invoke(h, h.level);
            }
            if (h.level >= settings.MaxLevel) h.levelProgress = 0f;
        }
        if (!h.queenReady)
        {
            h.queenProgress += amount;
            float need = QueenNeed(h);
            if (h.queenProgress >= need)
            {
                h.queenProgress = need;
                h.queenReady = true;
                h.expeditionTimer = 0f;
            }
        }
    }

    // ---------- Raids ----------

    // Telemetry: why hills that tried to raid did not (counts since the last "dir" log line, see LogDirector).
    public static readonly string[] SkipNames = { "ok", "ring", "giant", "range", "band", "spare", "giantcap", "relax", "wavegap", "budget", "unprov", "room", "units" };
    public readonly int[] raidSkip = new int[13];
    void Skip(int g) { raidSkip[g]++; }

    void TryLaunchRaid(Anthill h, RaidMuster reinforcement = null)
    {
        if (!MayRaid(h)) { Skip(1); return; }
        // Giants never raid alone: they join ordinary musters as leaders (JoinGiantLeaders in AnthillSystem.Musters.cs).
        if (!settings.legacyRaids && IsGiantHill(h)) { Skip(2); return; }
        if (reinforcement == null && BandsOn && !BandRaidRoll(h)) { Skip(4); return; }
        var level = LevelOf(h);
        int raidSoldiers = NightMods.RaidSoldiers(settings, level.raidSoldiers);   // night: smaller raids, sooner
        if (SpareSoldiers(h) < raidSoldiers || h.Workers < level.raidWorkers) { Skip(5); return; }
        // Performance: only so many giant raids walk the map at once.
        if (h.abomination && settings.maxGiantRaids > 0 && GiantRaidCount() >= settings.maxGiantRaids) { Skip(6); return; }
        // Standard / Very easy: the director decides (relax phase, attack budget; ANT_DIRECTOR.md).
        if (Difficulty.Directed && !DirectorAllowsRaid(raidSoldiers + level.raidWorkers))
        {
            RecordBlockedRaid(raidSoldiers + level.raidWorkers);
            Skip(dirRelaxing ? 7 : GameTime < dirWaveGapUntil && musters.Count == 0 ? 8 : 9);
            return;
        }
        if (!settings.legacyRaids && !IsGiantHill(h) && TryMusterRaid(h, raidSoldiers, level.raidWorkers, reinforcement)) return;
        var creature = BossSystem.Instance != null ? BossSystem.Instance.ReserveRaid(h, ref raidSoldiers) : null;
        var r = CreateRaid(h.position + RandomOffset(h.radius + 10f), raidSoldiers, level.raidWorkers, h.id);
        BossSystem.Instance?.JoinRaid(creature, r);
        h.counts[(int)AntRoleType.Soldier] -= raidSoldiers;
        h.counts[(int)AntRoleType.Worker] -= level.raidWorkers;
        MoveExcess(h, r);
        // Now and then one or two of the hill's shield ants march with the raid.
        if (ShieldQuota(h) > 0 && Range(0f, 1f) < settings.raidShieldChance)
            r.shields = Mathf.Min(raidSoldiers, rng.Next(1, Mathf.Max(1, settings.raidShieldMax) + 1));
        RaidsLaunched++;
    }

    Raid CreateRaid(Vector3 pos, int soldiers, int workers, int sourceId, int id = 0)
    {
        pos.y = ants.GroundHeight(pos);
        var r = new Raid { position = pos, sourceId = sourceId, radius = 0f };
        r.counts[(int)AntRoleType.Soldier] = soldiers;
        r.counts[(int)AntRoleType.Worker] = workers;
        raids.Add(r);
        AddGroup(r, id);
        var home = FindAnthill(sourceId);
        if (home != null)
        {
            r.tier = home.tier;
            // Giants of a hive raid (escorts of the hive's construction are ordinary soldiers).
            r.giants = home.giants && soldiers > 0;
            r.giantKind = home.giantKind;
        }
        r.waypoint = NextWaypoint(pos, false, r.giants);
        return r;
    }

    public Vector3 BaseCenter => baseController != null ? baseController.transform.position : settings.baseCenter;

    // Next roaming leg: random direction pulled towards the base by raidBaseBias (giants: giantBaseBias); during the
    // grace period the raid stays graceKeepOut away from the base.
    Vector3 NextWaypoint(Vector3 from, bool free = false, bool giants = false)
    {
        Vector3 toBase = BaseCenter - from;
        toBase.y = 0f;
        float a = Range(0f, Mathf.PI * 2f);
        Vector3 random = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
        // Giants march on the base across the whole map (giantBaseBias), not a slow random walk.
        float bias = free ? 0f : giants ? settings.GiantBias : settings.raidBaseBias;
        Vector3 dir = (random * (1f - bias) + toBase.normalized * bias).normalized;
        Vector3 wp = from + dir * Range(settings.raidStep.x, settings.raidStep.y);
        if (GraceActive)
        {
            Vector3 fromBase = wp - BaseCenter;
            fromBase.y = 0f;
            if (fromBase.magnitude < settings.graceKeepOut)
                wp = BaseCenter + (fromBase.sqrMagnitude > 1f ? fromBase.normalized : -dir) * settings.graceKeepOut;
        }
        wp.x = Mathf.Clamp(wp.x, mapMin.x, mapMax.x);
        wp.z = Mathf.Clamp(wp.z, mapMin.y, mapMax.y);
        wp.y = ants.GroundHeight(wp);
        return wp;
    }

    // Where a storming raid gathers: outside the walls on its side of the base.
    public Vector3 SiegePoint(Raid r)
    {
        Vector3 fromBase = r.position - BaseCenter;
        fromBase.y = 0f;
        if (fromBase.sqrMagnitude < 1f) fromBase = Vector3.forward;
        // The base is a 1:2 rectangle: the gathering point is where the ray from the centre crosses the rectangle grown by 16 m.
        Vector2 half = baseController != null ? baseController.innerHalfSize : new Vector2(20f, 20f);
        Vector3 dir = fromBase.normalized;
        float tx = Mathf.Abs(dir.x) < 1e-4f ? float.MaxValue : (half.x + 16f) / Mathf.Abs(dir.x);
        float tz = Mathf.Abs(dir.z) < 1e-4f ? float.MaxValue : (half.y + 16f) / Mathf.Abs(dir.z);
        Vector3 p = BaseCenter + dir * Mathf.Min(tx, tz);
        p.y = ants.GroundHeight(p);
        return p;
    }

    void MoveGroups(float dt)
    {
        for (int i = raids.Count - 1; i >= 0; i--) MoveRaid(raids[i], dt);
        for (int i = foragers.Count - 1; i >= 0; i--) MoveForager(foragers[i], dt);
        for (int i = expeditions.Count - 1; i >= 0; i--)
        {
            var e = expeditions[i];
            // Walks on while the escort fights.
            if (e.state == ExpeditionState.Travel && MoveTowards(e, e.target, e.TravelSpeed * dt))
            {
                // The site went radioactive on the way: the queen turns back (the escort roams on as a raid).
                if (RadiationZones.Contains(e.target, e.radius)) { LogExpeditionEnd(e, "radiation"); DisbandExpedition(e); }
                else StartBuilding(e);
            }
        }
    }

    void MoveRaid(Raid r, float dt)
    {
        // Reinforcement: straight to its expedition, joins it there.
        if (r.destination != null)
        {
            if (r.destination.removed) r.destination = null;
            else
            {
                // Ants are kept out of the hill dome, so the column joins at the door instead of walking to the dead centre.
                if (FlatDistance(r.position, r.destination.position) <= r.destination.HillRadius + 4f
                    || MoveTowards(r, r.destination.position, r.TravelSpeed * dt)) JoinGroup(r, r.destination);
                return;
            }
        }
        if (r.aggro && r.state == RaidState.Roam) r.state = RaidState.Chase;
        else if (!r.aggro && r.state == RaidState.Chase)
        {
            r.state = RaidState.Roam;
            r.waypoint = NextWaypoint(r.position, r.hunter, r.giants);
        }

        if (r.muster != null && r.state == RaidState.Roam && MusterMove(r, dt)) return;

        switch (r.state)
        {
            case RaidState.Chase:
                // Materialized: the anchor follows the fighting ants (no jump when they vanish).
                if (r.Materialized > 0) FollowAnts(r, dt);
                else
                {
                    var truck = TruckEntity.Find(r.targetTruckId);
                    if (truck != null) MoveTowards(r, truck.transform.position, settings.raidChaseSpeed * dt);
                }
                break;
            case RaidState.Roam:
                if (MoveTowards(r, r.waypoint, r.TravelSpeed * dt)) r.waypoint = NextWaypoint(r.position, r.hunter, r.giants);
                break;
            case RaidState.Siege:
                // Materialized: the anchor is where the ants are (inside or outside the walls).
                if (r.Materialized > 0)
                {
                    FollowAnts(r, dt);
                    if (Defense != null) r.insideBase = Defense.IsInside(r.position);
                }
                else if (!r.insideBase) MoveTowards(r, SiegePoint(r), r.TravelSpeed * dt);
                break;
        }
    }

    // Anchor drifts to the centroid of the group's materialized ants.
    void FollowAnts(AntGroup g, float dt)
    {
        Vector3 c = Vector3.zero;
        for (int i = 0; i < g.ants.Count; i++) c += g.ants[i].position;
        c /= g.ants.Count;
        MoveTowards(g, c, settings.raidChaseSpeed * 1.5f * dt);
    }

    // Returns true when the target is reached.
    bool MoveTowards(AntGroup g, Vector3 target, float step)
    {
        Vector3 destination = target;
        if (Defense != null && Defense.Route(g.position, target, 1f, out Vector3 routed)) target = routed;
        Vector3 to = target - g.position;
        to.y = 0f;
        float dist = to.magnitude;
        bool arrived = dist <= step;
        Vector3 next = arrived ? new Vector3(target.x, g.position.y, target.z) : g.position + to / Mathf.Max(dist, 1e-4f) * step;
        // Abstract groups obey the same intact perimeter as their materialized ants.
        if (Defense != null && Defense.CrossesWall(g.position, next, out float wallHit))
        {
            next = Vector3.Lerp(g.position, next, Mathf.Max(0f, wallHit - 0.5f / Mathf.Max(step, 0.5f)));
            arrived = false;
        }
        g.position = next;
        g.position.y = ants.GroundHeight(g.position);
        return arrived && FlatDistance(g.position, destination) <= step;
    }

    BaseDefense Defense => BaseDefense.Instance;

    // Abstract storming of every raid at the base that no player sees.
    void SimulateSieges(float t)
    {
        var bd = Defense;
        if (bd == null || bd.HeadquartersLost) return;
        int inside = 0;
        foreach (var r in raids)
        {
            if (!r.Storming || r.Materialized > 0 || r.playerDistance < settings.materializeRadius) continue;
            if (r.insideBase) inside += r.Population;
            // Still walking up to the walls.
            if (!r.insideBase && FlatDistance(r.position, SiegePoint(r)) > 3f) continue;
            AbstractTowerFire(bd, r, t);
            if (r.Population > 0) AbstractBites(bd, r, t);
        }
        bd.AbstractAntsInside = inside;
    }

    // Towers in range pour damage into the raid; it kills workers first, then soldiers.
    void AbstractTowerFire(BaseDefense bd, Raid r, float t)
    {
        var towers = bd.Towers;
        if (towers == null || BaseTowers.HoldFire) return;
        float dps = 0f;
        foreach (var tw in towers.Towers)
            if (!tw.structure.destroyed && (r.insideBase || FlatDistance(tw.structure.center, r.position) <= tw.Range + settings.formationRadius))
                dps += tw.Dps;
        r.siegeDamage += dps * t;
        while (r.Population > 0)
        {
            var role = r.Workers > 0 ? AntRoleType.Worker : AntRoleType.Soldier;
            float hp = (role == AntRoleType.Soldier ? SoldierRole(r) : ants.Role(role)).health * Evolution.HpMult(r.tier);
            if (r.siegeDamage < hp) break;
            r.siegeDamage -= hp;
            r.counts[(int)role]--;
            if (GameManager.Instance != null) GameManager.Instance.Stats.antsKilled++;
        }
    }

    // The raid's bites per second on its targets.
    void AbstractBites(BaseDefense bd, Raid r, float t)
    {
        var worker = ants.Role(AntRoleType.Worker);
        var soldier = SoldierRole(r);
        float dmg = Evolution.DamageMult(r.tier);
        float workerDps = dmg * r.Workers * worker.damageToStructures / worker.biteInterval;
        float soldierDps = dmg * r.Soldiers * soldier.damageToStructures / soldier.biteInterval;
        if (!r.insideBase)
        {
            var wall = bd.Structures.Count > r.siegeTarget && r.siegeTarget >= 0 ? bd.Structures[r.siegeTarget] : null;
            if (wall == null || wall.destroyed || !wall.IsWall)
            {
                // Through: a breach wide enough for the workers is enough to get in.
                if (wall != null && wall.destroyed && wall.IsWall && wall.layer == 0 && bd.BestBreach(r.position, worker.HitRadius + ants.wallBodyMargin) != null)
                {
                    GetInside(bd, r, wall);
                    return;
                }
                wall = bd.Nearest(r.position, true, false, false);
                r.siegeTarget = wall != null ? wall.index : -1;
                if (wall == null) return;
            }
            var tower = bd.Nearest(r.position, false, true, false);
            if (tower != null && tower.FlatDistance(r.position) < 45f)
                bd.Damage(tower, soldierDps * t, 0);
            else
                workerDps += soldierDps;
            bd.Damage(wall, workerDps * t, 0);
            return;
        }
        // Inside: soldiers on the towers (then the garage), workers on the garage.
        // The garage is the objective: half of the soldiers' bites go to it, the rest to the towers (BASE_LAYOUT.md).
        var target = bd.Nearest(r.position, false, true, false);
        if (target != null)
        {
            bd.Damage(target, soldierDps * 0.5f * t, 0);
            workerDps += soldierDps * 0.5f;
        }
        else workerDps += soldierDps;
        bd.Damage(bd.Headquarters, workerDps * t, 0);
    }

    void GetInside(BaseDefense bd, Raid r, BaseStructure breach)
    {
        r.insideBase = true;
        r.siegeTarget = -1;
        Vector3 p = breach.center - breach.outward * 10f;
        p.y = ants.GroundHeight(p);
        r.position = p;
    }

    void UpdateRaids()
    {
        for (int i = raids.Count - 1; i >= 0; i--)
        {
            Raid r = raids[i];
            if (r.Population <= 0 && r.Materialized == 0)
            {
                RemoveGroup(r);
                continue;
            }
            if (DebugOptions.AntsIgnoreBase)
            {
                if (r.state == RaidState.Siege)
                {
                    r.state = RaidState.Roam;
                    r.insideBase = false;
                    r.waypoint = NextWaypoint(r.position, r.hunter, r.giants);
                }
                continue;
            }
            // A hill's raid that belongs to no muster (survivors of a finished wave, a loaded save, escorts) never
            // storms on its own: it goes home and is sent again inside the next full muster (BROOD/MUSTER docs).
            if (IsOrphanRaid(r))
            {
                var refuge = Refuge(r.position);
                if (refuge != null) r.destination = refuge;
            }
            // Storm the base: near enough, big enough, grace period over. Muster members only after the common assault.
            bool mayStorm = r.muster != null ? r.muster.phase >= 2 : (r.giants || r.sourceId == 0 || settings.legacyRaids);
            if (r.destination == null && r.state != RaidState.Siege && !GraceActive && mayStorm && (r.Population >= settings.siegeMinSize || (r.giants && (r.Population >= 2 || settings.legacyRaids)))
                && FlatDistance(r.position, BaseCenter) < settings.siegeRadius)
                r.state = RaidState.Siege;
        }
        // Raids that meet join up (the smaller one into the bigger one): roaming with roaming,
        // storming with storming.
        for (int i = raids.Count - 1; i >= 0; i--)
        {
            if (i >= raids.Count) continue;
            Raid a = raids[i];
            if (a.destination != null || a.hunter || a.muster != null) continue;
            for (int j = i - 1; j >= 0; j--)
            {
                Raid b = raids[j];
                // Roaming and chasing raids join up (a roaming raid next to an attack joins it); storming only with storming.
                bool stateOk = b.state == a.state || (a.state != RaidState.Siege && b.state != RaidState.Siege);
                if (!stateOk || b.destination != null || b.hunter || b.muster != null || b.giants != a.giants || b.allGiants != a.allGiants
                    || a.openingQuestRaid || b.openingQuestRaid
                    || a.stand != b.stand || a.eliteBrood != b.eliteBrood || a.retaliation != b.retaliation
                    || (a.retaliation && a.sourceId != b.sourceId)
                    || (a.tactic == AntTactic.Retreat) != (b.tactic == AntTactic.Retreat)
                    || FlatDistance(a.position, b.position) > settings.raidMergeRadius) continue;
                if (a.giants && settings.giantRaidMax > 0 && a.Population + b.Population > settings.giantRaidMax) continue;
                Raid big = a.Population >= b.Population ? a : b, small = big == a ? b : a;
                if (small.state == RaidState.Chase) big.state = RaidState.Chase;
                MergeRaid(small, big);
                break;
            }
        }
    }

    // A raid (reinforcement) joins any group: numbers and materialized ants.
    void JoinGroup(Raid from, AntGroup into)
    {
        for (int r = 0; r < AntRole.RegularCount; r++)
        {
            into.counts[r] += from.counts[r];
            from.counts[r] = 0;
        }
        for (int i = from.ants.Count - 1; i >= 0; i--)
            ants.AssignGroup(from.ants[i], into, into.IsTraveling ? RandomOffset(settings.formationRadius) : from.ants[i].position - into.position);
        RemoveGroup(from);
    }

    void MergeRaid(Raid from, Raid into)
    {
        for (int r = 0; r < AntRole.RegularCount; r++)
        {
            into.counts[r] += from.counts[r];
            from.counts[r] = 0;
        }
        into.enraged |= from.enraged;
        into.shields += from.shields;
        BossSystem.Instance?.TransferRaid(from, into);
        for (int i = from.ants.Count - 1; i >= 0; i--) ants.AssignGroup(from.ants[i], into, RandomOffset(settings.formationRadius));
        RemoveGroup(from);
    }

    // After lowering 'from's counts: its materialized ants over the new numbers go to 'to'.
    void MoveExcess(AntGroup from, AntGroup to)
    {
        for (int r = 0; r < AntRole.RegularCount; r++)
        {
            var role = (AntRoleType)r;
            int excess = from.MaterializedOf(role) - from.counts[r];
            for (int i = from.ants.Count - 1; i >= 0 && excess > 0; i--)
            {
                if (from.ants[i].Role != role) continue;
                Vector3 offset = to.IsTraveling ? RandomOffset(settings.formationRadius) : from.ants[i].position - to.position;
                ants.AssignGroup(from.ants[i], to, offset);
                excess--;
            }
        }
    }

    // ---------- Food store ----------
    // Every laid ant is paid from the hill's food (supplies its workers brought home, plus a small
    // start stock): a hill whose workers are dead or kept home runs dry and stops laying.

    public float FoodCap(Anthill h) => settings.foodStorePerLevel * Mathf.Max(1, h.level);

    // Soldiers are counted in light-soldier units (lightSoldierCountMult of them = one old soldier).
    float AntFoodCost(bool worker) => settings.antFoodCost * (worker ? 1f : settings.SoldierStrength);

    bool TryPayFood(Anthill h, float cost)
    {
        if (!settings.foodEconomy) return true;
        if (h.food < cost) return false;
        h.food -= cost;
        return true;
    }

    // The queen lays one ant every productionInterval: soldiers for the guard first, then workers
    // and soldiers by the level's workerShare, each kind up to its cap (ants out foraging count).
    // Each ant costs food; with too little the queen waits (the timer does not bank laying time).
    void Produce(Anthill h, float t)
    {
        if (!h.hasQueen) return;
        // Fought over: waves with rests instead of the drip (AnthillSystem.Brood).
        if (UpdateBroodWaves(h, t)) return;
        var level = LevelOf(h);
        h.productionTimer += t;
        // The newly laid ants carry the current evolution (the hill moves up with them).
        if (h.productionTimer >= level.productionInterval && h.tier < Evolution.Tier) SetAnthillTier(h, Evolution.Tier);
        while (h.productionTimer >= level.productionInterval)
        {
            int totalWorkers = h.TotalWorkers, totalSoldiers = h.TotalSoldiers;
            bool needWorker = totalWorkers < level.workerCap, needSoldier = totalSoldiers < level.soldierCap;
            if (!needWorker && !needSoldier)
            {
                h.productionTimer = 0f;
                break;
            }
            bool worker;
            if (needSoldier && h.guardSoldiers < level.guardLimit) worker = false;
            else if (!needSoldier) worker = true;
            else if (!needWorker) worker = false;
            else worker = (float)totalWorkers / (totalWorkers + totalSoldiers + 1) < level.workerShare;
            if (!TryPayFood(h, AntFoodCost(worker)))
            {
                h.productionTimer = level.productionInterval;
                break;
            }

            if (worker)
            {
                h.counts[(int)AntRoleType.Worker]++;
            }
            else
            {
                h.counts[(int)AntRoleType.Soldier]++;
                if (h.guardSoldiers < level.guardLimit) h.guardSoldiers++;
            }
            h.productionTimer -= level.productionInterval;
        }
    }

    // ---------- Anthills ----------

    // The lowest ground under a footprint (two rings of samples and the centre): a model stood there never hangs in the air.
    Vector3 SunkViewPosition(Vector3 pos, float footprint)
    {
        Vector3 viewPos = pos;
        viewPos.y = Mathf.Min(pos.y, ants.GroundHeight(pos));
        for (int ring = 1; ring <= 2; ring++)
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI * 0.25f;
                var q = pos + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * footprint * (ring * 0.5f);
                viewPos.y = Mathf.Min(viewPos.y, ants.GroundHeight(q));
            }
        return viewPos;
    }

    Anthill CreateAnthill(Vector3 pos, int level, int id = 0, float queenHealth = -1f, bool hive = false, int kind = -1, string how = null, int parentId = 0)
    {
        if (id == 0 && !hive) pos = PoiCentreSpot(pos, 0);   // inside a POI: from its middle outwards
        pos.y = ants.GroundHeight(pos);
        var h = new Anthill
        {
            position = pos,
            hasQueen = true,
            food = settings.startFood,
            queenYaw = Range(0f, 360f),
            abomination = hive,
            giants = hive,
            // The hive's model and its giants: fixed by the spot.
            giantKind = hive ? (kind >= 0 ? Mathf.Min(kind, settings.HiveVariants - 1) : settings.HiveVariantAt(pos)) : 0,
        };
        // On a slope the downslope edge would hang in the air: sink the model to the lowest ground under its footprint.
        // Only the view moves; the logic position stays at the centre height.
        float footprint = hive ? 22f : 5f * Mathf.Pow(1.8f, Mathf.Clamp(level - 1, 0, 3));
        h.view = AnthillView.Create(viewRoot, SunkViewPosition(pos, footprint), Range(0f, 360f));
        if (hive) h.view.SetAbomination(true);
        anthills.Add(h);
        AddGroup(h, id);
        SetAnthillLevel(h, level);
        // A new hill founded inside a POI building wrecks it (the hill is dug into and through it).
        if (id == 0 && !hive)
        {
            InfestBuildingsUnder(pos, Mathf.Max(h.radius, 5f));
        }
        if (queenHealth > 0f) h.queenHealth = Mathf.Min(queenHealth, h.queenMaxHealth);
        UpdateAnthillState(h);
        // Build log (SESSION_LOG.md): how = expedition reason, "worldgen" hills are not logged (how == null).
        if (how != null)
            SessionLog.Event("hill_built", SessionLog.At(pos, "how", how, "parent", parentId, "hive", hive, "level", level, "id", h.id));
        return h;
    }

    // Registers a new group with a stable id (new or restored).
    void AddGroup(AntGroup g, int id = 0)
    {
        g.system = this;
        g.id = id != 0 ? id : EntityIds.Next();
        EntityIds.Reserve(g.id);
        g.tier = Evolution.Tier;
        groups.Add(g);
        if (g is Anthill hill) WorldActions.Register(hill);
    }

    // Room check for growing past the planned hill size: no other living hill (or hive) may overlap the bigger dome.
    bool CanGrow(Anthill h, int newLevel)
    {
        if (newLevel <= AnthillSettings.PlacementLevels) return true;
        float r = settings.GetLevel(newLevel).Diameter * 0.5f;
        for (int i = 0; i < anthills.Count; i++)
        {
            var o = anthills[i];
            if (o == h || o.IsRuins) continue;
            float dx = o.position.x - h.position.x, dz = o.position.z - h.position.z;
            float need = r + o.radius + 2f;
            if (dx * dx + dz * dz < need * need) return false;
        }
        return true;
    }

    void SetAnthillLevel(Anthill h, int level)
    {
        var stats = LevelOf(h, level);
        if (!h.abomination && h.level != level) RemapMounds(h, h.level, level);
        float oldMax = h.maxHealth, oldQueenMax = h.queenMaxHealth;
        bool grew = h.level != level && h.level > 0;
        h.level = level;
        // A level-up adds the extra health on top of what is left.
        h.maxHealth = stats.health * Evolution.HpMult(h.tier);
        h.health = oldMax > 0f ? h.health + (h.maxHealth - oldMax) : h.maxHealth;
        h.queenMaxHealth = h.maxHealth;   // the queen is as tough as her hill
        h.queenHealth = oldQueenMax > 0f ? h.queenHealth + (h.queenMaxHealth - oldQueenMax) : h.queenMaxHealth;
        if (h.queenAnt != null) SyncQueenAnt(h);
        h.radius = stats.Diameter * 0.5f;
        if (grew && !h.abomination) InfestBuildingsUnder(h.position, h.radius);   // a growing dome infests what it reaches
        h.view.SetLevel(stats);
        UpdateAnthillState(h);
    }

    // The hill (and its new ants) moves up to an evolution tier: tougher dome, same share of health.
    void SetAnthillTier(Anthill h, int tier)
    {
        float oldMax = h.maxHealth;
        h.tier = tier;
        h.maxHealth = LevelOf(h).health * Evolution.HpMult(tier);
        if (oldMax > 0f) h.health += h.maxHealth - oldMax;
        h.view.SetTier(tier);
        UpdateAnthillState(h);
    }

    void UpdateAnthillState(Anthill h)
    {
        if (h.state != AnthillState.Ruins)
            h.state = h.health < h.maxHealth * settings.damagedThreshold ? AnthillState.Damaged : AnthillState.Intact;
        h.view.SetState(h.state);
    }

    // Damage to the anthill itself (projectiles hitting the dome). The group turns on the shooter.
    public void DamageAnthill(Anthill h, float amount, int sourceId)
    {
        if (h.IsRuins || h.removed || amount <= 0f) return;
        amount *= Difficulty.PlayerDamage(sourceId);
        h.health -= amount;
        h.quiet = 0f;
        var source = TruckEntity.Find(sourceId);
        if (source != null && !source.IgnoredByAnts)
        {
            h.aggro = true;
            h.targetTruckId = source.Id;
            h.lastHillHit = h.lastHurt = Time.time;
            if (FlatDistance(h.position, source.transform.position) > settings.materializeRadius
                || !InLeash(h, source.transform.position))
                RespondToHillAttack(h, source);
        }
        if (h.health <= 0f) DestroyAnthill(h, sourceId);
        else
        {
            UpdateAnthillState(h);
            if (h.hasQueen && !h.queenOut && h.health < h.maxHealth * settings.queenEmergeThreshold)
            {
                h.queenOut = true;
                h.queenReturning = false;
                h.queenCalmTimer = 0f;
                h.queenSpawnTimer = 0f;
                StartQueenFlight(h, source);
            }
        }
    }

    // The queen is inside until the hill is badly hurt. Out, she lays an ant every
    // queenSpawnInterval while the hill is under fire (up to a cap) and walks back in when it is
    // left in peace for queenReturnDelay.
    void UpdateQueen(Anthill h, float t)
    {
        if (!h.hasQueen) return;
        if (!h.queenOut)
        {
            if (h.queenReturning && h.queenAnt == null) h.queenReturning = false;
            RegrowQueenBrood(h, t);
            return;
        }
        // Running for her life (AnthillSystem.QueenEscape): no going home, no laying of her own here.
        if (h.queenFleeing) { UpdateQueenFlight(h); return; }
        if (!h.aggro)
        {
            h.queenSpawnTimer = 0f;
            h.queenCalmTimer += t;
            if (h.queenCalmTimer >= settings.queenReturnDelay)
            {
                h.queenOut = false;
                h.queenReturning = h.queenAnt != null;
                h.queenCalmTimer = 0f;
            }
            return;
        }
        h.queenCalmTimer = 0f;
        // With brood waves she lays nothing of her own: the waves come faster while she is out.
        if (UsesBroodWaves(h)) { h.queenSpawnTimer = 0f; return; }
        var level = LevelOf(h);
        int cap =Mathf.RoundToInt((level.workerCap + level.soldierCap) * settings.queenSpawnCapMultiplier);
        // The brood mother of a hive lays giants: much slower.
        float interval = settings.queenSpawnInterval * (h.abomination ? Mathf.Lerp(settings.hiveLayMult, settings.hiveLayMultAngry, GiantAnger) : 1f) / (1f + AngerLayBonus * AngerExtra);
        h.queenSpawnTimer += t;
        while (h.queenSpawnTimer >= interval)
        {
            h.queenSpawnTimer -= interval;
            if (h.TotalWorkers + h.TotalSoldiers >= cap) continue;
            // Mostly soldiers (they go first), every third one a worker.
            bool worker = h.queenSpawned % 3 == 2;
            if (!TryPayFood(h, AntFoodCost(worker) * settings.queenSpawnFoodMult))
            {
                h.queenSpawnTimer = 0f;
                break;
            }
            h.queenSpawned++;
            h.counts[(int)(worker ? AntRoleType.Worker : AntRoleType.Soldier)]++;
        }
    }

    // Hill at 0 health: ruins, the queen dies with it, the rest attack as an enraged raid.
    void DestroyAnthill(Anthill h, int sourceId)
    {
        h.health = 0f;
        h.state = AnthillState.Ruins;
        h.ruinsTimer = settings.ruinsLifetime;
        h.queenReady = false;
        h.queenProgress = h.levelProgress = 0f;
        h.queenReturning = false;
        // A queen who is out fighting stays on the field (enraged ruins); one inside dies with the hill.
        if (!(h.queenOut && h.queenAnt != null))
        {
            if (h.queenAnt != null)
            {
                ants.Despawn(h.queenAnt);
                h.queenAnt = null;
            }
            h.queenOut = false;
            h.hasQueen = false;
            h.queenHealth = 0f;
        }
        UpdateAnthillState(h);
        AnthillsDestroyed++;
        Evolution.NotifyHillKill();
        StructureViews.Burst(h.position, h.radius, h.view.RuinsMaterial(), 25);
        if (h.Population > 0)
        {
            var r = CreateRaid(h.position, h.Soldiers, h.Workers, h.id);
            r.enraged = true;
            h.counts[0] = h.counts[1] = 0;
            h.guardSoldiers = 0;
            MoveExcess(h, r);
            // The hill's shield ants on the map go with it as shield ants (tough fighters), and stay so when they respawn.
            r.shields = MaterializedShields(r);
            var killer = TruckEntity.Find(sourceId);
            if (killer != null && !killer.IgnoredByAnts)
            {
                r.aggro = true;
                r.targetTruckId = killer.Id;
                r.state = RaidState.Chase;
            }
        }
        AnthillDestroyed?.Invoke(h, sourceId);
    }

    // ---------- Queens (called by AntManager) ----------

    public void OnQueenDamaged(AntGroup g, float health)
    {
        g.queenHealth = health;
    }

    // The queen is an ordinary ant now: her death stops laying and young queens of her anthill,
    // but the hill stands until its own health is gone. A young queen's death ends her expedition.
    public void OnQueenKilled(AntGroup g, int sourceId)
    {
        g.hasQueen = false;
        g.queenHealth = 0f;
        g.queenAnt = null;
        if (g is Anthill h)
        {
            h.queenReady = false;
            h.queenProgress = 0f;
            h.queenOut = h.queenReturning = h.queenFleeing = false;
        }
        else if (g is Expedition e)
        {
            CancelExpedition(e, sourceId);
        }
        QueenKilled?.Invoke(g, sourceId);
    }

    void SyncQueenAnt(AntGroup g)
    {
        g.queenAnt.maxHealth = g.queenMaxHealth;
        g.queenAnt.health = g.queenHealth;
        // She grows with her hill (hives keep the role size).
        if (g is Anthill qh && !qh.abomination) ants.SetSizeScale(g.queenAnt, 1f + settings.queenSizePerLevel * (qh.level - 1));
    }

    // ---------- Save / load ----------

    public AntWorldSave CaptureState()
    {
        var save = new AntWorldSave
        {
            anthillsBuilt = AnthillsBuilt,
            anthillsDestroyed = AnthillsDestroyed,
            expansionsCancelled = ExpansionsCancelled,
            simTimer = simTimer,
        };
        save.graceSkipped = GraceSkipped;
        save.raidsLaunched = RaidsLaunched;
        foreach (var r in raids)
        {
            save.raids.Add(new RaidSave
            {
                id = r.id, position = r.position, waypoint = r.waypoint, state = (int)r.state, hunter = r.hunter,
                workers = r.Workers, soldiers = r.Soldiers, sourceId = r.sourceId, enraged = r.enraged,
                openingQuestRaid = r.openingQuestRaid, stand = r.stand, eliteBrood = r.eliteBrood, retaliation = r.retaliation, retaliationRange = r.retaliationRange,
                insideBase = r.insideBase, siegeTarget = r.siegeTarget,
                destinationId = r.destination != null && !r.destination.removed ? r.destination.id : 0,
            });
        }
        foreach (var e in expeditions)
        {
            save.expeditions.Add(new ExpeditionSave
            {
                id = e.id, position = e.position, target = e.target, parentId = e.parentId, state = (int)e.state,
                progress = e.progress, stallTimer = e.stallTimer, reinforcementSent = e.reinforcementSent,
                workers = e.Workers, soldiers = e.Soldiers, queenHealth = e.queenHealth, queenYaw = e.queenYaw,
                colonyId = e.colonyId, abomination = e.abomination,
            });
        }
        foreach (var f in foragers)
        {
            save.foragers.Add(new ForagerSave
            {
                id = f.id, position = f.position, target = f.target, sourceId = f.sourceId, state = (int)f.state,
                workers = f.Workers, soldiers = f.Soldiers, carrying = f.carrying, gatherTimer = f.gatherTimer,
            });
        }
        save.suppliesDelivered = SuppliesDelivered;
        foreach (var h in anthills)
        {
            save.anthills.Add(new AnthillSave
            {
                id = h.id, position = h.position, level = h.level,
                workers = h.Workers, soldiers = h.Soldiers, guardSoldiers = h.guardSoldiers,
                hasQueen = h.hasQueen, queenHealth = h.queenHealth, queenYaw = h.queenYaw,
                ruinsTimer = h.ruinsTimer, productionTimer = h.productionTimer, expeditionTimer = h.expeditionTimer,
                health = h.health, tier = h.tier, destroyed = h.IsRuins, levelProgress = h.levelProgress, queenProgress = h.queenProgress,
                queenReady = h.queenReady, forageTimer = h.forageTimer, totalSupplies = h.totalSupplies, food = h.food, foodSaved = true,
                colonyId = h.colonyId, abomination = h.abomination, giantKind = h.giantKind, quiet = h.quiet, moundMask = h.moundMask, moundProgress = h.moundProgress, raidTarget = h.raidTarget,
            });
        }
        foreach (var c in colonies) save.colonies.Add(new ColonySave { id = c.id, center = c.center, solo = c.solo });
        save.ringRadius = RingRadius;
        save.ringPatienceTimer = ringPatienceTimer;
        save.angerTime = angerTime;
        save.bandsVersion = 1;
        SaveDirector(save);
        return save;
    }

    // Rebuilds the world from a save. Only abstract state is stored: ants near the truck are
    // materialized again from the restored numbers.
    public void RestoreState(AntWorldSave save, int seed)
    {
        Seed = seed;
        if (save == null) return;
        // The generator's position isn't saved: continue with a fresh stream derived from the seed.
        rng = new System.Random(seed ^ 0x51ED27 ^ save.anthills.Count * 7919);
        Clear();

        if (save.colonies != null)
            foreach (var cs in save.colonies) CreateColony(cs.center, cs.id).solo = cs.solo;
        foreach (var hs in save.anthills)
        {
            Anthill h = CreateAnthill(hs.position, hs.level, hs.id, hs.queenHealth, hs.abomination, hs.giantKind);
            h.quiet = hs.quiet;
            h.colonyId = hs.colonyId;
            if (hs.tier > 0) SetAnthillTier(h, hs.tier);
            h.counts[(int)AntRoleType.Worker] = hs.workers;
            h.counts[(int)AntRoleType.Soldier] = hs.soldiers;
            h.guardSoldiers = Mathf.Min(hs.guardSoldiers, hs.soldiers);
            h.queenYaw = hs.queenYaw;
            h.productionTimer = hs.productionTimer;
            h.expeditionTimer = hs.expeditionTimer;
            h.levelProgress = hs.levelProgress;
            h.queenProgress = hs.queenProgress;
            h.queenReady = hs.queenReady;
            h.forageTimer = hs.forageTimer;
            h.totalSupplies = hs.totalSupplies;
            h.food = hs.foodSaved ? hs.food : settings.startFood;
            h.moundMask = hs.moundMask;
            h.moundProgress = hs.moundProgress;
            h.raidTarget = hs.raidTarget;
            // Saves from before the anthill had its own health: alive ones are at full health,
            // the destroyed ones had no queen.
            bool destroyed = hs.destroyed || (!hs.hasQueen && hs.health <= 0f && hs.ruinsTimer > 0f);
            h.health = hs.health > 0f || destroyed ? hs.health : h.maxHealth;
            h.hasQueen = hs.hasQueen && !destroyed;
            if (!h.hasQueen) h.queenHealth = 0f;
            if (destroyed)
            {
                h.state = AnthillState.Ruins;
                h.ruinsTimer = hs.ruinsTimer;
            }
            UpdateAnthillState(h);
        }

        foreach (var es in save.expeditions)
        {
            var e = CreateExpedition(es.position, es.target, es.parentId, es.soldiers, es.workers, es.queenHealth, es.id, es.colonyId, es.abomination);
            e.queenYaw = es.queenYaw;
            e.progress = es.progress;
            e.stallTimer = es.stallTimer;
            e.reinforcementSent = es.reinforcementSent;
            if ((ExpeditionState)es.state != ExpeditionState.Travel)
            {
                StartBuilding(e);
                e.state = (ExpeditionState)es.state;
                e.progress = es.progress;
                e.view.SetRise(e.progress);
            }
        }
        foreach (var rs in save.raids)
        {
            var r = CreateRaid(rs.position, rs.soldiers, rs.workers, rs.sourceId, rs.id);
            r.waypoint = rs.waypoint;
            // A chase can't be restored (the truck starts at the base): back to roaming.
            r.state = (RaidState)rs.state == RaidState.Chase ? RaidState.Roam : (RaidState)rs.state;
            r.enraged = rs.enraged;
            r.hunter = rs.hunter;
            r.openingQuestRaid = rs.openingQuestRaid;
            r.stand = rs.stand;
            r.eliteBrood = rs.eliteBrood;
            r.retaliation = rs.retaliation;
            r.retaliationRange = rs.retaliationRange;
            r.insideBase = rs.insideBase;
            r.siegeTarget = rs.siegeTarget;
            if (rs.destinationId != 0) r.destination = expeditions.Find(x => x.id == rs.destinationId);
        }
        foreach (var fs in save.foragers)
        {
            var f = CreateForager(fs.position, fs.target, fs.sourceId, fs.workers, fs.soldiers, fs.id);
            f.state = (ForagerState)fs.state;
            f.carrying = fs.carrying;
            f.gatherTimer = fs.gatherTimer;
        }
        SuppliesDelivered = save.suppliesDelivered;
        GraceSkipped = save.graceSkipped;
        RaidsLaunched = save.raidsLaunched;
        AnthillsBuilt = save.anthillsBuilt;
        AnthillsDestroyed = save.anthillsDestroyed;
        ExpansionsCancelled = save.expansionsCancelled;
        simTimer = save.simTimer;
        if (save.ringRadius > 0f) RingRadius = save.ringRadius;
        ringPatienceTimer = save.ringPatienceTimer;
        // Saves from before the bands have no anger: it is rebuilt from the play time on the first tick.
        if (save.bandsVersion >= 1) angerTime = save.angerTime;
        else angerFromOldSave = true;
        LoadDirector(save);
        // Hills of saves from before the towns are grouped into towns here.
        UpdateColonies();
    }

    // ---------- Debug helpers ----------

    // Places an anthill ignoring all placement rules (base exclusion, spacing, limit).
    public Anthill DebugSpawnAnthill(Vector3 pos, int level, bool full)
    {
        var h = CreateAnthill(pos, Mathf.Clamp(level, 1, settings.MaxLevel), 0, -1f, false, -1, "debug");
        if (full) FillAnthill(h);
        return h;
    }

    public Raid DebugSpawnRaid(Vector3 pos, int soldiers, int workers)
    {
        var r = CreateRaid(pos, soldiers, workers, 0);
        RaidsLaunched++;
        return r;
    }

    // Debug "assault now": every raid (or a new one next to the base) storms the base.
    public void DebugSiegeNow(int soldiers, int workers)
    {
        GraceSkipped = true;
        if (raids.Count == 0)
        {
            Vector3 dir = Quaternion.Euler(0f, Range(0f, 360f), 0f) * Vector3.forward;
            DebugSpawnRaid(BaseCenter + dir * (settings.siegeRadius * 0.6f), soldiers, workers);
        }
        foreach (var r in raids)
        {
            r.state = RaidState.Siege;
            r.aggro = false;
        }
    }

    public void DebugFillAnthills()
    {
        foreach (var h in anthills) if (!h.IsRuins) FillAnthill(h);
    }

    void FillAnthill(Anthill h)
    {
        var level = LevelOf(h);
        h.guardSoldiers = level.guardLimit;
        h.counts[(int)AntRoleType.Soldier] = Mathf.Max(0, level.soldierCap - h.outSoldiers);
        h.counts[(int)AntRoleType.Worker] = Mathf.Max(0, level.workerCap - h.outWorkers);
    }

    // Debug: supplies to every living anthill (or the nearest one).
    public void DebugAddSupplies(float amount, Anthill only = null)
    {
        foreach (var h in anthills.ToArray())
            if (only == null || h == only) AddSupplies(h, amount);
    }

    // Debug: the young-queen bar is full right now.
    public void DebugForceQueenBirth(Anthill only = null)
    {
        foreach (var h in anthills)
        {
            if (h.IsRuins || !h.hasQueen || (only != null && h != only)) continue;
            h.queenProgress = QueenNeed(h);
            h.queenReady = true;
            h.expeditionTimer = 0f;
        }
    }

    // Debug: one level up for the anthill.
    public void DebugLevelUp(Anthill h)
    {
        if (h == null || h.IsRuins || h.abomination || h.level >= settings.MaxLevel) return;
        h.levelProgress = 0f;
        SetAnthillLevel(h, h.level + 1);
        AnthillLeveledUp?.Invoke(h, h.level);
    }

    public bool IsValidAnthillSpot(Vector3 pos, float extraSpacing)
    {
        if (pos.x < mapMin.x || pos.x > mapMax.x || pos.z < mapMin.y || pos.z > mapMax.y) return false;
        if (RadiationZones.Contains(pos, settings.MaxDiameter * 0.5f)) return false;
        // Room for both hills at their biggest, plus the spacing.
        float spacing = settings.MaxDiameter + settings.anthillMinSpacing + extraSpacing;
        for (int i = 0; i < anthills.Count; i++)
            if (FlatDistance(pos, anthills[i].position) < spacing) return false;
        for (int i = 0; i < expeditions.Count; i++)
            if (FlatDistance(pos, expeditions[i].target) < spacing) return false;

        Vector3 local = pos - terrain.transform.position;
        Vector3 size = terrain.terrainData.size;
        if (terrain.terrainData.GetSteepness(local.x / size.x, local.z / size.z) > settings.maxAnthillSlope) return false;
        return MapLayers.IsFreeGround(terrain, pos, settings.MaxDiameter * 0.5f + 4f);
    }

    // ---------- Hits on the anthill dome (projectiles) ----------

    // First living anthill whose dome (a half ellipsoid: footprint radius, model height) the
    // segment from..to enters; tHit = fraction along the segment.
    public Anthill SweepHills(Vector3 from, Vector3 to, out float tHit)
    {
        tHit = 1f;
        Anthill best = null;
        for (int i = 0; i < anthills.Count; i++)
        {
            var h = anthills[i];
            if (h.IsRuins || h.view == null) continue;
            float r = h.radius, height = Mathf.Max(0.5f, h.view.Height);
            Vector3 c = h.position;
            // Squash the ellipsoid into a sphere of radius r.
            float k = r / height;
            Vector3 o = new Vector3(from.x - c.x, (from.y - c.y) * k, from.z - c.z);
            Vector3 d = new Vector3(to.x - from.x, (to.y - from.y) * k, to.z - from.z);
            float a = d.sqrMagnitude;
            if (a < 1e-8f) continue;
            float b = 2f * Vector3.Dot(o, d);
            float cc = o.sqrMagnitude - r * r;
            float disc = b * b - 4f * a * cc;
            if (disc < 0f) continue;
            float t = cc <= 0f ? 0f : (-b - Mathf.Sqrt(disc)) / (2f * a);
            if (t < 0f || t > 1f || t >= tHit) continue;
            float y = from.y + (to.y - from.y) * t - c.y;
            if (y < -1f) continue;
            tHit = t;
            best = h;
        }
        return best;
    }

    // Explosion: every living anthill whose dome the burst reaches takes the damage once.
    public void SplashHills(Vector3 point, float radius, float damage, int sourceId)
    {
        for (int i = anthills.Count - 1; i >= 0; i--)
        {
            var h = anthills[i];
            if (h.IsRuins) continue;
            float flat = FlatDistance(point, h.position);
            if (flat <= h.radius + radius && point.y - h.position.y <= h.view.Height + radius)
            {
                // Distance from the blast to the hill's surface: full damage at the centre, 50% at the radius.
                float dealt = damage * ProjectileSystem.BlastFactor(Mathf.Max(0f, flat - h.radius), radius);
                DamageAnthill(h, dealt, sourceId);
                DamageNumbersFx.Show(h.id, point + Vector3.up * 1.5f, dealt, DamageNumbersFx.Kind.Explosion, false);
            }
        }
        SplashMounds(point, radius, damage);
    }

    // ---------- Materialization ----------

    readonly HashSet<AntGroup> wantQueenScratch = new HashSet<AntGroup>();

    void Materialize()
    {
        float enter = settings.materializeRadius;
        float exit = enter + settings.dematerializeHysteresis;

        candidates.Clear();
        for (int i = 0; i < groups.Count; i++)
        {
            AntGroup g = groups[i];
            g.playerDistance = AntManager.DistanceToPlayers(g.position);
            g.desired = 0;
            g.holdAnts = false;
            bool shown = g.Materialized > 0 || g.queenAnt != null;
            float radius = shown ? exit : enter;
            if (!(g.Population > 0 || g.hasQueen)) continue;
            if (g.playerDistance < radius)
            {
                candidates.Add(g);
            }
            else if (shown)
            {
                // The anchor (a hill) is out of range but some of its ants still chase the truck
                // nearby: keep exactly those, spawn nothing new (ANT_VANISH.md).
                float nearest = NearestMaterializedDistance(g);
                if (nearest < exit)
                {
                    g.holdAnts = true;
                    g.playerDistance = nearest;
                    candidates.Add(g);
                }
            }
        }

        // Closest groups get their ants first (a queen before her ants); the global cap cuts
        // off the far ones.
        candidates.Sort((a, b) => a.playerDistance.CompareTo(b.playerDistance));
        int budget = settings.maxMaterializedAnts - ants.FeralCount;
        var wantQueen = wantQueenScratch;   // reused: Materialize runs every frame
        wantQueen.Clear();
        for (int i = 0; i < candidates.Count; i++)
        {
            AntGroup g = candidates[i];
            if (g.holdAnts)
            {
                g.desired = g.Materialized;
                budget -= g.desired + (g.queenAnt != null ? 1 : 0);
                continue;
            }
            if (g.hasQueen && g.QueenShown && budget > 0)
            {
                wantQueen.Add(g);
                budget--;
            }
            g.desired = Mathf.Clamp(g.Population, 0, Mathf.Max(0, budget));
            budget -= g.desired;
        }

        int despawns = settings.maxDespawnsPerFrame;
        for (int i = 0; i < groups.Count && despawns > 0; i++)
        {
            AntGroup g = groups[i];
            if (g.holdAnts) continue;
            if (g.queenAnt != null && !wantQueen.Contains(g))
            {
                ants.Despawn(g.queenAnt);
                despawns--;
            }
            for (int r = 0; r < AntRole.RegularCount && despawns > 0; r++)
            {
                var role = (AntRoleType)r;
                int want = DesiredOf(g, role);
                while (g.MaterializedOf(role) > want && despawns > 0)
                {
                    ants.Despawn(FarthestAnt(g, role));
                    despawns--;
                }
            }
        }

        int spawns = settings.maxSpawnsPerFrame;
        for (int i = 0; i < candidates.Count && spawns > 0; i++)
        {
            AntGroup g = candidates[i];
            if (g.holdAnts) continue;
            if (wantQueen.Contains(g) && g.queenAnt == null && ants.AliveCount < settings.maxMaterializedAnts)
            {
                SpawnQueen(g);
                spawns--;
            }
            for (int r = 0; r < AntRole.RegularCount && spawns > 0; r++)
            {
                var role = (AntRoleType)r;
                int want = DesiredOf(g, role);
                while (g.MaterializedOf(role) < want && spawns > 0 && ants.AliveCount < settings.maxMaterializedAnts)
                {
                    if (!SpawnAnt(g, role)) break;
                    spawns--;
                }
            }
        }
    }

    // Distance from the nearest player truck to the group's closest materialized ant (queen included).
    static float NearestMaterializedDistance(AntGroup g)
    {
        float best = float.MaxValue;
        for (int i = 0; i < g.ants.Count; i++) best = Mathf.Min(best, AntManager.DistanceToPlayers(g.ants[i].position));
        if (g.queenAnt != null) best = Mathf.Min(best, AntManager.DistanceToPlayers(g.queenAnt.position));
        return best;
    }

    // Materialized share of one role: the group's desired number split by its composition.
    static int DesiredOf(AntGroup g, AntRoleType role)
    {
        int pop = g.Population;
        if (pop <= 0 || g.desired <= 0) return 0;
        int soldiers = Mathf.RoundToInt(g.desired * (float)g.Soldiers / pop);
        soldiers = Mathf.Clamp(soldiers, g.desired - g.Workers, Mathf.Min(g.desired, g.Soldiers));
        return role == AntRoleType.Soldier ? soldiers : g.desired - soldiers;
    }

    // Anthill ants come out of the entrances (one per entrance at a time); others appear in
    // the group's formation. False = no free entrance right now.
    bool SpawnAnt(AntGroup g, AntRoleType role)
    {
        Vector3 offset = SpawnOffset(g);
        var variant = RollVariant(g, role);
        // Giants of a hive leave one by one: a giant waits until the previous one has cleared the entrance.
        int giantRoll = -1;
        if (g is Anthill && g.giants && role == AntRoleType.Soldier)
        {
            if (g.pendingGiant < 0) g.pendingGiant = ants.RollHiveGiant(g) ? 1 : 0;
            giantRoll = g.pendingGiant;
            if (giantRoll == 1 && Time.time < g.nextGiantOut) return false;
        }
        if (g.SpawnSpot(role, out Vector3 pos, out Vector3 heading))
        {
            var ant = ants.SpawnForGroup(pos, g, offset, role, variant, giantRoll);
            if (giantRoll == 1) g.nextGiantOut = Time.time + settings.giantEntranceInterval;
            g.pendingGiant = -1;
            ants.Emerge(ant, pos, heading, g.spawnPath);
            return true;
        }
        if (g is Anthill) return false;
        ants.SpawnForGroup(g.position + offset, g, offset, role, variant);
        return true;
    }

    // A share of the soldiers are special, more of them as the ants evolve: hoppers (mutants),
    // exploding ants, leafcutters (thieves), burrowers. One roll against the shares in a row.
    AntVariant RollVariant(AntGroup g, AntRoleType role)
    {
        if (role != AntRoleType.Soldier || g.giants) return AntVariant.None;
        // A hill keeps its quota of shield ants (only hills, never raids / columns / hunters).
        if (g is Anthill home && !home.abomination)
        {
            int quota = ShieldQuota(home);
            if (quota > 0 && MaterializedShields(home) < quota) return AntVariant.Shield;
        }
        if (g is Raid shielded && shielded.shields > 0 && MaterializedShields(shielded) < shielded.shields) return AntVariant.Shield;
        float r = Range(0f, 1f);
        float acc = HopperShare(g.tier);
        if (r < acc) return AntVariant.Hopper;
        if (g.hunter) return AntVariant.None;
        acc += settings.ExploderShare(g.tier);
        if (r < acc) return AntVariant.Exploder;
        acc += settings.LeafcutterShare(g.tier);
        if (r < acc) return AntVariant.Leafcutter;
        acc += settings.BurrowerShare(g.tier);
        if (r < acc) return AntVariant.Burrower;
        acc += settings.SpitterShare(g.tier);
        if (r < acc) return AntVariant.Spitter;
        // A plain soldier is mostly the light one (LIGHT_SOLDIER.md).
        return Range(0f, 1f) < settings.lightSoldierShare ? AntVariant.Light : AntVariant.None;
    }

    float HopperShare(int tier)
    {
        var share = settings.hopperShare;
        return share == null || share.Length == 0 ? 0f : share[Mathf.Clamp(tier, 0, share.Length - 1)];
    }

    void SpawnQueen(AntGroup g)
    {
        // An anthill queen walks out of an entrance; the others are seated / walk with their group.
        if (g.SpawnSpot(AntRoleType.Queen, out Vector3 spot, out Vector3 exit))
        {
            var emerged = ants.SpawnForGroup(spot, g, Vector3.zero, AntRoleType.Queen);
            ants.Emerge(emerged, spot, exit, g.spawnPath);
            g.queenAnt = emerged;
            SyncQueenAnt(g);
            return;
        }
        if (!g.QueenPose(out Vector3 pos, out Vector3 heading)) pos = g.position;
        var queen = ants.SpawnForGroup(pos, g, Vector3.zero, AntRoleType.Queen);
        queen.heading = heading;
        g.queenAnt = queen;
        SyncQueenAnt(g);
    }

    Vector3 SpawnOffset(AntGroup g)
    {
        if (g.IsTraveling) return RandomOffset(settings.formationRadius);
        float inner = g.radius + 3f;
        float outer = g.radius + settings.guardRadius;
        float angle = Range(0f, Mathf.PI * 2f);
        float r = Range(inner, outer);
        return new Vector3(Mathf.Cos(angle) * r, 0f, Mathf.Sin(angle) * r);
    }

    // The group's ant of this role farthest from every player truck (despawned first).
    static AntManager.Ant FarthestAnt(AntGroup g, AntRoleType role)
    {
        AntManager.Ant best = null;
        float bestDist = -1f;
        for (int i = 0; i < g.ants.Count; i++)
        {
            if (g.ants[i].Role != role) continue;
            float d = AntManager.DistanceToPlayers(g.ants[i].position);
            if (d > bestDist)
            {
                bestDist = d;
                best = g.ants[i];
            }
        }
        return best;
    }

    // ---------- Helpers ----------

    void RemoveGroup(AntGroup g)
    {
        for (int i = g.ants.Count - 1; i >= 0; i--) ants.Despawn(g.ants[i]);
        if (g.queenAnt != null) ants.Despawn(g.queenAnt);
        g.removed = true;
        groups.Remove(g);
        if (g is Anthill h)
        {
            WorldActions.Unregister(h.id);
            anthills.Remove(h);
            if (h.view != null) Destroy(h.view.gameObject);
        }
        else if (g is Raid r)
        {
            raids.Remove(r);
        }
        else if (g is Forager fg)
        {
            foragers.Remove(fg);
        }
        else if (g is Expedition e)
        {
            expeditions.Remove(e);
            if (e.view != null) Destroy(e.view.gameObject);
        }
    }

    static float FlatDistance(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x, dz = a.z - b.z;
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    // ---------- Gizmos ----------

    void OnDrawGizmos()
    {
#if UNITY_EDITOR
        if (settings == null) return;
        var up = Vector3.up;
        UnityEditor.Handles.color = new Color(1f, 0.2f, 0.2f, 0.9f);
        UnityEditor.Handles.DrawWireDisc(settings.baseCenter, up, settings.baseExclusionRadius, 3f);
        foreach (var truck in TruckEntity.All)
        {
            if (truck.PlayerId == 0) continue;
            UnityEditor.Handles.color = new Color(0.3f, 0.8f, 1f, 0.9f);
            UnityEditor.Handles.DrawWireDisc(truck.transform.position, up, settings.materializeRadius, 2f);
            UnityEditor.Handles.DrawWireDisc(truck.transform.position, up, settings.materializeRadius + settings.dematerializeHysteresis);
        }
        UnityEditor.Handles.color = new Color(1f, 0.5f, 0.1f);
        UnityEditor.Handles.color = new Color(0.8f, 0.3f, 1f);
        foreach (var e in expeditions) UnityEditor.Handles.DrawLine(e.position, e.target);
        UnityEditor.Handles.color = new Color(1f, 0.5f, 0.1f);
        foreach (var r in raids) UnityEditor.Handles.DrawLine(r.position, r.state == RaidState.Siege ? SiegePoint(r) : r.waypoint);
        UnityEditor.Handles.color = new Color(0.4f, 1f, 0.4f);
        foreach (var f in foragers) UnityEditor.Handles.DrawLine(f.position, f.state == ForagerState.Return ? FindAnthill(f.sourceId)?.position ?? f.target : f.target);
        foreach (var h in anthills)
        {
            UnityEditor.Handles.color = Color.green;
            UnityEditor.Handles.DrawWireDisc(h.position, up, h.radius + settings.guardRadius);
            UnityEditor.Handles.color = Color.yellow;
            UnityEditor.Handles.DrawWireDisc(h.position, up, settings.aggroRadius * settings.combatSightMul);
        }
#endif
    }
}
