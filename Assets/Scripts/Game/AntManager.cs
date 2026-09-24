using System;
using System.Collections.Generic;
using UnityEngine;

// Owns every materialized ant: pooling, movement, contact damage and death. Ants are plain
// pooled GameObjects without colliders/rigidbodies or their own Update — one loop here moves
// them all and snaps them onto the terrain, which keeps hundreds of ants cheap.
//
// Ants attack trucks, not "the player": each ant goes for the nearest truck that isn't dead or
// safe in the base (TruckEntity.All), and can bite / be crushed by any truck it touches. All
// damage goes through WorldActions; randomness comes from this manager's seeded System.Random.
//
// Where ants come from depends on AnthillSettings.spawnMode:
//  * Anthills — AnthillSystem simulates anthills/squads/packs as numbers and asks this manager to
//    materialize some of their ants near the players' trucks (Ant.group points at the owner).
//  * AroundPlayer — the old prototype spawner below: the map is seeded with initialAnts and a
//    "director" keeps at least N ants within nearbyRadius of every player truck.
public class AntManager : MonoBehaviour
{
    public class Ant : IDamageable
    {
        public AntManager owner;
        public int id;                  // stable entity id, new for every spawn of a pooled ant
        public Transform transform;
        public Renderer body;
        public Vector3 position;
        public Vector3 velocity;        // last frame's movement, m/s (turrets lead with it)
        public Vector3 heading = Vector3.forward;
        public Vector3 wanderTarget;
        public Vector3 offset;          // formation slot / home spot relative to the group anchor
        public float wanderTimer;
        public float health;
        public float biteTimer;
        public float flashTimer;
        public bool chasing;            // AroundPlayer mode only
        public bool feral;              // lost its group (anthill destroyed): attacks until despawned
        public bool alive;
        public int index;
        public AntGroup group;

        public int Id => id;
        public bool IsAlive => alive;
        public void TakeDamage(float amount, int sourceId) => owner.Damage(this, amount, sourceId);
        public void Kill(int sourceId) => owner.Kill(this, true, sourceId);
    }

    public static AntManager Instance { get; private set; }

    [Header("References")]
    public AnthillSettings settings;
    public Terrain terrain;
    public Material antMaterial;
    public Material antHitMaterial;
    public Material antEyeMaterial;

    [Header("Ant")]
    public Vector3 antSize = new Vector3(1.8f, 1.8f, 1.8f);
    public float baseHealth = 20f;
    [Tooltip("Ant health grows by this fraction of baseHealth every minute.")]
    public float healthGrowthPerMinute = 0.2f;
    public float wanderSpeed = 2f;
    public float chaseSpeed = 6.5f;
    public float chaseSpeedGrowthPerMinute = 0.3f;
    public float maxChaseSpeed = 11f;
    public float separationStrength = 5f;
    public float contactDamage = 5f;
    public float biteInterval = 1f;
    [Tooltip("Truck faster than this (m/s) crushes ants it touches.")]
    public float roadkillSpeed = 10f;
    public int xpPerAnt = 1;

    [Header("Base")]
    public Vector3 safeZoneCenter = Vector3.zero;
    [Tooltip("Ants never enter this radius around the base centre (covers walls and gate).")]
    public float baseBlockRadius = 26f;
    public float mapMargin = 15f;

    [Header("AroundPlayer spawn mode")]
    public float aggroRadius = 30f;
    public float loseAggroRadius = 50f;
    public float noSpawnRadius = 70f;
    public int initialAnts = 300;
    public int maxAnts = 800;
    public float nearbyRadius = 90f;
    public float spawnRingMin = 55f;
    public float spawnRingMax = 80f;
    public int nearbyTargetStart = 40;
    public float nearbyTargetPerMinute = 20f;
    public int nearbyTargetMax = 300;
    public float spawnPerSecond = 20f;
    public float recycleDistance = 160f;

    const float CellSize = 4f;

    readonly List<Ant> alive = new List<Ant>();
    readonly Stack<Ant> pool = new Stack<Ant>();
    readonly Dictionary<long, List<Ant>> grid = new Dictionary<long, List<Ant>>();
    readonly List<long> usedCells = new List<long>();

    readonly List<TruckEntity> targets = new List<TruckEntity>();   // trucks ants may chase and bite
    readonly List<TruckEntity> contacts = new List<TruckEntity>();  // live trucks (pushing, roadkill)
    System.Random rng = new System.Random(1);
    Vector2 mapMin, mapMax;
    float spawnBudget;
    float antRadius;
    Transform antRoot;

