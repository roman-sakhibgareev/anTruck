using System.Collections.Generic;
using UnityEngine;

// One live boss (Docs/Design/BOSSES.md): owns the model, the modules (WarThunder-style parts with their own HP), the Dark Souls
// phases, the arena (ring wall that holds the trucks in) and the attack state machine (BossActor.Attacks.cs).
// The AntManager puppet carries the core HP so every weapon already targets it; Damage() calls FilterDamage first.
public partial class BossActor : MonoBehaviour
{
    public class Module
    {
        public BossModuleDef def;
        public Transform node;
        public float hp, max;
        public bool broken;
        public float centerAngle;    // degrees from the boss's forward, + to the right
    }

    public BossDef def;
    public AntManager.Ant puppet;
    public BossRig rig;
    public GameObject model;
    public readonly List<Module> modules = new List<Module>();
    public int Phase { get; private set; }
    public bool ArenaActive { get; private set; }
    public Vector3 ArenaCenter { get; private set; }
    public float ArenaRadius { get; private set; }
    public bool Dead { get; private set; }
    public bool Transitioning => transitionT > 0f;
    public Vector3 Pos => puppet != null ? puppet.position : transform.position;
    public float CoreHp => puppet != null ? puppet.health : 0f;
    public float CoreMax => puppet != null ? puppet.maxHealth : 1f;
    public Vector3 Forward => heading;
    public string CurrentWarning { get; private set; }
    public float WarningUntil { get; private set; }

    Vector3 heading = Vector3.forward;
    float transitionT;
    int pendingPhase;          // phase being entered (invulnerable roar)
    float disengagedFor;       // seconds since a truck was last in the arena / range
    float stunT;
    float walkSpeedNow;
    float ramCooldown;
    float baseHitTimer;
    float modelLift;           // jump height
    readonly List<(AntManager.Ant a, int id)> escorts = new List<(AntManager.Ant, int)>();
    TruckEntity target;
    float targetTimer;
    GameObject wall;
    Renderer wallRenderer;
    float wallFade;
    bool wallClosing;
    public System.Action<BossActor> Defeated;

    static Material wallMat;

    // ---------- creation ----------

    public static BossActor Create(BossDef def, Vector3 pos, GameObject modelPrefab)
    {
        var go = new GameObject("Boss_" + def.nameEn);
        var b = go.AddComponent<BossActor>();
        b.Init(def, pos, modelPrefab);
        return b;
    }

    void Init(BossDef d, Vector3 pos, GameObject modelPrefab)
    {
        def = d;
        var ants = GameManager.Instance.ants;
        var role = ScriptableObject.CreateInstance<AntRole>();
        role.name = "Boss_" + d.nameEn;
        role.type = AntRoleType.Soldier;
        role.displayName = d.nameRu;
        role.isBoss = true;
        role.scale = 1f;
        role.modelSize = new Vector3(d.hitRadius * 2f, d.centerHeight * 2f, d.hitHalfLength * 2f);
        role.bodyCenterHeight = d.centerHeight;
        role.hitRadius = d.hitRadius;
        role.hitHalfLength = d.hitHalfLength;
        role.collisionRadius = d.collisionRadius;
        role.health = d.coreHp;
        role.xp = 0;
        role.biomass = 0;
        role.walkSpeed = d.walkSpeed;
        role.runSpeed = d.runSpeed;
        puppet = ants.SpawnBossPuppet(pos, role, d.coreHp, this);
        heading = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward;

        model = modelPrefab != null ? Instantiate(modelPrefab) : BossPlaceholder.Build(d);
        if (modelPrefab != null) BossModelFix.Normalize(model);
        if (modelPrefab != null) BossLook.Apply(model, d.tier);
        model.name = "BossModel";
        model.transform.SetParent(transform, false);
        model.transform.localScale = Vector3.one * d.bodyScale;
        foreach (var c in model.GetComponentsInChildren<Collider>()) Destroy(c);
        rig = new BossRig();
        rig.Init(model.transform);
        rig.OnFootfall = Footfall;
        emergeT = EmergeTime;
        FindMarkers();

        float totalMod = d.coreHp * d.moduleHpFactor;
        foreach (var md in d.modules)
        {
            var node = rig.Find(model.transform, md.node);
            var m = new Module { def = md, node = node, max = totalMod * md.hpShare };
            m.hp = m.max;
            if (node != null)
            {
                Transform body = rig.BodyT != null ? rig.BodyT : model.transform;
                Vector3 local = body.InverseTransformPoint(node.position);
                // Boss forward is -Y in Blender = +Z in Unity after export; the model root is aligned with the boss heading.
                Vector3 l2 = model.transform.InverseTransformPoint(node.position);
                m.centerAngle = Mathf.Atan2(l2.x, l2.z) * Mathf.Rad2Deg;
                if (local.sqrMagnitude < 0.0001f) m.centerAngle = 0f;
            }
            else m.centerAngle = 0f;
            modules.Add(m);
        }
        ApplyPose(0f, 0f);
        SetupCooldowns();
    }

