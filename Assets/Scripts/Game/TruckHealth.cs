using System;
using UnityEngine;

public class TruckHealth : MonoBehaviour
{
    public TruckStats stats;

    public float Current { get; private set; }
    public float Max { get; private set; }
    public bool IsDead { get; private set; }

    public event Action Died;
    public event Action<float> Damaged;

    void Awake()
    {
        Max = stats.MaxHealth;
        Current = Max;
        stats.Changed += OnStatsChanged;
    }

    void OnDestroy()
    {
        if (stats != null) stats.Changed -= OnStatsChanged;
    }

    void OnStatsChanged()
    {
        float newMax = stats.MaxHealth;
        if (newMax > Max) Current += newMax - Max; // added max health arrives already filled
        Max = newMax;
        Current = Mathf.Min(Current, Max);
    }

    public void TakeDamage(float amount)
    {
        if (IsDead || DebugOptions.Invulnerable) return;
        Current -= amount;
        Damaged?.Invoke(amount);
        if (Current <= 0f) Kill();
    }

    public void Kill()
    {
        if (IsDead) return;
        Current = 0f;
        IsDead = true;
        Died?.Invoke();
    }

    public void Heal(float amount)
    {
        if (IsDead) return;
        Current = Mathf.Min(Max, Current + amount);
    }

    // Fresh truck: alive with full health.
    public void Revive()
    {
        Max = stats.MaxHealth;
        Current = Max;
        IsDead = false;
    }

    public void Restore(float health)
    {
        Revive();
        Current = Mathf.Clamp(health, 1f, Max);
    }
}
