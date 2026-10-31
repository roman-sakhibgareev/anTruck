using System;
using UnityEngine;

// Global ant evolution: the more ants the players kill, the stronger the new ones are.
// Tier 0 = standard, 1 = green, 2 = blue, 3 = red. Every ant group (anthill and what it sends
// out) has a tier it was born with; an anthill moves up to the current global tier when it lays
// its next ant, new anthills start at the current one. The tier scales health and damage and
// tints the models.
public static class Evolution
{
    public const int MaxTier = 3;

    // Evolution runs this many times slower than the original tuning (kills needed x this).
    public const int EvolutionSlowdown = 3;
    // Kills needed to reach tier 1, 2, 3 (original 120 / 450 / 1100, x EvolutionSlowdown).
    public static int[] killsForTier = { 0, 120 * EvolutionSlowdown, 450 * EvolutionSlowdown, 1100 * EvolutionSlowdown };
    public static float[] hpMultiplier = { 1f, 1.6f, 2.5f, 4f };
    public static float[] damageMultiplier = { 1f, 1.4f, 2f, 3f };
    public static readonly string[] names = { "обычные", "зелёные", "синие", "красные" };
    public static readonly Color[] tints =
    {
        Color.white,
        new Color(0.55f, 1f, 0.5f),
        new Color(0.5f, 0.65f, 1f),
        new Color(1f, 0.4f, 0.35f),
    };

    // Debug: fixed global tier (-1 = from kills).
    public static int forcedTier = -1;

    public static event Action<int> TierChanged;
    static int lastTier;

    public static int Kills
    {
        get { var g = GameManager.Instance; return g != null ? g.Stats.evolutionKills : 0; }
        set { var g = GameManager.Instance; if (g != null) g.Stats.evolutionKills = Mathf.Max(0, value); Refresh(); }
    }

    // Anthills destroyed (AnthillSystem.AnthillsDestroyed, already in the save): each counts as one kill.
    public static int HillKills
    {
        get { var a = AnthillSystem.Instance; return a != null ? a.AnthillsDestroyed : 0; }
    }

    // Evolution progress = whichever is bigger: kills + hill kills, or kills x 2 (so a pure ant-killer
    // evolves twice as fast as the old rule, and hill raids add on top for a player who hunts hills).
    public static int Progress
    {
        get { int k = Kills; return Mathf.Max(k + HillKills, k * 2); }
    }

    public static int Tier
    {
        get
        {
            if (forcedTier >= 0) return Mathf.Min(forcedTier, MaxTier);
            int kills = Progress, tier = 0;
            for (int i = 1; i <= MaxTier; i++) if (kills >= killsForTier[i]) tier = i;
            return tier;
        }
    }

    public static float HpMult(int tier) => hpMultiplier[Mathf.Clamp(tier, 0, MaxTier)];
    public static float DamageMult(int tier) => damageMultiplier[Mathf.Clamp(tier, 0, MaxTier)];
    public static Color Tint(int tier) => tints[Mathf.Clamp(tier, 0, MaxTier)];

    // Stripe paint of an evolved ant (zebra / tiger look over the natural colour); tier 4+ = black.
    public static Color StripeColor(int tier)
    {
        switch (tier)
        {
            case 1: return new Color(0.2f, 0.9f, 0.15f);
            case 2: return new Color(0.15f, 0.35f, 1f);
            case 3: return new Color(0.95f, 0.1f, 0.08f);
            default: return tier >= 4 ? new Color(0.03f, 0.03f, 0.04f) : Color.white;
        }
    }
    // Share of the body covered by stripes: grows with the tier.
    // Stripes are off: the saturated bands covered the ant texture and read as a glow. Restore the old value to bring them back:
    // tier <= 0 ? 0f : Mathf.Min(0.3f + 0.08f * tier, 0.62f).
    public static float StripeCoverage(int tier) => 0f;
    public static string Name(int tier) => names[Mathf.Clamp(tier, 0, MaxTier)];

    // Kills still needed for the next tier (0 at the top).
    public static int KillsToNext => Tier >= MaxTier ? 0 : Mathf.Max(0, killsForTier[Tier + 1] - Progress);

    // Call when the hill-kill count changes (an anthill was destroyed).
    public static void NotifyHillKill() => Refresh();

    public static void RegisterKill(AntRoleType role)
    {
        var g = GameManager.Instance;
        if (g == null) return;
        g.Stats.evolutionKills += role == AntRoleType.Queen ? 10 : 1;
        Refresh();
    }

    // Call after loading / resetting the world so a tier change is not announced as news.
    public static void Sync() => lastTier = Tier;

    static void Refresh()
    {
        int tier = Tier;
        if (tier == lastTier) return;
        lastTier = tier;
        TierChanged?.Invoke(tier);
    }
}