    void OnDestroy()
    {
        DestroyPillars();
        if (wall != null) Destroy(wall);
        DropProjectiles();
        // Telegraphs are scene objects, not children: a boss destroyed mid-attack must take them along.
        foreach (var c in circles) if (c.tg != null) Destroy(c.tg.gameObject);
        circles.Clear();
        if (areaTg != null) Destroy(areaTg.gameObject);
        if (puppet != null && puppet.alive && puppet.boss == this)
        {
            puppet.boss = null;
            GameManager.Instance?.ants?.Despawn(puppet);
        }
        foreach (var e in escorts) if (e.a != null && e.a.alive && e.a.id == e.id) e.a.Kill(0);
        escorts.Clear();
    }

    // ---------- damage routing ----------

    // True when the boss cannot be hurt: nobody is fighting it yet (far away), a phase roar, or it is dead.
    float nextImmuneText;
    public bool Immune => Dead || (!WorldCreature && (!ArenaActive || transitionT > 0f)) || burrowed;

    // Called by AntManager.Damage for every hit on the puppet. Returns the damage that reaches the core.
    public float FilterDamage(float amount, int sourceId)
    {
        if (Dead || amount <= 0f) return 0f;
        if (Immune)
        {
            if (Time.time >= nextImmuneText)
            {
                nextImmuneText = Time.time + 1.5f;
                FxText("НЕУЯЗВИМ", puppet.AimPoint);
            }
            return 0f;
        }
        // Which sector was hit: the direction to whatever shot (a truck; turrets use the nearest truck).
        Vector3 from = Pos + heading * 10f;
        var src = TruckEntity.Find(sourceId);
        if (src != null) from = src.transform.position;
        else if (target != null) from = target.transform.position;
        Vector3 d = from - Pos; d.y = 0f;
        float ang = d.sqrMagnitude < 0.01f ? 0f : Vector3.SignedAngle(heading, d, Vector3.up);

        Module hit = null;
        float bestDelta = 999f;
        foreach (var m in modules)
        {
            float delta = Mathf.Abs(Mathf.DeltaAngle(ang, m.centerAngle));
            if (delta > m.def.halfAngle || m.broken) continue;
            // Same direction (Ironback's horn and front plate both sit on the nose): the narrower, more specific part is hit first.
            if (hit == null || delta < bestDelta - 0.5f || (delta <= bestDelta + 0.5f && m.def.halfAngle < hit.def.halfAngle)) { hit = m; bestDelta = delta; }
        }
        float core;
        if (AntManager.BypassDisc)
        {
            // Fire / poison / bleed burn the body itself: full damage to the HP pool, no sector armor.
            core = amount;
            if (hit != null) DamageModule(hit, amount);
        }
        else if (hit != null)
        {
            // A module is a part of the boss's HP, not a separate shield: the hit counts on the module and on the HP pool alike.
            // Only its armor value (< 1 on real armor plates like Ironback's front shield) cuts the damage.
            float dmg = amount * Mathf.Max(0.05f, hit.def.armor);
            DamageModule(hit, dmg);
            core = dmg;
        }
        else
        {
            // Open sector: a broken module there exposes the core.
            float mult = 1f;
            foreach (var m in modules)
                if (m.broken && Mathf.Abs(Mathf.DeltaAngle(ang, m.centerAngle)) <= m.def.halfAngle) mult = Mathf.Max(mult, m.def.exposed);
            core = amount * mult;
        }
        if (stunT > 0f) core *= ExposedMult;       // stunned: the back is open
        // A heavy blow (rocket, shell: 1%+ of the pool in one hit) rocks the body.
        if (core > CoreMax * 0.01f && Time.time >= nextFlinch && !AntManager.BypassDisc)
        {
            nextFlinch = Time.time + 0.35f;
            rig.Flinch(-d, Mathf.Clamp(core / (CoreMax * 0.04f), 0.25f, 0.8f));
        }
        // Phase gate: the core stops at the next threshold, then the roar and the new phase begin.
        int phases = def.phaseAt.Length;
        if (Phase < phases && !Transitioning)
        {
            float floor = def.phaseAt[Phase] * CoreMax;
            if (puppet.health - core <= floor)
            {
                core = Mathf.Max(0f, puppet.health - floor);
                pendingPhase = Phase + 1;
                transitionT = 3.2f;
                BeginTransition();
            }
        }
        return core;
    }

