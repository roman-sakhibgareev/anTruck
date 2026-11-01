using UnityEngine;

// Game difficulty (see Docs/Design/DIFFICULTY.md). Stored in the save (SaveData.difficulty, 0 =
// Standard, so old saves load as Standard) and applied at the start / load of a game.
// Ids are append-only: Hardcore = 2 is the old Standard ant pressure.
public enum GameDifficulty { Standard = 0, VeryEasy = 1, Hardcore = 2 }

public static class Difficulty
{
    public const float VeryEasyPlayerDamage = 1.2f;

    // Ant pressure on Standard / Very easy (Hardcore = 1 everywhere, the settings asset as tuned).
    public const float SoftGraceMul = 1.5f;        // 10 -> 15 min without base assaults
    public const float SoftAngerMul = 0.7f;        // ants' anger (band wake-up, map fill) grows 70% as fast
    public const float SoftRaidGrowthMul = 0.5f;   // failed-raid size growth x1.2 -> x1.1
    public const float SoftRaidMaxMul = 0.6f;      // pooled raid cap 200 -> 120
    // Per-hill rest between two raids: RaidRestStart s right after the grace, easing down to RaidRestEnd s
    // at RaidRampSeconds of play (smoothstep). Hardcore: no rest (raid whenever soldiers are spare).
    public const float RaidRestStart = 300f, RaidRestEnd = 75f, RaidRampSeconds = 5400f;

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
    public static float AngerMul => Hardcore ? 1f : SoftAngerMul;
    public static float RaidGrowth(float growth) => Hardcore ? growth : 1f + (growth - 1f) * SoftRaidGrowthMul;
    public static int RaidMax(int max) => Hardcore ? max : Mathf.Max(1, Mathf.RoundToInt(max * SoftRaidMaxMul));

    // Seconds a hill rests after its raid before it may raid again (0 on Hardcore).
    public static float RaidRest(float gameTime, float graceEnd)
    {
        if (Hardcore) return 0f;
        float p = Mathf.Clamp01((gameTime - graceEnd) / Mathf.Max(1f, RaidRampSeconds - graceEnd));
        return Mathf.Lerp(RaidRestStart, RaidRestEnd, p * p * (3f - 2f * p));
    }

    // Global quiet break after a raid wave (a muster that set off, or a lone raid) before the next one may form:
    // WaveBreakStart s right after the grace, easing to WaveBreakEnd s at RaidRampSeconds; Very easy x1.5, Hardcore 0.
    // Only one muster gathers at a time on these difficulties.
    public const float WaveBreakStart = 420f, WaveBreakEnd = 180f, VeryEasyWaveMul = 1.5f;

    public static float WaveBreak(float gameTime, float graceEnd)
    {
        if (Hardcore) return 0f;
        float p = Mathf.Clamp01((gameTime - graceEnd) / Mathf.Max(1f, RaidRampSeconds - graceEnd));
        float s = Mathf.Lerp(WaveBreakStart, WaveBreakEnd, p * p * (3f - 2f * p));
        return Current == GameDifficulty.VeryEasy ? s * VeryEasyWaveMul : s;
    }
}
