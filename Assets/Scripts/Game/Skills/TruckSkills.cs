using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// The truck's skills (SKILLS.md): bought in the garage, used with Z / V / G / B. Purchases and cooldowns
// are part of the truck's state (TruckState.skillsOwned / skillCooldowns), so they are saved and lost with
// the truck like parts and cards. Active effects (caltrop trail, nitro) are not saved: the cooldown starts
// at activation, so a reload during an effect just ends it. Added to the truck by TruckEntity.Awake.
public class TruckSkills : MonoBehaviour
{
    class Patch
    {
        public Vector3 position;
        public float expires;
        public Transform view;
    }

    TruckEntity entity;
    TruckEntity Entity => entity != null ? entity : entity = GetComponent<TruckEntity>();
    TruckState State => Entity.State;

    readonly List<Patch> patches = new List<Patch>();
    readonly List<AntManager.Ant> hits = new List<AntManager.Ant>();
    readonly HashSet<AntManager.Ant> unique = new HashSet<AntManager.Ant>();
    float caltropsLeft, nitroLeft, caltropsTick;
    float repairLeft, repairTotal, unstuckLeft, magnetLeft, magnetPulse;
    const float MagnetPulseInterval = 2.5f;
    Vector3 lastDrop;
    bool dropped;
    float nitroTotal, caltropsTotal;
    GameObject nitroFx;

    public HelicopterRescue Rescue => GetComponent<HelicopterRescue>() ?? gameObject.AddComponent<HelicopterRescue>();
    public string RescueStatus => Rescue.Status;
    public float RescueWaitingLeft => Rescue.Remaining;
    public event Action Changed;

    // Magnet pull (SkillInfo.Magnet*): BiomassSystem asks while it picks a collector for an orb.
    public bool MagnetActive => magnetLeft > 0f;
    public float MagnetRadius => SkillInfo.MagnetRadius
        + (GameManager.Instance?.biomass?.economy?.pickupRadius ?? 0f)
        * (Entity.Stats != null ? Entity.Stats.OrbPickupRadiusMultiplier : 1f);

    // ---------- State ----------

    void Ensure()
    {
        var s = State;
        if (s.skillCooldowns == null || s.skillCooldowns.Length != SkillInfo.Count) Array.Resize(ref s.skillCooldowns, SkillInfo.Count);
    }

    public bool Owns(SkillType t) => SkillInfo.AlwaysOwned(t) || (State.skillsOwned & (1 << (int)t)) != 0;

    // Repair level 1..4 (garage upgrades); the skill itself is always available.
    public int RepairLevel => Mathf.Clamp(State.repairLevel, 1, SkillInfo.RepairMaxLevel);

    // No payment here: WorldActions.TryUpgradeRepair does that.
    public void SetRepairLevel(int level)
    {
        State.repairLevel = Mathf.Clamp(level, 1, SkillInfo.RepairMaxLevel);
        Changed?.Invoke();
    }

    public int OwnedCount
    {
        get
        {
            int n = 0;
            for (int i = 0; i < SkillInfo.Count; i++) if (Owns((SkillType)i)) n++;
            return n;
        }
    }

    // No payment here: WorldActions.TryBuySkill does that.
    public void Grant(SkillType t)
    {
        State.skillsOwned |= 1 << (int)t;
        Changed?.Invoke();
    }

    // The truck is gone: everything is lost with it.
    public void Clear()
    {
        Rescue.Cancel();
        State.skillsOwned = 0;
        State.repairLevel = 0;
        State.skillCooldowns = new float[SkillInfo.Count];
        caltropsLeft = nitroLeft = repairLeft = unstuckLeft = magnetLeft = 0f;
        EndNitro();
        ClearPatches();
        Changed?.Invoke();
    }

    public float Cooldown(SkillType t)
    {
        Ensure();
        return State.skillCooldowns[(int)t];
    }

    public void SetCooldown(SkillType t, float seconds)
    {
        Ensure();
        State.skillCooldowns[(int)t] = Mathf.Max(0f, seconds);
    }

