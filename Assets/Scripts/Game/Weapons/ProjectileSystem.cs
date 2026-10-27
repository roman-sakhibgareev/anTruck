using System.Collections.Generic;
using UnityEngine;

// All weapon projectiles in flight (pooled). Projectiles are real: they fly straight from the
// muzzle and can miss. Each step sweeps against ants and the ground — never
// against trucks, so a truck can't shoot itself (or another truck). Also owns the simple
// effects: muzzle flashes, tracers (the projectile visual) and shell bursts.
public class ProjectileSystem : MonoBehaviour
{
    public static ProjectileSystem Instance { get; private set; }

    public AntManager ants;
    public AnthillSystem anthills;
    public Material tracerMaterial;
    public Material flashMaterial;
    public Material explosionMaterial;
    public float projectileRadius = 0.15f;

    class Projectile
    {
        public int id;
        public int ownerId;
        public WeaponDefinition weapon;
        public Transform visual;
        public GameObject model;     // pool key: null = tracer box
        public Vector3 position;
        public Vector3 velocity;
        public float traveled;
        public float maxDistance;
        public float damage;
        public AmmoType ammo;
        public bool crit;                          // rolled a crit (only for the damage number's colour)
        public float splash;                      // burst radius: the weapon's own, or the explosive ammo's
        public int pierceLeft;                     // ants still to fly through
        public readonly List<int> hitIds = new List<int>();   // ants already passed through
        public Renderer[] renderers;
        public AmmoType tinted;                    // ammo the visual is currently coloured for
        public Vector3 baseScale;                  // model visual's own scale (set on first use)
        public bool freePierce;                   // piercing by the weapon's own chance, not by a pack
    }

    // A free piercing shot shows as a brighter, bigger tracer.
    const float FreePierceScale = 1.6f;

    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    static readonly int ColorId = Shader.PropertyToID("_Color");
    static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
    MaterialPropertyBlock tintBlock;   // created on first use: Unity objects can't be made in a MonoBehaviour field initializer

    // Special rounds glow in their colour; pooled visuals are recoloured only when the kind changes.
    void TintProjectile(Projectile p)
    {
        if (p.renderers == null) p.renderers = p.visual.GetComponentsInChildren<Renderer>();
        if (p.tinted == p.ammo) return;
        p.tinted = p.ammo;
        if (p.ammo == AmmoType.Standard && !p.freePierce)
        {
            foreach (var r in p.renderers) r.SetPropertyBlock(null);
            return;
        }
        // A free pierce on plain ammo glows piercing-white; on other packs the pack colour stays and only the size shows it.
        Color c = AmmoInfo.Tint(p.ammo == AmmoType.Standard ? AmmoType.Piercing : p.ammo);
        if (tintBlock == null) tintBlock = new MaterialPropertyBlock();
        tintBlock.Clear();
        tintBlock.SetColor(BaseColorId, c);
        tintBlock.SetColor(ColorId, c);
        tintBlock.SetColor(EmissionId, c * 2f);
        foreach (var r in p.renderers) r.SetPropertyBlock(tintBlock);
    }

    class Effect
    {
        public Transform transform;
        public float age;
        public float life;
        public float size;
        public bool grows;      // explosion: grows then shrinks; flash: shrinks
    }

    readonly List<Projectile> flying = new List<Projectile>();
    readonly Dictionary<EntityId, Stack<Projectile>> projectilePools = new Dictionary<EntityId, Stack<Projectile>>();
    readonly List<Effect> effects = new List<Effect>();
    readonly Stack<Transform> flashPool = new Stack<Transform>();
    readonly Stack<Transform> explosionPool = new Stack<Transform>();
    readonly List<AntManager.Ant> splashHits = new List<AntManager.Ant>();
    Transform root;
    readonly RaycastHit[] rayBuffer = new RaycastHit[16];

    // Shots damage the player's own base walls, gate and towers.
    public static bool FriendlyFire
    {
        get => PlayerPrefs.GetInt("weapons.friendlyFire", 1) != 0;
        set { PlayerPrefs.SetInt("weapons.friendlyFire", value ? 1 : 0); PlayerPrefs.Save(); }
    }

