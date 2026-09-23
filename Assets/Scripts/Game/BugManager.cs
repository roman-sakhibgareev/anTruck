using System;
using System.Collections.Generic;
using UnityEngine;

// Owns every bug: spawning, movement, contact damage and death. Bugs are plain pooled
// GameObjects without colliders/rigidbodies or their own Update — one loop here moves them
// all and snaps them onto the terrain, which keeps hundreds of bugs cheap.
//
// Spawning:
//  * At start the map is seeded with initialBugs scattered everywhere except near the base.
//  * A spawn "director" keeps at least N bugs within nearbyRadius of the truck, spawning the
//    missing ones on a ring (spawnRingMin..spawnRingMax) around it — outside the turret range,
//    mostly off screen. N grows over time, so the pressure ramps up.
//  * Total bugs are capped by maxBugs; at the cap, bugs far from the truck get recycled.
//  * Nothing spawns within noSpawnRadius of the base and bugs never enter baseBlockRadius.
public class BugManager : MonoBehaviour
{
    public class Bug
    {
        public Transform transform;
        public Renderer body;
        public Vector3 position;
        public Vector3 heading = Vector3.forward;
        public Vector3 wanderTarget;
        public float wanderTimer;
        public float health;
        public float biteTimer;
        public float flashTimer;
        public bool chasing;
        public bool alive;
        public int index;
    }

    public static BugManager Instance { get; private set; }

    [Header("References")]
    public Transform player;
    public BoxCollider playerBody;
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
    public float aggroRadius = 30f;
    public float loseAggroRadius = 50f;
    public float separationStrength = 5f;
    public float contactDamage = 5f;
    public float biteInterval = 1f;
    [Tooltip("Truck faster than this (m/s) crushes bugs it touches.")]
    public float roadkillSpeed = 10f;
    public int xpPerBug = 1;

    [Header("Spawning")]
    public Vector3 safeZoneCenter = Vector3.zero;
    public float noSpawnRadius = 70f;
    public float baseBlockRadius = 24f;
    public float mapMargin = 15f;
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
    float Minutes => Time.timeSinceLevelLoad / 60f;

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

    void Start()
    {
        int attempts = initialBugs * 4;
        while (alive.Count < initialBugs && attempts-- > 0)
        {
            var pos = new Vector3(UnityEngine.Random.Range(mapMin.x, mapMax.x), 0f, UnityEngine.Random.Range(mapMin.y, mapMax.y));
            if (IsValidSpawn(pos)) Spawn(pos);
        }
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        RunDirector(dt);
        RebuildGrid();

        Vector3 playerPos = player.position;
        Vector3 playerFromBase = playerPos - safeZoneCenter;
        playerFromBase.y = 0f;
        bool playerSafe = playerFromBase.sqrMagnitude < baseBlockRadius * baseBlockRadius;
        float speed = Mathf.Min(maxChaseSpeed, chaseSpeed + chaseSpeedGrowthPerMinute * Minutes);
        float truckSpeed = playerRb != null ? playerRb.linearVelocity.magnitude : 0f;

        // Iterate backwards: a bug killed here is swap-removed with the last (already updated) one.
        for (int i = alive.Count - 1; i >= 0; i--)
            UpdateBug(alive[i], dt, playerPos, playerSafe, speed, truckSpeed);
    }

