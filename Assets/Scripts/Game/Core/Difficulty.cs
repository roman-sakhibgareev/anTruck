using UnityEngine;

// Game difficulty (see Docs/Design/DIFFICULTY.md). Stored in the save (SaveData.difficulty, 0 =
// Standard, so old saves load as Standard) and applied at the start / load of a game.
public enum GameDifficulty { Standard = 0, VeryEasy = 1 }

public static class Difficulty
{
    public const float VeryEasyPlayerDamage = 1.2f;

    public static GameDifficulty Current { get; set; } = GameDifficulty.Standard;

    public static string Name(GameDifficulty d) => d == GameDifficulty.VeryEasy ? "Очень легко" : "Стандартная";

    public static string Name(int d) => Name(Sanitize(d));

    public static GameDifficulty Sanitize(int d) => d == (int)GameDifficulty.VeryEasy ? GameDifficulty.VeryEasy : GameDifficulty.Standard;

    // Multiplier on damage dealt by a player's truck (weapons, ammo effects, ram) to ants and anthills.
    // Base towers (their own source ids) and damage to structures/trucks are not scaled.
    public static float PlayerDamage(int sourceId)
    {
        if (Current != GameDifficulty.VeryEasy || sourceId == 0) return 1f;
        return TruckEntity.Find(sourceId) != null ? VeryEasyPlayerDamage : 1f;
    }
}