    public int FlyingCount => flying.Count;

    void Awake()
    {
        Instance = this;
        root = new GameObject("Projectiles").transform;
    }

    // One projectile. 'damage' is before distance falloff.
    // Explosive ammo radius card ("Радиус взрыва") of the firing truck; 1 for towers.
    static float BlastMultiplier(int ownerId)
    {
        var truck = ownerId != 0 ? TruckEntity.Find(ownerId) : null;
        return truck != null && truck.Ammo != null ? truck.Ammo.ExplosionRadiusMultiplier : 1f;
    }

    public int Fire(WeaponDefinition weapon, int ownerId, Vector3 origin, Vector3 direction, float damage, float range, AmmoType ammo = AmmoType.Standard, bool crit = false, bool freePierce = false)
    {
        GameObject model = weapon.projectileModel;
        Projectile p = null;
        if (projectilePools.TryGetValue(PoolKey(model), out var pool) && pool.Count > 0) p = pool.Pop();
        if (p == null) p = new Projectile { model = model, visual = model != null ? CreateModel(model) : CreateTracer() };
        p.ammo = ammo;
        p.crit = crit;
        p.splash = ammo == AmmoType.Explosive ? Mathf.Max(weapon.splashRadius, AmmoInfo.ExplosiveRadius) * BlastMultiplier(ownerId) : weapon.splashRadius;
        // A free piercing shot (WeaponDefinition.piercingChance) passes one ant like a piercing pack round, without using a pack.
        // Explosive rounds burst instead of piercing, so the free pierce is wasted on them.
        p.freePierce = freePierce && ammo != AmmoType.Explosive && ammo != AmmoType.Piercing;
        p.pierceLeft = ammo == AmmoType.Piercing || p.freePierce ? AmmoInfo.PierceTargets : 0;
        p.hitIds.Clear();
        p.tinted = (AmmoType)(-1);   // force a recolour: the same pooled visual may be a free pierce this time and not last time
        TintProjectile(p);
        if (model != null) p.visual.localScale = (p.baseScale == Vector3.zero ? (p.baseScale = p.visual.localScale) : p.baseScale) * (p.freePierce ? FreePierceScale : 1f);
        p.id = EntityIds.Next();
        p.ownerId = ownerId;
        p.weapon = weapon;
        p.position = origin;
        p.velocity = direction.normalized * weapon.projectileSpeed;
        p.traveled = 0f;
        p.maxDistance = range * 1.1f;
        p.damage = damage;
        PlaceTracer(p);
        if (ammo == AmmoType.Electric || ammo == AmmoType.Fire) AmmoVfx.Muzzle(origin, direction.normalized, ammo);
        p.visual.gameObject.SetActive(true);
        flying.Add(p);
        return p.id;
    }

    public void MuzzleFlash(Vector3 position, Vector3 forward, float size)
    {
        Transform t = flashPool.Count > 0 ? flashPool.Pop() : CreateSphere("MuzzleFlash", flashMaterial);
        t.position = position + forward * size * 0.3f;
        t.rotation = Quaternion.LookRotation(forward);
        t.gameObject.SetActive(true);
        effects.Add(new Effect { transform = t, life = 0.06f, size = size });
    }

    // Is a round in flight heading for 'pos' (its line passes within 'radius', still ahead of the
    // round, with at least 'minTime' s to go)? 'side' = which way off that line (+1 left of the
    // round's direction, -1 right) is the nearer way out; 'escape' = that way as a flat unit vector
    // (perpendicular to the round's line). Ants use it to dodge real shots.
    public static bool Incoming(Vector3 pos, float radius, float liveTime, out Vector3 escape)
    {
        escape = Vector3.zero;
        float best = float.MaxValue;
        float now = Time.time;
        for (int i = 0; i < aimLineCount; i++)
        {
            ref AimLine l = ref aimLines[i];
            if (now - l.time > liveTime) continue;
            float tx = pos.x - l.origin.x, tz = pos.z - l.origin.z;
            float along = tx * l.dir.x + tz * l.dir.z;
            if (along < 0f || along > l.range) continue;
            float lateral = tx * -l.dir.z + tz * l.dir.x;     // + = ant is left of the line
            if (Mathf.Abs(lateral) >= radius || along >= best) continue;
            best = along;                                      // the nearest line decides
            escape = new Vector3(-l.dir.z, 0f, l.dir.x) * (lateral >= 0f ? 1f : -1f);
        }
        return best < float.MaxValue;
    }

