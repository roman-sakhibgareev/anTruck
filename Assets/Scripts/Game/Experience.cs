using System;
using UnityEngine;

public class Experience : MonoBehaviour
{
    public int baseXpToLevel = 5;
    public int xpGrowthPerLevel = 4;

    public int Level { get; private set; } = 1;
    public int Xp { get; private set; }
    public int XpToNext => baseXpToLevel + xpGrowthPerLevel * (Level - 1);

    public event Action LeveledUp;

    public void ResetProgress() => Restore(1, 0);

    public void Restore(int level, int xp)
    {
        Level = Mathf.Max(1, level);
        Xp = Mathf.Max(0, xp);
    }

    public void Add(int amount)
    {
        Xp += amount;
        while (Xp >= XpToNext)
        {
            Xp -= XpToNext;
            Level++;
            LeveledUp?.Invoke();
        }
    }
}