    public void ResetCooldowns()
    {
        Ensure();
        Array.Clear(State.skillCooldowns, 0, SkillInfo.Count);
    }

    public float CooldownTotal(SkillType t) => t == SkillType.HelicopterRescue ? 600f : t == SkillType.Repair ? SkillInfo.RepairCooldown(RepairLevel)
                                              : t == SkillType.Unstuck ? 0f : SkillInfo.BaseCooldown(t) * CooldownFactor(t);

    // Seconds the effect has left (0 = not running).
    public float ActiveLeft(SkillType t) => t == SkillType.Caltrops ? caltropsLeft : t == SkillType.Nitro ? nitroLeft
                                          : t == SkillType.Repair ? repairLeft : t == SkillType.Unstuck ? unstuckLeft : t == SkillType.Magnet ? magnetLeft : 0f;
    public float ActiveTotal(SkillType t) => t == SkillType.Caltrops ? caltropsTotal : t == SkillType.Nitro ? nitroTotal
                                           : t == SkillType.Repair ? repairTotal : t == SkillType.Unstuck ? SkillInfo.UnstuckSeconds : t == SkillType.Magnet ? SkillInfo.MagnetSeconds : 0f;
    public bool Ready(SkillType t) => Owns(t) && Cooldown(t) <= 0f;

    // ---------- Card factors ----------

    TruckStats Stats => Entity.Stats;

    float CooldownFactor(SkillType t)
    {
        if (SkillInfo.AlwaysOwned(t)) return 1f;
        UpgradeType card = t == SkillType.Caltrops ? UpgradeType.CaltropsCooldown : t == SkillType.FrostNova ? UpgradeType.FrostCooldown
                         : t == SkillType.Thunder ? UpgradeType.ThunderCooldown : t == SkillType.FireNova ? UpgradeType.FireCooldown : UpgradeType.NitroCooldown;
        return Stats != null ? Stats.SkillCooldownFactor(card) : 1f;
    }

    float Sum(UpgradeType card) => Stats != null ? Stats.CardSum(card) : 0f;
    // Skill damage follows the weapon damage card (TruckStats.SkillDamageFactor); old skill-damage picks still add.
    float DamageFactor(UpgradeType oldCard) => Stats != null ? Stats.SkillDamageFactor(oldCard) : 1f;

    public float CaltropsSeconds => SkillInfo.CaltropsDropSeconds * (1f + Sum(UpgradeType.CaltropsDuration));
    public float CaltropsDamageFactor => DamageFactor(UpgradeType.CaltropsDamage);
    // Garage "Усилитель умений" factor on every area skill radius.
    float AreaFactor => Stats != null ? Stats.SkillRadiusGarageMultiplier : 1f;
    public float FrostRadius => SkillInfo.FrostRadius * (1f + Sum(UpgradeType.FrostRadius)) * AreaFactor;
    public float FrostFactor => 1f + Sum(UpgradeType.FrostDuration);
    public float ThunderRadius => SkillInfo.ThunderRadius * (1f + Sum(UpgradeType.ThunderRadius)) * AreaFactor;
    public float ThunderDamage => SkillInfo.ThunderDamage * DamageFactor(UpgradeType.ThunderDamage);
    public float FireNovaRadius => SkillInfo.FireNovaRadius * (1f + Sum(UpgradeType.FireRadius)) * AreaFactor;
    public float FireNovaSeconds => SkillInfo.FireNovaSeconds * (1f + Sum(UpgradeType.FireDuration));
    public float FireNovaDamageFactor => DamageFactor(UpgradeType.FireDamage);
    public float NitroSeconds => SkillInfo.NitroSeconds * (1f + Sum(UpgradeType.NitroDuration));

    // ---------- Frame ----------

