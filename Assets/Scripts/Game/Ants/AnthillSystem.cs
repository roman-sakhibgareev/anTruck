using System;
using System.Collections.Generic;
using UnityEngine;

// Simulation side of the ant world. Anthills, expansion squads and roaming packs are plain data
// (AntGroup) simulated across the whole map every simTickInterval, without ant GameObjects.
// Every frame the materializer compares each group with the positions of all players' trucks
// and asks AntManager to spawn/despawn real ants so that groups near any player are
// represented by pooled ant objects (closest groups first, up to maxMaterializedAnts).
// Groups and structures have stable entity ids; randomness comes from a System.Random seeded
// with the world seed.
public class AnthillSystem : MonoBehaviour
{
    public static AnthillSystem Instance { get; private set; }

    public AnthillSettings settings;
    public AntManager ants;
    public Terrain terrain;

    [Header("Materials")]
    [Tooltip("One per anthill level.")]
    public Material[] anthillMaterials;
    public Material siteMaterial;
    public Material siteProgressMaterial;
    public Material healthBarBackground;
    public Material healthBarFill;

    readonly List<AntGroup> groups = new List<AntGroup>();
    readonly List<Anthill> anthills = new List<Anthill>();
    readonly List<Squad> squads = new List<Squad>();
    readonly List<Pack> packs = new List<Pack>();
    readonly List<AntGroup> candidates = new List<AntGroup>();

    Vector2 mapMin, mapMax;
    float simTimer;
    Transform viewRoot;
    System.Random rng = new System.Random(1);

    // (destroyed structure, xp reward, id of the entity that destroyed it)
    public event Action<AntGroup, int, int> StructureDestroyed;

    public IReadOnlyList<Anthill> Anthills => anthills;
    public IReadOnlyList<Squad> Squads => squads;
    public IReadOnlyList<Pack> Packs => packs;
    public bool Active => settings != null;
    public int AnthillsDestroyed { get; private set; }
    public int AnthillsBuilt { get; private set; }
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
        viewRoot = new GameObject("AnthillViews").transform;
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

    // New game: initial anthills from the seed. The world is empty until this (or RestoreState).
    public void Initialize(int seed)
    {
        Seed = seed;
        rng = new System.Random(seed ^ 0x51ED27);
        Clear();
        if (Active) GenerateInitialAnthills(seed);
    }

