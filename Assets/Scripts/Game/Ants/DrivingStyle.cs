using UnityEngine;

// Driving style read by the Ant Director (Docs/Design/ANT_DIRECTOR.md): how much damage the trucks dealt lately
// (and how much of it by ramming), and the resulting style values 0..1 - fast roaming / ramming, or standing off
// in one spot. Elites answer the style: Berserker / Exploder catch a fast truck; Burrower / AcidBlood punish a
// parked one. (The old per-damage-type resistance, "counter-mutation", was removed on 2026-11-04.)
public static class DrivingStyle
{
    // Damage dealt since the director last asked.
    static float recentRam, recentAll;

    public static void Record(bool ram, float amount)
    {
        if (amount <= 0f) return;
        recentAll += amount;
        if (ram) recentRam += amount;
    }

    public static void TakeRecent(out float ram, out float all)
    {
        ram = recentRam; all = recentAll;
        recentRam = recentAll = 0f;
    }

    // Set by the director (0..1).
    public static float StyleFast, StyleStatic;
    const float StylePick = 0.35f;

    // One affix roll: an affix answering the style, or None (= uniform roll).
    public static EliteAffix PickAffix(System.Random rng)
    {
        float fast = StyleFast, still = StyleStatic;
        if (rng.NextDouble() >= StylePick * Mathf.Max(fast, still)) return EliteAffix.None;
        bool pickFast = rng.NextDouble() * (fast + still) < fast;
        if (pickFast) return rng.Next(2) == 0 ? EliteAffix.Berserker : EliteAffix.Exploder;
        return rng.Next(2) == 0 ? EliteAffix.Burrower : EliteAffix.AcidBlood;
    }

    public static void Reset()
    {
        recentRam = recentAll = 0f;
        StyleFast = StyleStatic = 0f;
    }
}