    void Update()
    {
        if (Entity == null) return;
        float dt = Time.deltaTime;
        Ensure();
        for (int i = 0; i < SkillInfo.Count; i++)
            if (State.skillCooldowns[i] > 0f) State.skillCooldowns[i] = Mathf.Max(0f, State.skillCooldowns[i] - dt);

        if (!Entity.IsAlive)
        {
            repairLeft = unstuckLeft = magnetLeft = 0f;
            if (caltropsLeft > 0f || nitroLeft > 0f) { caltropsLeft = nitroLeft = 0f; EndNitro(); }
        }
        else
        {
            ReadInput();
            UpdateCaltrops(dt);
            UpdateNitro(dt);
            UpdateRepair(dt);
            UpdateUnstuck(dt);
            if (magnetLeft > 0f)
            {
                magnetLeft = Mathf.Max(0f, magnetLeft - dt);
                // The pull keeps working the whole time (BiomassSystem asks MagnetActive every frame, so orbs dropped later fly in too);
                // a gentle full-radius ring shows that the field is still on.
                magnetPulse -= dt;
                if (magnetPulse <= 0f && magnetLeft > 0f)
                {
                    magnetPulse = MagnetPulseInterval;
                    SkillFx.MagnetPulse(transform.position, MagnetRadius, Mathf.Min(MagnetPulseInterval, magnetLeft));
                }
            }
        }
        UpdatePatches(dt);
    }

    void ReadInput()
    {
        var game = GameManager.Instance;
        var kb = Keyboard.current;
        if (kb == null || game == null || game.LocalTruck != Entity || !game.IsStarted || game.IsPaused) return;
        if (game.garage != null && game.garage.IsOpen) return;
        if (kb.jKey.wasPressedThisFrame) Activate(SkillType.HelicopterRescue);
        if (kb.zKey.wasPressedThisFrame) Activate(SkillType.Caltrops);
        if (kb.vKey.wasPressedThisFrame) Activate(SkillType.FrostNova);
        if (kb.gKey.wasPressedThisFrame) Activate(SkillType.Thunder);
        if (kb.bKey.wasPressedThisFrame) Activate(SkillType.Nitro);
        if (kb.nKey.wasPressedThisFrame) Activate(SkillType.FireNova);
        if (kb.yKey.wasPressedThisFrame) Activate(SkillType.Repair);
        if (kb.uKey.wasPressedThisFrame) Activate(SkillType.Unstuck);
        if (kb.backquoteKey.wasPressedThisFrame) Activate(SkillType.Magnet);
    }

    // Uses the skill if it is bought, off cooldown and the truck is free to act. Returns true when it fired.
    public bool Activate(SkillType t)
    {
        if (!Entity.IsAlive || State.convoyEscaping || Rescue.Attached || !Ready(t)) return false;
        using var telemetry = SessionLog.Source("skill", t.ToString());
        switch (t)
        {
            case SkillType.HelicopterRescue:
                if (!Rescue.Dispatch()) return false;
                break;
            case SkillType.Caltrops:
                if (caltropsLeft > 0f) return false;
                caltropsLeft = caltropsTotal = CaltropsSeconds;
                dropped = false;
                break;
            case SkillType.FrostNova: CastFrost(); break;
            case SkillType.FireNova: CastFireNova(); break;
            case SkillType.Thunder: CastThunder(); break;
            case SkillType.Nitro:
                if (nitroLeft > 0f) return false;
                nitroLeft = nitroTotal = NitroSeconds;
                BeginNitro();
                break;
            case SkillType.Repair:
                // Cooldown starts when the repair is done (UpdateRepair); a cancelled repair costs nothing.
                if (repairLeft > 0f || !Standing || Entity.Damage == null || Entity.Damage.Overall <= 0f) return false;
                repairLeft = repairTotal = SkillInfo.RepairUseSeconds(RepairLevel);
                SessionLog.SkillCast(t, Entity.Id, CooldownTotal(t));
                Changed?.Invoke();
                return true;
            case SkillType.Magnet:
                if (magnetLeft > 0f) return false;
                magnetLeft = SkillInfo.MagnetSeconds;
                magnetPulse = MagnetPulseInterval;
                SkillFx.MagnetPulse(transform.position, MagnetRadius, Mathf.Min(MagnetPulseInterval, magnetLeft));
                break;
            case SkillType.Unstuck:
                if (unstuckLeft > 0f) return false;
                unstuckLeft = SkillInfo.UnstuckSeconds;
                SessionLog.SkillCast(t, Entity.Id, CooldownTotal(t));
                Changed?.Invoke();
                return true;
        }
        SessionLog.SkillCast(t, Entity.Id, CooldownTotal(t));
        SetCooldown(t, CooldownTotal(t));
        Changed?.Invoke();
        return true;
    }

