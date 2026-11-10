using System.Collections.Generic;
using UnityEngine;

// Per-weapon optics (Docs/Design/WEAPON_RANGES.md): Mk1..Mk3 range bonus bought for a weapon TYPE (a twin shares the
// level of the single it upgrades, like ammo), stored in TruckState.opticsKeys / opticsLevels. Tiers replace each
// other (the installed tier's bonus applies, not a sum) and are bought in order.
public static class WeaponOptics
{
    public const int Tiers = 3;
    public const int BasePrice = 100;
    // Share of the x1 weapon price added to BasePrice for Mk1 / Mk2 / Mk3.
    public static readonly float[] PriceShare = { 0.2f, 0.4f, 0.6f };

    public static string Key(TruckPart part) => TruckAmmo.Key(part);

    static int Find(TruckState s, string key)
    {
        if (s.opticsKeys == null || key == null) return -1;
        for (int i = 0; i < s.opticsKeys.Length; i++) if (s.opticsKeys[i] == key) return i;
        return -1;
    }

    // Installed tier 0..3 for the weapon type of 'part'.
    public static int Level(TruckState s, TruckPart part)
    {
        int at = Find(s, Key(part));
        if (at < 0 || s.opticsLevels == null || at >= s.opticsLevels.Length) return 0;
        return Mathf.Clamp(s.opticsLevels[at], 0, Tiers);
    }

    public static void SetLevel(TruckState s, TruckPart part, int level)
    {
        string key = Key(part);
        if (key == null) return;
        int at = Find(s, key);
        if (at < 0)
        {
            var keys = new List<string>(s.opticsKeys ?? new string[0]);
            var levels = new List<int>(s.opticsLevels ?? new int[0]);
            while (levels.Count < keys.Count) levels.Add(0);
            keys.Add(key);
            levels.Add(0);
            s.opticsKeys = keys.ToArray();
            s.opticsLevels = levels.ToArray();
            at = keys.Count - 1;
        }
        s.opticsLevels[at] = Mathf.Clamp(level, 0, Tiers);
    }

    // Range bonus (0.15 = +15%) of tier 'level' (1..3) for a weapon; 0 for level 0.
    public static float Bonus(WeaponDefinition w, int level)
    {
        if (w == null || level <= 0) return 0f;
        level = Mathf.Min(level, Tiers);
        var o = w.opticsBonus;
        if (o.x > 0f || o.y > 0f || o.z > 0f) return level == 1 ? o.x : level == 2 ? o.y : o.z;
        return AutoBonus(w, level);
    }

    // Short guns gain the most, rockets and long-range guns the least.
    public static float AutoBonus(WeaponDefinition w, int level)
    {
        float r = w.range;
        float[] t = w.rocket || r > 60f ? new[] { 0.05f, 0.10f, 0.15f }
                  : r > 40f ? new[] { 0.10f, 0.18f, 0.25f }
                  : new[] { 0.15f, 0.25f, 0.35f };
        return t[Mathf.Clamp(level, 1, Tiers) - 1];
    }

    // Bonus of the tier installed for the weapon type of 'part'.
    public static float InstalledBonus(TruckState s, TruckPart part) => part == null ? 0f : Bonus(part.weapon, Level(s, part));

    // Price of tier 1..3 for the weapon: BasePrice + share of the x1 variant's price (the free Maxim counts as 100).
    public static int Price(TruckPart part, int tier)
    {
        tier = Mathf.Clamp(tier, 1, Tiers);
        int gun = part != null ? part.Root.price : 0;
        if (gun <= 0) gun = AmmoInfo.StockGunPrice;
        return BasePrice + Mathf.RoundToInt(gun * PriceShare[tier - 1]);
    }

    // Old global Optics slot (optics_t1..t3, before per-weapon optics): bio to refund for the saved part id, 0 if none.
    public static int LegacyRefund(string partId)
    {
        switch (partId)
        {
            case "optics_t1": return 450;
            case "optics_t2": return 450 + 1500;
            case "optics_t3": return 450 + 1500 + 3750;
            default: return 0;
        }
    }

    // Truck death / weapon sold: levels stay only for weapon types still owned (same rule as bought ammo slots).
    public static void OnDeath(TruckState s, TruckLoadout loadout)
    {
        if (s.opticsKeys == null || loadout == null || loadout.catalog == null) return;
        var keys = new List<string>();
        var levels = new List<int>();
        for (int i = 0; i < s.opticsKeys.Length; i++)
        {
            var single = loadout.catalog.Find(s.opticsKeys[i]);
            bool kept = single != null && loadout.WeaponOwned(single) > 0;
            if (!kept && single != null)
                foreach (var p in loadout.catalog.parts)
                    if (p != null && p.Root == single && p != single && loadout.WeaponOwned(p) > 0) { kept = true; break; }
            if (!kept || s.opticsLevels == null || i >= s.opticsLevels.Length) continue;
            keys.Add(s.opticsKeys[i]);
            levels.Add(s.opticsLevels[i]);
        }
        s.opticsKeys = keys.ToArray();
        s.opticsLevels = levels.ToArray();
    }
}