    void DamageModule(Module m, float amount)
    {
        if (m.broken) return;
        m.hp -= amount;
        if (m.hp > 0f) return;
        m.hp = 0f;
        m.broken = true;
        BreakModule(m);
    }

    void BreakModule(Module m)
    {
        var sys = BossSystem.Instance;
        Vector3 at = m.node != null ? m.node.position : Pos + Vector3.up * def.centerHeight;
        FxText(m.def.label + " РАЗБИТ", at + Vector3.up * 2f);
        Sfx.Play(Sfx.Id.ExplosionSmall, at);
        BossFx.Puff(at, new Color(0.9f, 0.8f, 0.5f), 40, 9f, 0.9f, 1.1f);
        var cam = GameManager.Instance.cameraFollow; if (cam != null) cam.Shake(0.35f);
        rig.Flinch(Flat(Pos - at), 1f);
        if (m.node != null) DetachGib(m.node, at);
        if (m.def.burst)
        {
            BossFx.Shockwave(at, 9f, 0.6f, m.def.burstColor);
            BossFx.SpawnZone(at, 7f, 7f, AtkEffect.Acid, puppet.id, 0.05f);
            foreach (var t in TruckEntity.All)
                if (t != null && t.IsAlive && Flat(t.transform.position - at).magnitude < 9f)
                    HurtTruck(t, 0.12f, at, AtkEffect.Knock);
        }
        // Attacks that need this module are gone.
        foreach (var a in def.attacks)
            if (a.needModule == m.def.node) FxText("Атака потеряна: " + a.name.TrimEnd('!'), Pos + Vector3.up * (def.centerHeight * 2.4f));
        if (sys != null) sys.OnModuleBroken(this, m);
    }

    void DetachGib(Transform node, Vector3 at)
    {
        ReleaseNestedModules(node);
        rig.Release(node);
        node.SetParent(null, true);
        var rb = node.gameObject.AddComponent<Rigidbody>();
        rb.mass = 40f;
        var mf = node.GetComponentInChildren<MeshFilter>();
        if (mf != null && mf.sharedMesh != null)
        {
            var mc = mf.gameObject.AddComponent<MeshCollider>();
            mc.sharedMesh = mf.sharedMesh; mc.convex = true;
        }
        else node.gameObject.AddComponent<SphereCollider>().radius = 0.6f;
        Vector3 away = Flat(at - Pos).normalized;
        rb.AddForce((away * 9f + Vector3.up * 8f) , ForceMode.VelocityChange);
        rb.AddTorque(Random.insideUnitSphere * 6f, ForceMode.VelocityChange);
        Destroy(node.gameObject, 9f);
    }

    // ---------- phases ----------

    void BeginTransition()
    {
        CancelAttack();
        ShowWarning("Фаза " + (pendingPhase + 1) + "!");
        rig.SetPose(AtkPose.ArmsUp);
        // The roar comes after a short beat so the invulnerability reads on the bar first.
        Invoke(nameof(PhaseRoar), 1.0f);
    }

    void PhaseRoar()
    {
        if (Dead) return;
        Phase = pendingPhase;
        Sfx.Play(Sfx.Id.Evolve, Pos, 1f, 0.6f);
        BossFx.Shockwave(Pos, 38f, 1.1f, def.tint, 0.1f);
        BossFx.Column(Pos, 4f, 30f, 1.2f, def.tint);
        var cam = GameManager.Instance.cameraFollow; if (cam != null) cam.Shake(0.9f);
        foreach (var t in TruckEntity.All)
            if (t != null && t.IsAlive && Flat(t.transform.position - Pos).magnitude < 36f)
                HurtTruck(t, 0.05f, Pos, AtkEffect.Knock);
        if (def.escortBase > 0) SpawnEscorts(Mathf.Max(2, def.escortBase / 2));
        walkSpeedNow = 0f;
        Invoke(nameof(EndTransition), 1.8f);
    }

    void EndTransition()
    {
        transitionT = 0f;
        rig.SetPose(AtkPose.None);
    }

    // ---------- helpers ----------

    public static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