    // ---------- Repair ----------

    bool Standing => Entity.Body == null || Entity.Body.linearVelocity.magnitude <= SkillInfo.RepairMoveLimit;

    void UpdateRepair(float dt)
    {
        if (repairLeft <= 0f) return;
        if (!Standing) { SessionLog.Event("skill_end", "skill", "Repair", "result", "interrupted", "truck", Entity.Id); repairLeft = 0f; Changed?.Invoke(); return; }   // moved: the repair is interrupted
        repairLeft = Mathf.Max(0f, repairLeft - dt);
        if (repairLeft > 0f) return;
        Entity.Damage.Repair();
        SessionLog.Event("skill_end", "skill", "Repair", "result", "completed", "truck", Entity.Id);
        SkillFx.Nova(transform.position, 3f, new Color(0.45f, 0.95f, 0.5f, 0.5f), 0.7f);
        SetCooldown(SkillType.Repair, CooldownTotal(SkillType.Repair));
        Changed?.Invoke();
    }

    // ---------- Unstuck ----------

    void UpdateUnstuck(float dt)
    {
        if (unstuckLeft <= 0f) return;
        unstuckLeft = Mathf.Max(0f, unstuckLeft - dt);
        if (unstuckLeft > 0f) return;
        Unstuck();
        Changed?.Invoke();
    }

    // Moves the truck UnstuckSide m to its right (else its left), onto the ground there plus a small lift, upright, at rest.
    void Unstuck()
    {
        Vector3 right = Flat(transform.right).normalized;
        Vector3 from = transform.position;
        Vector3 best = Vector3.zero;
        bool found = false;
        for (int i = 0; i < 2 && !found; i++)
        {
            Vector3 p = from + right * (i == 0 ? SkillInfo.UnstuckSide : -SkillInfo.UnstuckSide);
            p.y = GroundAt(p, from.y) + SkillInfo.UnstuckLift;
            best = p;
            found = SpotFree(p);
        }
        SkillFx.Nova(from, 2.5f, new Color(0.95f, 0.95f, 0.5f, 0.45f), 0.5f);
        var rot = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
        transform.SetPositionAndRotation(best, rot);
        var rb = Entity.Body;
        if (rb != null)
        {
            rb.position = best;
            rb.rotation = rot;
            if (!rb.isKinematic) { rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }
        }
        SkillFx.Nova(best, 2.5f, new Color(0.95f, 0.95f, 0.5f, 0.45f), 0.5f);
    }

    // Nearest ground surface below a point a few metres above the old height (not the truck itself).
    float GroundAt(Vector3 at, float fallback)
    {
        float y = fallback - SkillInfo.UnstuckLift;
        var hits = Physics.RaycastAll(at + Vector3.up * 6f, Vector3.down, 40f, ~0, QueryTriggerInteraction.Ignore);
        float bestDist = float.MaxValue;
        foreach (var h in hits)
        {
            if (h.collider.transform.IsChildOf(transform) || h.distance >= bestDist) continue;
            bestDist = h.distance;
            y = h.point.y;
        }
        return y;
    }

    bool SpotFree(Vector3 p)
    {
        Vector3 half = Entity.hullSize * 0.5f;
        Vector3 center = p + Vector3.up * (half.y + 0.2f);
        var cols = Physics.OverlapBox(center, new Vector3(half.x * 0.9f, half.y * 0.8f, half.z * 0.9f), Quaternion.Euler(0f, transform.eulerAngles.y, 0f), ~0, QueryTriggerInteraction.Ignore);
        foreach (var c in cols) if (!c.transform.IsChildOf(transform)) return false;
        return true;
    }

