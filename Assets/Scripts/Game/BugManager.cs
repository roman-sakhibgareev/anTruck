using System;
using System.Collections.Generic;
using UnityEngine;

// Owns every materialized bug: pooling, movement, contact damage and death. Bugs are plain
// pooled GameObjects without colliders/rigidbodies or their own Update — one loop here moves
// them all and snaps them onto the terrain, which keeps hundreds of bugs cheap.
//
// Where bugs come from depends on HiveSettings.spawnMode:
//  * Hives — HiveSystem simulates hives/squads/packs as numbers and asks this manager to
//    materialize some of their bugs near the truck (Bug.group points at the owner).
//  * AroundPlayer — the old prototype spawner below: the map is seeded with initialBugs and a
//    "director" keeps at least N bugs within nearbyRadius of the truck, spawning on a ring.
public class BugManager : MonoBehaviour
{
    public class Bug
    {
        public int id;                  // stable entity id, new for every spawn of a pooled bug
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
        public bool feral;              // lost its group (hive destroyed): attacks until despawned
        public bool alive;
        public int index;
        public BugGroup group;
    }

    public static BugManager Instance { get; private set; }

    [Header("References")]
    public HiveSettings settings;
    public Transform player;
    public TruckEntity playerBody;
    public TruckHealth playerHealth;
    public Terrain terrain;
    public Material bugMaterial;
    public Material bugHitMaterial;
    public Material bugEyeMaterial;

    [Header("Bug")]
    public Vector3 bugSize = new Vector3(1.8f, 1.8f, 1.8f);
    public float baseHealth = 20f;
    [Tooltip("Bug health grows by this fraction of baseHealth every minute.")]
    public float healthGrowthPerMinute = 0.2f;
    public float wanderSpeed = 2f;
    public float chaseSpeed = 6.5f;
    public float chaseSpeedGrowthPerMinute = 0.3f;
    public float maxChaseSpeed = 11f;
    public float separationStrength = 5f;
    public float contactDamage = 5f;
    public float biteInterval = 1f;
    [Tooltip("Truck faster than this (m/s) crushes bugs it touches.")]
    public float roadkillSpeed = 10f;
    public int xpPerBug = 1;

    [Header("Base")]
    public Vector3 safeZoneCenter = Vector3.zero;
    [Tooltip("Bugs never enter this radius around the base centre (covers walls and gate).")]
    public float baseBlockRadius = 26f;
    [Tooltip("Truck inside this square (half size) is 'at the base': bugs lose interest.")]
    public float baseSafeHalfSize = 17f;
    public float mapMargin = 15f;

    [Header("AroundPlayer spawn mode")]
    public float aggroRadius = 30f;
    public float loseAggroRadius = 50f;
    public float noSpawnRadius = 70f;
    public int initialBugs = 300;
    public int maxBugs = 800;
    public float nearbyRadius = 90f;
    public float spawnRingMin = 55f;
    public float spawnRingMax = 80f;
    public int nearbyTargetStart = 40;
    public float nearbyTargetPerMinute = 20f;
    public int nearbyTargetMax = 300;
    public float spawnPerSecond = 20f;
    public float recycleDistance = 160f;

    const float CellSize = 4f;

    readonly List<Bug> alive = new List<Bug>();
    readonly Stack<Bug> pool = new Stack<Bug>();
    readonly Dictionary<long, List<Bug>> grid = new Dictionary<long, List<Bug>>();
    readonly List<long> usedCells = new List<long>();

    Rigidbody playerRb;
    Vector2 mapMin, mapMax;
    float spawnBudget;
    float bugRadius;
    Transform bugRoot;

    public event Action<Bug> BugKilled;

    public int AliveCount => alive.Count;
    public int FeralCount { get; private set; }
    // Truck is inside the base (or bugs are told to ignore it for debugging): no chasing, no biting.
    public bool PlayerSafe { get; private set; }
    public float BugRadius => bugRadius;
    bool LegacyMode => settings == null || settings.spawnMode == SpawnMode.AroundPlayer;
    float Minutes => GameManager.Instance != null ? GameManager.Instance.GameTime / 60f : 0f;
    bool started;