    // Where a truck weapon is shooting: one flat line per weapon (muzzle, barrel direction),
    // refreshed by every shot. Ants dodge these lines, not individual rounds (cheap: O(weapons)).
    struct AimLine { public int key; public Vector3 origin, dir; public float range, time; }
    static readonly AimLine[] aimLines = new AimLine[16];
    static int aimLineCount;

    public static void NoteShot(int weaponKey, Vector3 origin, Vector3 forward, float range)
    {
        Vector3 d = forward; d.y = 0f;
        if (d.sqrMagnitude < 1e-4f) return;
        int slot = -1;
        for (int i = 0; i < aimLineCount; i++) if (aimLines[i].key == weaponKey) { slot = i; break; }
        if (slot < 0)
        {
            if (aimLineCount >= aimLines.Length) return;
            slot = aimLineCount++;
        }
        aimLines[slot] = new AimLine { key = weaponKey, origin = origin, dir = d.normalized, range = range, time = Time.time };
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        UpdateProjectiles(dt);
        UpdateEffects(dt);
    }

    void UpdateProjectiles(float dt)
    {
        for (int i = flying.Count - 1; i >= 0; i--)
        {
            Projectile p = flying[i];
            Vector3 from = p.position;
            Vector3 step = p.velocity * dt;
            float stepLength = step.magnitude;
            bool expired = p.traveled + stepLength >= p.maxDistance;
            if (expired) step *= Mathf.Max(0f, p.maxDistance - p.traveled) / Mathf.Max(stepLength, 1e-5f);
            Vector3 to = from + step;

            AntManager.Ant hitAnt = ants.SweepTest(from, to, projectileRadius);
            // An ant the round already went through can't stop it again while it is still inside it.
            if (hitAnt != null && p.hitIds.Count > 0 && p.hitIds.Contains(hitAnt.id)) hitAnt = null;
            // The anthill dome stops a shot that reaches it before any ant does.
            float hillT = 1f;
            Anthill hitHill = anthills != null ? anthills.SweepHills(from, to, out hillT) : null;
            if (hitHill != null && hitAnt != null)
            {
                float antDistance = Vector3.Distance(from, ClosestOnSegment(from, to, hitAnt.AimPoint));
                if (antDistance <= hillT * stepLength) hitHill = null;
                else hitAnt = null;
            }
            // A shield ant wall in front of the hill covers what is behind its discs.
            Anthill hitWall = null;
            AntManager.Ant hitDisc = null;
            float wallT = 1f;
            if (anthills != null)
            {
                hitWall = anthills.SweepWalls(from, to, out wallT, out hitDisc);
                if (hitWall != null)
                {
                    float wallDist = wallT * stepLength;
                    float antDist = hitAnt != null ? Vector3.Distance(from, ClosestOnSegment(from, to, hitAnt.AimPoint)) : float.MaxValue;
                    float hillDist = hitHill != null ? hillT * stepLength : float.MaxValue;
                    if (wallDist <= antDist && wallDist <= hillDist) { hitAnt = null; hitHill = null; }
                    else hitWall = null;
                }
            }
            float ground = ants.GroundHeight(to);
            bool hitGround = hitAnt == null && hitHill == null && hitWall == null && to.y < ground;

            // Solid scenery (houses, trunks) stops a shot that reaches it before anything else.
            RaycastHit sceneryHit = default;
            bool hitScenery = false;
            bool solid = stepLength > 1e-4f && Physics.Linecast(from, to, out sceneryHit, 1 << MapLayers.Scenery, QueryTriggerInteraction.Ignore);
            // Base walls, gate and towers are not on the scenery layer.
            BaseStructure hitStructure = null;
            if (stepLength > 1e-4f && BaseDefense.Instance != null && BaseDefense.Instance.Raycast(from, to, out RaycastHit baseHit, out BaseStructure structure, p.ownerId)
                && (!solid || baseHit.distance < sceneryHit.distance)) { sceneryHit = baseHit; solid = true; hitStructure = structure; }
            // The hangar is built from plain colliders on the default layer (trucks share it, so filter by parent).
            if (stepLength > 1e-4f)
            {
                int n = Physics.RaycastNonAlloc(from, step / stepLength, rayBuffer, stepLength, ~0, QueryTriggerInteraction.Ignore);
                for (int k = 0; k < n; k++)
                {
                    if (rayBuffer[k].collider.GetComponentInParent<Hangar>() == null) continue;
                    if (solid && rayBuffer[k].distance >= sceneryHit.distance) continue;
                    sceneryHit = rayBuffer[k]; solid = true; hitStructure = null;
                }
            }
            // Props without a collider (bushes, gates, low things) are tested against their footprint boxes.
            DestructibleChunk softChunk = null; int softIndex = -1;
            if (stepLength > 1e-4f && MapDestructibles.SegmentHit(from, to, out float softDist, out var sc, out int si)
                && (!solid || softDist < sceneryHit.distance))
            {
                Vector3 sdir = (to - from).normalized;
                sceneryHit = new RaycastHit { point = from + sdir * softDist, normal = -sdir, distance = softDist };
                solid = true; hitStructure = null; softChunk = sc; softIndex = si;
            }
            if (solid)
            {
                float sceneryDist = sceneryHit.distance;
                float otherDist = hitAnt != null ? Vector3.Distance(from, ClosestOnSegment(from, to, hitAnt.AimPoint))
                    : hitHill != null ? hillT * stepLength : hitWall != null ? wallT * stepLength : hitGround ? stepLength : float.MaxValue;
                hitScenery = sceneryDist < otherDist;
                if (hitScenery) { hitAnt = null; hitHill = null; hitWall = null; hitGround = false; }
            }

            if (hitAnt != null || hitHill != null || hitWall != null || hitGround || hitScenery || expired)
            {
                Vector3 impact = hitScenery ? sceneryHit.point
                    : hitAnt != null ? ClosestOnSegment(from, to, hitAnt.AimPoint)
                    : hitHill != null ? Vector3.Lerp(from, to, hillT)
                    : hitWall != null ? Vector3.Lerp(from, to, wallT)
                    : hitGround ? new Vector3(to.x, ground, to.z) : to;
                float distance = p.traveled + Vector3.Distance(from, impact);
                float damage = p.damage * p.weapon.Falloff(distance);

                if (p.splash > 0f)
                {
                    Explode(p, impact, damage);
                    if (hitScenery && hitStructure != null && FriendlyFire) WorldActions.ApplyDamage(hitStructure.id, damage, p.ownerId);
                    if (hitScenery)
                        ImpactFx.Hit(impact, sceneryHit.normal, p.velocity.normalized, ImpactFx.Surface.Hill, 1f);
                    // (the blast itself already reached the heaps: SplashHills)
                    else if (hitGround || hitHill != null)
                        ImpactFx.Hit(impact, Vector3.up, p.velocity.normalized, hitHill != null ? ImpactFx.Surface.Hill : ImpactFx.Surface.Ground, 1f);
                }
                else if (hitWall != null)
                {
                    anthills.WallHit(hitWall, hitDisc, damage, p.ownerId);
                    Sfx.Play(Sfx.Id.Hit, impact, 0.8f, 0.55f);
                    Vector3 dir = p.velocity.normalized;
                    ImpactFx.Hit(impact, -dir, dir, ImpactFx.Surface.Hill, Mathf.Clamp01(damage / 40f));
                }
                else if (hitAnt != null)
                {
                    DamageNumbersFx.CritContext = p.crit;
                    WorldActions.ApplyDamage(hitAnt.id, damage, p.ownerId);
                    DamageNumbersFx.CritContext = false;
                    Blood.Hit(impact, p.velocity, damage, !hitAnt.alive);
                    Sfx.Play(Sfx.Id.Hit, impact);
                    if (p.ammo == AmmoType.Poison || p.ammo == AmmoType.Fire) ants.ApplyStatus(hitAnt, p.ammo, p.ownerId);
                    if (p.ammo == AmmoType.Frozen) ants.ApplyStatus(hitAnt, p.ammo, p.ownerId);
                    if (p.ammo == AmmoType.Electric) ants.Shock(hitAnt, damage, p.ownerId);
                    if (p.pierceLeft > 0 && !expired)
                    {
                        // Through the ant and on: step past its body so the next sweep starts behind it.
                        p.pierceLeft--;
                        p.hitIds.Add(hitAnt.id);
                        Vector3 dir = p.velocity.normalized;
                        p.position = impact + dir * (hitAnt.Radius + projectileRadius);
                        p.traveled += Vector3.Distance(from, p.position);
                        PlaceTracer(p);
                        continue;
                    }
                }
                else if (hitHill != null)
                {
                    DamageNumbersFx.Show(hitHill.id, impact + Vector3.up * 1.5f, damage, DamageNumbersFx.Kind.Normal, p.crit);
                    WorldActions.ApplyDamage(hitHill.id, damage, p.ownerId);
                    Sfx.Play(Sfx.Id.Hit, impact, 0.7f, 0.7f);
                    Vector3 dir = p.velocity.normalized;
                    ImpactFx.Hit(impact, (-dir + Vector3.up).normalized, dir, ImpactFx.Surface.Hill, Mathf.Clamp01(damage / 40f));
                }
                else if (hitScenery)
                {
                    var mound = hitStructure == null && sceneryHit.collider != null ? sceneryHit.collider.GetComponentInParent<AntMound>() : null;
                    if (mound != null) mound.Damage(damage * Difficulty.PlayerDamage(p.ownerId));
                    if (hitStructure != null && FriendlyFire) WorldActions.ApplyDamage(hitStructure.id, damage, p.ownerId);
                    Vector3 dir = p.velocity.normalized;
                    if (softChunk != null) MapDestructibles.ShotRecord(softChunk, softIndex, p.weapon.CaliberMm, dir);
                    else if (mound == null && hitStructure == null) MapDestructibles.Shot(impact, p.weapon.CaliberMm, dir);
                    ImpactFx.Hit(impact, sceneryHit.normal, dir, ImpactFx.Surface.Hill, Mathf.Clamp01(damage / 40f));
                    Sfx.Play(Sfx.Id.Hit, impact, 0.6f, 0.9f);
                }
                else if (hitGround)
                {
                    Vector3 dir = p.velocity.normalized;
                    ImpactFx.Hit(impact, Vector3.up, dir, ImpactFx.Surface.Ground, Mathf.Clamp01(damage / 40f));
                }
                Release(i);
                continue;
            }

            p.position = to;
            p.traveled += stepLength;
            PlaceTracer(p);
        }
    }