    // ---------- Caltrops ----------

    void UpdateCaltrops(float dt)
    {
        if (caltropsLeft <= 0f) return;
        caltropsLeft = Mathf.Max(0f, caltropsLeft - dt);
        Vector3 rear = transform.TransformPoint(Entity.hullCenter + new Vector3(0f, 0f, -Entity.hullSize.z * 0.5f - 0.4f));
        if (!dropped || Flat(rear - lastDrop).sqrMagnitude >= SkillInfo.CaltropsSpacing * SkillInfo.CaltropsSpacing)
        {
            DropPatch(rear);
            lastDrop = rear;
            dropped = true;
        }
    }

    static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

    void DropPatch(Vector3 at)
    {
        // Ground under the rear bumper: the nearest hit that is not the truck itself.
        Vector3 pos = at;
        var down = Physics.RaycastAll(at + Vector3.up * 3f, Vector3.down, 8f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        foreach (var h in down)
        {
            if (h.collider.transform.IsChildOf(transform) || h.distance >= best) continue;
            best = h.distance;
            pos = h.point;
        }
        patches.Add(new Patch { position = pos, expires = Time.time + SkillInfo.CaltropsPatchLife, view = SkillFx.CaltropPatch(pos) });
    }

    void UpdatePatches(float dt)
    {
        using var telemetry = SessionLog.Source("skill", "Caltrops");
        if (patches.Count == 0) return;
        for (int i = patches.Count - 1; i >= 0; i--)
        {
            if (Time.time < patches[i].expires) continue;
            if (patches[i].view != null) Destroy(patches[i].view.gameObject);
            patches.RemoveAt(i);
        }
        caltropsTick -= dt;
        if (caltropsTick > 0f || patches.Count == 0) return;
        caltropsTick = SkillInfo.CaltropsTick;
        var ants = AntManager.Instance;
        if (ants == null) return;

        // Every ant standing on any patch is hit once per tick, however many patches overlap.
        unique.Clear();
        foreach (var p in patches)
        {
            hits.Clear();
            ants.QueryRadius(p.position, SkillInfo.CaltropsPatchRadius, hits);
            foreach (var a in hits) if (a.alive && !a.Hidden && a.position.y < p.position.y + 1.5f) unique.Add(a);
        }
        float dmg = SkillInfo.CaltropsDps * SkillInfo.CaltropsTick * CaltropsDamageFactor;
        foreach (var a in unique)
        {
            ants.Damage(a, dmg, Entity.Id);
            if (a.alive) ants.ApplyBleed(a, SkillInfo.BleedSeconds, Entity.Id);
        }
    }

    void ClearPatches()
    {
        foreach (var p in patches) if (p.view != null) Destroy(p.view.gameObject);
        patches.Clear();
    }

    void OnDestroy() => ClearPatches();

    // ---------- Frost nova ----------

    void CastFrost()
    {
        var ants = AntManager.Instance;
        float radius = FrostRadius;
        Vector3 center = transform.position;
        SkillFx.Nova(center, radius, new Color(0.55f, 0.88f, 1f, 0.55f), 0.7f);
        if (ants == null) return;
        hits.Clear();
        ants.QueryRadius(center, radius, hits);
        float f = FrostFactor;
        int affected = 0;
        foreach (var a in hits)
        {
            if (!a.alive || a.Hidden) continue;
            affected++;
            ants.ApplyStun(a, SkillInfo.FrostStun * f);
            ants.ApplySlow(a, (SkillInfo.FrostStun + SkillInfo.FrostSlow) * f);   // the slow starts with the freeze and outlasts the stun
            SkillFx.IceChunk(a.position, a.role.Height);
        }
        SessionLog.Event("skill_effect", "skill", "FrostNova", "truck", Entity.Id, "targets", affected);
    }

    // ---------- Fire nova ----------

    void CastFireNova()
    {
        var ants = AntManager.Instance;
        float radius = FireNovaRadius;
        Vector3 center = transform.position;
        SkillFx.Nova(center, radius, new Color(1f, 0.45f, 0.1f, 0.6f), 0.8f);
        SkillFx.Nova(center, radius * 0.6f, new Color(1f, 0.15f, 0.05f, 0.5f), 0.55f);
        if (ants == null) return;
        hits.Clear();
        ants.QueryRadius(center, radius, hits);
        float seconds = FireNovaSeconds, scale = FireNovaDamageFactor * SkillInfo.FireNovaDps / AmmoInfo.FireDps;
        int affected = 0;
        foreach (var a in hits)
        {
            if (!a.alive || a.Hidden) continue;
            affected++;
            ants.ApplyBurn(a, seconds, scale, Entity.Id);
        }
        var hills = AnthillSystem.Instance;
        if (hills != null) hills.IgniteHills(center, radius, AmmoInfo.HillBurnSeconds, Entity.Id);
        SessionLog.Event("skill_effect", "skill", "FireNova", "truck", Entity.Id, "targets", affected);
    }

    // ---------- Truck thunder ----------

    void CastThunder()
    {
        var ants = AntManager.Instance;
        float radius = ThunderRadius;
        Vector3 center = transform.position;
        SkillFx.Nova(center, radius, new Color(0.8f, 0.8f, 1f, 0.35f), 0.5f);
        if (ants == null) return;
        hits.Clear();
        ants.QueryRadius(center, radius, hits);
        hits.Sort((p, q) => Flat(p.position - center).sqrMagnitude.CompareTo(Flat(q.position - center).sqrMagnitude));
        float dmg = ThunderDamage;
        int bolts = 0;
        foreach (var a in hits)
        {
            if (!a.alive || a.Hidden) continue;
            if (bolts++ < SkillFx.MaxBolts) SkillFx.Bolt(a.AimPoint);
            ants.ApplyStun(a, SkillInfo.ThunderStun);
            ants.ApplyDaze(a, SkillInfo.ThunderStun + SkillInfo.ThunderDaze);
            DamageNumbersFx.Context = DamageNumbersFx.Kind.Electric;
            ants.Damage(a, dmg, Entity.Id);
            DamageNumbersFx.Context = DamageNumbersFx.Kind.Normal;
        }
        SessionLog.Event("skill_effect", "skill", "Thunder", "truck", Entity.Id, "targets", bolts);
        if (bolts == 0) SkillFx.Bolt(center + transform.forward * 4f);   // nothing in range: still a visible strike
        Sfx.Play2D(Sfx.Id.Explosion);
    }

    // ---------- Nitro ----------

    void BeginNitro()
    {
        var car = Entity.Car;
        if (car != null) car.nitro = true;
        if (nitroFx == null) nitroFx = SkillFx.NitroTrail(transform, Entity);
        if (nitroFx != null) nitroFx.SetActive(true);
    }

    void UpdateNitro(float dt)
    {
        if (nitroLeft <= 0f) return;
        nitroLeft = Mathf.Max(0f, nitroLeft - dt);
        if (nitroLeft <= 0f) EndNitro();
    }

    void EndNitro()
    {
        var car = Entity != null ? Entity.Car : null;
        if (car != null) car.nitro = false;
        if (nitroFx != null) nitroFx.SetActive(false);
    }

    // ---------- Debug text ----------

    public string Report()
    {
        var sb = new System.Text.StringBuilder("skills:");
        for (int i = 0; i < SkillInfo.Count; i++)
        {
            var t = (SkillType)i;
            sb.Append(' ').Append(t).Append(Owns(t) ? "" : "(no)");
            if (Owns(t)) sb.Append($" cd {Cooldown(t):0}/{CooldownTotal(t):0}");
            if (ActiveLeft(t) > 0f) sb.Append($" ACTIVE {ActiveLeft(t):0.0}");
        }
        sb.Append($" patches {patches.Count}");
        return sb.ToString();
    }
}

