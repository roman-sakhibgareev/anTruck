using System;
using System.Collections.Generic;
using UnityEngine;

// Simulation side of the ant world. Anthills (and later the groups they send out) are plain
// data (AntGroup) simulated across the whole map every simTickInterval, without ant
// GameObjects. Every frame the materializer compares each group with the positions of all
// players' trucks and asks AntManager to spawn/despawn real ants so that groups near any
// player are represented by pooled ants (closest groups first, up to maxMaterializedAnts).
//
// An anthill has no health of its own: its queen has. She sits on (or next to) the hill and
// produces ants: first the guard (soldiers, up to the level's limit), then raiders (workers
// and soldiers by the level's workerShare). Hills grow a level every levelUpInterval — a
// bigger model, faster production, more guards, a tougher queen. Queen below
// damagedThreshold → Damaged model; queen killed → Ruins: production stops, the remaining ants
// attack everything (they become an enraged raid), the ruins disappear after ruinsLifetime.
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
// through, soldiers bite the towers and workers the HQ. The walls, towers and HQ take the
// damage for real (BaseDefense), so a player arriving later finds the base as it is and the
// raid materializes with its current numbers where it stands (inside, if it got through).
//
// Expeditions: an anthill of expeditionMinLevel+ raises a young queen every expeditionCooldown
// and sends her with an escort (escortSoldiers + escortWorkers) to a spot closer to the base
// (expeditionAdvance, ± expeditionDeviation, never nearer than expeditionMinBaseDistance, and
// with room to the other hills). The front of anthills creeps towards the base.
// Groups have stable entity ids; randomness comes from a System.Random seeded with the world seed.
public class AnthillSystem : MonoBehaviour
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
    readonly List<AntGroup> candidates = new List<AntGroup>();

    Vector2 mapMin, mapMax;
    float simTimer;
    Transform viewRoot;
    System.Random rng = new System.Random(1);

    // (group whose queen died, id of the entity that killed her)
    public event Action<AntGroup, int> QueenKilled;

    public IReadOnlyList<AntGroup> Groups => groups;
    public IReadOnlyList<Anthill> Anthills => anthills;
    public IReadOnlyList<Raid> Raids => raids;
    public IReadOnlyList<Expedition> Expeditions => expeditions;
    public float YoungQueenSpeed => ants.Role(AntRoleType.Queen).WalkSpeed;
    // Debug switch: the grace period is over right away.
    public bool GraceSkipped { get; set; }
    public float GraceLeft => GraceSkipped ? 0f : Mathf.Max(0f, settings.gracePeriod - GameTime);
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

        UpdateAggro();
        MoveGroups(dt);

        simTimer += dt;
        while (simTimer >= settings.simTickInterval)
        {
            simTimer -= settings.simTickInterval;
            SimTick(settings.simTickInterval);
        }

        Materialize();
    }

    // ---------- Map start ----------

    // New game: initial anthills from the seed. The world is empty until this (or RestoreState).
    public void Initialize(int seed)
    {
        Seed = seed;
        rng = new System.Random(seed ^ 0x51ED27);
        Clear();
        GenerateInitialAnthills(seed);
    }

    // Removes every group (starting a new world in the same scene).
    void Clear()
    {
        for (int i = groups.Count - 1; i >= 0; i--) RemoveGroup(groups[i]);
        AnthillsBuilt = AnthillsDestroyed = ExpansionsCancelled = RaidsLaunched = 0;
        GraceSkipped = false;
        simTimer = 0f;
    }

    float Range(float min, float max) => min + (float)rng.NextDouble() * (max - min);

    Vector3 RandomOffset(float radius)
    {
        float a = (float)rng.NextDouble() * Mathf.PI * 2f;
        float r = Mathf.Sqrt((float)rng.NextDouble()) * radius;
        return new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
    }

    // Best-candidate sampling with a seeded RNG: each new anthill is the valid candidate farthest
    // from the anthills placed so far, which spreads them evenly and reproducibly.
    void GenerateInitialAnthills(int seed)
    {
        var rng = new System.Random(seed);
        for (int i = 0; i < settings.initialAnthills; i++)
        {
            Vector3 best = default;
            float bestScore = -1f;
            for (int k = 0; k < 60; k++)
            {
                var pos = new Vector3(
                    Mathf.Lerp(mapMin.x, mapMax.x, (float)rng.NextDouble()), 0f,
                    Mathf.Lerp(mapMin.y, mapMax.y, (float)rng.NextDouble()));
                if (FlatDistance(pos, settings.baseCenter) < settings.baseExclusionRadius) continue;
                if (!IsValidAnthillSpot(pos, 0f)) continue;
                float score = NearestAnthillDistance(pos);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = pos;
                }
            }
            if (bestScore < 0f) break;
            if (bestScore < settings.initialAnthillSpacing && anthills.Count > 0)
                Debug.LogWarning($"Initial anthill {i + 1} is only {bestScore:0} m from another anthill.");
            var h = CreateAnthill(best, 1);
            h.counts[(int)AntRoleType.Soldier] = h.guardSoldiers = settings.GetLevel(1).guardLimit;
        }
    }

    float NearestAnthillDistance(Vector3 pos)
    {
        float best = float.MaxValue;
        for (int i = 0; i < anthills.Count; i++) best = Mathf.Min(best, FlatDistance(pos, anthills[i].position));
        return best;
    }

    // ---------- Aggro ----------

    // A group attacks the nearest truck that comes within aggroRadius of its anchor and gives
    // up once its target is dead, safe in the base or beyond leashRadius (then it may pick
    // another truck in range). Ruins attack anything within the materialization range.
    void UpdateAggro()
    {
        for (int i = 0; i < groups.Count; i++)
        {
            AntGroup g = groups[i];
            float aggro = g.Enraged ? settings.materializeRadius : settings.aggroRadius;
            float leash = g.Enraged ? settings.materializeRadius + settings.dematerializeHysteresis
                : g.Kind == GroupKind.Raid ? settings.raidLeashRadius : settings.leashRadius;
            if (g.aggro)
            {
                var target = TruckEntity.Find(g.targetTruckId);
                if (target != null && !target.IgnoredByAnts && FlatDistance(target.transform.position, g.position) <= leash)
                    continue;
                g.aggro = false;
                g.targetTruckId = 0;
            }
            var nearest = TruckEntity.Nearest(g.position, t => !t.IgnoredByAnts, out float d);
            if (nearest != null && d < aggro)
            {
                g.aggro = true;
                g.targetTruckId = nearest.Id;
            }
        }
    }

    // ---------- Simulation tick ----------

    void SimTick(float t)
    {
        UpdateRaids();
        SimulateSieges(t);
        UpdateExpeditions(t);
        for (int i = anthills.Count - 1; i >= 0; i--)
        {
            Anthill h = anthills[i];
            if (h.IsRuins)
            {
                h.ruinsTimer -= t;
                if (h.ruinsTimer <= 0f)
                {
                    // Whoever is still around keeps fighting on its own; the rest is gone.
                    for (int k = h.ants.Count - 1; k >= 0; k--) ants.MakeFeral(h.ants[k]);
                    RemoveGroup(h);
                }
                continue;
            }
            Produce(h, t);
            if (!TryExpedition(h, t)) TryLaunchRaid(h);
            if (h.level < settings.MaxLevel)
            {
                h.levelTimer += t;
                if (h.levelTimer >= settings.levelUpInterval)
                {
                    h.levelTimer = 0f;
                    SetAnthillLevel(h, h.level + 1);
                }
            }
        }
    }

    // ---------- Expeditions ----------

    // Level 2+ anthills raise a young queen every expeditionCooldown; she leaves once the escort
    // has gathered (raids keep going meanwhile). Returns false (raids may launch) except on the
    // tick she leaves.
    bool TryExpedition(Anthill h, float t)
    {
        if (h.level < settings.expeditionMinLevel) return false;
        h.expeditionTimer -= t;
        if (h.expeditionTimer > 0f) return false;
        if (anthills.Count + expeditions.Count >= settings.maxAnthills)
        {
            h.expeditionTimer = settings.expeditionCooldown;
            return false;
        }
        if (h.Soldiers - h.guardSoldiers < settings.escortSoldiers || h.Workers < settings.escortWorkers) return false;
        h.expeditionTimer = settings.expeditionCooldown;
        if (!FindExpeditionSpot(h.position, out Vector3 spot)) return false;

        var e = CreateExpedition(h.position + RandomOffset(h.radius + 6f), spot, h.id, settings.escortSoldiers, settings.escortWorkers,
            settings.GetLevel(1).queenHealth);
        h.counts[(int)AntRoleType.Soldier] -= settings.escortSoldiers;
        h.counts[(int)AntRoleType.Worker] -= settings.escortWorkers;
        MoveExcess(h, e);
        return true;
    }

    Expedition CreateExpedition(Vector3 pos, Vector3 target, int parentId, int soldiers, int workers, float queenHealth, int id = 0)
    {
        pos.y = ants.GroundHeight(pos);
        target.y = ants.GroundHeight(target);
        var e = new Expedition
        {
            position = pos,
            target = target,
            parentId = parentId,
            hasQueen = true,
            queenMaxHealth = settings.GetLevel(1).queenHealth,
            queenHealth = queenHealth,
            queenYaw = Range(0f, 360f),
            radius = settings.GetLevel(1).diameter * 0.5f,
        };
        e.counts[(int)AntRoleType.Soldier] = soldiers;
        e.counts[(int)AntRoleType.Worker] = workers;
        expeditions.Add(e);
        AddGroup(e, id);
        return e;
    }

    // Closer to the base than the parent (by expeditionAdvance, turned by up to
    // ±expeditionDeviation), not closer than expeditionMinBaseDistance, room to other hills.
    bool FindExpeditionSpot(Vector3 origin, out Vector3 spot)
    {
        Vector3 fromBase = origin - BaseCenter;
        fromBase.y = 0f;
        float dist = fromBase.magnitude;
        for (int i = 0; i < 20; i++)
        {
            float newDist = Mathf.Max(settings.expeditionMinBaseDistance, dist - Range(settings.expeditionAdvance.x, settings.expeditionAdvance.y));
            // The parent is already at the front: nowhere closer to go.
            if (newDist > dist - settings.expeditionAdvance.x * 0.5f) break;
            Vector3 dir = Quaternion.Euler(0f, Range(-settings.expeditionDeviation, settings.expeditionDeviation), 0f) * fromBase.normalized;
            spot = BaseCenter + dir * newDist;
            if (IsValidAnthillSpot(spot, 0f)) return true;
        }
        spot = default;
        return false;
    }

    void StartBuilding(Expedition e)
    {
        e.state = ExpeditionState.Build;
        e.position = e.target;
        e.progress = 0f;
        e.view = AnthillView.Create(viewRoot, e.target, Range(0f, 360f));
        e.view.SetLevel(settings.GetLevel(1));
        e.view.SetRise(0f);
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
                e.progress += workers * settings.buildRatePerWorker * t;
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
        int n = Mathf.Min(settings.escortWorkers, parent.Workers);
        var r = CreateRaid(parent.position + RandomOffset(parent.radius + 6f), 0, n, parent.id);
        r.destination = e;
        parent.counts[(int)AntRoleType.Worker] -= n;
        MoveExcess(parent, r);
        return true;
    }

    // Built: an L1 anthill with this queen; the soldiers are its guard, workers its raiders.
    void CompleteExpedition(Expedition e)
    {
        var h = CreateAnthill(e.target, 1, 0, e.queenHealth);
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
        }
        e.hasQueen = false;
        RemoveGroup(e);
        AnthillsBuilt++;
    }

    // Queen killed: the expedition is off, the escort goes on as a raid.
    void CancelExpedition(Expedition e, int sourceId)
    {
        ExpansionsCancelled++;
        if (e.view != null) StructureViews.Burst(e.target, e.radius * 0.6f, e.view.RuinsMaterial(), 12);
        EscortToRaid(e, sourceId);
    }

    // No builders for too long: the young queen is gone, the escort roams on as a raid.
    void DisbandExpedition(Expedition e)
    {
        ExpansionsCancelled++;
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

    // Debug: an expedition from the nearest anthill (or from 'pos') towards the base.
    public Expedition DebugSpawnExpedition(Vector3 pos)
    {
        pos.y = ants.GroundHeight(pos);
        if (!FindExpeditionSpot(pos, out Vector3 spot))
        {
            Vector3 toBase = BaseCenter - pos;
            toBase.y = 0f;
            spot = pos + toBase.normalized * Mathf.Min(120f, toBase.magnitude * 0.5f);
        }
        return CreateExpedition(pos, spot, 0, settings.escortSoldiers, settings.escortWorkers, settings.GetLevel(1).queenHealth);
    }

    // ---------- Raids ----------

    void TryLaunchRaid(Anthill h)
    {
        var level = settings.GetLevel(h.level);
        if (h.Soldiers - h.guardSoldiers < level.raidSoldiers || h.Workers < level.raidWorkers) return;
        var r = CreateRaid(h.position + RandomOffset(h.radius + 10f), level.raidSoldiers, level.raidWorkers, h.id);
        h.counts[(int)AntRoleType.Soldier] -= level.raidSoldiers;
        h.counts[(int)AntRoleType.Worker] -= level.raidWorkers;
        MoveExcess(h, r);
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
        r.waypoint = NextWaypoint(pos);
        return r;
    }

    public Vector3 BaseCenter => baseController != null ? baseController.transform.position : settings.baseCenter;

    // Next roaming leg: random direction pulled towards the base by raidBaseBias; during the
    // grace period the raid stays graceKeepOut away from the base.
    Vector3 NextWaypoint(Vector3 from)
    {
        Vector3 toBase = BaseCenter - from;
        toBase.y = 0f;
        float a = Range(0f, Mathf.PI * 2f);
        Vector3 random = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
        Vector3 dir = (random * (1f - settings.raidBaseBias) + toBase.normalized * settings.raidBaseBias).normalized;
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
        float half = baseController != null ? Mathf.Max(baseController.innerHalfSize.x, baseController.innerHalfSize.y) : 20f;
        Vector3 p = BaseCenter + fromBase.normalized * (half + 16f);
        p.y = ants.GroundHeight(p);
        return p;
    }

    void MoveGroups(float dt)
    {
        for (int i = raids.Count - 1; i >= 0; i--) MoveRaid(raids[i], dt);
        for (int i = expeditions.Count - 1; i >= 0; i--)
        {
            var e = expeditions[i];
            // Stands its ground while the escort fights.
            if (e.state == ExpeditionState.Travel && !e.aggro && MoveTowards(e, e.target, e.TravelSpeed * dt)) StartBuilding(e);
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
                if (MoveTowards(r, r.destination.position, r.TravelSpeed * dt)) JoinGroup(r, r.destination);
                return;
            }
        }
        if (r.aggro && r.state == RaidState.Roam) r.state = RaidState.Chase;
        else if (!r.aggro && r.state == RaidState.Chase)
        {
            r.state = RaidState.Roam;
            r.waypoint = NextWaypoint(r.position);
        }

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
                if (MoveTowards(r, r.waypoint, r.TravelSpeed * dt)) r.waypoint = NextWaypoint(r.position);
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
        Vector3 to = target - g.position;
        to.y = 0f;
        float dist = to.magnitude;
        bool arrived = dist <= step;
        g.position = arrived ? new Vector3(target.x, g.position.y, target.z) : g.position + to / Mathf.Max(dist, 1e-4f) * step;
        g.position.y = ants.GroundHeight(g.position);
        return arrived;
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
        float range = towers.Stats.Range + settings.formationRadius;
        foreach (var tw in towers.Towers)
            if (!tw.structure.destroyed && (r.insideBase || FlatDistance(tw.structure.center, r.position) <= range))
                dps += towers.DamagePerSecond;
        r.siegeDamage += dps * t;
        while (r.Population > 0)
        {
            var role = r.Workers > 0 ? AntRoleType.Worker : AntRoleType.Soldier;
            float hp = ants.Role(role).health;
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
        var soldier = ants.Role(AntRoleType.Soldier);
        float workerDps = r.Workers * worker.damageToStructures / worker.biteInterval;
        float soldierDps = r.Soldiers * soldier.damageToStructures / soldier.biteInterval;
        if (!r.insideBase)
        {
            var wall = bd.Structures.Count > r.siegeTarget && r.siegeTarget >= 0 ? bd.Structures[r.siegeTarget] : null;
            if (wall == null || wall.destroyed || !wall.IsWall)
            {
                // Through: a breach wide enough for the workers is enough to get in.
                if (wall != null && wall.destroyed && wall.IsWall && bd.BestBreach(r.position, worker.HitRadius + ants.wallBodyMargin) != null)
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
        // Inside: soldiers on the towers (then the HQ), workers on the HQ.
        var target = bd.Nearest(r.position, false, true, false);
        if (target != null) bd.Damage(target, soldierDps * t, 0);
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
            // Storm the base: near enough, big enough, grace period over.
            if (r.destination == null && r.state != RaidState.Siege && !GraceActive && r.Population >= settings.siegeMinSize
                && FlatDistance(r.position, BaseCenter) < settings.siegeRadius)
                r.state = RaidState.Siege;
        }
        // Raids that meet join up (the smaller one into the bigger one): roaming with roaming,
        // storming with storming.
        for (int i = raids.Count - 1; i >= 0; i--)
        {
            if (i >= raids.Count) continue;
            Raid a = raids[i];
            if (a.state == RaidState.Chase || a.destination != null) continue;
            for (int j = i - 1; j >= 0; j--)
            {
                Raid b = raids[j];
                if (b.state != a.state || b.destination != null || FlatDistance(a.position, b.position) > settings.raidMergeRadius) continue;
                Raid big = a.Population >= b.Population ? a : b, small = big == a ? b : a;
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

    // The queen lays one ant every productionInterval: the guard first, then raiders.
    void Produce(Anthill h, float t)
    {
        var level = settings.GetLevel(h.level);
        h.productionTimer += t;
        while (h.productionTimer >= level.productionInterval)
        {
            if (h.guardSoldiers < level.guardLimit)
            {
                h.counts[(int)AntRoleType.Soldier]++;
                h.guardSoldiers++;
            }
            else if (h.Raiders < level.raiderCap)
            {
                h.workerAccumulator += level.workerShare;
                if (h.workerAccumulator >= 1f)
                {
                    h.workerAccumulator -= 1f;
                    h.counts[(int)AntRoleType.Worker]++;
                }
                else
                {
                    h.counts[(int)AntRoleType.Soldier]++;
                }
            }
            else
            {
                h.productionTimer = 0f;
                break;
            }
            h.productionTimer -= level.productionInterval;
        }
    }

    // ---------- Anthills ----------

    Anthill CreateAnthill(Vector3 pos, int level, int id = 0, float queenHealth = -1f)
    {
        pos.y = ants.GroundHeight(pos);
        var h = new Anthill
        {
            position = pos,
            hasQueen = true,
            queenYaw = Range(0f, 360f),
            expeditionTimer = settings.expeditionCooldown * Range(0.7f, 1.3f),
        };
        h.view = AnthillView.Create(viewRoot, pos, Range(0f, 360f));
        anthills.Add(h);
        AddGroup(h, id);
        SetAnthillLevel(h, level);
        if (queenHealth > 0f) h.queenHealth = Mathf.Min(queenHealth, h.queenMaxHealth);
        UpdateAnthillState(h);
        return h;
    }

    // Registers a new group with a stable id (new or restored).
    void AddGroup(AntGroup g, int id = 0)
    {
        g.system = this;
        g.id = id != 0 ? id : EntityIds.Next();
        EntityIds.Reserve(g.id);
        groups.Add(g);
    }

    void SetAnthillLevel(Anthill h, int level)
    {
        var stats = settings.GetLevel(level);
        float oldMax = h.queenMaxHealth;
        h.level = level;
        h.queenMaxHealth = stats.queenHealth;
        // A level-up adds the extra queen health on top of what she has.
        h.queenHealth = oldMax > 0f ? h.queenHealth + (h.queenMaxHealth - oldMax) : h.queenMaxHealth;
        if (h.queenAnt != null) SyncQueenAnt(h);
        h.radius = stats.diameter * 0.5f;
        h.view.SetLevel(stats);
        UpdateAnthillState(h);
    }

    void UpdateAnthillState(Anthill h)
    {
        if (!h.hasQueen) h.state = AnthillState.Ruins;
        else h.state = h.queenHealth < h.queenMaxHealth * settings.damagedThreshold ? AnthillState.Damaged : AnthillState.Intact;
        h.view.SetState(h.state);
    }

    // ---------- Queens (called by AntManager) ----------

    public void OnQueenDamaged(AntGroup g, float health)
    {
        g.queenHealth = health;
        if (g is Anthill h) UpdateAnthillState(h);
    }

    public void OnQueenKilled(AntGroup g, int sourceId)
    {
        g.hasQueen = false;
        g.queenHealth = 0f;
        g.queenAnt = null;
        if (g is Anthill h)
        {
            h.ruinsTimer = settings.ruinsLifetime;
            UpdateAnthillState(h);
            AnthillsDestroyed++;
            StructureViews.Burst(h.position, h.radius, h.view.RuinsMaterial(), 25);
            // The rest leave the ruins as an enraged raid, on whoever did it.
            if (h.Population > 0)
            {
                var r = CreateRaid(h.position, h.Soldiers, h.Workers, h.id);
                r.enraged = true;
                h.counts[0] = h.counts[1] = 0;
                h.guardSoldiers = 0;
                MoveExcess(h, r);
                var killer = TruckEntity.Find(sourceId);
                if (killer != null && !killer.IgnoredByAnts)
                {
                    r.aggro = true;
                    r.targetTruckId = killer.Id;
                    r.state = RaidState.Chase;
                }
            }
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
                id = r.id, position = r.position, waypoint = r.waypoint, state = (int)r.state,
                workers = r.Workers, soldiers = r.Soldiers, sourceId = r.sourceId, enraged = r.enraged,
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
            });
        }
        foreach (var h in anthills)
        {
            save.anthills.Add(new AnthillSave
            {
                id = h.id, position = h.position, level = h.level,
                workers = h.Workers, soldiers = h.Soldiers, guardSoldiers = h.guardSoldiers,
                hasQueen = h.hasQueen, queenHealth = h.queenHealth, queenYaw = h.queenYaw,
                ruinsTimer = h.ruinsTimer, productionTimer = h.productionTimer, levelTimer = h.levelTimer,
                workerAccumulator = h.workerAccumulator, expeditionTimer = h.expeditionTimer,
            });
        }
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

        foreach (var hs in save.anthills)
        {
            Anthill h = CreateAnthill(hs.position, hs.level, hs.id, hs.queenHealth);
            h.counts[(int)AntRoleType.Worker] = hs.workers;
            h.counts[(int)AntRoleType.Soldier] = hs.soldiers;
            h.guardSoldiers = Mathf.Min(hs.guardSoldiers, hs.soldiers);
            h.queenYaw = hs.queenYaw;
            h.productionTimer = hs.productionTimer;
            h.levelTimer = hs.levelTimer;
            h.workerAccumulator = hs.workerAccumulator;
            h.expeditionTimer = hs.expeditionTimer;
            if (!hs.hasQueen)
            {
                h.hasQueen = false;
                h.queenHealth = 0f;
                h.ruinsTimer = hs.ruinsTimer;
            }
            UpdateAnthillState(h);
        }

        foreach (var es in save.expeditions)
        {
            var e = CreateExpedition(es.position, es.target, es.parentId, es.soldiers, es.workers, es.queenHealth, es.id);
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
            r.insideBase = rs.insideBase;
            r.siegeTarget = rs.siegeTarget;
            if (rs.destinationId != 0) r.destination = expeditions.Find(x => x.id == rs.destinationId);
        }
        GraceSkipped = save.graceSkipped;
        RaidsLaunched = save.raidsLaunched;
        AnthillsBuilt = save.anthillsBuilt;
        AnthillsDestroyed = save.anthillsDestroyed;
        ExpansionsCancelled = save.expansionsCancelled;
        simTimer = save.simTimer;
    }

    // ---------- Debug helpers ----------

    // Places an anthill ignoring all placement rules (base exclusion, spacing, limit).
    public Anthill DebugSpawnAnthill(Vector3 pos, int level, bool full)
    {
        var h = CreateAnthill(pos, Mathf.Clamp(level, 1, settings.MaxLevel));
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
        var level = settings.GetLevel(h.level);
        int raiders = level.raiderCap;
        int workers = Mathf.RoundToInt(raiders * level.workerShare);
        h.guardSoldiers = level.guardLimit;
        h.counts[(int)AntRoleType.Soldier] = level.guardLimit + raiders - workers;
        h.counts[(int)AntRoleType.Worker] = workers;
    }

    public bool IsValidAnthillSpot(Vector3 pos, float extraSpacing)
    {
        if (pos.x < mapMin.x || pos.x > mapMax.x || pos.z < mapMin.y || pos.z > mapMax.y) return false;
        // Room for both hills at their biggest, plus the spacing.
        float spacing = settings.MaxDiameter + settings.anthillMinSpacing + extraSpacing;
        for (int i = 0; i < anthills.Count; i++)
            if (FlatDistance(pos, anthills[i].position) < spacing) return false;
        for (int i = 0; i < expeditions.Count; i++)
            if (FlatDistance(pos, expeditions[i].target) < spacing) return false;

        Vector3 local = pos - terrain.transform.position;
        Vector3 size = terrain.terrainData.size;
        return terrain.terrainData.GetSteepness(local.x / size.x, local.z / size.z) <= settings.maxAnthillSlope;
    }

    // ---------- Materialization ----------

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
            bool shown = g.Materialized > 0 || g.queenAnt != null;
            float radius = shown ? exit : enter;
            if ((g.Population > 0 || g.hasQueen) && g.playerDistance < radius) candidates.Add(g);
        }

        // Closest groups get their ants first (a queen before her ants); the global cap cuts
        // off the far ones.
        candidates.Sort((a, b) => a.playerDistance.CompareTo(b.playerDistance));
        int budget = settings.maxMaterializedAnts - ants.FeralCount;
        var wantQueen = new HashSet<AntGroup>();
        for (int i = 0; i < candidates.Count; i++)
        {
            AntGroup g = candidates[i];
            if (g.hasQueen && budget > 0)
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
        if (g.SpawnSpot(role, out Vector3 pos, out Vector3 heading))
        {
            var ant = ants.SpawnForGroup(pos, g, offset, role);
            ants.Emerge(ant, pos, heading);
            return true;
        }
        if (g is Anthill) return false;
        ants.SpawnForGroup(g.position + offset, g, offset, role);
        return true;
    }

    void SpawnQueen(AntGroup g)
    {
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
            anthills.Remove(h);
            if (h.view != null) Destroy(h.view.gameObject);
        }
        else if (g is Raid r)
        {
            raids.Remove(r);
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
        foreach (var h in anthills)
        {
            UnityEditor.Handles.color = Color.green;
            UnityEditor.Handles.DrawWireDisc(h.position, up, h.radius + settings.guardRadius);
            UnityEditor.Handles.color = Color.yellow;
            UnityEditor.Handles.DrawWireDisc(h.position, up, settings.aggroRadius);
        }
#endif
    }
}
