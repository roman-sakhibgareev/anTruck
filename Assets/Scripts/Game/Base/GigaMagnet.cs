using UnityEngine;

// Base building "Гига-магнит" (ROADMAP_2026_11 item 7): once built, a button in the Штаб tab pulls every loose orb
// (bio and XP, also rocket-blast drops) to the truck for a few seconds. Reload counts game time, so F2 / 0 speed it up.
// State is static like StartQuest; BaseDefense captures / restores it with the rest of the base. The pull itself is in
// BiomassSystem (a huge pickup radius and a faster flight while Pulling, and no sound / burst per orb past a small budget).
public static class GigaMagnet
{
    public static int Price => Balance.Price(1800);
    public const float Reload = 360f;        // seconds of game time between pulls
    public const float PullSeconds = 14f;    // how long the pull lasts

    public static bool Built { get; private set; }
    public static float Cooldown { get; private set; }
    public static float PullLeft { get; private set; }
    public static bool Pulling => PullLeft > 0f;
    public static bool Ready => Built && Cooldown <= 0f && !Pulling;

    public static void Reset() { Built = false; Cooldown = 0f; PullLeft = 0f; }
    public static void Restore(bool built, float cooldown) { Built = built; Cooldown = Mathf.Max(0f, cooldown); PullLeft = 0f; }
    public static void Build() => Built = true;

    public static bool Fire()
    {
        if (!Ready) return false;
        PullLeft = PullSeconds;
        Cooldown = Reload;
        Sfx.Play2D(Sfx.Id.LevelUp);
        return true;
    }

    // Called every frame by BiomassSystem with scaled time.
    public static void Tick(float dt)
    {
        if (PullLeft > 0f) PullLeft = Mathf.Max(0f, PullLeft - dt);
        else if (Cooldown > 0f) Cooldown = Mathf.Max(0f, Cooldown - dt);
    }
}
