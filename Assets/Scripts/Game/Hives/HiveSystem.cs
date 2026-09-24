using System;
using System.Collections.Generic;
using UnityEngine;

// Simulation side of the bug world. Hives, expansion squads and roaming packs are plain data
// (BugGroup) simulated across the whole map every simTickInterval, without bug GameObjects.
// Every frame the materializer compares each group with the positions of all players' trucks
// and asks BugManager to spawn/despawn real bugs so that groups near any player are
// represented by pooled bug objects (closest groups first, up to maxMaterializedBugs).
// Groups and structures have stable entity ids; randomness comes from a System.Random seeded
// with the world seed.
public class HiveSystem : MonoBehaviour
{
    public static HiveSystem Instance { get; private set; }

    public HiveSettings settings;
    public BugManager bugs;
    public Terrain terrain;

    [Header("Materials")]
    [Tooltip("One per hive level.")]
    public Material[] hiveMaterials;
    public Material siteMaterial;
    public Material siteProgressMaterial;
    public Material healthBarBackground;
    public Material healthBarFill;

    readonly List<BugGroup> groups = new List<BugGroup>();
    readonly List<Hive> hives = new List<Hive>();
    readonly List<Squad> squads = new List<Squad>();
    readonly List<Pack> packs = new List<Pack>();
    readonly List<BugGroup> candidates = new List<BugGroup>();

    Vector2 mapMin, mapMax;
    float simTimer;
    Transform viewRoot;
    System.Random rng = new System.Random(1);

    // (destroyed structure, xp reward, id of the entity that destroyed it)
    public event Action<BugGroup, int, int> StructureDestroyed;

    public IReadOnlyList<Hive> Hives => hives;
    public IReadOnlyList<Squad> Squads => squads;
    public IReadOnlyList<Pack> Packs => packs;
    public bool Active => settings != null && settings.spawnMode == SpawnMode.Hives;
    public int HivesDestroyed { get; private set; }
    public int HivesBuilt { get; private set; }
    public int ExpansionsCancelled { get; private set; }
    public int Seed { get; private set; }

    public int TotalPopulation
    {
        get
        {
            int sum = 0;
            for (int i = 0; i < groups.Count; i++) sum += groups[i].population;
            return sum;
        }
    }

    void Awake()
    {
        Instance = this;
        viewRoot = new GameObject("HiveViews").transform;
        Vector3 p = terrain.transform.position;
        Vector3 s = terrain.terrainData.size;
        const float margin = 30f;
        mapMin = new Vector2(p.x + margin, p.z + margin);
        mapMax = new Vector2(p.x + s.x - margin, p.z + s.z - margin);
    }

    void Start()
    {
        if (!Active) enabled = false;
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        MoveGroups(dt);
        UpdateAggro();

        simTimer += dt;
        while (simTimer >= settings.simTickInterval)
        {
            simTimer -= settings.simTickInterval;
            SimTick(settings.simTickInterval);
        }

        Materialize();
    }

    // ---------- Map start ----------

    // New game: initial hives from the seed. The world is empty until this (or RestoreState).
    public void Initialize(int seed)
    {
        Seed = seed;
        rng = new System.Random(seed ^ 0x51ED27);
        Clear();
        if (Active) GenerateInitialHives(seed);
    }

    // Removes every group (starting a new world in the same scene).
    void Clear()
    {
        for (int i = groups.Count - 1; i >= 0; i--) RemoveGroup(groups[i]);
        HivesBuilt = HivesDestroyed = ExpansionsCancelled = 0;
        simTimer = 0f;
    }

    float Range(float min, float max) => min + (float)rng.NextDouble() * (max - min);

    Vector3 RandomOffset(float radius)
    {
        float a = (float)rng.NextDouble() * Mathf.PI * 2f;
        float r = Mathf.Sqrt((float)rng.NextDouble()) * radius;
        return new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
    }

