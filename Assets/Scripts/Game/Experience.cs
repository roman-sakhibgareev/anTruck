using System;
using UnityEngine;

// Level and XP of a truck (TruckState.level / xp).
public class Experience : MonoBehaviour
{
    public float baseXp = 2f;
    public float growth = 0.7f;
    public float exponent = 1.3f;
    [Tooltip("Scales the growing part of the curve (level 1 still needs baseXp). 0.75 = every gap 25% shorter at high levels.")]
    public float gapScale = 0.75f;
    [Tooltip("Global XP gain multiplier applied to every XP source (orbs, quest); level thresholds are unchanged.")]
    public float globalXpGainMultiplier = 1.25f;

    TruckEntity entity;
    TruckState State => (entity != null ? entity : entity = GetComponent<TruckEntity>()).State;

    public int Level => State.level;
    // Level for stat bonuses: 1 while the truck state is not there yet (stats evaluate during Awake).
    public int LevelSafe { get { var e = entity != null ? entity : entity = GetComponent<TruckEntity>(); return e != null && e.State != null ? e.State.level : 1; } }
    public int Xp => State.xp;
    // Slower levelling: the old curve x2 at the start, the factor keeps growing with the level (not serialized,
    // so scenes with the old field values pick it up).
    const float SlowStart = 2f, SlowPerLevel = 0.06f;
    public int XpToNext => Mathf.Max(2, Mathf.RoundToInt((baseXp + gapScale * growth * Mathf.Pow(Level - 1, exponent)) * (SlowStart + SlowPerLevel * (Level - 1))));

    public event Action LeveledUp;

    public void ResetProgress() => Restore(1, 0);

    public void Restore(int level, int xp)
    {
        State.level = Mathf.Max(1, level);
        State.xp = Mathf.Max(0, xp);
    }

    float xpRemainder; // fraction left over by the XP-bonus card

    public void Add(int amount)
    {
        if (State.convoyEscaping) return;
        var stats = entity != null ? entity.Stats : GetComponent<TruckStats>();
        float gained = amount * globalXpGainMultiplier * (stats != null ? stats.XpGainMultiplier : 1f) + xpRemainder;
        int whole = Mathf.FloorToInt(gained);
        xpRemainder = gained - whole;
        SessionLog.XpGain(State.truckId, amount, whole);
        State.xp += whole;
        while (State.xp >= XpToNext)
        {
            State.xp -= XpToNext;
            State.level++;
            SessionLog.Event("level", "truck", State.truckId, "level", State.level, "xp", State.xp, "nextXp", XpToNext);
            LeveledUp?.Invoke();
        }
    }
}
