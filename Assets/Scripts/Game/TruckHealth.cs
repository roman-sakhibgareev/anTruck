using System;
using UnityEngine;

public class TruckHealth : MonoBehaviour
{
    public TruckStats stats;

    public float Current { get; private set; }
    public float Max { get; private set; }
    public bool IsDead { get; private set; }

    public event Action Died;

    void Awake()
    {
        Max = stats.MaxHealth;
        Current = Max;
        stats.Upgraded += OnUpgraded;
    }

    void OnDestroy()
    {
        if (stats != null) stats.Upgraded -= OnUpgraded;
    }

    void OnUpgraded(UpgradeType type)
    {
        if (type != UpgradeType.Health) return;
        float newMax = stats.MaxHealth;
        Current += newMax - Max; // the added max health arrives already filled
        Max = newMax;
    }

    public void TakeDamage(float amount)
    {
        if (IsDead || DebugOptions.Invulnerable) return;
        Current -= amount;
        if (Current <= 0f)
        {
            Current = 0f;
            IsDead = true;
            Died?.Invoke();
        }
    }
}