    // (ant, id of the entity that killed it — a truck, 0 = world)
    public event Action<Ant, int> AntKilled;

    public int AliveCount => alive.Count;
    public int FeralCount { get; private set; }
    public float AntRadius => antRadius;
    bool LegacyMode => settings == null || settings.spawnMode == SpawnMode.AroundPlayer;
    float Minutes => GameManager.Instance != null ? GameManager.Instance.GameTime / 60f : 0f;
    bool started;

    void Awake()
    {
        Instance = this;
        antRadius = Mathf.Max(antSize.x, antSize.z) * 0.5f;
        antRoot = new GameObject("Ants").transform;

        if (terrain != null)
        {
            Vector3 p = terrain.transform.position;
            Vector3 s = terrain.terrainData.size;
            mapMin = new Vector2(p.x + mapMargin, p.z + mapMargin);
            mapMax = new Vector2(p.x + s.x - mapMargin, p.z + s.z - mapMargin);
        }
        else
        {
            mapMin = new Vector2(-250f, -250f);
            mapMax = new Vector2(250f, 250f);
        }
    }

    // Called by GameManager when a game starts (the world is empty in the main menu).
    public void BeginLegacySpawn(int seed)
    {
        rng = new System.Random(seed ^ 0x2F6B3A1);
        started = true;
        if (!LegacyMode) return;
        int attempts = initialAnts * 4;
        while (alive.Count < initialAnts && attempts-- > 0)
        {
            var pos = new Vector3(Range(mapMin.x, mapMax.x), 0f, Range(mapMin.y, mapMax.y));
            if (IsValidLegacySpawn(pos)) Spawn(pos);
        }
    }

    float Range(float min, float max) => min + (float)rng.NextDouble() * (max - min);

    Vector2 InsideUnitCircle()
    {
        float a = (float)rng.NextDouble() * Mathf.PI * 2f;
        float r = Mathf.Sqrt((float)rng.NextDouble());
        return new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r);
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        if (LegacyMode && started) RunDirector(dt);
        RebuildGrid();

        targets.Clear();
        contacts.Clear();
        foreach (var truck in TruckEntity.All)
        {
            if (!truck.IsAlive) continue;
            contacts.Add(truck);
            if (!truck.IgnoredByAnts) targets.Add(truck);
        }
        float speed = Mathf.Min(maxChaseSpeed, chaseSpeed + chaseSpeedGrowthPerMinute * Minutes);