    // Removes every group (starting a new world in the same scene).
    void Clear()
    {
        for (int i = groups.Count - 1; i >= 0; i--) RemoveGroup(groups[i]);
        AnthillsBuilt = AnthillsDestroyed = ExpansionsCancelled = 0;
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
                if (!IsValidAnthillSpot(pos, settings.anthillMinSpacing)) continue;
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
            CreateAnthill(best, 1, settings.initialAnthillPopulation);
        }
    }

    float NearestAnthillDistance(Vector3 pos)
    {
        float best = float.MaxValue;
        for (int i = 0; i < anthills.Count; i++) best = Mathf.Min(best, FlatDistance(pos, anthills[i].position));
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
    bool MoveTowards(AntGroup g, Vector3 target, float step)
    {
        Vector3 to = target - g.position;
        to.y = 0f;
        float dist = to.magnitude;
        bool arrived = dist <= step;
        g.position = arrived ? target : g.position + to / dist * step;
        g.position.y = ants.GroundHeight(g.position);
        return arrived;
    }

    // A group attacks the nearest truck that comes within aggroRadius of its anchor and gives
    // up once its target is dead, safe in the base or beyond leashRadius (then it may pick
    // another truck in range).
    void UpdateAggro()
    {
        for (int i = 0; i < groups.Count; i++)
        {
            AntGroup g = groups[i];
            if (g.aggro)
            {
                var target = TruckEntity.Find(g.targetTruckId);
                if (target != null && !target.IgnoredByAnts && FlatDistance(target.transform.position, g.position) <= settings.leashRadius)
                    continue;
                g.aggro = false;
                g.targetTruckId = 0;
            }
            var nearest = TruckEntity.Nearest(g.position, t => !t.IgnoredByAnts, out float d);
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
        for (int i = anthills.Count - 1; i >= 0; i--)
        {
            Anthill h = anthills[i];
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
                    SetAnthillLevel(h, h.level + 1);
                }
            }

            h.expansionTimer -= t;
            if (h.expansionTimer <= 0f && h.population >= settings.expansionMinPopulation) TryExpand(h);

            h.packTimer -= t;
            if (h.packTimer <= 0f && h.level >= settings.packMinAnthillLevel) TrySendPack(h);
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

    // ---------- Anthills ----------

    Anthill CreateAnthill(Vector3 pos, int level, int population, int id = 0)
    {
        pos.y = ants.GroundHeight(pos);
        var h = new Anthill
        {
            position = pos,
            population = population,
            expansionTimer = settings.expansionCooldown * Range(0.7f, 1.3f),
            packTimer = Range(settings.packCooldown.x, settings.packCooldown.y),
        };
        h.view = AnthillView.Create(viewRoot, pos, healthBarBackground, healthBarFill);
        SetAnthillLevel(h, level);
        anthills.Add(h);
        AddGroup(h, id);
        return h;
    }

    // Registers a new group: stable id (new or restored) and, for structures, damageable by id.
    void AddGroup(AntGroup g, int id = 0)
    {
        g.system = this;
        g.id = id != 0 ? id : EntityIds.Next();
        EntityIds.Reserve(g.id);
        groups.Add(g);
        if (g.IsStructure) WorldActions.Register(g);
    }

    void SetAnthillLevel(Anthill h, int level)
    {
        var stats = settings.GetLevel(level);
        float oldMax = h.maxHealth;
        h.level = level;
        h.maxHealth = stats.health;
        h.health = oldMax > 0f ? h.health + (h.maxHealth - oldMax) : h.maxHealth;
        h.radius = stats.diameter * 0.5f;
        h.view.SetLevel(stats.diameter, anthillMaterials[Mathf.Clamp(level - 1, 0, anthillMaterials.Length - 1)]);
        h.view.SetHealth(h.health / h.maxHealth);
    }

    // ---------- Save / load ----------

    public AnthillWorldSave CaptureState()
    {
        var save = new AnthillWorldSave
        {
            anthillsBuilt = AnthillsBuilt,
            anthillsDestroyed = AnthillsDestroyed,
            expansionsCancelled = ExpansionsCancelled,
            simTimer = simTimer,
        };
        foreach (var h in anthills)
        {
            save.anthills.Add(new AnthillSave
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

    // Rebuilds the world from a save. Only abstract state is stored: ants near the truck
    // are materialized again from the restored populations.
    public void RestoreState(AnthillWorldSave save, int seed)
    {
        Seed = seed;
        if (!Active || save == null) return;
        // The generator's position isn't saved: continue with a fresh stream derived from the seed.
        rng = new System.Random(seed ^ 0x51ED27 ^ save.anthills.Count * 7919);
        Clear();

        var byId = new Dictionary<int, Anthill>();
        foreach (var hs in save.anthills)
        {
            Anthill h = CreateAnthill(hs.position, hs.level, hs.population, hs.id);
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

        AnthillsBuilt = save.anthillsBuilt;
        AnthillsDestroyed = save.anthillsDestroyed;
        ExpansionsCancelled = save.expansionsCancelled;
        simTimer = save.simTimer;
    }

    // ---------- Debug helpers ----------

    // Places an anthill ignoring all placement rules (base exclusion, spacing, anthill limit).
    public Anthill DebugSpawnAnthill(Vector3 pos, int level, int population)
    {
        return CreateAnthill(pos, Mathf.Clamp(level, 1, settings.MaxLevel), population);
    }

    public void DebugFillAnthills()
    {
        foreach (var h in anthills) h.population = settings.GetLevel(h.level).populationCap;
    }

    public void DebugSetExpansionReady()
    {
        foreach (var h in anthills) h.expansionTimer = 0f;
    }

    // ---------- Expansion ----------

    void TryExpand(Anthill h)
    {
        h.expansionTimer = settings.expansionCooldown;
        if (anthills.Count + squads.Count >= settings.maxAnthills) return;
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
        TransferAnts(h, s, settings.squadSize);
    }

    bool FindExpansionSpot(Vector3 origin, out Vector3 spot)
    {
        for (int i = 0; i < settings.siteSearchAttempts; i++)
        {
            float angle = Range(0f, Mathf.PI * 2f);
            float dist = Range(settings.expansionMinDistance, settings.expansionMaxDistance);
            spot = origin + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * dist;
            if (IsValidAnthillSpot(spot, settings.anthillMinSpacing)) return true;
        }
        spot = default;
        return false;
    }

    public bool IsValidAnthillSpot(Vector3 pos, float spacing)
    {
        if (pos.x < mapMin.x || pos.x > mapMax.x || pos.z < mapMin.y || pos.z > mapMax.y) return false;
        if (FlatDistance(pos, settings.baseCenter) < settings.baseExclusionRadius) return false;
        for (int i = 0; i < anthills.Count; i++)
            if (FlatDistance(pos, anthills[i].position) < spacing) return false;
        for (int i = 0; i < squads.Count; i++)
            if (FlatDistance(pos, squads[i].target) < spacing) return false;

        Vector3 local = pos - terrain.transform.position;
        Vector3 size = terrain.terrainData.size;
        return terrain.terrainData.GetSteepness(local.x / size.x, local.z / size.z) <= settings.maxAnthillSlope;
    }

    void StartBuilding(Squad s)
    {
        s.building = true;
        s.buildTimer = settings.buildTime;
        s.maxHealth = settings.siteHealth;
        s.health = s.maxHealth;
        s.view = SiteView.Create(viewRoot, s.position, settings.siteDiameter, siteMaterial, siteProgressMaterial, healthBarBackground, healthBarFill);
        WorldActions.Register(s);   // a construction site can now be shot
        // Ants now guard the site instead of walking in formation.
        for (int i = 0; i < s.ants.Count; i++) s.ants[i].offset = RandomOffset(s.radius + 6f);
    }

    void CompleteSite(Squad s)
    {
        Anthill h = CreateAnthill(s.position, 1, s.population);
        TransferAnts(s, h, s.ants.Count);
        RemoveGroup(s);
        AnthillsBuilt++;
    }

    // ---------- Roaming packs ----------

    void TrySendPack(Anthill h)
    {
        h.packTimer = Range(settings.packCooldown.x, settings.packCooldown.y);
        int size = rng.Next(settings.packSizeMin, settings.packSizeMax + 1);
        if (h.population - size < settings.packAnthillReserve) return;
        Anthill destination = PickPackDestination(h.position, h);
        if (destination == null) return;

        var p = new Pack { position = h.position, destination = destination, population = size };
        h.population -= size;
        packs.Add(p);
        AddGroup(p);
        TransferAnts(h, p, size);
    }

    Anthill PickPackDestination(Vector3 from, Anthill exclude)
    {
        Anthill pick = null;
        int seen = 0;
        for (int i = 0; i < anthills.Count; i++)
        {
            Anthill h = anthills[i];
            if (h == exclude || FlatDistance(from, h.position) > settings.packMaxTravel) continue;
            // Reservoir sampling: uniform random pick without building a list.
            if (rng.Next(0, ++seen) == 0) pick = h;
        }
        return pick;
    }

    void MergePack(Pack p)
    {
        p.destination.population += p.population;
        TransferAnts(p, p.destination, p.ants.Count);
        RemoveGroup(p);
    }

    // ---------- Structures (turret targets) ----------

    public AntGroup FindNearestStructure(Vector3 from, float range)
    {
        AntGroup best = null;
        float bestDist = range;
        for (int i = 0; i < groups.Count; i++)
        {
            AntGroup g = groups[i];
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

    public bool InRange(AntGroup g, Vector3 from, float range)
    {
        return !g.removed && g.IsStructure && FlatDistance(from, g.position) - g.radius <= range;
    }

    // First structure touched by a sphere moving from 'from' to 'to'.
    public AntGroup SweepStructures(Vector3 from, Vector3 to, float radius)
    {
        for (int i = 0; i < groups.Count; i++)
        {
            AntGroup g = groups[i];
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
            AntGroup g = groups[i];
            if (g.IsStructure && FlatDistance(point, g.position) - g.radius <= radius) WorldActions.ApplyDamage(g.id, amount, sourceId);
        }
    }

    // Use WorldActions.ApplyDamage(structure.id, ...) from gameplay code.
    public void DamageStructure(AntGroup g, float amount, int sourceId)
    {
        if (g.removed || !g.IsStructure) return;
        g.health -= amount;
        var source = TruckEntity.Find(sourceId);
        if (source != null && !source.IgnoredByAnts)
        {
            g.aggro = true;
            g.targetTruckId = source.Id;
        }
        if (g is Anthill h)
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

    void DestroyStructure(AntGroup g, int sourceId)
    {
        // Remaining materialized ants turn feral and attack; the abstract rest is gone.
        for (int i = g.ants.Count - 1; i >= 0; i--) ants.MakeFeral(g.ants[i]);
        g.population = 0;

        int xp;
        if (g is Anthill h)
        {
            xp = settings.anthillKillXp;
            AnthillsDestroyed++;
            StructureViews.Burst(h.position, h.radius, anthillMaterials[Mathf.Clamp(h.level - 1, 0, anthillMaterials.Length - 1)], 30);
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
            AntGroup g = groups[i];
            g.playerDistance = AntManager.DistanceToPlayers(g.position);
            g.desired = 0;
            float radius = g.Materialized > 0 ? exit : enter;
            if (g.population > 0 && g.playerDistance < radius) candidates.Add(g);
        }

        // Closest groups get their ants first; the global cap cuts off the far ones.
        candidates.Sort((a, b) => a.playerDistance.CompareTo(b.playerDistance));
        int budget = settings.maxMaterializedAnts - ants.FeralCount;
        for (int i = 0; i < candidates.Count; i++)
        {
            AntGroup g = candidates[i];
            g.desired = Mathf.Clamp(g.population, 0, Mathf.Max(0, budget));
            budget -= g.desired;
        }

        int despawns = settings.maxDespawnsPerFrame;
        for (int i = 0; i < groups.Count && despawns > 0; i++)
        {
            AntGroup g = groups[i];
            while (g.Materialized > g.desired && despawns > 0)
            {
                ants.Despawn(FarthestAnt(g));
                despawns--;
            }
        }

        int spawns = settings.maxSpawnsPerFrame;
        for (int i = 0; i < candidates.Count && spawns > 0; i++)
        {
            AntGroup g = candidates[i];
            while (g.Materialized < g.desired && spawns > 0 && ants.AliveCount < settings.maxMaterializedAnts)
            {
                Vector3 offset = SpawnOffset(g);
                // Mixed groups until the roles get their own numbers: about a third soldiers.
                var role = g.MaterializedOf(AntRoleType.Soldier) < Mathf.RoundToInt(g.desired * 0.3f) ? AntRoleType.Soldier : AntRoleType.Worker;
                ants.SpawnForGroup(g.position + offset, g, offset, role);
                spawns--;
            }
        }
    }

    Vector3 SpawnOffset(AntGroup g)
    {
        if (g.IsTraveling) return RandomOffset(settings.formationRadius);
        float inner = g.Kind == GroupKind.Anthill ? g.radius + 2f : 0f;
        float outer = g.Kind == GroupKind.Anthill ? settings.guardRadius : g.radius + 6f;
        float angle = Range(0f, Mathf.PI * 2f);
        float r = Range(inner, Mathf.Max(inner + 1f, outer));
        return new Vector3(Mathf.Cos(angle) * r, 0f, Mathf.Sin(angle) * r);
    }

    // The group's ant farthest from every player truck (despawned first).
    static AntManager.Ant FarthestAnt(AntGroup g)
    {
        AntManager.Ant best = g.ants[0];
        float bestDist = -1f;
        for (int i = 0; i < g.ants.Count; i++)
        {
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

    // Moves up to 'count' materialized ants from one group to another (population is adjusted
    // by the caller, so materialized never exceeds population).
    void TransferAnts(AntGroup from, AntGroup to, int count)
    {
        count = Mathf.Min(count, from.ants.Count);
        for (int i = 0; i < count; i++)
        {
            var b = from.ants[from.ants.Count - 1];
            Vector3 offset = to.IsTraveling ? RandomOffset(settings.formationRadius) : b.position - to.position;
            ants.AssignGroup(b, to, offset);
        }
    }

    void RemoveGroup(AntGroup g)
    {
        for (int i = g.ants.Count - 1; i >= 0; i--) ants.Despawn(g.ants[i]);
        g.removed = true;
        groups.Remove(g);
        WorldActions.Unregister(g.id);
        switch (g)
        {
            case Anthill h:
                anthills.Remove(h);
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
        foreach (var h in anthills)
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
            UnityEditor.Handles.DrawWireDisc(s.target, up, settings.anthillMinSpacing);
        }
#endif
    }
}