    void UpdateBug(Bug b, float dt, Vector3 playerPos, bool playerSafe, float speed, float truckSpeed)
    {
        Vector3 toPlayer = playerPos - b.position;
        toPlayer.y = 0f;
        float distSq = toPlayer.sqrMagnitude;

        if (playerSafe || distSq > loseAggroRadius * loseAggroRadius) b.chasing = false;
        else if (distSq < aggroRadius * aggroRadius) b.chasing = true;

        Vector3 move = Vector3.zero;
        if (b.chasing)
        {
            move = toPlayer.normalized * speed;
        }
        else
        {
            b.wanderTimer -= dt;
            if (b.wanderTimer <= 0f)
            {
                Vector2 r = UnityEngine.Random.insideUnitCircle * 15f;
                b.wanderTarget = b.position + new Vector3(r.x, 0f, r.y);
                b.wanderTimer = UnityEngine.Random.Range(3f, 7f);
            }
            Vector3 toTarget = b.wanderTarget - b.position;
            toTarget.y = 0f;
            if (toTarget.sqrMagnitude > 1f) move = toTarget.normalized * wanderSpeed;
        }

        if (distSq < 100f * 100f) move += Separation(b) * separationStrength;
        b.position += move * dt;

        if (distSq < 15f * 15f && HandleTruckContact(b, dt, truckSpeed)) return;

        KeepOutOfBase(b);
        b.position.x = Mathf.Clamp(b.position.x, mapMin.x, mapMax.x);
        b.position.z = Mathf.Clamp(b.position.z, mapMin.y, mapMax.y);
        b.position.y = GroundHeight(b.position) + bugSize.y * 0.5f;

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

    // Returns true if the bug died (was run over).
    bool HandleTruckContact(Bug b, float dt, float truckSpeed)
    {
        Transform t = playerBody.transform;
        Vector3 half = playerBody.size * 0.5f;
        Vector3 local = t.InverseTransformPoint(b.position) - playerBody.center;
        Vector3 clamped = new Vector3(
            Mathf.Clamp(local.x, -half.x, half.x),
            Mathf.Clamp(local.y, -half.y, half.y),
            Mathf.Clamp(local.z, -half.z, half.z));
        Vector3 closest = t.TransformPoint(clamped + playerBody.center);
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
            Vector3 normal = dist > 0.001f ? delta / dist : t.right * Mathf.Sign(local.x == 0f ? 1f : local.x);
            normal.y = 0f;
            b.position = closest + normal.normalized * bugRadius;
        }

        b.biteTimer -= dt;
        if (b.biteTimer <= 0f)
        {
            b.biteTimer = biteInterval;
            if (playerHealth != null) playerHealth.TakeDamage(contactDamage);
        }
        return false;
    }

    void KeepOutOfBase(Bug b)
    {
        Vector3 fromBase = b.position - safeZoneCenter;
        fromBase.y = 0f;
        float sq = fromBase.sqrMagnitude;
        if (sq >= baseBlockRadius * baseBlockRadius) return;
        Vector3 dir = sq > 0.001f ? fromBase / Mathf.Sqrt(sq) : Vector3.forward;
        b.position = safeZoneCenter + dir * baseBlockRadius;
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

    public Bug FindNearest(Vector3 from, float range)
    {
        Bug best = null;
        float bestSq = range * range;
        for (int i = 0; i < alive.Count; i++)
        {
            Vector3 d = alive[i].position - from;
            d.y = 0f;
            float sq = d.sqrMagnitude;
            if (sq < bestSq)
            {
                bestSq = sq;
                best = alive[i];
            }
        }
        return best;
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

    public void Damage(Bug b, float amount)
    {
        if (!b.alive) return;
        b.health -= amount;
        if (b.health <= 0f)
        {
            Kill(b, true);
            return;
        }
        b.flashTimer = 0.08f;
        b.body.sharedMaterial = bugHitMaterial;
    }

    public float GroundHeight(Vector3 pos)
    {
        return terrain != null ? terrain.SampleHeight(pos) + terrain.transform.position.y : 0f;
    }

    // ---------- Spawning ----------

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
            if (!IsValidSpawn(pos)) continue;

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

    bool IsValidSpawn(Vector3 pos)
    {
        if (pos.x < mapMin.x || pos.x > mapMax.x || pos.z < mapMin.y || pos.z > mapMax.y) return false;
        Vector3 fromBase = pos - safeZoneCenter;
        fromBase.y = 0f;
        return fromBase.sqrMagnitude >= noSpawnRadius * noSpawnRadius;
    }

    void Spawn(Vector3 pos)
    {
        Bug b = pool.Count > 0 ? pool.Pop() : CreateBug();
        pos.y = GroundHeight(pos) + bugSize.y * 0.5f;
        b.position = pos;
        b.heading = Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f) * Vector3.forward;
        b.wanderTarget = pos;
        b.wanderTimer = UnityEngine.Random.Range(0f, 3f);
        b.health = baseHealth * (1f + healthGrowthPerMinute * Minutes);
        b.biteTimer = 0f;
        b.flashTimer = 0f;
        b.chasing = false;
        b.alive = true;
        b.body.sharedMaterial = bugMaterial;
        b.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(b.heading));
        b.transform.gameObject.SetActive(true);
        b.index = alive.Count;
        alive.Add(b);
    }

    void Kill(Bug b, bool rewarded)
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

        if (rewarded) BugKilled?.Invoke(b);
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