    // Best-candidate sampling with a seeded RNG: each new hive is the valid candidate farthest
    // from the hives placed so far, which spreads them evenly and reproducibly.
    void GenerateInitialHives(int seed)
    {
        var rng = new System.Random(seed);
        for (int i = 0; i < settings.initialHives; i++)
        {
            Vector3 best = default;
            float bestScore = -1f;
            for (int k = 0; k < 60; k++)
            {
                var pos = new Vector3(
                    Mathf.Lerp(mapMin.x, mapMax.x, (float)rng.NextDouble()), 0f,
                    Mathf.Lerp(mapMin.y, mapMax.y, (float)rng.NextDouble()));
                if (!IsValidHiveSpot(pos, settings.hiveMinSpacing)) continue;
                float score = NearestHiveDistance(pos);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = pos;
                }
            }
            if (bestScore < 0f) break;
            if (bestScore < settings.initialHiveSpacing && hives.Count > 0)
                Debug.LogWarning($"Initial hive {i + 1} is only {bestScore:0} m from another hive.");
            CreateHive(best, 1, settings.initialHivePopulation);
        }
    }

    float NearestHiveDistance(Vector3 pos)
    {
        float best = float.MaxValue;
        for (int i = 0; i < hives.Count; i++) best = Mathf.Min(best, FlatDistance(pos, hives[i].position));
        return best;
    }

    // ---------- Per-frame ----------

    void MoveGroups(float dt)
    {
        for (int i = squads.Count - 1; i >= 0; i--)
        {
            Squad s = squads[i];
            if (s.building || s.aggro) continue;
            if (MoveTowards(s, s.target, settings.squadSpeed * dt)) StartBuilding(s);
        }

        for (int i = packs.Count - 1; i >= 0; i--)
        {
            Pack p = packs[i];
            if (p.aggro) continue;
            if (p.destination == null || p.destination.removed)
            {
                p.destination = PickPackDestination(p.position, null);
                if (p.destination == null) continue;
            }
            if (FlatDistance(p.position, p.destination.position) < p.destination.radius + settings.guardRadius * 0.5f)
                MergePack(p);
            else
                MoveTowards(p, p.destination.position, settings.packSpeed * dt);
        }
    }

    // Returns true when the target is reached.
    bool MoveTowards(BugGroup g, Vector3 target, float step)
    {
        Vector3 to = target - g.position;
        to.y = 0f;
        float dist = to.magnitude;
        bool arrived = dist <= step;
        g.position = arrived ? target : g.position + to / dist * step;
        g.position.y = bugs.GroundHeight(g.position);
        return arrived;
    }

    // A group attacks the nearest truck that comes within aggroRadius of its anchor and gives
    // up once its target is dead, safe in the base or beyond leashRadius (then it may pick
    // another truck in range).
    void UpdateAggro()
    {
        for (int i = 0; i < groups.Count; i++)
        {
            BugGroup g = groups[i];
            if (g.aggro)
            {
                var target = TruckEntity.Find(g.targetTruckId);
                if (target != null && !target.IgnoredByBugs && FlatDistance(target.transform.position, g.position) <= settings.leashRadius)
                    continue;
                g.aggro = false;
                g.targetTruckId = 0;
            }
            var nearest = TruckEntity.Nearest(g.position, t => !t.IgnoredByBugs, out float d);
            if (nearest != null && d < settings.aggroRadius)
            {
                g.aggro = true;
                g.targetTruckId = nearest.Id;
            }
        }
    }

    // ---------- Simulation tick ----------

    void SimTick(float t)
    {
        for (int i = hives.Count - 1; i >= 0; i--)
        {
            Hive h = hives[i];
            var level = settings.GetLevel(h.level);

            if (h.population < level.populationCap)
            {
                h.productionTimer += t;
                while (h.productionTimer >= level.productionInterval && h.population < level.populationCap)
                {
                    h.productionTimer -= level.productionInterval;
                    h.population++;
                }
            }
            else
            {
                h.productionTimer = 0f;
            }

            if (h.level < settings.MaxLevel)
            {
                h.levelTimer += t;
                if (h.levelTimer >= settings.levelUpInterval)
                {
                    h.levelTimer = 0f;
                    SetHiveLevel(h, h.level + 1);
                }
            }

            h.expansionTimer -= t;
            if (h.expansionTimer <= 0f && h.population >= settings.expansionMinPopulation) TryExpand(h);

            h.packTimer -= t;
            if (h.packTimer <= 0f && h.level >= settings.packMinHiveLevel) TrySendPack(h);
        }

        for (int i = squads.Count - 1; i >= 0; i--)
        {
            Squad s = squads[i];
            if (s.population <= 0)
            {
                ExpansionsCancelled++;
                RemoveGroup(s);
                continue;
            }
            if (!s.building) continue;
            s.buildTimer -= t;
            s.view.SetProgress(1f - s.buildTimer / settings.buildTime);
            if (s.buildTimer <= 0f) CompleteSite(s);
        }

        for (int i = packs.Count - 1; i >= 0; i--)
            if (packs[i].population <= 0) RemoveGroup(packs[i]);
    }

    // ---------- Hives ----------

    Hive CreateHive(Vector3 pos, int level, int population, int id = 0)
    {
        pos.y = bugs.GroundHeight(pos);
        var h = new Hive
        {
            position = pos,
            population = population,
            expansionTimer = settings.expansionCooldown * Range(0.7f, 1.3f),
            packTimer = Range(settings.packCooldown.x, settings.packCooldown.y),
        };
        h.view = HiveView.Create(viewRoot, pos, healthBarBackground, healthBarFill);
        SetHiveLevel(h, level);
        hives.Add(h);
        AddGroup(h, id);
        return h;
    }

    // Registers a new group: stable id (new or restored) and, for structures, damageable by id.
    void AddGroup(BugGroup g, int id = 0)
    {
        g.system = this;
        g.id = id != 0 ? id : EntityIds.Next();
        EntityIds.Reserve(g.id);
        groups.Add(g);
        if (g.IsStructure) WorldActions.Register(g);
    }

    void SetHiveLevel(Hive h, int level)
    {
        var stats = settings.GetLevel(level);
        float oldMax = h.maxHealth;
        h.level = level;
        h.maxHealth = stats.health;
        h.health = oldMax > 0f ? h.health + (h.maxHealth - oldMax) : h.maxHealth;
        h.radius = stats.diameter * 0.5f;
        h.view.SetLevel(stats.diameter, hiveMaterials[Mathf.Clamp(level - 1, 0, hiveMaterials.Length - 1)]);
        h.view.SetHealth(h.health / h.maxHealth);
    }

    // ---------- Save / load ----------

    public HiveWorldSave CaptureState()
    {
        var save = new HiveWorldSave
        {
            hivesBuilt = HivesBuilt,
            hivesDestroyed = HivesDestroyed,
            expansionsCancelled = ExpansionsCancelled,
            simTimer = simTimer,
        };
        foreach (var h in hives)
        {
            save.hives.Add(new HiveSave
            {
                id = h.id, position = h.position, level = h.level, population = h.population, health = h.health,
                productionTimer = h.productionTimer, levelTimer = h.levelTimer,
                expansionTimer = h.expansionTimer, packTimer = h.packTimer,
            });
        }
        foreach (var s in squads)
        {
            save.squads.Add(new SquadSave
            {
                id = s.id,
                position = s.position, target = s.target, population = s.population,
                parentId = s.parent != null && !s.parent.removed ? s.parent.id : -1,
                building = s.building, buildTimer = s.buildTimer, health = s.health,
            });
        }
        foreach (var p in packs)
        {
            save.packs.Add(new PackSave
            {
                id = p.id,
                position = p.position, population = p.population,
                destinationId = p.destination != null && !p.destination.removed ? p.destination.id : -1,
            });
        }
        return save;
    }

    // Rebuilds the world from a save. Only abstract state is stored: bugs near the truck
    // are materialized again from the restored populations.
    public void RestoreState(HiveWorldSave save, int seed)
    {
        Seed = seed;
        if (!Active || save == null) return;
        // The generator's position isn't saved: continue with a fresh stream derived from the seed.
        rng = new System.Random(seed ^ 0x51ED27 ^ save.hives.Count * 7919);
        Clear();

        var byId = new Dictionary<int, Hive>();
        foreach (var hs in save.hives)
        {
            Hive h = CreateHive(hs.position, hs.level, hs.population, hs.id);
            h.health = Mathf.Clamp(hs.health, 1f, h.maxHealth);
            h.view.SetHealth(h.health / h.maxHealth);
            h.productionTimer = hs.productionTimer;
            h.levelTimer = hs.levelTimer;
            h.expansionTimer = hs.expansionTimer;
            h.packTimer = hs.packTimer;
            byId[h.id] = h;
        }
        foreach (var ss in save.squads)
        {
            var s = new Squad
            {
                position = ss.position,
                target = ss.target,
                population = ss.population,
                radius = settings.siteDiameter * 0.5f,
            };
            byId.TryGetValue(ss.parentId, out s.parent);
            squads.Add(s);
            AddGroup(s, ss.id);
            if (ss.building)
            {
                StartBuilding(s);
                s.buildTimer = ss.buildTimer;
                s.health = Mathf.Clamp(ss.health, 1f, s.maxHealth);
                s.view.SetProgress(1f - s.buildTimer / settings.buildTime);
                s.view.SetHealth(s.health / s.maxHealth);
            }
        }
        foreach (var ps in save.packs)
        {
            var p = new Pack { position = ps.position, population = ps.population };
            byId.TryGetValue(ps.destinationId, out p.destination);
            packs.Add(p);
            AddGroup(p, ps.id);
        }

        HivesBuilt = save.hivesBuilt;
        HivesDestroyed = save.hivesDestroyed;
        ExpansionsCancelled = save.expansionsCancelled;
        simTimer = save.simTimer;
    }

    // ---------- Debug helpers ----------

    // Places a hive ignoring all placement rules (base exclusion, spacing, hive limit).
    public Hive DebugSpawnHive(Vector3 pos, int level, int population)
    {
        return CreateHive(pos, Mathf.Clamp(level, 1, settings.MaxLevel), population);
    }

    public void DebugFillHives()
    {
        foreach (var h in hives) h.population = settings.GetLevel(h.level).populationCap;
    }

    public void DebugSetExpansionReady()
    {
        foreach (var h in hives) h.expansionTimer = 0f;
    }

    // ---------- Expansion ----------

    void TryExpand(Hive h)
    {
        h.expansionTimer = settings.expansionCooldown;
        if (hives.Count + squads.Count >= settings.maxHives) return;
        if (!FindExpansionSpot(h.position, out Vector3 spot)) return;

        var s = new Squad
        {
            parent = h,
            position = h.position,
            target = spot,
            population = settings.squadSize,
            radius = settings.siteDiameter * 0.5f,
        };
        h.population -= settings.squadSize;
        squads.Add(s);
        AddGroup(s);
        TransferBugs(h, s, settings.squadSize);
    }

    bool FindExpansionSpot(Vector3 origin, out Vector3 spot)
    {
        for (int i = 0; i < settings.siteSearchAttempts; i++)
        {
            float angle = Range(0f, Mathf.PI * 2f);
            float dist = Range(settings.expansionMinDistance, settings.expansionMaxDistance);
            spot = origin + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * dist;
            if (IsValidHiveSpot(spot, settings.hiveMinSpacing)) return true;
        }
        spot = default;
        return false;
    }

    public bool IsValidHiveSpot(Vector3 pos, float spacing)
    {
        if (pos.x < mapMin.x || pos.x > mapMax.x || pos.z < mapMin.y || pos.z > mapMax.y) return false;
        if (FlatDistance(pos, settings.baseCenter) < settings.baseExclusionRadius) return false;
        for (int i = 0; i < hives.Count; i++)
            if (FlatDistance(pos, hives[i].position) < spacing) return false;
        for (int i = 0; i < squads.Count; i++)
            if (FlatDistance(pos, squads[i].target) < spacing) return false;

        Vector3 local = pos - terrain.transform.position;
        Vector3 size = terrain.terrainData.size;
        return terrain.terrainData.GetSteepness(local.x / size.x, local.z / size.z) <= settings.maxHiveSlope;
    }

    void StartBuilding(Squad s)
    {
        s.building = true;
        s.buildTimer = settings.buildTime;
        s.maxHealth = settings.siteHealth;
        s.health = s.maxHealth;
        s.view = SiteView.Create(viewRoot, s.position, settings.siteDiameter, siteMaterial, siteProgressMaterial, healthBarBackground, healthBarFill);
        WorldActions.Register(s);   // a construction site can now be shot
        // Bugs now guard the site instead of walking in formation.
        for (int i = 0; i < s.bugs.Count; i++) s.bugs[i].offset = RandomOffset(s.radius + 6f);
    }

    void CompleteSite(Squad s)
    {
        Hive h = CreateHive(s.position, 1, s.population);
        TransferBugs(s, h, s.bugs.Count);
        RemoveGroup(s);
        HivesBuilt++;
    }

    // ---------- Roaming packs ----------

    void TrySendPack(Hive h)
    {
        h.packTimer = Range(settings.packCooldown.x, settings.packCooldown.y);
        int size = rng.Next(settings.packSizeMin, settings.packSizeMax + 1);
        if (h.population - size < settings.packHiveReserve) return;
        Hive destination = PickPackDestination(h.position, h);
        if (destination == null) return;

        var p = new Pack { position = h.position, destination = destination, population = size };
        h.population -= size;
        packs.Add(p);
        AddGroup(p);
        TransferBugs(h, p, size);
    }

    Hive PickPackDestination(Vector3 from, Hive exclude)
    {
        Hive pick = null;
        int seen = 0;
        for (int i = 0; i < hives.Count; i++)
        {
            Hive h = hives[i];
            if (h == exclude || FlatDistance(from, h.position) > settings.packMaxTravel) continue;
            // Reservoir sampling: uniform random pick without building a list.
            if (rng.Next(0, ++seen) == 0) pick = h;
        }
        return pick;
    }

    void MergePack(Pack p)
    {
        p.destination.population += p.population;
        TransferBugs(p, p.destination, p.bugs.Count);
        RemoveGroup(p);
    }

    // ---------- Structures (turret targets) ----------

    public BugGroup FindNearestStructure(Vector3 from, float range)
    {
        BugGroup best = null;
        float bestDist = range;
        for (int i = 0; i < groups.Count; i++)
        {
            BugGroup g = groups[i];
            if (!g.IsStructure) continue;
            float d = FlatDistance(from, g.position) - g.radius;
            if (d < bestDist)
            {
                bestDist = d;
                best = g;
            }
        }
        return best;
    }

    public bool InRange(BugGroup g, Vector3 from, float range)
    {
        return !g.removed && g.IsStructure && FlatDistance(from, g.position) - g.radius <= range;
    }

    // First structure touched by a sphere moving from 'from' to 'to'.
    public BugGroup SweepStructures(Vector3 from, Vector3 to, float radius)
    {
        for (int i = 0; i < groups.Count; i++)
        {
            BugGroup g = groups[i];
            if (!g.IsStructure) continue;
            // Squash the ellipsoid hit volume into a sphere by scaling the vertical axis.
            float yScale = 1f / g.HeightRatio;
            Vector3 a = from - g.position;
            Vector3 b = to - g.position;
            a.y *= yScale;
            b.y *= yScale;
            Vector3 seg = b - a;
            float lenSq = seg.sqrMagnitude;
            float t = lenSq > 0f ? Mathf.Clamp01(-Vector3.Dot(a, seg) / lenSq) : 0f;
            float reach = g.radius + radius;
            if ((a + seg * t).sqrMagnitude <= reach * reach) return g;
        }
        return null;
    }

    // Every structure whose footprint is within 'radius' of 'point' (shell bursts).
    public void DamageStructuresInRadius(Vector3 point, float radius, float amount, int sourceId = 0)
    {
        for (int i = groups.Count - 1; i >= 0; i--)
        {
            if (i >= groups.Count) continue;
            BugGroup g = groups[i];
            if (g.IsStructure && FlatDistance(point, g.position) - g.radius <= radius) WorldActions.ApplyDamage(g.id, amount, sourceId);
        }
    }

    // Use WorldActions.ApplyDamage(structure.id, ...) from gameplay code.
    public void DamageStructure(BugGroup g, float amount, int sourceId)
    {
        if (g.removed || !g.IsStructure) return;
        g.health -= amount;
        var source = TruckEntity.Find(sourceId);
        if (source != null && !source.IgnoredByBugs)
        {
            g.aggro = true;
            g.targetTruckId = source.Id;
        }
        if (g is Hive h)
        {
            h.view.Hit();
            h.view.SetHealth(h.health / h.maxHealth);
        }
        else if (g is Squad s)
        {
            s.view.SetHealth(s.health / s.maxHealth);
        }
        if (g.health <= 0f) DestroyStructure(g, sourceId);
    }

    void DestroyStructure(BugGroup g, int sourceId)
    {
        // Remaining materialized bugs turn feral and attack; the abstract rest is gone.
        for (int i = g.bugs.Count - 1; i >= 0; i--) bugs.MakeFeral(g.bugs[i]);
        g.population = 0;

        int xp;
        if (g is Hive h)
        {
            xp = settings.hiveKillXp;
            HivesDestroyed++;
            StructureViews.Burst(h.position, h.radius, hiveMaterials[Mathf.Clamp(h.level - 1, 0, hiveMaterials.Length - 1)], 30);
        }
        else
        {
            xp = settings.siteKillXp;
            ExpansionsCancelled++;
            StructureViews.Burst(g.position, g.radius * 0.6f, siteProgressMaterial, 12);
        }
        RemoveGroup(g);
        StructureDestroyed?.Invoke(g, xp, sourceId);
    }

    // ---------- Materialization ----------

    void Materialize()
    {
        float enter = settings.materializeRadius;
        float exit = enter + settings.dematerializeHysteresis;

        candidates.Clear();
        for (int i = 0; i < groups.Count; i++)
        {
            BugGroup g = groups[i];
            g.playerDistance = BugManager.DistanceToPlayers(g.position);
            g.desired = 0;
            float radius = g.Materialized > 0 ? exit : enter;
            if (g.population > 0 && g.playerDistance < radius) candidates.Add(g);
        }

        // Closest groups get their bugs first; the global cap cuts off the far ones.
        candidates.Sort((a, b) => a.playerDistance.CompareTo(b.playerDistance));
        int budget = settings.maxMaterializedBugs - bugs.FeralCount;
        for (int i = 0; i < candidates.Count; i++)
        {
            BugGroup g = candidates[i];
            g.desired = Mathf.Clamp(g.population, 0, Mathf.Max(0, budget));
            budget -= g.desired;
        }

        int despawns = settings.maxDespawnsPerFrame;
        for (int i = 0; i < groups.Count && despawns > 0; i++)
        {
            BugGroup g = groups[i];
            while (g.Materialized > g.desired && despawns > 0)
            {
                bugs.Despawn(FarthestBug(g));
                despawns--;
            }
        }

        int spawns = settings.maxSpawnsPerFrame;
        for (int i = 0; i < candidates.Count && spawns > 0; i++)
        {
            BugGroup g = candidates[i];
            while (g.Materialized < g.desired && spawns > 0 && bugs.AliveCount < settings.maxMaterializedBugs)
            {
                Vector3 offset = SpawnOffset(g);
                bugs.SpawnForGroup(g.position + offset, g, offset);
                spawns--;
            }
        }
    }

    Vector3 SpawnOffset(BugGroup g)
    {
        if (g.IsTraveling) return RandomOffset(settings.formationRadius);
        float inner = g.Kind == GroupKind.Hive ? g.radius + 2f : 0f;
        float outer = g.Kind == GroupKind.Hive ? settings.guardRadius : g.radius + 6f;
        float angle = Range(0f, Mathf.PI * 2f);
        float r = Range(inner, Mathf.Max(inner + 1f, outer));
        return new Vector3(Mathf.Cos(angle) * r, 0f, Mathf.Sin(angle) * r);
    }

    // The group's bug farthest from every player truck (despawned first).
    static BugManager.Bug FarthestBug(BugGroup g)
    {
        BugManager.Bug best = g.bugs[0];
        float bestDist = -1f;
        for (int i = 0; i < g.bugs.Count; i++)
        {
            float d = BugManager.DistanceToPlayers(g.bugs[i].position);
            if (d > bestDist)
            {
                bestDist = d;
                best = g.bugs[i];
            }
        }
        return best;
    }

    // ---------- Helpers ----------

    // Moves up to 'count' materialized bugs from one group to another (population is adjusted
    // by the caller, so materialized never exceeds population).
    void TransferBugs(BugGroup from, BugGroup to, int count)
    {
        count = Mathf.Min(count, from.bugs.Count);
        for (int i = 0; i < count; i++)
        {
            var b = from.bugs[from.bugs.Count - 1];
            Vector3 offset = to.IsTraveling ? RandomOffset(settings.formationRadius) : b.position - to.position;
            bugs.AssignGroup(b, to, offset);
        }
    }

    void RemoveGroup(BugGroup g)
    {
        for (int i = g.bugs.Count - 1; i >= 0; i--) bugs.Despawn(g.bugs[i]);
        g.removed = true;
        groups.Remove(g);
        WorldActions.Unregister(g.id);
        switch (g)
        {
            case Hive h:
                hives.Remove(h);
                if (h.view != null) Destroy(h.view.gameObject);
                break;
            case Squad s:
                squads.Remove(s);
                if (s.view != null) Destroy(s.view.gameObject);
                break;
            case Pack p:
                packs.Remove(p);
                break;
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
        foreach (var h in hives)
        {
            UnityEditor.Handles.color = Color.green;
            UnityEditor.Handles.DrawWireDisc(h.position, up, settings.guardRadius);
            UnityEditor.Handles.color = Color.yellow;
            UnityEditor.Handles.DrawWireDisc(h.position, up, settings.aggroRadius);
            UnityEditor.Handles.color = new Color(1f, 0.5f, 0f);
            UnityEditor.Handles.DrawWireDisc(h.position, up, settings.leashRadius);
        }
        UnityEditor.Handles.color = Color.white;
        foreach (var s in squads)
        {
            UnityEditor.Handles.DrawLine(s.position, s.target);
            UnityEditor.Handles.DrawWireDisc(s.target, up, settings.hiveMinSpacing);
        }
#endif
    }
}
