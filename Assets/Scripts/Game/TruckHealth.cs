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
        Heal(stats.RegenPerSecond * Time.deltaTime);
    }

    void OnStatsChanged()
    {
        float newMax = stats.MaxHealth;
        if (newMax > Max && !IsDead) State.health += newMax - Max; // added max health arrives already filled
        Max = newMax;
        State.health = Mathf.Min(State.health, Max);
    }

    public void TakeDamage(float amount, int sourceId)
    {
        if (IsDead || DebugOptions.Invulnerable) return;
        amount *= stats.DamageTakenMultiplier; // plating cards
        State.health -= amount;
        Damaged?.Invoke(amount, sourceId);
        if (State.health <= 0f) Kill(sourceId);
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
        Max = stats.MaxHealth;
        State.health = Max;
        State.dead = false;
    }

    public void Restore(float health)
    {
        Revive();
        State.health = Mathf.Clamp(health, 1f, Max);
    }
}
