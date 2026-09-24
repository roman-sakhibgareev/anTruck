using System;
using UnityEngine;

// Level and XP of a truck (TruckState.level / xp).
public class Experience : MonoBehaviour
{
    public int baseXpToLevel = 5;
    public int xpGrowthPerLevel = 4;

    TruckEntity entity;
    TruckState State => (entity != null ? entity : entity = GetComponent<TruckEntity>()).State;

    public int Level => State.level;
    public int Xp => State.xp;
    public int XpToNext => baseXpToLevel + xpGrowthPerLevel * (Level - 1);

    public event Action LeveledUp;

    public void ResetProgress() => Restore(1, 0);

    public void Restore(int level, int xp)
    {
        State.level = Mathf.Max(1, level);
        State.xp = Mathf.Max(0, xp);
    }

    public void Add(int amount)
    {
        State.xp += amount;
        while (State.xp >= XpToNext)
        {
            State.xp -= XpToNext;
            State.level++;
            LeveledUp?.Invoke();
        }
    }
}