    void FxText(string text, Vector3 at)
    {
        BossFx.FloatText(at, text, Color.Lerp(def.tint, Color.white, 0.5f));
    }

    public void ShowWarning(string text, float seconds = 2.5f)
    {
        CurrentWarning = text;
        WarningUntil = Time.time + seconds;
    }

    TruckEntity PickTarget()
    {
        TruckEntity best = null; float bd = float.MaxValue;
        foreach (var t in TruckEntity.All)
        {
            if (t == null || !t.IsAlive || t.IgnoredByAnts) continue;
            float d = Flat(t.transform.position - Pos).sqrMagnitude;
            if (d < bd) { bd = d; best = t; }
        }
        return best;
    }

    // ---------- escorts ----------

    public int EscortCount()
    {
        int n = 0;
        for (int i = escorts.Count - 1; i >= 0; i--)
        {
            var e = escorts[i];
            if (e.a == null || !e.a.alive || e.a.id != e.id) { escorts.RemoveAt(i); continue; }
            n++;
        }
        return n;
    }

    int guardCycle;   // walks the boss's guard list so every kind shows up

    public void SpawnEscorts(int count)
    {
        var ants = GameManager.Instance.ants;
        int tier = Mathf.Max(0, def.tier);
        var pool = BossDefs.Guards(def.kind);
        count = Mathf.Min(count, Mathf.Max(0, 26 - EscortCount()));
        for (int i = 0; i < count; i++)
        {
            float a = Random.Range(0f, 360f) * Mathf.Deg2Rad;
            Vector3 p = Pos + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * Random.Range(def.collisionRadius + 4f, def.collisionRadius + 16f);
            var ant = ants.SpawnGuard(pool[guardCycle++ % pool.Length], p, tier);
            if (ant != null) escorts.Add((ant, ant.id));
            BossFx.Puff(p, new Color(0.5f, 0.4f, 0.3f), 8, 3f, 0.6f, 0.7f);
        }
    }

    // ---------- main loop ----------

    void Update()
    {
        if (puppet == null || !puppet.alive) return;
        float dt = Time.deltaTime;
        if (Dead) return;
        if (WorldCreature) { TickWorldActor(dt); return; }
        UpdateCooldowns(dt);

        targetTimer -= dt;
        if (targetTimer <= 0f || target == null || !target.IsAlive) { target = PickTarget(); targetTimer = 0.4f; }

        float distT = target != null ? Flat(target.transform.position - Pos).magnitude : float.MaxValue;

        if (!ArenaActive)
        {
            if (target != null && distT <= def.engageRange && !BossSystem.Disabled) BeginArena(target);
        }
        else
        {
            UpdateArena(dt);
        }

        stunT -= dt;
        bool busy = UpdateAttack(dt);
        Locomotion(dt, busy, distT);
        ContactWithTrucks(dt);
        BaseAssault(dt);
        Regen(dt);
        PoseModel(dt);
    }

    void Regen(float dt)
    {
        if (ArenaActive || puppet.health >= puppet.maxHealth) return;
        puppet.health = Mathf.Min(puppet.maxHealth, puppet.health + puppet.maxHealth * 0.01f * dt);
    }

    // ---------- movement ----------

    void Locomotion(float dt, bool busy, float distT)
    {
        float want = 0f;
        Vector3 goal = Pos;
        bool hasGoal = false;
        if (!busy && stunT <= 0f && transitionT <= 0f)
        {
            if (target != null && (ArenaActive || distT < def.engageRange * 1.4f))
            {
                goal = target.transform.position; hasGoal = true;
                float stop = def.collisionRadius + 3f;
                if (def.kiteDistance > 0f)
                {
                    if (distT < def.kiteDistance * 0.75f) { goal = Pos - Flat(target.transform.position - Pos).normalized * 30f; stop = 0f; }
                    else if (distT < def.kiteDistance * 1.2f) hasGoal = false;
                }
                else if (distT < stop) hasGoal = false;
            }
            else
            {
                var bc = AnthillSystem.Instance != null ? AnthillSystem.Instance.BaseCenter : Vector3.zero;
                goal = bc; hasGoal = Flat(bc - Pos).magnitude > 40f;
            }
        }
        if (hasGoal)
        {
            Vector3 dir = Flat(goal - Pos);
            if (dir.sqrMagnitude > 0.01f)
            {
                dir.Normalize();
                SteerTo(dir, 70f + 25f * Phase, dt);
                float k = Vector3.Dot(heading, dir);
                want = (ArenaActive ? def.runSpeed : def.walkSpeed) * (1f + 0.08f * Phase) * Mathf.Clamp01(k * 1.6f);
            }
        }
        walkSpeedNow = Mathf.MoveTowards(walkSpeedNow, want, 14f * dt);
        if (walkSpeedNow > 0.01f) MoveBy(heading * walkSpeedNow * dt, dt);
        else puppet.velocity = Vector3.zero;
        puppet.speed = walkSpeedNow;
    }

