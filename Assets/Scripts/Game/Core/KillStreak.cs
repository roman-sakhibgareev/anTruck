using System;
using UnityEngine;

// Kill streak of the local truck, Devil May Cry style (Docs/Design/KILL_STREAKS.md).
// Plain logic: GameManager feeds it kills and time, the HUD only reads it. Not saved (a streak is seconds long).
public class KillStreak
{
    // Tuning tables. Rank 0 = no rank yet.
    public static readonly int[] Thresholds = { 5, 10, 20, 35, 55, 80, 120 };
    public static readonly string[] Letters = { "", "D", "C", "B", "A", "S", "SS", "SSS" };
    public static readonly string[] Words = { "", "Неплохо", "Хорошо", "Жарко", "Бешено", "Сокрушительно", "Беспощадно", "Мясорубка" };
    // XP orb multiplier per rank (index = Rank).
    public static readonly float[] XpMultipliers = { 1f, 1.1f, 1.2f, 1.35f, 1.5f, 1.7f, 1.85f, 2f };
    public const float Window = 8f;   // seconds without a kill before the streak is lost
    public const int DowngradeFromRank = 5;       // S and above are downgraded one tier at a time instead of vanishing
    const float FadeSpeedup = 0.7f, MinWindow = 1.5f;   // each consecutive downgrade gets a shorter timer
    float window = Window;
    int downgrades;

    public static bool HudEnabled = true;

    public int Count { get; private set; }
    public int Rank { get; private set; }
    public float TimeLeft { get; private set; }
    public float Fraction => Count > 0 ? Mathf.Clamp01(TimeLeft / window) : 0f;
    public float XpMultiplier => XpMultipliers[Rank];
    public string Letter => Letters[Rank];
    public string Word => Words[Rank];

    public event Action<int> RankChanged;   // new rank (also on a drop to 0 when the streak ends)
    public event Action<int> Killed;        // new count

    public static int RankFor(int count)
    {
        int r = 0;
        while (r < Thresholds.Length && count >= Thresholds[r]) r++;
        return r;
    }

    public void RegisterKill()
    {
        Count++;
        window = Window;
        downgrades = 0;
        TimeLeft = window;
        int rank = RankFor(Count);
        Killed?.Invoke(Count);
        if (rank != Rank) { Rank = rank; RankChanged?.Invoke(rank); }
    }

    public void Tick(float dt)
    {
        if (Count == 0) return;
        TimeLeft -= dt;
        if (TimeLeft > 0f) return;
        // A streak that reached S fades tier by tier (S -> A -> B ... each step faster) unless the kills resume.
        if ((Rank >= DowngradeFromRank || downgrades > 0) && Rank > 1)
        {
            Rank--;
            Count = Thresholds[Rank - 1];
            downgrades++;
            window = Mathf.Max(MinWindow, Window * Mathf.Pow(FadeSpeedup, downgrades));
            TimeLeft = window;
            RankChanged?.Invoke(Rank);
            return;
        }
        Reset();
    }

    public void Reset()
    {
        bool hadRank = Rank != 0;
        Count = 0;
        Rank = 0;
        TimeLeft = 0f;
        window = Window;
        downgrades = 0;
        if (hadRank) RankChanged?.Invoke(0);
    }
}
