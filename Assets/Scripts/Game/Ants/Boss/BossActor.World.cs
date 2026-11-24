using UnityEngine;

// Colony creatures share the part damage and attacks of the legacy duels, without their arena lifecycle.
public partial class BossActor
{
    public bool WorldCreature { get; private set; }
    public ColonyBossSave WorldState { get; private set; }
    public Raid WorldRaid { get; set; }
    public Vector3 WorldHome { get; private set; }
    public const float WorldLeash = 220f;
    Vector3 WorldAnchor => WorldRaid != null && !WorldRaid.removed ? WorldRaid.position : WorldHome;
    public bool CombatReady => WorldCreature && !BossSystem.Disabled && target != null && target.IsAlive
        && Flat(target.transform.position - Pos).sqrMagnitude <= def.engageRange * def.engageRange * 2.25f
        && Flat(target.transform.position - WorldAnchor).sqrMagnitude <= WorldLeash * WorldLeash;
    public bool ShowHealthBar => WorldCreature ? CombatReady : ArenaActive;

    public void ConfigureWorld(ColonyBossSave state, Vector3 home)
    {
        WorldCreature = true;
        WorldState = state;
        WorldHome = home;
        ArenaActive = false;
    }

    public void CaptureWorldState()
    {
        if (WorldState == null || puppet == null || Dead) return;
        WorldState.position = Pos;
        WorldState.rotation = Quaternion.LookRotation(heading);
        WorldState.health = puppet.health;
        WorldState.moduleHealth = new float[modules.Count];
        for (int i = 0; i < modules.Count; i++) WorldState.moduleHealth[i] = modules[i].broken ? 0f : modules[i].hp;
    }

    public void RestoreWorldState()
    {
        if (WorldState == null) return;
        puppet.health = Mathf.Clamp(WorldState.health, 1f, puppet.maxHealth);
        heading = WorldState.rotation * Vector3.forward;
        if (heading.sqrMagnitude < 0.01f) heading = Vector3.forward;
        if (WorldState.moduleHealth != null)
            for (int i = 0; i < modules.Count && i < WorldState.moduleHealth.Length; i++)
            {
                var module = modules[i];
                module.hp = Mathf.Clamp(WorldState.moduleHealth[i], 0f, module.max);
                module.broken = module.hp <= 0f;
                if (module.broken && module.node != null) { rig.Release(module.node); module.node.gameObject.SetActive(false); }
            }
        Phase = 0;
        while (Phase < def.phaseAt.Length && puppet.health / puppet.maxHealth <= def.phaseAt[Phase]) Phase++;
        emergeT = 0f;
        model.transform.localScale = Vector3.one * def.bodyScale;
        model.transform.localPosition = Vector3.zero;
    }

    void ResolveWorldRaid()
    {
        if (WorldState == null || WorldState.raidId == 0) { WorldRaid = null; return; }
        if (WorldRaid == null && AnthillSystem.Instance != null)
            foreach (var raid in AnthillSystem.Instance.Raids)
                if (raid.id == WorldState.raidId) { WorldRaid = raid; break; }
        if (WorldRaid == null || WorldRaid.removed || WorldRaid.destination != null || WorldRaid.tactic == AntTactic.Retreat)
        {
            WorldRaid = null;
            WorldState.raidId = 0;
        }
    }