    void SteerTo(Vector3 dir, float degPerSec, float dt)
    {
        float a = Vector3.SignedAngle(heading, dir, Vector3.up);
        float step = Mathf.Clamp(a, -degPerSec * dt, degPerSec * dt);
        turnRate = step / Mathf.Max(0.0001f, dt);
        steered = true;
        heading = Quaternion.Euler(0f, step, 0f) * heading;
    }

    float turnRate;

    void MoveBy(Vector3 delta, float dt)
    {
        Vector3 p = puppet.position + delta;
        p = ConstrainWorldPosition(p);
        // Stay inside the arena, never walk into the base's HQ.
        if (ArenaActive)
        {
            Vector3 off = Flat(p - ArenaCenter);
            float lim = ArenaRadius - def.collisionRadius - 2f;
            if (off.magnitude > lim) p = ArenaCenter + off.normalized * lim;
        }
        var ants = GameManager.Instance.ants;
        p.y = ants.GroundHeight(p);
        puppet.velocity = dt > 0f ? (p - puppet.position) / dt : Vector3.zero;
        puppet.position = p;
    }

    void TeleportTo(Vector3 p)
    {
        p = ConstrainWorldPosition(p);
        p.y = GameManager.Instance.ants.GroundHeight(p);
        puppet.position = p;
        puppet.velocity = Vector3.zero;
    }

    void PoseModel(float dt)
    {
        var ants = GameManager.Instance.ants;
        Vector3 n = ants.GroundNormal(puppet.position);
        puppet.up = Vector3.Slerp(puppet.up, n, 6f * dt);
        puppet.heading = heading;
        Vector3 pos = puppet.position + Vector3.up * modelLift;
        transform.position = pos;
        var fwd = Vector3.ProjectOnPlane(heading, puppet.up);
        if (fwd.sqrMagnitude < 0.001f) fwd = heading;
        transform.rotation = Quaternion.LookRotation(fwd, puppet.up);
        if (puppet.transform != null) puppet.transform.position = puppet.position;
        float windup = attackActive ? Mathf.Clamp01(attackT / Mathf.Max(0.01f, curAtk.windup)) : 0f;
        ApplyPose(windup, strikeFlash);
        strikeFlash = Mathf.MoveTowards(strikeFlash, 0f, 3f * dt);
        Vector3 look = target != null && target.IsAlive ? Flat(target.transform.position - Pos) : Vector3.zero;
        rig.Tick(dt, walkSpeedNow, steered ? turnRate : 0f, look, windup, strikeFlash, Mathf.Clamp01(Phase / 2f));
        steered = false;
        Emerge(dt);
    }

    void ApplyPose(float windup, float strike) { }
    float strikeFlash;
    bool steered;
    float nextFlinch;

    // ---------- animation hooks ----------

    const float EmergeTime = 1.4f;
    float emergeT;
    float stepSfxT;

    // Just hatched: the model rises out of the ground and unfolds to full size with a small overshoot.
    void Emerge(float dt)
    {
        if (emergeT <= 0f || model == null) return;
        emergeT = Mathf.Max(0f, emergeT - dt);
        float k = 1f - emergeT / EmergeTime;
        float grow = 1f - Mathf.Pow(1f - k, 3f);
        float over = Mathf.Sin(k * Mathf.PI) * 0.08f;
        model.transform.localScale = Vector3.one * def.bodyScale * (0.55f + 0.45f * grow + over);
        model.transform.localPosition = Vector3.down * def.centerHeight * 0.9f * (1f - grow);
        if (emergeT <= 0f) { model.transform.localScale = Vector3.one * def.bodyScale; model.transform.localPosition = Vector3.zero; }
        else if (Random.value < 0.4f) BossFx.Puff(Pos + Random.insideUnitSphere * def.hitRadius, new Color(0.42f, 0.33f, 0.22f), 4, 5f, 0.9f, 0.9f);
    }