    // Shell burst: full damage to every ant within the splash radius.
    void Explode(Projectile p, Vector3 point, float damage)
    {
        float radius = p.splash;
        splashHits.Clear();
        ants.QueryRadius(point, radius, splashHits);
        AntManager.ExplosiveDamage = true;
        DamageNumbersFx.Context = DamageNumbersFx.Kind.Explosion;
        foreach (var b in splashHits)
        {
            WorldActions.ApplyDamage(b.id, damage, p.ownerId);
            Vector3 away = b.AimPoint - point;
            away.y = Mathf.Max(away.y, 0.3f);
            Blood.Hit(b.AimPoint, away, damage, !b.alive);
            // Shell bursts carry the pack's status too (poison / fire / cold / shock on every ant in the blast).
            if (p.ammo == AmmoType.Poison || p.ammo == AmmoType.Fire || p.ammo == AmmoType.Frozen) ants.ApplyStatus(b, p.ammo, p.ownerId);
            else if (p.ammo == AmmoType.Electric) ants.Shock(b, damage, p.ownerId);
        }
        AntManager.ExplosiveDamage = false;
        DamageNumbersFx.Context = DamageNumbersFx.Kind.Normal;
        Sfx.Play(Sfx.Id.Explosion, point, Mathf.Clamp(0.5f + radius * 0.15f, 0.5f, 1.2f));
        if (anthills != null) anthills.SplashHills(point, radius, damage, p.ownerId);
        MapDestructibles.Blast(point, radius, p.weapon.CaliberMm, p.ammo == AmmoType.Explosive ? 4f : 1.5f);
        MapGrass.Clear(point, radius);

        Transform t = explosionPool.Count > 0 ? explosionPool.Pop() : CreateSphere("Burst", explosionMaterial);
        t.position = point;
        t.gameObject.SetActive(true);
        effects.Add(new Effect { transform = t, life = 0.3f, size = radius * 2f, grows = true });
    }

