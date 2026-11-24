using System;
using UnityEngine;

// Truck health logic over TruckState.health / dead. Damage arrives through
// WorldActions.ApplyDamage (this component is the truck's IDamageable).
public class TruckHealth : MonoBehaviour, IDamageable
{
    public TruckStats stats;

    TruckEntity entity;
    TruckEntity Entity => entity != null ? entity : entity = GetComponent<TruckEntity>();
    TruckState State => Entity.State;

    public int Id => Entity.Id;
    public bool IsAlive => !IsDead;
    public float Current => State.health;
    public float Max { get; private set; }
    public bool IsDead => State.dead;

    public event Action Died;
    // (amount, source entity id)
    public event Action<float, int> Damaged;
    // A lethal hit was survived with a "Второе дыхание" charge (GARAGE_EQUIPMENT.md).
    public event Action Survived;

    [Header("Survive death (Revive garage slot)")]
    public const float reviveHealthShare = 1f;   // a survive-death charge restores full health
    [Tooltip("Seconds of invulnerability after a save.")]
    public float reviveInvulnSeconds = 3f;
    float invulnUntil = -1f;
    public bool ReviveShielded => Time.time < invulnUntil;
    public bool EscapeConcealed => State.convoyEscaping && ReviveShielded;
    public int ReviveCharges => State.reviveCharges;
    public int SuperBreaths => State.superBreath;
    // Lethal hits the truck can still survive (bought charges + the level-25 card's one): shown in the HUD and the garage.
    public int Breaths => State.reviveCharges + State.superBreath;

    void Awake()
    {
        Max = stats.MaxHealth;
        if (State.health <= 0f && !State.dead) State.health = Max;
        stats.Changed += OnStatsChanged;
    }

    void OnDestroy()
    {
        if (stats != null) stats.Changed -= OnStatsChanged;
    }

    // Auto-repair from the Regen cards (game time: stops while paused).
    void Update()
    {
        if (IsDead || Time.deltaTime <= 0f || !stats.HasRegen || State.health >= Max) return;
        Heal(stats.RegenPerSecond * Time.deltaTime);   // fixed HP per second
    }

    void OnStatsChanged()
    {
        float newMax = State.convoyEscaping ? TruckSupaCards.EscapeHealth : stats.MaxHealth;
        if (newMax > Max && !IsDead) State.health += newMax - Max; // added max health arrives already filled
        Max = newMax;
        State.health = Mathf.Min(State.health, Max);
    }

    float AntResist
    {
        get
        {
            var ch = GetComponent<TruckChassis>();
            var spec = ch != null ? TruckSpecs.Get(ch.Current) : null;
            return spec != null ? spec.antResist : 0f;
        }
    }

    public void TakeDamage(float amount, int sourceId)
    {
        if (IsDead || DebugOptions.Invulnerable || ReviveShielded || Entity.Skills.Rescue.Attached) return;
        var supa = GetComponent<TruckSupaCards>();
        if (supa != null) amount = supa.AbsorbScrap(amount);
        if (amount <= 0f) return;
        if (Entity.Armor != null) amount = Entity.Armor.Absorb(amount, sourceId);   // bolt-on plates (ARMOR_PLATES.md)
        amount *= stats.DamageTakenMultiplier; // plating cards
        if (sourceId != 0) amount *= 1f - AntResist;   // secret vehicles take less damage from ants
        State.health -= amount;
        Damaged?.Invoke(amount, sourceId);
        if (State.health <= 0f && !TrySurvive()) Kill(sourceId);
    }

    // Spends a survive-death charge: back to a share of max health with a short invulnerability.
    // Not while a garage preview is on (the truck is in the hangar then anyway).
    bool TrySurvive()
    {
        if (Entity.Loadout != null && Entity.Loadout.Previewing) return false;
        if (State.reviveCharges > 0) State.reviveCharges--;
        else if (State.superBreath > 0) State.superBreath--;   // level-25 super card: one extra breath per run
        else return false;
        State.health = Mathf.Max(1f, Max * reviveHealthShare);
        invulnUntil = Time.time + reviveInvulnSeconds;
        Survived?.Invoke();
        ReviveFx.Play(Entity, reviveInvulnSeconds);
        return true;
    }

    // Bought survive-death charges (a tier upgrade passes only the difference). Not refilled at the base.
    public void GrantReviveCharges(int n) => State.reviveCharges = Mathf.Max(0, State.reviveCharges + n);

    public void ProtectEscapeLaunch()
    {
        if (State.convoyEscaping) invulnUntil = Time.time + 2f;
    }

    public void Kill(int sourceId)
    {
        if (IsDead) return;
        State.health = 0f;
        State.dead = true;
        Died?.Invoke();
    }

    public void Heal(float amount)
    {
        if (IsDead) return;
        State.health = Mathf.Min(Max, State.health + amount);
    }

    // Fresh truck: alive with full health.
    public void Revive()
    {
        Max = State.convoyEscaping ? TruckSupaCards.EscapeHealth : stats.MaxHealth;
        State.health = Max;
        State.dead = false;
        invulnUntil = -1f;
        if (Entity.Damage != null) Entity.Damage.Repair();
    }

    public void Restore(float health)
    {
        Revive();
        State.health = Mathf.Clamp(health, 1f, Max);
    }
}