    // A foot came down (BossRig): dust, and the ground shakes under the heavy ones.
    void Footfall(Vector3 at, float weight)
    {
        var cam = GameManager.Instance.cameraFollow;
        var view = Camera.main;
        if (view != null && (view.transform.position - at).sqrMagnitude > 160f * 160f) return;
        float size = Mathf.Clamp(def.hitRadius * 0.16f * weight, 0.25f, 1.6f);
        at.y = GameManager.Instance.ants.GroundHeight(at) + 0.1f;
        ImpactFx.Puff(at, size * 2.2f, new Color(0.47f, 0.4f, 0.3f, 0.7f), 3, size * 1.2f, 0.5f, 0.9f);
        if (def.hitRadius < 4f || weight < 0.6f) return;
        // Colossus steps: a thud and a small shake when a truck is close.
        if (cam != null && target != null && Flat(target.transform.position - at).sqrMagnitude < 45f * 45f) cam.Shake(0.07f * weight);
        if (Time.time >= stepSfxT) { stepSfxT = Time.time + 0.22f; Sfx.Play(Sfx.Id.Squash, at, 0.35f * weight, 0.5f); }
    }

    // ---------- truck contact ----------

    void ContactWithTrucks(float dt)
    {
        ramCooldown -= dt;
        if (burrowed) return;
        foreach (var t in TruckEntity.All)
        {
            if (t == null || !t.IsAlive) continue;
            Vector3 d = Flat(t.transform.position - Pos);
            float dist = d.magnitude;
            float r = def.collisionRadius + 1.4f;
            if (dist >= r) continue;
            Vector3 dirOut = dist > 0.01f ? d / dist : heading;
            // Solid body: the truck is pushed out of it; fast boss movement hurts.
            if (t.Body != null && !t.Body.isKinematic)
            {
                t.Body.position += dirOut * Mathf.Min(r - dist, 1.5f);
                float vin = Vector3.Dot(t.Body.linearVelocity, -dirOut);
                if (vin > 0f) t.Body.linearVelocity += dirOut * vin;
            }
            if (ramCooldown <= 0f && (walkSpeedNow > 2f || attackActive))
            {
                ramCooldown = 1.2f;
                HurtTruck(t, def.ramDamage * 0.5f, Pos, AtkEffect.Knock);
            }
        }
    }

    // Applies one boss hit to a truck. 'share' is a fraction of the truck's max health.
    public void HurtTruck(TruckEntity t, float share, Vector3 from, AtkEffect effect, float effectTime = 3f)
    {
        if (t == null || !t.IsAlive) return;
        float dmg = share * t.Health.Max;
        WorldActions.ApplyDamage(t.Id, dmg, puppet.id, "boss");
        if (t.Damage != null) t.Damage.RegisterHit(t.transform.position, dmg);
        Vector3 dir = Flat(t.transform.position - from).normalized;
        if (dir.sqrMagnitude < 0.01f) dir = heading;
        switch (effect)
        {
            case AtkEffect.Knock:
                if (t.Body != null && !t.Body.isKinematic) t.Body.AddForce(dir * 11f + Vector3.up * 4.5f, ForceMode.VelocityChange);
                break;
            case AtkEffect.Daze: t.ApplySlow(0.4f, effectTime); break;
            case AtkEffect.Web: t.ApplySlow(0.25f, effectTime); break;
            case AtkEffect.Acid: t.ApplySlow(0.6f, effectTime); break;
            case AtkEffect.Poison: t.ApplyVenom(Mathf.Max(1f, t.Health.Max * 0.01f), effectTime); break;
        }
        var cam = GameManager.Instance.cameraFollow;
        if (cam != null && t == GameManager.Instance.localTruck) cam.Shake(Mathf.Clamp01(share * 3f + 0.2f));
        Sfx.Play(Sfx.Id.TruckHit, t.transform.position);
    }

    // ---------- base ----------

    void BaseAssault(float dt)
    {
        var bd = BaseDefense.Instance;
        if (bd == null) return;
        baseHitTimer -= dt;
        if (baseHitTimer > 0f) return;
        baseHitTimer = 0.8f;
        var s = bd.Nearest(Pos, true, true, true);
        if (s == null) return;
        Vector3 c = s.ClosestPoint(Pos);
        if (Flat(c - Pos).magnitude > def.collisionRadius + 4f) return;
        WorldActions.ApplyDamage(s.Id, def.structureDamage, puppet.id, "boss");
        BossFx.Puff(c + Vector3.up * 1.5f, new Color(0.6f, 0.55f, 0.5f), 12, 5f, 0.7f, 0.8f);
    }

    // ---------- arena ----------