    void Awake()
    {
        Instance = this;
        playerRb = player.GetComponent<Rigidbody>();
        bugRadius = Mathf.Max(bugSize.x, bugSize.z) * 0.5f;
        bugRoot = new GameObject("Bugs").transform;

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
    public void BeginLegacySpawn()
    {
        started = true;
        if (!LegacyMode) return;
        int attempts = initialBugs * 4;
        while (alive.Count < initialBugs && attempts-- > 0)
        {
            var pos = new Vector3(UnityEngine.Random.Range(mapMin.x, mapMax.x), 0f, UnityEngine.Random.Range(mapMin.y, mapMax.y));
            if (IsValidLegacySpawn(pos)) Spawn(pos);
        }
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        if (LegacyMode && started) RunDirector(dt);
        RebuildGrid();

        Vector3 playerPos = player.position;
        PlayerSafe = (Mathf.Abs(playerPos.x - safeZoneCenter.x) < baseSafeHalfSize && Mathf.Abs(playerPos.z - safeZoneCenter.z) < baseSafeHalfSize)
            || playerHealth.IsDead || DebugOptions.BugsIgnorePlayer;
        float speed = Mathf.Min(maxChaseSpeed, chaseSpeed + chaseSpeedGrowthPerMinute * Minutes);
        float truckSpeed = playerRb != null ? playerRb.linearVelocity.magnitude : 0f;

        // Iterate backwards: a bug removed here is swap-removed with the last (already updated) one.
        for (int i = alive.Count - 1; i >= 0; i--)
            UpdateBug(alive[i], dt, playerPos, speed, truckSpeed);
    }

    void UpdateBug(Bug b, float dt, Vector3 playerPos, float speed, float truckSpeed)
    {
        Vector3 toPlayer = playerPos - b.position;
        toPlayer.y = 0f;
        float distSq = toPlayer.sqrMagnitude;

        Vector3 move;
        if (b.group != null)
        {
            move = GroupMove(b, dt, toPlayer, distSq, speed);
        }
        else if (b.feral)
        {
            float despawn = settings.materializeRadius + settings.dematerializeHysteresis;
            if (distSq > despawn * despawn)
            {
                Kill(b, false);
                return;
            }
            move = PlayerSafe ? Wander(b, dt, b.position, 15f) : toPlayer.normalized * speed;
        }
        else
        {
            move = LegacyMove(b, dt, toPlayer, distSq, speed);
        }

        if (distSq < 100f * 100f) move += Separation(b) * separationStrength;
        Vector3 previous = b.position;
        b.position += move * dt;

        if (distSq < 15f * 15f && HandleTruckContact(b, dt, truckSpeed)) return;

        KeepOutOfCircle(b, safeZoneCenter, baseBlockRadius);
        if (b.group is Hive hive) KeepOutOfCircle(b, hive.position, hive.radius + bugRadius);
        b.position.x = Mathf.Clamp(b.position.x, mapMin.x, mapMax.x);
        b.position.z = Mathf.Clamp(b.position.z, mapMin.y, mapMax.y);
        b.position.y = GroundHeight(b.position) + bugSize.y * 0.5f;

        b.velocity = (b.position - previous) / dt;
        move.y = 0f;
        if (move.sqrMagnitude > 0.01f)
            b.heading = Vector3.Slerp(b.heading, move.normalized, 10f * dt);
        b.transform.SetPositionAndRotation(b.position, Quaternion.LookRotation(b.heading));

        if (b.flashTimer > 0f)
        {
            b.flashTimer -= dt;
            if (b.flashTimer <= 0f) b.body.sharedMaterial = bugMaterial;
        }
    }

    // Hive / squad / pack bug: attack when the group is aggroed, otherwise keep formation
    // (traveling groups) or guard the anchor, running back home when too far from it.
    Vector3 GroupMove(Bug b, float dt, Vector3 toPlayer, float distSq, float speed)
    {
        BugGroup g = b.group;
        float aggro = settings.aggroRadius;
        if (!PlayerSafe && !g.aggro && distSq < aggro * aggro) g.aggro = true;
        if (g.aggro && !PlayerSafe) return toPlayer.normalized * speed;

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

        float guard = g.Kind == GroupKind.Hive ? settings.guardRadius : g.radius + 8f;
        if (toAnchor.sqrMagnitude > guard * guard * 1.3f)
        {
            b.wanderTimer = 0f;
            return toAnchor.normalized * speed;
        }
        return Wander(b, dt, g.position, guard);
    }

    Vector3 LegacyMove(Bug b, float dt, Vector3 toPlayer, float distSq, float speed)
    {
        if (PlayerSafe || distSq > loseAggroRadius * loseAggroRadius) b.chasing = false;
        else if (distSq < aggroRadius * aggroRadius) b.chasing = true;
        return b.chasing ? toPlayer.normalized * speed : Wander(b, dt, b.position, 15f);
    }

    // Slow walk to random points within 'radius' of 'center' with pauses.
    Vector3 Wander(Bug b, float dt, Vector3 center, float radius)
    {
        b.wanderTimer -= dt;
        if (b.wanderTimer <= 0f)
        {
            Vector2 r = UnityEngine.Random.insideUnitCircle * radius;
            b.wanderTarget = center + new Vector3(r.x, 0f, r.y);
            b.wanderTimer = UnityEngine.Random.Range(3f, 7f);
        }
        Vector3 toTarget = b.wanderTarget - b.position;
        toTarget.y = 0f;
        return toTarget.sqrMagnitude > 1f ? toTarget.normalized * wanderSpeed : Vector3.zero;
    }

    // Returns true if the bug died (was run over).
    bool HandleTruckContact(Bug b, float dt, float truckSpeed)
    {
        Transform t = playerBody.transform;
        Vector3 closest = playerBody.ClosestHullPoint(b.position);
        Vector3 delta = b.position - closest;
        delta.y = 0f;
        float dist = delta.magnitude;
        if (dist > bugRadius + 0.3f) return false;

        if (truckSpeed >= roadkillSpeed)
        {
            Kill(b, true);
            return true;
        }

        if (dist < bugRadius)
        {
            Vector3 normal = dist > 0.001f ? delta / dist : t.right * Mathf.Sign(Vector3.Dot(b.position - t.position, t.right) >= 0f ? 1f : -1f);
            normal.y = 0f;
            b.position = closest + normal.normalized * bugRadius;
        }

        b.biteTimer -= dt;
        if (b.biteTimer <= 0f && !PlayerSafe)
        {
            b.biteTimer = biteInterval;
            if (playerHealth != null) playerHealth.TakeDamage(contactDamage);
        }
        return false;
    }

    void KeepOutOfCircle(Bug b, Vector3 center, float radius)
    {
        Vector3 fromCenter = b.position - center;
        fromCenter.y = 0f;
        float sq = fromCenter.sqrMagnitude;
        if (sq >= radius * radius) return;
        Vector3 dir = sq > 0.001f ? fromCenter / Mathf.Sqrt(sq) : Vector3.forward;
        b.position = center + dir * radius;
        b.wanderTimer = 0f;
    }

    Vector3 Separation(Bug b)
    {
        int cx = Cell(b.position.x), cz = Cell(b.position.z);
        float minDist = bugRadius * 2f;
        float minDistSq = minDist * minDist;
        Vector3 push = Vector3.zero;
        for (int dx = -1; dx <= 1; dx++)
        for (int dz = -1; dz <= 1; dz++)
        {
            if (!grid.TryGetValue(Key(cx + dx, cz + dz), out var list)) continue;
            for (int i = 0; i < list.Count; i++)
            {
                Bug o = list[i];
                if (o == b || !o.alive) continue;
                Vector3 d = b.position - o.position;
                d.y = 0f;
                float sq = d.sqrMagnitude;
                if (sq >= minDistSq) continue;
                if (sq < 0.0001f)
                {
                    d = new Vector3(UnityEngine.Random.Range(-1f, 1f), 0f, UnityEngine.Random.Range(-1f, 1f));
                    sq = Mathf.Max(d.sqrMagnitude, 0.0001f);
                }
                float dist = Mathf.Sqrt(sq);
                push += d / dist * (minDist - dist);
            }
        }
        return push;
    }

    // ---------- Queries used by the turret ----------

    public Bug FindNearest(Vector3 from, float range) => FindNearest(from, range, null);

    // Nearest bug within 'range' (flat distance) that passes 'filter'.
    public Bug FindNearest(Vector3 from, float range, Func<Bug, bool> filter)
    {
        Bug best = null;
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

    // Bugs whose body is within 'radius' of 'center' (splash damage).
    public void QueryRadius(Vector3 center, float radius, List<Bug> results)
    {
        float reach = radius + bugRadius;
        int x0 = Cell(center.x - reach), x1 = Cell(center.x + reach);
        int z0 = Cell(center.z - reach), z1 = Cell(center.z + reach);
        for (int x = x0; x <= x1; x++)
        for (int z = z0; z <= z1; z++)
        {
            if (!grid.TryGetValue(Key(x, z), out var list)) continue;
            for (int i = 0; i < list.Count; i++)
            {
                Bug o = list[i];
                if (o.alive && (o.position - center).sqrMagnitude <= reach * reach) results.Add(o);
            }
        }
    }

    // First bug touched by a sphere of the given radius moving from 'from' to 'to'.
    public Bug SweepTest(Vector3 from, Vector3 to, float radius)
    {
        float reach = radius + bugRadius;
        int x0 = Cell(Mathf.Min(from.x, to.x) - reach), x1 = Cell(Mathf.Max(from.x, to.x) + reach);
        int z0 = Cell(Mathf.Min(from.z, to.z) - reach), z1 = Cell(Mathf.Max(from.z, to.z) + reach);
        Vector3 seg = to - from;
        float segLenSq = seg.sqrMagnitude;

        Bug best = null;
        float bestT = float.MaxValue;
        for (int x = x0; x <= x1; x++)
        for (int z = z0; z <= z1; z++)
        {
            if (!grid.TryGetValue(Key(x, z), out var list)) continue;
            for (int i = 0; i < list.Count; i++)
            {
                Bug o = list[i];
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

    public void Damage(Bug b, float amount, int sourceId = 0)
    {
        if (!b.alive) return;
        b.health -= amount;
        if (b.health <= 0f)
        {
            Kill(b, true);
            return;
        }
        if (b.group != null && !PlayerSafe) b.group.aggro = true;
        b.flashTimer = 0.08f;
        b.body.sharedMaterial = bugHitMaterial;
    }

    public float GroundHeight(Vector3 pos)
    {
        return terrain != null ? terrain.SampleHeight(pos) + terrain.transform.position.y : 0f;
    }

    // ---------- Group API used by HiveSystem ----------

    public Bug SpawnForGroup(Vector3 pos, BugGroup group, Vector3 offset)
    {
        Bug b = Spawn(pos);
        AssignGroup(b, group, offset);
        return b;
    }

    public void AssignGroup(Bug b, BugGroup group, Vector3 offset)
    {
        if (b.group != null) b.group.bugs.Remove(b);
        b.group = group;
        b.offset = offset;
        b.wanderTimer = 0f;
        group.bugs.Add(b);
    }

    // Returns the bug to the pool without touching its group's population (it goes back to
    // being "just a number" in the hive/squad).
    public void Despawn(Bug b) => Kill(b, false);

    // The bug's group is gone (e.g. hive destroyed): it keeps attacking on its own.
    public void MakeFeral(Bug b)
    {
        if (!b.alive || b.feral) return;
        if (b.group != null) b.group.bugs.Remove(b);
        b.group = null;
        b.feral = true;
        FeralCount++;
    }

    // ---------- AroundPlayer spawning ----------

    void RunDirector(float dt)
    {
        int target = Mathf.Min(nearbyTargetMax, Mathf.RoundToInt(nearbyTargetStart + nearbyTargetPerMinute * Minutes));
        int nearby = CountWithin(player.position, nearbyRadius);
        if (nearby >= target)
        {
            spawnBudget = 0f;
            return;
        }

        spawnBudget += spawnPerSecond * dt;
        while (spawnBudget >= 1f && nearby < target)
        {
            spawnBudget -= 1f;
            if (!TrySpawnNearPlayer()) break;
            nearby++;
        }
    }

    bool TrySpawnNearPlayer()
    {
        for (int attempt = 0; attempt < 10; attempt++)
        {
            float angle = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
            float radius = UnityEngine.Random.Range(spawnRingMin, spawnRingMax);
            Vector3 pos = player.position + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
            if (!IsValidLegacySpawn(pos)) continue;

            if (alive.Count >= maxBugs)
            {
                Bug far = FindFarthest(player.position, recycleDistance);
                if (far == null) return false;
                Kill(far, false);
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

    Bug Spawn(Vector3 pos)
    {
        Bug b = pool.Count > 0 ? pool.Pop() : CreateBug();
        pos.y = GroundHeight(pos) + bugSize.y * 0.5f;
        b.id = EntityIds.Next();
        b.position = pos;
        b.velocity = Vector3.zero;
        b.heading = Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f) * Vector3.forward;
        b.wanderTarget = pos;
        b.wanderTimer = UnityEngine.Random.Range(0f, 3f);
        b.health = baseHealth * (1f + healthGrowthPerMinute * Minutes);
        b.biteTimer = 0f;
        b.flashTimer = 0f;
        b.chasing = false;
        b.feral = false;
        b.group = null;
        b.alive = true;
        b.body.sharedMaterial = bugMaterial;
        b.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(b.heading));
        b.transform.gameObject.SetActive(true);
        b.index = alive.Count;
        alive.Add(b);
        return b;
    }

    // byPlayer: the truck killed it (reward + population loss). Otherwise it is only despawned.
    void Kill(Bug b, bool byPlayer)
    {
        if (!b.alive) return;
        b.alive = false;
        b.transform.gameObject.SetActive(false);

        int last = alive.Count - 1;
        Bug moved = alive[last];
        alive[b.index] = moved;
        moved.index = b.index;
        alive.RemoveAt(last);
        pool.Push(b);

        if (b.group != null)
        {
            b.group.bugs.Remove(b);
            if (byPlayer) b.group.population--;
            b.group = null;
        }
        if (b.feral)
        {
            b.feral = false;
            FeralCount--;
        }

        if (byPlayer) BugKilled?.Invoke(b);
    }

    Bug CreateBug()
    {
        var root = new GameObject("Bug").transform;
        root.SetParent(bugRoot, false);

        var body = CreatePart(PrimitiveType.Cube, "Body", root, Vector3.zero, bugSize, bugMaterial);
        float eyeY = bugSize.y * 0.2f;
        float eyeZ = bugSize.z * 0.5f;
        Vector3 eyeSize = Vector3.one * bugSize.x * 0.22f;
        CreatePart(PrimitiveType.Cube, "EyeL", root, new Vector3(-bugSize.x * 0.25f, eyeY, eyeZ), eyeSize, bugEyeMaterial);
        CreatePart(PrimitiveType.Cube, "EyeR", root, new Vector3(bugSize.x * 0.25f, eyeY, eyeZ), eyeSize, bugEyeMaterial);

        return new Bug { transform = root, body = body };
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

    Bug FindFarthest(Vector3 from, float minDistance)
    {
        Bug best = null;
        float bestSq = minDistance * minDistance;
        for (int i = 0; i < alive.Count; i++)
        {
            Vector3 d = alive[i].position - from;
            d.y = 0f;
            float sq = d.sqrMagnitude;
            if (sq > bestSq)
            {
                bestSq = sq;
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
            Bug b = alive[i];
            long key = Key(Cell(b.position.x), Cell(b.position.z));
            if (!grid.TryGetValue(key, out var list))
            {
                list = new List<Bug>(4);
                grid.Add(key, list);
            }
            if (list.Count == 0) usedCells.Add(key);
            list.Add(b);
        }
    }

    static int Cell(float v) => Mathf.FloorToInt(v / CellSize);
    static long Key(int x, int z) => ((long)x << 32) | (uint)z;
}