        // Iterate backwards: an ant removed here is swap-removed with the last (already updated) one.
        for (int i = alive.Count - 1; i >= 0; i--)
            UpdateAnt(alive[i], dt, speed);
    }

    // Nearest truck in 'list' (flat), or null.
    static TruckEntity Nearest(List<TruckEntity> list, Vector3 from, out float distSq)
    {
        TruckEntity best = null;
        distSq = float.MaxValue;
        for (int i = 0; i < list.Count; i++)
        {
            Vector3 d = list[i].transform.position - from;
            float sq = d.x * d.x + d.z * d.z;
            if (sq < distSq)
            {
                distSq = sq;
                best = list[i];
            }
        }
        return best;
    }

    // Distance from 'from' to the nearest truck of a player (materialization anchors).
    public static float DistanceToPlayers(Vector3 from)
    {
        TruckEntity.Nearest(from, t => t.PlayerId != 0, out float d);
        return d;
    }

    static Vector3 FlatTo(Vector3 from, Vector3 to)
    {
        Vector3 d = to - from;
        d.y = 0f;
        return d;
    }

    void UpdateAnt(Ant b, float dt, float speed)
    {
        TruckEntity target = Nearest(targets, b.position, out float targetDistSq);

        Vector3 move;
        if (b.group != null)
        {
            move = GroupMove(b, dt, target, targetDistSq, speed);
        }
        else if (b.feral)
        {
            float despawn = settings.materializeRadius + settings.dematerializeHysteresis;
            if (DistanceToPlayers(b.position) > despawn)
            {
                Kill(b, false, 0);
                return;
            }
            move = target == null ? Wander(b, dt, b.position, 15f) : FlatTo(b.position, target.transform.position).normalized * speed;
        }
        else
        {
            move = LegacyMove(b, dt, target, targetDistSq, speed);
        }

        Nearest(contacts, b.position, out float contactDistSq);
        if (contactDistSq < 100f * 100f) move += Separation(b) * separationStrength;
        Vector3 previous = b.position;
        b.position += move * dt;

        if (contactDistSq < 15f * 15f)
        {
            for (int i = 0; i < contacts.Count; i++)
            {
                Vector3 d = contacts[i].transform.position - b.position;
                if (d.x * d.x + d.z * d.z < 15f * 15f && HandleTruckContact(b, contacts[i], dt)) return;
            }
        }

        KeepOutOfCircle(b, safeZoneCenter, baseBlockRadius);
        if (b.group is Anthill anthill) KeepOutOfCircle(b, anthill.position, anthill.radius + antRadius);
        b.position.x = Mathf.Clamp(b.position.x, mapMin.x, mapMax.x);
        b.position.z = Mathf.Clamp(b.position.z, mapMin.y, mapMax.y);
        b.position.y = GroundHeight(b.position) + antSize.y * 0.5f;

        b.velocity = (b.position - previous) / dt;
        move.y = 0f;
        if (move.sqrMagnitude > 0.01f)
            b.heading = Vector3.Slerp(b.heading, move.normalized, 10f * dt);
        b.transform.SetPositionAndRotation(b.position, Quaternion.LookRotation(b.heading));

        if (b.flashTimer > 0f)
        {
            b.flashTimer -= dt;
            if (b.flashTimer <= 0f) b.body.sharedMaterial = antMaterial;
        }
    }

    // Anthill / squad / pack ant: attack the group's target truck when the group is aggroed,
    // otherwise keep formation (traveling groups) or guard the anchor, running back home when
    // too far from it. A truck coming close to any of the group's ants aggroes the whole group.
    Vector3 GroupMove(Ant b, float dt, TruckEntity nearest, float nearestDistSq, float speed)
    {
        AntGroup g = b.group;
        float aggro = settings.aggroRadius;
        if (!g.aggro && nearest != null && nearestDistSq < aggro * aggro)
        {
            g.aggro = true;
            g.targetTruckId = nearest.Id;
        }
        if (g.aggro)
        {
            TruckEntity target = TruckEntity.Find(g.targetTruckId);
            if (target == null || target.IgnoredByAnts) target = nearest;
            if (target != null) return FlatTo(b.position, target.transform.position).normalized * speed;
        }

        Vector3 toAnchor = g.position - b.position;
        toAnchor.y = 0f;

        if (g.IsTraveling)
        {
            Vector3 toSlot = toAnchor + b.offset;
            float dist = toSlot.magnitude;
            if (dist < 0.3f) return Vector3.zero;
            float travelSpeed = g is Squad ? settings.squadSpeed : settings.packSpeed;
            return toSlot / dist * Mathf.Min(speed, travelSpeed + dist * 1.5f);
        }

        float guard = g.Kind == GroupKind.Anthill ? settings.guardRadius : g.radius + 8f;
        if (toAnchor.sqrMagnitude > guard * guard * 1.3f)
        {
            b.wanderTimer = 0f;
            return toAnchor.normalized * speed;
        }
        return Wander(b, dt, g.position, guard);
    }

    Vector3 LegacyMove(Ant b, float dt, TruckEntity target, float distSq, float speed)
    {
        if (target == null || distSq > loseAggroRadius * loseAggroRadius) b.chasing = false;
        else if (distSq < aggroRadius * aggroRadius) b.chasing = true;
        return b.chasing ? FlatTo(b.position, target.transform.position).normalized * speed : Wander(b, dt, b.position, 15f);
    }

    // Slow walk to random points within 'radius' of 'center' with pauses.
    Vector3 Wander(Ant b, float dt, Vector3 center, float radius)
    {
        b.wanderTimer -= dt;
        if (b.wanderTimer <= 0f)
        {
            Vector2 r = InsideUnitCircle() * radius;
            b.wanderTarget = center + new Vector3(r.x, 0f, r.y);
            b.wanderTimer = Range(3f, 7f);
        }
        Vector3 toTarget = b.wanderTarget - b.position;
        toTarget.y = 0f;
        return toTarget.sqrMagnitude > 1f ? toTarget.normalized * wanderSpeed : Vector3.zero;
    }

    // Returns true if the ant died (was run over).
    bool HandleTruckContact(Ant b, TruckEntity truck, float dt)
    {
        Transform t = truck.transform;
        Vector3 closest = truck.ClosestHullPoint(b.position);
        Vector3 delta = b.position - closest;
        delta.y = 0f;
        float dist = delta.magnitude;
        if (dist > antRadius + 0.3f) return false;

        if (truck.Speed >= roadkillSpeed)
        {
            WorldActions.Kill(b.id, truck.Id);
            return true;
        }

        if (dist < antRadius)
        {
            Vector3 normal = dist > 0.001f ? delta / dist : t.right * Mathf.Sign(Vector3.Dot(b.position - t.position, t.right) >= 0f ? 1f : -1f);
            normal.y = 0f;
            b.position = closest + normal.normalized * antRadius;
        }

        b.biteTimer -= dt;
        if (b.biteTimer <= 0f && !truck.IgnoredByAnts)
        {
            b.biteTimer = biteInterval;
            WorldActions.ApplyDamage(truck.Id, contactDamage, b.id);
        }
        return false;
    }

    void KeepOutOfCircle(Ant b, Vector3 center, float radius)
    {
        Vector3 fromCenter = b.position - center;
        fromCenter.y = 0f;
        float sq = fromCenter.sqrMagnitude;
        if (sq >= radius * radius) return;
        Vector3 dir = sq > 0.001f ? fromCenter / Mathf.Sqrt(sq) : Vector3.forward;
        b.position = center + dir * radius;
        b.wanderTimer = 0f;
    }

    Vector3 Separation(Ant b)
    {
        int cx = Cell(b.position.x), cz = Cell(b.position.z);
        float minDist = antRadius * 2f;
        float minDistSq = minDist * minDist;
        Vector3 push = Vector3.zero;
        for (int dx = -1; dx <= 1; dx++)
        for (int dz = -1; dz <= 1; dz++)
        {
            if (!grid.TryGetValue(Key(cx + dx, cz + dz), out var list)) continue;
            for (int i = 0; i < list.Count; i++)
            {
                Ant o = list[i];
                if (o == b || !o.alive) continue;
                Vector3 d = b.position - o.position;
                d.y = 0f;
                float sq = d.sqrMagnitude;
                if (sq >= minDistSq) continue;
                if (sq < 0.0001f)
                {
                    d = new Vector3(Range(-1f, 1f), 0f, Range(-1f, 1f));
                    sq = Mathf.Max(d.sqrMagnitude, 0.0001f);
                }
                float dist = Mathf.Sqrt(sq);
                push += d / dist * (minDist - dist);
            }
        }
        return push;
    }

    // ---------- Queries used by the turret ----------

    public Ant FindNearest(Vector3 from, float range) => FindNearest(from, range, null);

    // Nearest ant within 'range' (flat distance) that passes 'filter'.
    public Ant FindNearest(Vector3 from, float range, Func<Ant, bool> filter)
    {
        Ant best = null;
        float bestSq = range * range;
        for (int i = 0; i < alive.Count; i++)
        {
            Vector3 d = alive[i].position - from;
            d.y = 0f;
            float sq = d.sqrMagnitude;
            if (sq < bestSq && (filter == null || filter(alive[i])))
            {
                bestSq = sq;
                best = alive[i];
            }
        }
        return best;
    }

    // Ants whose body is within 'radius' of 'center' (splash damage).
    public void QueryRadius(Vector3 center, float radius, List<Ant> results)
    {
        float reach = radius + antRadius;
        int x0 = Cell(center.x - reach), x1 = Cell(center.x + reach);
        int z0 = Cell(center.z - reach), z1 = Cell(center.z + reach);
        for (int x = x0; x <= x1; x++)
        for (int z = z0; z <= z1; z++)
        {
            if (!grid.TryGetValue(Key(x, z), out var list)) continue;
            for (int i = 0; i < list.Count; i++)
            {
                Ant o = list[i];
                if (o.alive && (o.position - center).sqrMagnitude <= reach * reach) results.Add(o);
            }
        }
    }

    // First ant touched by a sphere of the given radius moving from 'from' to 'to'.
    public Ant SweepTest(Vector3 from, Vector3 to, float radius)
    {
        float reach = radius + antRadius;
        int x0 = Cell(Mathf.Min(from.x, to.x) - reach), x1 = Cell(Mathf.Max(from.x, to.x) + reach);
        int z0 = Cell(Mathf.Min(from.z, to.z) - reach), z1 = Cell(Mathf.Max(from.z, to.z) + reach);
        Vector3 seg = to - from;
        float segLenSq = seg.sqrMagnitude;

        Ant best = null;
        float bestT = float.MaxValue;
        for (int x = x0; x <= x1; x++)
        for (int z = z0; z <= z1; z++)
        {
            if (!grid.TryGetValue(Key(x, z), out var list)) continue;
            for (int i = 0; i < list.Count; i++)
            {
                Ant o = list[i];
                if (!o.alive) continue;
                float t = segLenSq > 0f ? Mathf.Clamp01(Vector3.Dot(o.position - from, seg) / segLenSq) : 0f;
                if ((o.position - (from + seg * t)).sqrMagnitude <= reach * reach && t < bestT)
                {
                    best = o;
                    bestT = t;
                }
            }
        }
        return best;
    }

    // Use WorldActions.ApplyDamage(ant.id, ...) from gameplay code.
    public void Damage(Ant b, float amount, int sourceId)
    {
        if (!b.alive) return;
        b.health -= amount;
        if (b.health <= 0f)
        {
            Kill(b, true, sourceId);
            return;
        }
        // The group turns on whoever shot it.
        var source = TruckEntity.Find(sourceId);
        if (b.group != null && source != null && !source.IgnoredByAnts)
        {
            b.group.aggro = true;
            b.group.targetTruckId = source.Id;
        }
        b.flashTimer = 0.08f;
        b.body.sharedMaterial = antHitMaterial;
    }

    public float GroundHeight(Vector3 pos)
    {
        return terrain != null ? terrain.SampleHeight(pos) + terrain.transform.position.y : 0f;
    }

    // ---------- Group API used by AnthillSystem ----------

    public Ant SpawnForGroup(Vector3 pos, AntGroup group, Vector3 offset)
    {
        Ant b = Spawn(pos);
        AssignGroup(b, group, offset);
        return b;
    }

    public void AssignGroup(Ant b, AntGroup group, Vector3 offset)
    {
        if (b.group != null) b.group.ants.Remove(b);
        b.group = group;
        b.offset = offset;
        b.wanderTimer = 0f;
        group.ants.Add(b);
    }

    // Returns the ant to the pool without touching its group's population (it goes back to
    // being "just a number" in the anthill/squad).
    public void Despawn(Ant b) => Kill(b, false, 0);

    // The ant's group is gone (e.g. anthill destroyed): it keeps attacking on its own.
    public void MakeFeral(Ant b)
    {
        if (!b.alive || b.feral) return;
        if (b.group != null) b.group.ants.Remove(b);
        b.group = null;
        b.feral = true;
        FeralCount++;
    }

    // ---------- AroundPlayer spawning ----------

    // Keeps the ant count up around every player's truck.
    void RunDirector(float dt)
    {
        int target = Mathf.Min(nearbyTargetMax, Mathf.RoundToInt(nearbyTargetStart + nearbyTargetPerMinute * Minutes));
        spawnBudget += spawnPerSecond * dt;
        bool anyShort = false;
        foreach (var truck in TruckEntity.All)
        {
            if (truck.PlayerId == 0) continue;
            int nearby = CountWithin(truck.transform.position, nearbyRadius);
            while (spawnBudget >= 1f && nearby < target)
            {
                anyShort = true;
                spawnBudget -= 1f;
                if (!TrySpawnNear(truck.transform.position)) break;
                nearby++;
            }
            if (nearby < target) anyShort = true;
        }
        if (!anyShort) spawnBudget = 0f;
    }

    bool TrySpawnNear(Vector3 center)
    {
        for (int attempt = 0; attempt < 10; attempt++)
        {
            float angle = Range(0f, Mathf.PI * 2f);
            float radius = Range(spawnRingMin, spawnRingMax);
            Vector3 pos = center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
            if (!IsValidLegacySpawn(pos)) continue;

            if (alive.Count >= maxAnts)
            {
                Ant far = FindFarthestFromPlayers(recycleDistance);
                if (far == null) return false;
                Kill(far, false, 0);
            }
            Spawn(pos);
            return true;
        }
        return false;
    }

    bool IsValidLegacySpawn(Vector3 pos)
    {
        if (pos.x < mapMin.x || pos.x > mapMax.x || pos.z < mapMin.y || pos.z > mapMax.y) return false;
        Vector3 fromBase = pos - safeZoneCenter;
        fromBase.y = 0f;
        return fromBase.sqrMagnitude >= noSpawnRadius * noSpawnRadius;
    }

    // ---------- Pool ----------

    Ant Spawn(Vector3 pos)
    {
        Ant b = pool.Count > 0 ? pool.Pop() : CreateAnt();
        pos.y = GroundHeight(pos) + antSize.y * 0.5f;
        b.id = EntityIds.Next();
        b.position = pos;
        b.velocity = Vector3.zero;
        b.heading = Quaternion.Euler(0f, Range(0f, 360f), 0f) * Vector3.forward;
        b.wanderTarget = pos;
        b.wanderTimer = Range(0f, 3f);
        b.health = baseHealth * (1f + healthGrowthPerMinute * Minutes);
        b.biteTimer = 0f;
        b.flashTimer = 0f;
        b.chasing = false;
        b.feral = false;
        b.group = null;
        b.alive = true;
        b.body.sharedMaterial = antMaterial;
        b.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(b.heading));
        b.transform.gameObject.SetActive(true);
        b.index = alive.Count;
        alive.Add(b);
        WorldActions.Register(b);
        return b;
    }

    // killed: really died (population loss, AntKilled with the killer's id). Otherwise the ant is
    // only despawned back into its group's numbers.
    void Kill(Ant b, bool killed, int sourceId)
    {
        if (!b.alive) return;
        b.alive = false;
        WorldActions.Unregister(b.id);
        b.transform.gameObject.SetActive(false);

        int last = alive.Count - 1;
        Ant moved = alive[last];
        alive[b.index] = moved;
        moved.index = b.index;
        alive.RemoveAt(last);
        pool.Push(b);

        if (b.group != null)
        {
            b.group.ants.Remove(b);
            if (killed) b.group.population--;
            b.group = null;
        }
        if (b.feral)
        {
            b.feral = false;
            FeralCount--;
        }

        if (killed) AntKilled?.Invoke(b, sourceId);
    }

    Ant CreateAnt()
    {
        var root = new GameObject("Ant").transform;
        root.SetParent(antRoot, false);

        var body = CreatePart(PrimitiveType.Cube, "Body", root, Vector3.zero, antSize, antMaterial);
        float eyeY = antSize.y * 0.2f;
        float eyeZ = antSize.z * 0.5f;
        Vector3 eyeSize = Vector3.one * antSize.x * 0.22f;
        CreatePart(PrimitiveType.Cube, "EyeL", root, new Vector3(-antSize.x * 0.25f, eyeY, eyeZ), eyeSize, antEyeMaterial);
        CreatePart(PrimitiveType.Cube, "EyeR", root, new Vector3(antSize.x * 0.25f, eyeY, eyeZ), eyeSize, antEyeMaterial);

        return new Ant { owner = this, transform = root, body = body };
    }

    static Renderer CreatePart(PrimitiveType type, string name, Transform parent, Vector3 localPos, Vector3 scale, Material mat)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = scale;
        var r = go.GetComponent<Renderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        return r;
    }

    int CountWithin(Vector3 center, float radius)
    {
        float rSq = radius * radius;
        int count = 0;
        for (int i = 0; i < alive.Count; i++)
        {
            Vector3 d = alive[i].position - center;
            d.y = 0f;
            if (d.sqrMagnitude < rSq) count++;
        }
        return count;
    }

    // Ant farthest from every player truck (at least minDistance away).
    Ant FindFarthestFromPlayers(float minDistance)
    {
        Ant best = null;
        float bestDist = minDistance;
        for (int i = 0; i < alive.Count; i++)
        {
            float d = DistanceToPlayers(alive[i].position);
            if (d > bestDist)
            {
                bestDist = d;
                best = alive[i];
            }
        }
        return best;
    }

    // ---------- Spatial grid ----------

    void RebuildGrid()
    {
        for (int i = 0; i < usedCells.Count; i++) grid[usedCells[i]].Clear();
        usedCells.Clear();

        for (int i = 0; i < alive.Count; i++)
        {
            Ant b = alive[i];
            long key = Key(Cell(b.position.x), Cell(b.position.z));
            if (!grid.TryGetValue(key, out var list))
            {
                list = new List<Ant>(4);
                grid.Add(key, list);
            }
            if (list.Count == 0) usedCells.Add(key);
            list.Add(b);
        }
    }

    static int Cell(float v) => Mathf.FloorToInt(v / CellSize);
    static long Key(int x, int z) => ((long)x << 32) | (uint)z;
}
