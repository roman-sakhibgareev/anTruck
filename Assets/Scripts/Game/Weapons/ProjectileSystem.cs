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
        public readonly List<AntManager.Ant> dragged = new List<AntManager.Ant>();
        public readonly List<int> draggedIds = new List<int>();   // cannonball: ants it carries along (SHIP_CANNON.md)
        public Renderer[] renderers;
        public AmmoType tinted;                    // ammo the visual is currently coloured for
        public Vector3 baseScale;                  // model visual's own scale (set on first use)
        public bool freePierce;                   // piercing by the weapon's own chance, not by a pack
        public bool cardPierce;                   // super card bypasses shield discs
        public float age;                          // rockets: seconds in flight
        public AntManager.Ant target;              // guided rockets: the ant they steer at
        public int targetId;
        public bool assigned;                      // guided rockets: launched at a chosen target (else a free, short-range seeker)
        public bool lost;                          // guided rockets: lock broken by a too-hard turn, flies ballistic from now on
        public float seek;                         // guided rockets: time to the next search for a target
        public bool trailStarted;
        public float trailProgress;
        public Vector3 trailPos;                   // Last sampled exhaust position.
        public float loft;                         // top attack: cruise height above the target, fixed on the first steer frame
        public bool diving;                        // top attack: over the target, falling on it
    }

    // A free piercing shot shows as a brighter, bigger tracer.
    const float FreePierceScale = 1.6f;
    const float DragSpeedFactor = 0.8f;      // cannonball: carried ants move at this share of the ball's speed (SHIP_CANNON.md)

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
        public Renderer renderer;
    }

    readonly List<Projectile> flying = new List<Projectile>();
    readonly Dictionary<EntityId, Stack<Projectile>> projectilePools = new Dictionary<EntityId, Stack<Projectile>>();
    readonly List<Effect> effects = new List<Effect>();
    readonly Stack<Transform> flashPool = new Stack<Transform>();
    readonly Stack<Transform> explosionPool = new Stack<Transform>();
    const int RocketSmokeCap = 960;
    const float RocketPuffsPerSecond = 480f;
    int rocketsInFlight;
    float rocketPuffsPerRocket;
    ParticleSystem rocketSmoke;
    Material rocketSmokeMaterial;
    Texture2D rocketSmokeTexture;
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

    public int Fire(WeaponDefinition weapon, int ownerId, Vector3 origin, Vector3 direction, float damage, float range, AmmoType ammo = AmmoType.Standard, bool crit = false, bool freePierce = false, AntManager.Ant target = null, bool noGuidance = false)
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
        if (ammo != AmmoType.Explosive && weapon.pierceTargets > p.pierceLeft) p.pierceLeft = weapon.pierceTargets;   // a cannonball plows through a crowd
        // Level-25 super card: every bullet of the player's guns pierces one more target (rockets excluded). Explosive rounds then burst on the last one.
        p.cardPierce = false;
        if (!weapon.rocket && ownerId != 0) { var own = TruckEntity.Find(ownerId); if (own != null && own.State.ExtraPierce > 0) { p.pierceLeft += own.State.ExtraPierce; p.cardPierce = true; } }
        p.hitIds.Clear();
        p.dragged.Clear(); p.draggedIds.Clear();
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
        p.age = 0f;
        p.seek = 0f;
        p.trailStarted = false;
        p.trailProgress = (p.id & 255) / 256f;
        p.lost = noGuidance;     // manual aim: the seeker is off, the rocket flies ballistic
        p.target = weapon.guidance != WeaponDefinition.Guidance.None ? target : null;
        p.assigned = p.target != null;
        p.targetId = p.target != null ? p.target.id : 0;
        // Guided flights are longer than the straight line (climb and dive).
        if (weapon.guidance == WeaponDefinition.Guidance.TopAttack) p.maxDistance *= 1.8f;
        else if (weapon.guidance == WeaponDefinition.Guidance.Homing) p.maxDistance *= 1.3f;
        if (weapon.rocket) p.velocity = p.velocity.normalized * (weapon.RocketPeakSpeed * WeaponDefinition.RocketLaunchFraction);
        p.damage = damage;
        PlaceTracer(p);
        if (ammo == AmmoType.Electric || ammo == AmmoType.Fire) AmmoVfx.Muzzle(origin, direction.normalized, ammo);
        p.visual.gameObject.SetActive(true);
        flying.Add(p);
        if (weapon.rocket) rocketsInFlight++;
        return p.id;
    }

    // Last time a truck shot struck an ant (HUD hit marker) and whether it killed.
    public static float LastAntHitTime = -10f;
    public static bool LastAntHitKill;

    public void MuzzleFlash(Vector3 position, Vector3 forward, float size, float life = 0.06f)
    {
        Transform t = flashPool.Count > 0 ? flashPool.Pop() : CreateSphere("MuzzleFlash", flashMaterial);
        t.position = position + forward * size * 0.3f;
        t.rotation = Quaternion.LookRotation(forward);
        t.gameObject.SetActive(true);
        effects.Add(new Effect { transform = t, life = life, size = size });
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
        rocketPuffsPerRocket = RocketPuffsPerSecond / Mathf.Max(1, rocketsInFlight);
        UpdateProjectiles(dt);
        UpdateEffects(dt);
    }

    static readonly Unity.Profiling.ProfilerMarker MkFly = new Unity.Profiling.ProfilerMarker("Rocket.Fly"), MkSeek = new Unity.Profiling.ProfilerMarker("Rocket.Seek"), MkExplode = new Unity.Profiling.ProfilerMarker("Rocket.Explode");

    void UpdateProjectiles(float dt)
    {
        for (int i = flying.Count - 1; i >= 0; i--)
        {
            Projectile p = flying[i];
            using var telemetry = SessionLog.Source("weapon", p.weapon.id);
            if (p.weapon.rocket) { using (MkFly.Auto()) FlyRocket(p, dt); }
            // Cannonball: every ant it has hit is carried along at the ball's speed (shove is re-set each frame; it decays
            // once the ball is gone). Heavy ants (giants, shields) lag behind through Knock's scale.
            for (int d = p.dragged.Count - 1; d >= 0; d--)
            {
                var da = p.dragged[d];
                if (da == null || !da.alive || da.id != p.draggedIds[d]) { p.dragged.RemoveAt(d); p.draggedIds.RemoveAt(d); continue; }
                da.shove = Vector3.zero;
                ants.Knock(da, p.velocity, p.velocity.magnitude * DragSpeedFactor, p.velocity.magnitude);
            }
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
            if (stepLength > 1e-4f && NearHangar(from, to))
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
                    // A blast on a shield wall: the discs in the radius are hit by Explode (rocket = 15 bullets each), the shared pool too.
                    if (hitWall != null) anthills.WallHit(hitWall, hitDisc, damage, p.ownerId, p.weapon.rocket ? AntManager.RocketDiscHits : AntManager.BlastDiscHits, false);
                    if (p.ammo == AmmoType.Explosive && p.weapon.splashRadius <= 0f)
                    {
                        // Explosive ammo on a plain gun: full bullet damage to the target, then a small burst at a share of it.
                        if (hitAnt != null)
                        {
                            DamageNumbersFx.CritContext = p.crit;
                            WorldActions.ApplyDamage(hitAnt.id, damage, p.ownerId);
                            DamageNumbersFx.CritContext = false;
                            Blood.Hit(impact, p.velocity, damage, !hitAnt.alive, hitAnt.Role == AntRoleType.Queen);
                            if (hitAnt.alive && p.weapon.knockback > 0f) ants.Knock(hitAnt, p.velocity, p.weapon.knockback, AntManager.MaxShotKnock);
                        }
                        float blast = damage * AmmoInfo.ExplosiveBlastFactor * (p.weapon.pellets > 1 ? AmmoInfo.ExplosivePelletFactor : 1f);
                        Explode(p, impact, blast, damage);
                    }
                    else Explode(p, impact, damage);
                    if (hitScenery && hitStructure != null && FriendlyFire) WorldActions.ApplyDamage(hitStructure.id, damage, p.ownerId);
                    if (hitScenery)
                        ImpactFx.Hit(impact, sceneryHit.normal, p.velocity.normalized, ImpactFx.Surface.Hill, 1f);
                    // (the blast itself already reached the heaps: SplashHills)
                    else if (hitGround || hitHill != null)
                        ImpactFx.Hit(impact, Vector3.up, p.velocity.normalized, hitHill != null ? ImpactFx.Surface.Hill : ImpactFx.Surface.Ground, 1f);
                }
                else if (hitWall != null)
                {
                    bool piercing = p.pierceLeft > 0 && !expired;
                    if (piercing)
                    {
                        // A piercing round goes through the disc: it hurts the ant behind it at full strength (no disc soak) and flies on.
                        AntManager.BypassDisc = true;
                        WorldActions.ApplyDamage(hitDisc.id, damage, p.ownerId);
                        AntManager.BypassDisc = false;
                    }
                    anthills.WallHit(hitWall, hitDisc, damage, p.ownerId, 1, !piercing);
                    // Fire and poison stick to the ant carrying the disc: full damage over time through the disc.
                    if (hitDisc != null && hitDisc.alive && (p.ammo == AmmoType.Poison || p.ammo == AmmoType.Fire)) ants.ApplyStatus(hitDisc, p.ammo, p.ownerId, damage);
                    Sfx.Play(Sfx.Id.Hit, impact, 0.8f, 0.55f);
                    Vector3 dir = p.velocity.normalized;
                    ImpactFx.Hit(impact, -dir, dir, ImpactFx.Surface.Hill, Mathf.Clamp01(damage / 40f));
                    if (piercing)
                    {
                        p.pierceLeft--;
                        p.position = impact + dir * 1.2f;       // behind the disc plane: the next sweep skips this disc
                        p.traveled += Vector3.Distance(from, p.position);
                        PlaceTracer(p);
                        continue;
                    }
                }
                else if (hitAnt != null)
                {
                    DamageNumbersFx.CritContext = p.crit;
                    AntManager.BypassDisc = p.ammo == AmmoType.Piercing || p.freePierce || p.cardPierce;     // piercing rounds go through a shield ant's disc
                    if (p.ammo == AmmoType.Electric) DamageNumbersFx.Context = DamageNumbersFx.Kind.Electric;   // the hit itself is electric damage
                    WorldActions.ApplyDamage(hitAnt.id, damage, p.ownerId);
                    DamageNumbersFx.Context = DamageNumbersFx.Kind.Normal;
                    AntManager.BypassDisc = false;
                    DamageNumbersFx.CritContext = false;
                    Blood.Hit(impact, p.velocity, damage, !hitAnt.alive, hitAnt.Role == AntRoleType.Queen);
                    if (p.ownerId != 0) { LastAntHitTime = Time.unscaledTime; LastAntHitKill = !hitAnt.alive; }
                    if (hitAnt.alive && p.weapon != null && p.weapon.knockback > 0f) ants.Knock(hitAnt, p.velocity, p.weapon.knockback, p.weapon.pierceTargets > 0 ? p.weapon.knockback : AntManager.MaxShotKnock);
                    Sfx.Play(Sfx.Id.Hit, impact);
                    if (p.ammo == AmmoType.Poison || p.ammo == AmmoType.Fire || p.ammo == AmmoType.Frozen) ants.ApplyStatus(hitAnt, p.ammo, p.ownerId, damage);
                    if (p.ammo == AmmoType.Electric) ants.Shock(hitAnt, damage, p.ownerId);
                    if (p.pierceLeft > 0 && !expired)
                    {
                        // Through the ant and on: step past its body so the next sweep starts behind it.
                        p.pierceLeft--;
                        p.hitIds.Add(hitAnt.id);
                        if (p.weapon.pierceTargets > 0 && p.weapon.knockback > 0f && hitAnt.alive && hitAnt.Role != AntRoleType.Queen) { p.dragged.Add(hitAnt); p.draggedIds.Add(hitAnt.id); }
                        Vector3 dir = p.velocity.normalized;
                        p.position = impact + dir * (hitAnt.Radius + projectileRadius);
                        p.traveled += Vector3.Distance(from, p.position);
                        PlaceTracer(p);
                        continue;
                    }
                }
                else if (hitHill != null)
                {
                    if (!p.weapon.rocket && distance > p.weapon.range) damage *= 0.5f;   // bullets from beyond the weapon range hurt anthills half as much (no sniping hills)
                    DamageNumbersFx.Show(hitHill.id, impact + Vector3.up * 1.5f, damage, DamageNumbersFx.Kind.Normal, p.crit);
                    WorldActions.ApplyDamage(hitHill.id, damage, p.ownerId);
                    if (p.ammo == AmmoType.Fire) anthills.IgniteHill(hitHill, AmmoInfo.HillBurnSeconds, p.ownerId);
                    Sfx.Play(Sfx.Id.Hit, impact, 0.7f, 0.7f);
                    Vector3 dir = p.velocity.normalized;
                    ImpactFx.Hit(impact, (-dir + Vector3.up).normalized, dir, ImpactFx.Surface.Hill, Mathf.Clamp01(damage / 40f));
                }
                else if (hitScenery)
                {
                    var mound = hitStructure == null && sceneryHit.collider != null ? sceneryHit.collider.GetComponentInParent<AntMound>() : null;
                    var egg = SecretEgg.Of(sceneryHit.collider);
                    if (egg != null) egg.Hurt(damage * Difficulty.PlayerDamage(p.ownerId));
                    var crate = TownCrate.Of(sceneryHit.collider);
                    if (crate != null) crate.Shot(p.weapon.CaliberMm);
                    var swall = SecretWall.Of(sceneryHit.collider);
                    if (swall != null) swall.Shot(p.weapon.CaliberMm, p.velocity.normalized);
                    if (mound != null) mound.Damage(damage * Difficulty.PlayerDamage(p.ownerId));
                    if (hitStructure != null && FriendlyFire) WorldActions.ApplyDamage(hitStructure.id, damage, p.ownerId);
                    Vector3 dir = p.velocity.normalized;
                    var wreck = mound == null && hitStructure == null && softChunk == null ? TruckWreck.Of(sceneryHit.collider) : null;
                    var pump = mound == null && hitStructure == null && softChunk == null && wreck == null ? TownPump.Of(sceneryHit.collider) : null;
                    var poi = mound == null && hitStructure == null && softChunk == null && wreck == null && pump == null ? PoiBuilding.Of(sceneryHit.collider) : null;
                    if (wreck != null) wreck.Shot(p.weapon.CaliberMm, dir);
                    else if (pump != null) pump.Shot(p.weapon.CaliberMm);
                    else if (poi != null) poi.Shot(p.weapon.CaliberMm, impact, dir);
                    else if (softChunk != null) MapDestructibles.ShotRecord(softChunk, softIndex, p.weapon.CaliberMm, dir);
                    else if (mound == null && hitStructure == null && swall == null) MapDestructibles.Shot(impact, p.weapon.CaliberMm, dir);
                    ImpactFx.Hit(impact, sceneryHit.normal, dir, wreck != null ? ImpactFx.Surface.Metal : ImpactFx.Surface.Hill, Mathf.Clamp01(damage / 40f));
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

    // Rocket flight (WeaponDefinition.Rocket*): ejected slowly, the motor burns and accelerates it hard, then it coasts,
    // losing speed to drag and sinking under gravity. Guided rockets steer with a limited turn rate; top-attack
    // missiles loft over the target, then dive at three times the turn rate.
    const float GuideSearchRange = 70f;
    // Free seeker (rocket fired without a chosen target, e.g. manual aim): narrow cone, short range, short window.
    const float FreeSeekRange = 35f, FreeSeekCone = 0.45f, FreeSeekEnd = 1.5f;
    // A homing rocket that would need a bigger turn than this to reach its target loses the lock (flies ballistic).
    const float LockBreakAngle = 80f;
    const float DiveTurnBoost = 1.5f;

    void FlyRocket(Projectile p, float dt)
    {
        var w = p.weapon;
        p.age += dt;
        Vector3 dir = p.velocity.normalized;
        float speed = p.velocity.magnitude;
        float peak = w.RocketPeakSpeed;
        bool burning = p.age < w.RocketBurnTime;
        if (burning) speed = Mathf.Min(peak, speed + peak * (1f - WeaponDefinition.RocketLaunchFraction) / w.RocketBurnTime * dt);
        else speed = Mathf.Max(peak * 0.35f, speed - w.RocketDragCoef * speed * speed * dt);

        if (w.guidance != WeaponDefinition.Guidance.None && p.age > 0.35f)
        {
            if (p.target != null && (!p.target.alive || p.target.id != p.targetId)) p.target = null;
            p.seek -= dt;
            bool canSearch = !p.lost && (p.assigned || p.age < FreeSeekEnd);
            if (p.target == null && p.seek <= 0f && canSearch)
            {
                p.seek = 0.2f;
                float coneDeg = p.assigned ? w.guideCone : w.guideCone * FreeSeekCone;
                float range = p.assigned ? GuideSearchRange : FreeSeekRange;
                float cos = Mathf.Cos(coneDeg * Mathf.Deg2Rad);
                float bestSq = range * range;
                var list = ants.Alive;
                using (MkSeek.Auto())
                for (int k = 0; k < list.Count; k++)
                {
                    var a = list[k];
                    if (a.Hidden) continue;
                    Vector3 d = a.AimPoint - p.position;
                    float sq = d.sqrMagnitude;
                    if (sq >= bestSq || sq < 1f || Vector3.Dot(d / Mathf.Sqrt(sq), dir) < cos) continue;
                    bestSq = sq;
                    p.target = a;
                    p.targetId = a.id;
                }
            }
            if (p.target != null)
            {
                // Aim where the ant will be when the rocket arrives, not where it is.
                Vector3 aim = p.target.AimPoint;
                Vector3 flat = aim - p.position;
                flat.y = 0f;
                float lead = Mathf.Min(1.5f, flat.magnitude / Mathf.Max(speed, 1f));
                Vector3 drift = p.target.velocity;
                drift.y = 0f;
                aim += drift * lead;
                // Fixed lateral-acceleration limit: the quoted turn rate holds at cruise speed, wider while slow, never instant.
                float turn = w.guideTurnRate * Mathf.Clamp(peak / Mathf.Max(speed, 1f), 0.6f, 1.5f);
                if (w.guidance == WeaponDefinition.Guidance.TopAttack)
                {
                    // Loft to a height fixed on the first frame, fly over the target, then fall on it.
                    if (p.loft <= 0f) p.loft = Mathf.Clamp(flat.magnitude * 0.35f, 6f, 22f);
                    if (!p.diving && flat.magnitude < p.loft * 1.5f + speed * 0.1f) p.diving = true;
                    if (p.diving) turn *= DiveTurnBoost;
                    else aim.y += p.loft;
                }
                Vector3 want = aim - p.position;
                if (w.guidance == WeaponDefinition.Guidance.Homing && want.sqrMagnitude > 4f && Vector3.Angle(dir, want) > LockBreakAngle)
                {
                    p.target = null; p.lost = true;     // too hard a turn: the seeker loses the target
                    want = Vector3.zero;
                }
                if (want.sqrMagnitude > 1e-4f) dir = Vector3.RotateTowards(dir, want.normalized, turn * Mathf.Deg2Rad * dt, 0f);
            }
        }
        Vector3 velocity = dir * speed;
        if (!burning) velocity.y -= WeaponDefinition.RocketCoastGravity * dt;
        p.velocity = velocity;
        dir = velocity.normalized;

        EmitRocketSmoke(p, dir, speed);
    }

    void EmitRocketSmoke(Projectile p, Vector3 direction, float speed)
    {
        if (p.age < 0.04f) return;

        float caliber = p.weapon.CaliberMm;
        Vector3 tail = p.position - direction * (0.5f + caliber * 0.003f);
        Vector3 previous = p.trailStarted ? p.trailPos : tail - direction * 0.72f;
        p.trailPos = tail;
        p.trailStarted = true;

        // Preserve the fractional spacing through changes in speed and salvo size.
        Vector3 segment = tail - previous;
        float spacing = Mathf.Max(0.72f, speed / Mathf.Min(60f, rocketPuffsPerRocket));
        float samples = segment.magnitude / spacing;
        float progress = p.trailProgress + samples;
        int count = Mathf.FloorToInt(progress);
        float first = 1f - p.trailProgress;
        p.trailProgress = progress - count;
        if (count == 0 || !EnsureRocketSmoke()) return;

        var puff = new ParticleSystem.EmitParams
        {
            startSize = 0.65f + caliber * 0.004f,
            startLifetime = Mathf.Min(1.55f, 1.05f + caliber * 0.0015f),
            velocity = Vector3.up * 0.85f - direction * 0.55f
        };

        // After a long frame, keep only the samples closest to the rocket.
        for (int i = Mathf.Max(0, count - 3); i < count; i++)
        {
            puff.position = previous + segment * ((first + i) / samples);
            rocketSmoke.Emit(puff, 1);
        }
    }

    bool EnsureRocketSmoke()
    {
        if (rocketSmoke != null) return true;

        // Resources keeps this runtime-created material's shader in player builds.
        var shader = Resources.Load<Shader>("RocketSmoke");
        if (shader == null) return false;

        rocketSmokeTexture = CreateRocketSmokeTexture();
        rocketSmokeMaterial = new Material(shader) { name = "Rocket Smoke", mainTexture = rocketSmokeTexture };
        var go = new GameObject("Rocket Smoke");
        go.transform.SetParent(transform, false);
        rocketSmoke = go.AddComponent<ParticleSystem>();
        rocketSmoke.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = rocketSmoke.main;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
        main.maxParticles = RocketSmokeCap;
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, 2f * Mathf.PI);
        var emission = rocketSmoke.emission;
        emission.enabled = false;
        var shape = rocketSmoke.shape;
        shape.enabled = false;

        var size = rocketSmoke.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 4.4f));
        var color = rocketSmoke.colorOverLifetime;
        color.enabled = true;
        var fade = new Gradient();
        fade.SetKeys(
            new[] { new GradientColorKey(new Color(0.78f, 0.77f, 0.75f), 0f), new GradientColorKey(Color.white, 0.22f) },
            new[] { new GradientAlphaKey(0.38f, 0f), new GradientAlphaKey(0.68f, 0.17f),
                    new GradientAlphaKey(0.36f, 0.58f), new GradientAlphaKey(0f, 1f) });
        color.color = fade;

        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = rocketSmokeMaterial;
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.sortMode = ParticleSystemSortMode.Distance;
        renderer.maxParticleSize = 0.035f;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        rocketSmoke.Play();
        return true;
    }

    static Texture2D CreateRocketSmokeTexture()
    {
        const int resolution = 64;
        var texture = new Texture2D(resolution, resolution, TextureFormat.RGBA32, true)
        {
            name = "Rocket Smoke Puff",
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Trilinear
        };
        var pixels = new Color32[resolution * resolution];
        for (int y = 0; y < resolution; y++)
        for (int x = 0; x < resolution; x++)
        {
            float u = 2f * x / (resolution - 1) - 1f;
            float v = 2f * y / (resolution - 1) - 1f;
            float noise = 0.75f * Mathf.PerlinNoise(8f + u * 2.8f, 13f + v * 2.8f)
                        + 0.25f * Mathf.PerlinNoise(17f + u * 6f, 25f + v * 6f);
            float radius = Mathf.Sqrt(u * u + v * v);
            float density = Mathf.Clamp01((0.57f + 0.38f * noise - radius) * 2.3f);
            byte shade = (byte)Mathf.RoundToInt(Mathf.Lerp(207f, 255f, noise));
            pixels[y * resolution + x] = new Color32(shade, shade, shade, (byte)Mathf.RoundToInt(255f * density * density));
        }
        texture.SetPixels32(pixels);
        texture.Apply(true, true);
        return texture;
    }

    void OnDestroy()
    {
        if (rocketSmoke != null) Destroy(rocketSmoke.gameObject);
        if (rocketSmokeMaterial != null) Destroy(rocketSmokeMaterial);
        if (rocketSmokeTexture != null) Destroy(rocketSmokeTexture);
    }

    // Shell burst: full damage to every ant within the splash radius.
    // 'damage' goes to the ants in the radius; 'structureDamage' (default = damage) to anthill heaps.
    // Blast damage share by distance from the centre: 1 at the centre, 0.75 half-way, 0.5 at the radius (linear).
    public const float BlastEdgeFactor = 0.5f;
    // Big blasts fall off harder: the edge share drops from 0.5 (radius <= 3 m) to 0.25 (radius >= 12 m), so a wide blast hurts the centre most.
    public static float BlastEdge(float radius) => Mathf.Lerp(BlastEdgeFactor, 0.25f, Mathf.Clamp01((radius - 3f) / 9f));
    public static float BlastFactor(float distance, float radius) => radius <= 0f ? 1f : 1f - (1f - BlastEdge(radius)) * Mathf.Clamp01(distance / radius);

    void Explode(Projectile p, Vector3 point, float damage, float structureDamage = -1f)
    {
        using (MkExplode.Auto()) ExplodeImpl(p, point, damage, structureDamage);
    }

    void ExplodeImpl(Projectile p, Vector3 point, float damage, float structureDamage)
    {
        using var telemetry = SessionLog.Source("weapon", p.weapon.id);
        if (structureDamage < 0f) structureDamage = damage;
        float radius = p.splash;
        splashHits.Clear();
        ants.QueryRadius(point, radius, splashHits);
        AntManager.ExplosiveDamage = true;
        AntManager.ExplosiveDiscHits = p.weapon.rocket ? AntManager.RocketDiscHits : AntManager.BlastDiscHits;
        AntManager.BlastOrigin = point;
        AntManager.BlastPower = AntManager.BlastPowerFromRadius(radius);
        AntManager.BlastGoreCount = 0;
        DamageNumbersFx.Context = DamageNumbersFx.Kind.Explosion;
        foreach (var b in splashHits)
        {
            Vector3 away = b.AimPoint - point;
            float hit = damage * BlastFactor(Mathf.Max(0f, away.magnitude - b.Radius), radius);   // full at the centre, 75% half-way, 50% at the edge
            WorldActions.ApplyDamage(b.id, hit, p.ownerId);
            away.y = Mathf.Max(away.y, 0.3f);
            Blood.Hit(b.AimPoint, away, hit, !b.alive, b.Role == AntRoleType.Queen);
            // Shell bursts carry the pack's status too (poison / fire / cold / shock on every ant in the blast).
            if (p.ammo == AmmoType.Poison || p.ammo == AmmoType.Fire || p.ammo == AmmoType.Frozen) ants.ApplyStatus(b, p.ammo, p.ownerId, hit);
            else if (p.ammo == AmmoType.Electric) ants.Shock(b, hit, p.ownerId);
        }
        AntManager.ExplosiveDamage = false;
        AntManager.ExplosiveDiscHits = AntManager.BlastDiscHits;
        DamageNumbersFx.Context = DamageNumbersFx.Kind.Normal;
        if (AntManager.BlastGoreCount > AntManager.BlastFullGore)
        {
            // Many bodies blown apart at once: one big cloud and burst for the blast instead of one per body.
            Vector3 mid = point + Vector3.up * 0.8f;
            Blood.Burst(mid, Vector3.up * 0.5f, 3f);
            Blood.Cloud(mid, 3f, Mathf.Clamp01(AntManager.BlastPower));
        }
        Sfx.Play(radius < 2.5f ? Sfx.Id.ExplosionSmall : radius < 6f ? Sfx.Id.Explosion : Sfx.Id.ExplosionBig, point, Mathf.Clamp(0.6f + radius * 0.08f, 0.6f, 1.2f));
        if (anthills != null)
        {
            anthills.SplashHills(point, radius, structureDamage, p.ownerId);
            if (p.ammo == AmmoType.Fire) anthills.IgniteHills(point, radius, AmmoInfo.HillBurnSeconds, p.ownerId);
        }
        MapDestructibles.Blast(point, radius, p.weapon.CaliberMm, p.ammo == AmmoType.Explosive ? 4f : 1.5f);
        TruckWreck.Blast(point, radius, p.weapon.CaliberMm, p.ammo == AmmoType.Explosive ? 4f : 1.5f);
        PoiSystem.Blast(point, radius, p.weapon.CaliberMm, p.ammo == AmmoType.Explosive ? 4f : 1.5f);
        SecretSites.Blast(point, radius, p.weapon.CaliberMm * (p.ammo == AmmoType.Explosive ? 8f : 3f));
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
        // Cannonball ended: the ants it carried keep only the usual throw-back speed and slide to a stop.
        for (int d = 0; d < p.dragged.Count; d++)
        {
            var da = p.dragged[d];
            if (da != null && da.alive && da.id == p.draggedIds[d]) da.shove = Vector3.ClampMagnitude(da.shove, p.weapon.knockback);
        }
        p.dragged.Clear(); p.draggedIds.Clear();
        p.visual.gameObject.SetActive(false);
        EntityId key = PoolKey(p.model);
        if (!projectilePools.TryGetValue(key, out var pool)) projectilePools[key] = pool = new Stack<Projectile>();
        pool.Push(p);
        flying[index] = flying[flying.Count - 1];
        flying.RemoveAt(flying.Count - 1);
        if (p.weapon.rocket) rocketsInFlight--;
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
        foreach (var r in go.GetComponentsInChildren<Renderer>()) { r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off; r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off; }   // fast movers: no per-object probe sampling
        return go.transform;
    }

    Transform CreateTracer()
    {
        var go = Ps1Style.Primitive(PrimitiveType.Cube);
        go.name = "Tracer";
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(root, false);
        var r = go.GetComponent<Renderer>();
        r.sharedMaterial = tracerMaterial;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off; r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        return go.transform;
    }

    Transform CreateSphere(string name, Material material)
    {
        var go = Ps1Style.Primitive(PrimitiveType.Sphere);
        go.name = name;
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(root, false);
        var r = go.GetComponent<Renderer>();
        r.sharedMaterial = material;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off; r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        return go.transform;
    }

    // The all-layer hangar raycast runs only for segments that come near a hangar (most rounds fly in the field).
    static bool NearHangar(Vector3 a, Vector3 b)
    {
        var all = Hangar.All;
        if (all.Count == 0) return false;
        var seg = new Bounds(a, Vector3.zero);
        seg.Encapsulate(b);
        for (int i = 0; i < all.Count; i++) if (all[i].OuterBounds.Intersects(seg)) return true;
        return false;
    }

    static Vector3 ClosestOnSegment(Vector3 a, Vector3 b, Vector3 p)
    {
        Vector3 ab = b - a;
        float len = ab.sqrMagnitude;
        float t = len > 0f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / len) : 0f;
        return a + ab * t;
    }
}
