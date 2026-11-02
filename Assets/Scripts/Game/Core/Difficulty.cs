using UnityEngine;

// Game difficulty (see Docs/Design/DIFFICULTY.md). Stored in the save (SaveData.difficulty, 0 =
// Standard, so old saves load as Standard) and applied at the start / load of a game.
// Ids are append-only: Hardcore = 2 is the old Standard ant pressure.
public enum GameDifficulty { Standard = 0, VeryEasy = 1, Hardcore = 2 }

public static class Difficulty
{
    public const float VeryEasyPlayerDamage = 1.2f;

    // Ant pressure on Standard / Very easy (Hardcore = 1 everywhere, the settings asset as tuned).
    public const float SoftGraceMul = 1.5f;        // unused on directed difficulties (provocation replaces the grace)
    public const float SoftAngerMul = 0.7f;        // ants' anger (band wake-up, map fill) grows 70% as fast
    public const float SoftRaidGrowthMul = 0.5f;   // failed-raid size growth x1.2 -> x1.1
    public const float SoftRaidMaxMul = 0.6f;      // pooled raid cap 200 -> 120

    public static GameDifficulty Current { get; set; } = GameDifficulty.Standard;

    public static bool Hardcore => Current == GameDifficulty.Hardcore;

    public static string Name(GameDifficulty d) =>
        d == GameDifficulty.VeryEasy ? "Очень легко" : d == GameDifficulty.Hardcore ? "Хардкор" : "Стандартная";

    public static string Name(int d) => Name(Sanitize(d));

    public static GameDifficulty Sanitize(int d) =>
        d == (int)GameDifficulty.VeryEasy ? GameDifficulty.VeryEasy :
        d == (int)GameDifficulty.Hardcore ? GameDifficulty.Hardcore : GameDifficulty.Standard;

    // New-game toggle order: Very easy -> Standard -> Hardcore -> Very easy.
    public static GameDifficulty Next(GameDifficulty d) =>
        d == GameDifficulty.VeryEasy ? GameDifficulty.Standard :
        d == GameDifficulty.Standard ? GameDifficulty.Hardcore : GameDifficulty.VeryEasy;

    // Multiplier on damage dealt by a player's truck (weapons, ammo effects, ram) to ants and anthills.
    // Base towers (their own source ids) and damage to structures/trucks are not scaled.
    public static float PlayerDamage(int sourceId)
    {
        if (Current != GameDifficulty.VeryEasy || sourceId == 0) return 1f;
        return TruckEntity.Find(sourceId) != null ? VeryEasyPlayerDamage : 1f;
    }

    public static float GraceMul => Hardcore ? 1f : SoftGraceMul;
    public static float AngerMul => (Hardcore ? 1f : SoftAngerMul) * Balance.Anger;   // x the debug anger slider
    public static float RaidGrowth(float growth) => Hardcore ? growth : 1f + (growth - 1f) * SoftRaidGrowthMul;
    public static int RaidMax(int max) => Hardcore ? max : Mathf.Max(1, Mathf.RoundToInt(max * SoftRaidMaxMul));

    // Standard / Very easy: raids are paced by the Ant Director (what the player does), not by timers
    // (ANT_DIRECTOR.md). Hardcore keeps the old grace timer and raids whenever soldiers are spare.
    public static bool Directed => !Hardcore;
    // Very easy: the director's pressure x0.7.
    public static float PressureMul => Current == GameDifficulty.VeryEasy ? 0.7f : 1f;
}