    void TickWorldActor(float dt)
    {
        if (BossSystem.Disabled || dt <= 0f) return;
        ResolveWorldRaid();
        UpdateCooldowns(dt);
        targetTimer -= dt;
        if (targetTimer <= 0f || target == null || !target.IsAlive) { target = PickTarget(); targetTimer = 0.4f; }
        bool engaged = CombatReady;
        if (!engaged && attackActive) CancelAttack();
        stunT -= dt;
        bool busy = engaged && UpdateAttack(dt);
        Vector3 goal = WorldAnchor;
        float stop = WorldRaid != null ? 12f : 8f;
        if (engaged)
        {
            goal = target.transform.position;
            stop = def.collisionRadius + 3f;
            float distance = Flat(goal - Pos).magnitude;
            if (def.kiteDistance > 0f)
            {
                if (distance < def.kiteDistance * 0.75f) { goal = Pos - Flat(goal - Pos).normalized * 30f; stop = 0f; }
                else if (distance < def.kiteDistance * 1.2f) goal = Pos;
            }
        }
        float want = 0f;
        Vector3 delta = Flat(goal - Pos);
        if (!busy && stunT <= 0f && transitionT <= 0f && delta.magnitude > stop)
        {
            SteerTo(delta.normalized, 70f + 25f * Phase, dt);
            want = (engaged ? def.runSpeed : def.walkSpeed) * Mathf.Clamp01(Vector3.Dot(heading, delta.normalized) * 1.6f);
        }
        walkSpeedNow = Mathf.MoveTowards(walkSpeedNow, want, 14f * dt);
        if (!busy && walkSpeedNow > 0.01f) MoveBy(heading * Mathf.Min(walkSpeedNow * dt, delta.magnitude), dt);
        else if (!busy) puppet.velocity = Vector3.zero;
        puppet.speed = walkSpeedNow;
        ContactWithTrucks(dt);
        if (WorldRaid != null) BaseAssault(dt);
        PoseModel(dt);
    }

    Vector3 ConstrainWorldPosition(Vector3 point)
    {
        if (!WorldCreature) return point;
        Vector3 offset = Flat(point - WorldAnchor);
        float currentDistance = Flat(Pos - WorldAnchor).magnitude;
        // A raid can end far from home: walk back rather than snapping to the home leash.
        float limit = Mathf.Max(WorldLeash, currentDistance);
        if (offset.magnitude > limit) point = WorldAnchor + offset.normalized * limit;
        Vector3 delta = Flat(point - Pos);
        float length = delta.magnitude;
        // First slide around scenery, then constrain that result against intact base walls and gates.
        if (!burrowed && length > 0.001f && Physics.SphereCast(Pos + Vector3.up * def.centerHeight,
            Mathf.Min(2f, def.collisionRadius * 0.45f), delta.normalized, out var scenery, length,
            LayerMask.GetMask("Scenery"), QueryTriggerInteraction.Ignore))
        {
            Vector3 slide = Vector3.ProjectOnPlane(delta, scenery.normal); slide.y = 0f;
            if (slide.sqrMagnitude < 0.01f) slide = Vector3.Cross(Vector3.up, scenery.normal);
            point = Pos + slide.normalized * Mathf.Min(length, 1f);
        }
        var defense = BaseDefense.Instance;
        delta = Flat(point - Pos); length = delta.magnitude;
        if (defense == null || Flat(Pos - defense.Center).magnitude > defense.FarHalf * 2f + length + def.collisionRadius) return point;
        if (length > 0.001f)
        {
            float allowed = length;
            var ray = new Ray(Pos + Vector3.up * 2f, delta.normalized);
            foreach (var wall in defense.Structures)
                if (wall.IsWall && !wall.destroyed && !wall.inactive && wall.collider != null && wall.collider.enabled
                    && wall.collider.Raycast(ray, out var hit, length + def.collisionRadius))
                    allowed = Mathf.Min(allowed, Mathf.Max(0f, hit.distance - def.collisionRadius - 0.2f));
            point = Pos + delta.normalized * allowed;
        }
        foreach (var wall in defense.Structures)
        {
            if (!wall.IsWall || wall.destroyed || wall.inactive || wall.collider == null || !wall.collider.enabled) continue;
            Vector3 away = Flat(point - wall.ClosestPoint(point));
            float gap = away.magnitude;
            if (gap >= def.collisionRadius) continue;
            if (gap < 0.001f) { point = Pos; continue; }
            point += away / gap * (def.collisionRadius - gap + 0.2f);
        }
        return point;
    }
}
