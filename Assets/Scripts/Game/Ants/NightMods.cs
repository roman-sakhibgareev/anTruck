using UnityEngine;

// What night does to the ants. Every modifier reads DayNightCycle.Night (0 day .. 1 full night,
// smooth at dusk and dawn) and blends the daytime value towards the "night..." value in
// AnthillSettings; with no DayNightCycle in the scene, or Enabled off (debug menu), it is all
// daytime. Night makes ants bolder near their hills and raids bigger in number but smaller in
// size — foragers stay home, hunters multiply (design: Docs/Design/NIGHT_ANTS.md).
public static class NightMods
{
    // Debug switch (F1 menu): off = the ants ignore the time of day.
    public static bool Enabled = true;

    public static float Factor => Enabled && DayNightCycle.Instance != null ? DayNightCycle.Instance.Night : 0f;

    // 'dayValue' at Factor 0, dayValue * nightMul at Factor 1.
    public static float Scale(float dayValue, float nightMul) => dayValue * Mathf.Lerp(1f, nightMul, Factor);

    // How far a group (or one of its ants) sees a truck.
    public static float Sight(AnthillSettings s, bool enraged) =>
        Scale(enraged ? s.enragedRadius : s.aggroRadius * s.combatSightMul, s.nightAggroMul);

    // Multiplier of the leash radius: sight and leash grow together, or ants would chase and drop at once.
    public static float Leash(AnthillSettings s) => Scale(1f, s.nightAggroMul);

    public static float Speed(AnthillSettings s) => Scale(1f, s.nightSpeedMul);

    public static bool ForagingAllowed(AnthillSettings s) => Factor < s.nightForageStop;

    public static int RaidSoldiers(AnthillSettings s, int dayValue) =>
        Mathf.Max(1, Mathf.RoundToInt(Scale(dayValue, s.nightRaidSizeMul)));

    public static int HunterMax(AnthillSettings s, int tier) =>
        Mathf.RoundToInt(Scale(s.HunterMax(tier), s.nightHunterMaxMul));

    public static float HunterRespawn(AnthillSettings s, float dayValue) => Scale(dayValue, s.nightHunterRespawnMul);

    public static float EliteChance(AnthillSettings s, float dayValue) => Scale(dayValue, s.nightEliteChanceMul);

    public static string Report(AnthillSettings s) => s == null ? "night: no settings"
        : $"night={Factor:0.00} enabled={Enabled} sight={Sight(s, false):0}/{Sight(s, true):0}m leash x{Leash(s):0.00} raidSpeed x{Speed(s):0.00}"
        + $" foraging={(ForagingAllowed(s) ? "yes" : "no")} raid14->{RaidSoldiers(s, 14)} hunterMax(t0)={HunterMax(s, 0)}";
}