    void BeginArena(TruckEntity t)
    {
        Vector3 mid = (Pos + t.transform.position) * 0.5f;
        mid.y = 0f;
        float dist = Flat(t.transform.position - Pos).magnitude;
        ArenaCenter = mid;
        ArenaRadius = Mathf.Max(def.arenaRadius, dist * 0.5f + 30f);
        ArenaActive = true;
        disengagedFor = 0f;
        BuildWall();
        SpawnPillars();
        ShowWarning(def.nameRu.ToUpper() + ": АРЕНА ЗАКРЫТА!", 4f);
        Sfx.Play(Sfx.Id.Evolve, Pos, 1f, 0.7f);
        var cam = GameManager.Instance.cameraFollow; if (cam != null) cam.Shake(0.6f);
        BossFx.Shockwave(ArenaCenter, ArenaRadius, 1.6f, def.tint, 0.04f);
        BossSystem.Instance?.OnFightBegan(this);
        if (def.escortBase > 0) SpawnEscorts(def.escortBase);
        EnterCooldownAll(3f);
    }

    void UpdateArena(float dt)
    {
        bool anyIn = false;
        foreach (var t in TruckEntity.All)
        {
            if (t == null || !t.IsAlive) continue;
            Vector3 off = Flat(t.transform.position - ArenaCenter);
            float lim = ArenaRadius - 1.5f;
            if (off.magnitude > lim && t.Body != null && !t.Body.isKinematic)
            {
                Vector3 n = off.normalized;
                Vector3 np = ArenaCenter + n * lim; np.y = t.Body.position.y;
                t.Body.position = np;
                Vector3 v = t.Body.linearVelocity;
                float outv = Vector3.Dot(v, n);
                if (outv > 0f) { v -= n * outv * 1.2f; t.Body.linearVelocity = v; }
            }
            if (off.magnitude <= ArenaRadius) anyIn = true;
        }
        disengagedFor = anyIn ? 0f : disengagedFor + dt;
        if (disengagedFor > 6f) EndArena(false);
        UpdateWall(dt);
    }

    public void EndArena(bool victory)
    {
        if (!ArenaActive) return;
        ArenaActive = false;
        wallClosing = true;
        DestroyPillars();
        CancelAttack();
        if (!victory)
        {
            // Every truck is gone: the boss recovers (modules stay broken) and goes back to marching.
            puppet.health = Mathf.Min(puppet.maxHealth, puppet.health + puppet.maxHealth * 0.25f);
            ShowWarning(def.nameRu + " отступает", 3f);
        }
        BossSystem.Instance?.OnFightEnded(this, victory);
    }

    void BuildWall()
    {
        if (wall != null) Destroy(wall);
        if (wallMat == null)
        {
            wallMat = new Material(Shader.Find("Sprites/Default")) { name = "BossWall" };
            wallMat.renderQueue = 3050;
        }
        const int seg = 96;
        var ants = GameManager.Instance.ants;
        var verts = new List<Vector3>(); var cols = new List<Color>(); var tris = new List<int>();
        float h = 22f;
        for (int i = 0; i <= seg; i++)
        {
            float a = i / (float)seg * Mathf.PI * 2f;
            Vector3 p = ArenaCenter + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * ArenaRadius;
            float gy = ants.GroundHeight(p);
            Color low = new Color(def.tint.r, def.tint.g, def.tint.b, 0.55f), hi = new Color(def.tint.r, def.tint.g, def.tint.b, 0f);
            verts.Add(new Vector3(p.x, gy - 1f, p.z)); cols.Add(low);
            verts.Add(new Vector3(p.x, gy + h, p.z)); cols.Add(hi);
            if (i > 0) { int b = i * 2; tris.Add(b - 2); tris.Add(b - 1); tris.Add(b + 1); tris.Add(b - 2); tris.Add(b + 1); tris.Add(b); }
        }
        var mesh = new Mesh { name = "BossArenaWall" };
        mesh.SetVertices(verts); mesh.SetColors(cols); mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();
        wall = new GameObject("BossArenaWall");
        wall.AddComponent<MeshFilter>().sharedMesh = mesh;
        wallRenderer = wall.AddComponent<MeshRenderer>();
        wallRenderer.sharedMaterial = wallMat;
        wallRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        wallFade = 0f;
        wallClosing = false;
    }

