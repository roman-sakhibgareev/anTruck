using UnityEngine;

// Global balance multipliers, set from the F1 debug overlay ("Баланс" tab, Docs/Design/BALANCE_SLIDERS.md).
// 1 = as designed. Not saved; release builds never change them (F1 is DevMode only).
public static class Balance
{
    public const string Revision = "2026-11-15-director-3";
    public const float AngerMin = 0.25f, AngerMax = 3f;
    public const float PricesMin = 0.25f, PricesMax = 3f;

    // Ants' overall anger: multiplies the Director's pressure and the anger growth (Difficulty.AngerMul).
    public static float Anger = 1f;

    // All bio prices except ammo and the cheap starting items (base price 50-60, see Price).
    public static float Prices = 1f;

    // A base price after the price multiplier: 0 and 50-60 stay as they are (the starting items),
    // the rest is rounded like the 2026-11-02 price cut (nearest 5, under 40 nearest 1, at least 1).
    public static int Price(int basePrice)
    {
        if (basePrice <= 0 || (basePrice >= 50 && basePrice <= 60) || Mathf.Approximately(Prices, 1f)) return basePrice;
        float v = basePrice * Prices;
        int p = v < 40f ? Mathf.RoundToInt(v) : Mathf.RoundToInt(v / 5f) * 5;
        return Mathf.Max(1, p);
    }

    public static void Reset() { Anger = 1f; Prices = 1f; }
}

// A fixed list of base prices read through Balance.Price (drop-in for a static int[] of prices).
public readonly struct PriceList
{
    readonly int[] values;
    public PriceList(params int[] values) { this.values = values; }
    public int this[int i] => Balance.Price(values[i]);
    public int Length => values.Length;
}
