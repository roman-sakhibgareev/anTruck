using System;
using UnityEngine;

// Global ant evolution: the more ants the players kill, the stronger the new ones are.
// Tier 0 = standard, 1 = green, 2 = blue, 3 = yellow, 4 = red, 5 = black, 6 = white. Every ant group (anthill and what it
// sends out) has a tier it was born with; an anthill moves up to the current global tier when it lays
// its next ant, new anthills start at the current one. The tier scales health and damage and
// tints the models.
public static class Evolution
{
    public const int MaxTier = 6;

    // A tier is reached by EITHER path: killsForTier ant kills, OR mixedKills ant kills plus
    // mixedHills anthills destroyed (Docs/Design/ANTHILL_LEVELS_AND_EVOLUTION.md).
    public static int[] killsForTier = { 0,  800, 2400, 4800,  7000, 12500, 22000 };
    public static int[] mixedKills   = { 0,  400, 1200, 2400,  3500,  5000,  8500 };
    public static int[] mixedHills   = { 0,    8,   16,   24,    32,    40,    50 };
    public static float[] hpMultiplier = { 1f, 1.6f, 2.5f, 3.2f, 4f, 6f, 9f };
    public static float[] damageMultiplier = { 1f, 1.4f, 2f, 2.5f, 3f, 4f, 5.5f };
    public static float[] speedMultiplier = { 1f, 1.1f, 1.2f, 1.25f, 1.3f, 1.5f, 1.65f };    // walking speed by tier
    public static float[] rewardMultiplier = { 1f, 1.1f, 1.2f, 1.25f, 1.3f, 1.5f, 1.8f };   // biomass per kill by tier
    // Endgame biomass buys little; XP must still support levels and card builds. Combat scaling stays brutal.
    public static readonly float[] xpMultiplier = { 1f, 1.1f, 1.25f, 1.5f, 1.8f, 2.4f, 3.2f };
    public static readonly string[] names = { "обычные", "зелёные", "синие", "жёлтые", "красные", "чёрные", "белые" };
    public static readonly Color[] tints =
    {
        Color.white,
        new Color(0.55f, 1f, 0.5f),
        new Color(0.5f, 0.65f, 1f),
        new Color(1f, 0.92f, 0.35f),
        new Color(1f, 0.4f, 0.35f),
        new Color(0.3f, 0.3f, 0.35f),
        new Color(1f, 1f, 1f),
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

    // Tier i is reached by kills >= killsForTier[i], or by kills >= mixedKills[i] with hills >= mixedHills[i].
    public static bool Reached(int i, int kills, int hills) =>
        kills >= killsForTier[i] || (kills >= mixedKills[i] && hills >= mixedHills[i]);

    // Ant Director hooks (ANT_DIRECTOR.md, Standard / Very easy): KillScale > 1 makes kills count more
    // for a strong truck; Hold() keeps the tier from rising while the player is under stress.
    public static Func<float> KillScale;
    public static Func<bool> Hold;

    // Kills as the tier tables see them (scaled by the truck rating).
    public static int EffectiveKills => Mathf.RoundToInt(Kills * (KillScale != null ? Mathf.Max(1f, KillScale()) : 1f));

    public static bool Held => (Hold != null && Hold()) || BossSystem.FightActive;

    public static int RawTier
    {
        get
        {
            if (forcedTier >= 0) return Mathf.Min(forcedTier, MaxTier);
            int kills = EffectiveKills, hills = HillKills, tier = 0;
            for (int i = 1; i <= MaxTier; i++) if (Reached(i, kills, hills)) tier = i;
            return tier;
        }
    }

    public static int Tier
    {
        get
        {
            int raw = RawTier;
            return forcedTier < 0 && raw > lastTier && Held ? lastTier : raw;
        }
    }

    // Debug text: what the next tier still needs on each path.
    public static string NextGoalText
    {
        get
        {
            int t = Tier;
            if (t >= MaxTier) return "max";
            int n = t + 1, k = EffectiveKills, h = HillKills;
            return $"{Name(n)}: {k}/{killsForTier[n]} kills, or {k}/{mixedKills[n]} kills + {h}/{mixedHills[n]} hills";
        }
    }

    public static float HpMult(int tier) => hpMultiplier[Mathf.Clamp(tier, 0, MaxTier)];
    public static float DamageMult(int tier) => damageMultiplier[Mathf.Clamp(tier, 0, MaxTier)];
    public static float SpeedMult(int tier) => speedMultiplier[Mathf.Clamp(tier, 0, MaxTier)];
    public static float RewardMult(int tier) => rewardMultiplier[Mathf.Clamp(tier, 0, MaxTier)];
    public static float XpMult(int tier) => xpMultiplier[Mathf.Clamp(tier, 0, MaxTier)];
    public static Color Tint(int tier) => tints[Mathf.Clamp(tier, 0, MaxTier)];

    // Stripe paint of an evolved ant (zebra / tiger look over the natural colour); tier 5 = black, 6 = white.
    public static Color StripeColor(int tier)
    {
        switch (tier)
        {
            case 1: return new Color(0.2f, 0.9f, 0.15f);
            case 2: return new Color(0.15f, 0.35f, 1f);
            case 3: return new Color(1f, 0.85f, 0.05f);
            case 4: return new Color(0.95f, 0.1f, 0.08f);
            case 5: return new Color(0.03f, 0.03f, 0.04f);
            default: return Color.white;
        }
    }
    // Share of the body covered by stripes: grows with the tier.
    // Stripes are back (2026-11-07) with texture-preserving paint in Ps1Lit, so they no longer read as a glow.
    public static float StripeCoverage(int tier) => tier <= 0 ? 0f : Mathf.Min(0.3f + 0.08f * tier, 0.55f);
    public static string Name(int tier) => names[Mathf.Clamp(tier, 0, MaxTier)];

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
    public static void Sync() => lastTier = RawTier;

    // The director calls this every sim tick so a released hold or a changed truck rating is announced.
    public static void Poll() => Refresh();

    static void Refresh()
    {
        int tier = Tier;
        if (tier == lastTier) return;
        lastTier = tier;
        TierChanged?.Invoke(tier);
    }
}