    void UpdateWall(float dt)
    {
        if (wall == null) return;
        wallFade = Mathf.MoveTowards(wallFade, 1f, dt * 0.7f);
        float pulse = 0.85f + 0.15f * Mathf.Sin(Time.time * 3f);
        var b = new MaterialPropertyBlock();
        b.SetColor("_Color", new Color(1f, 1f, 1f, wallFade * pulse));
        wallRenderer.SetPropertyBlock(b);
    }

    void LateUpdate()
    {
        if (wall != null && wallClosing)
        {
            wallFade -= Time.deltaTime * 0.8f;
            if (wallFade <= 0f) { Destroy(wall); wall = null; return; }
            var b = new MaterialPropertyBlock();
            b.SetColor("_Color", new Color(1f, 1f, 1f, wallFade));
            wallRenderer.SetPropertyBlock(b);
        }
    }

    // ---------- death ----------

    public void OnPuppetKilled(int killerId)
    {
        if (Dead) return;
        Dead = true;
        CancelInvoke();
        CancelAttack();
        ShowWarning(def.nameRu + " повержен!", 5f);
        Sfx.Play(Sfx.Id.DeathGiga, Pos, 1f, 0.55f);
        var cam = GameManager.Instance.cameraFollow; if (cam != null) cam.Shake(1f);
        BossFx.Shockwave(Pos, 40f, 1.4f, Color.white, 0.12f);
        BossFx.Column(Pos, 4f, 40f, 2f, def.tint);
        BossFx.Puff(Pos + Vector3.up * def.centerHeight, def.tint, 160, 14f, 1.4f, 2.2f, 0.9f, 3f);
        foreach (var m in modules)
            if (!m.broken && m.node != null) { m.broken = true; DetachGib(m.node, m.node.position); }
        rig.ResetPose();
        foreach (var e in escorts) if (e.a != null && e.a.alive && e.a.id == e.id) e.a.Kill(0);
        escorts.Clear();
        puppet = null;
        EndArenaOnDeath();
        BossSystem.Instance?.OnBossKilled(this, killerId);
        StartCoroutine(Collapse());
    }

    void EndArenaOnDeath()
    {
        DestroyPillars();
        if (ArenaActive) { ArenaActive = false; wallClosing = true; BossSystem.Instance?.OnFightEnded(this, true); }
    }

    System.Collections.IEnumerator Collapse()
    {
        float t = 0f;
        Quaternion r0 = transform.rotation;
        Vector3 p0 = transform.position;
        float side = Random.value < 0.5f ? -1f : 1f;
        bool landed = false;
        while (t < 4.5f)
        {
            float dt = Time.deltaTime;
            t += dt;
            rig.TickDeath(dt);
            // Stagger for a beat, then the legs give way: the body drops fast, hits the ground and settles on its side.
            float stagger = Mathf.Clamp01(t / 0.7f);
            float fall = Mathf.Clamp01((t - 0.7f) / 0.75f);
            float drop = fall * fall;
            float settle = Mathf.Clamp01((t - 1.45f) / 1.2f);
            float wobble = Mathf.Sin(t * 22f) * 2.5f * (1f - stagger) + Mathf.Sin(settle * Mathf.PI * 3f) * 3f * (1f - settle);
            transform.rotation = r0 * Quaternion.Euler(-4f * stagger + 4f * drop, 0f, side * (6f * stagger + 16f * drop + 6f * settle) + wobble);
            transform.position = p0 + Vector3.down * (def.centerHeight * 0.5f * drop);
            if (!landed && fall >= 1f)
            {
                landed = true;
                BossFx.Shockwave(p0, def.hitRadius * 3f, 0.7f, new Color(0.6f, 0.5f, 0.4f), 0.2f);
                BossFx.Puff(p0, new Color(0.45f, 0.36f, 0.26f), 60, 10f, 1.4f, 1.6f, 0.5f, def.hitRadius);
                Sfx.Play(Sfx.Id.ExplosionSmall, p0, 0.8f, 0.5f);
                var cam = GameManager.Instance.cameraFollow; if (cam != null) cam.Shake(0.6f);
            }
            if (Random.value < 0.25f) BossFx.Puff(p0 + Random.insideUnitSphere * def.hitRadius, new Color(0.4f, 0.3f, 0.2f), 5, 4f, 0.8f, 0.9f);
            yield return null;
        }
        yield return new WaitForSeconds(15f);
        Destroy(gameObject);
    }

    // Debug / save: kill outright, set HP.
    public void DebugKill()
    {
        if (puppet != null && puppet.alive) { puppet.health = 1f; ArenaActive = true; transitionT = 0f; puppet.Kill(0); }
    }
}