    void PlaceTracer(Projectile p)
    {
        if (p.model != null)
        {
            // Blender model: centred on the projectile, nose along local +Y (see Docs/Design/PROJECTILE_MODELS.md).
            Vector3 d = p.velocity.normalized;
            p.visual.SetPositionAndRotation(p.position, Quaternion.LookRotation(d) * ModelToFlight);
            return;
        }
        // Tail of the tracer at the projectile, pointing along the flight.
        Vector3 dir = p.velocity.normalized;
        float length = Mathf.Min(p.weapon.tracerLength, p.traveled + 0.01f);
        float k = p.freePierce ? FreePierceScale : 1f;
        length *= k;
        p.visual.localScale = new Vector3(p.weapon.tracerWidth * k, p.weapon.tracerWidth * k, length);
        p.visual.SetPositionAndRotation(p.position - dir * (length * 0.5f), Quaternion.LookRotation(dir));
    }

    void Release(int index)
    {
        Projectile p = flying[index];
        p.visual.gameObject.SetActive(false);
        EntityId key = PoolKey(p.model);
        if (!projectilePools.TryGetValue(key, out var pool)) projectilePools[key] = pool = new Stack<Projectile>();
        pool.Push(p);
        flying[index] = flying[flying.Count - 1];
        flying.RemoveAt(flying.Count - 1);
    }

    void UpdateEffects(float dt)
    {
        for (int i = effects.Count - 1; i >= 0; i--)
        {
            Effect e = effects[i];
            e.age += dt;
            float t = e.age / e.life;
            if (t >= 1f)
            {
                e.transform.gameObject.SetActive(false);
                (e.grows ? explosionPool : flashPool).Push(e.transform);
                effects[i] = effects[effects.Count - 1];
                effects.RemoveAt(effects.Count - 1);
                continue;
            }
            float scale = e.grows ? e.size * Mathf.Sin(Mathf.Min(1f, t * 1.4f) * Mathf.PI * 0.5f) * (1f - t * t) + 0.01f : e.size * (1f - t);
            e.transform.localScale = e.grows ? Vector3.one * scale : new Vector3(scale * 0.7f, scale * 0.7f, scale * 1.6f);
        }
    }

    // 0 = tracer box.
    static EntityId PoolKey(GameObject model) => model != null ? model.GetEntityId() : default;
    static readonly Quaternion ModelToFlight = Quaternion.Euler(90f, 0f, 0f);   // local +Y -> forward

    Transform CreateModel(GameObject prefab)
    {
        var go = Instantiate(prefab, root);
        go.name = prefab.name;
        foreach (var c in go.GetComponentsInChildren<Collider>()) Destroy(c);
        foreach (var r in go.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return go.transform;
    }

    Transform CreateTracer()
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = "Tracer";
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(root, false);
        var r = go.GetComponent<Renderer>();
        r.sharedMaterial = tracerMaterial;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return go.transform;
    }

    Transform CreateSphere(string name, Material material)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = name;
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(root, false);
        var r = go.GetComponent<Renderer>();
        r.sharedMaterial = material;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return go.transform;
    }

    static Vector3 ClosestOnSegment(Vector3 a, Vector3 b, Vector3 p)
    {
        Vector3 ab = b - a;
        float len = ab.sqrMagnitude;
        float t = len > 0f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / len) : 0f;
        return a + ab * t;
    }
}
