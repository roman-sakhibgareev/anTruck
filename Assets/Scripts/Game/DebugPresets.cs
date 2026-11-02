using System;
using UnityEngine;

// Debug-menu settings (the F1 toggles and tuning steppers, not one-shot actions): reset to the
// values the game started with, and three save slots in PlayerPrefs. Init is called by DebugOverlay.
public static class DebugPresets
{
    public const int SlotCount = 3;

    [Serializable]
    public class Values
    {
        public bool noLevelUps, antsIgnorePlayer, turretIgnoresAnts, freezeTruck, invulnerable, showWeaponDebug,
            antsAsCubes, towersHoldFire, showIntents, infiniteFuel, infiniteAmmo, baseInvincible, antsIgnoreBase;
        public bool nightMods, bloodEnabled;
        public float forageSplit, bloodAmount, bloodSize, materializeRadius;
        public float balanceAnger = 1f, balancePrices = 1f;   // "Баланс" tab (0 in slots saved before it = 1)
        public int forcedTier, maxDecals, maxMaterializedAnts;
    }

    static DebugOptions options;
    static AnthillSettings settings;
    static Values defaults;

    // Fixed defaults, not captured from live values: with domain reload off, statics and the
    // AnthillSettings asset keep last session's debug tweaks. Update these if the asset's base values change.
    static Values MakeDefaults() => new Values
    {
        nightMods = true, bloodEnabled = true,
        forageSplit = 3f, bloodAmount = 1f, bloodSize = 1f,
        forcedTier = -1, maxDecals = 12000,
        materializeRadius = 280f, maxMaterializedAnts = 800,
    };

    public static void Init(DebugOptions debugOptions, AnthillSettings anthillSettings)
    {
        options = debugOptions;
        settings = anthillSettings;
        if (defaults == null) defaults = MakeDefaults();
    }

    static string Key(int slot) => "debug.preset." + slot;

    public static bool HasSlot(int slot) => PlayerPrefs.HasKey(Key(slot));

    public static Values Capture()
    {
        var v = new Values
        {
            noLevelUps = options.noLevelUps, antsIgnorePlayer = options.antsIgnorePlayer,
            turretIgnoresAnts = options.turretIgnoresAnts, freezeTruck = options.freezeTruck,
            invulnerable = options.invulnerable, showWeaponDebug = options.showWeaponDebug,
            antsAsCubes = options.antsAsCubes, towersHoldFire = options.towersHoldFire,
            showIntents = options.showIntents, infiniteFuel = options.infiniteFuel, infiniteAmmo = options.infiniteAmmo,
            baseInvincible = options.baseInvincible, antsIgnoreBase = options.antsIgnoreBase,
            nightMods = NightMods.Enabled, bloodEnabled = Blood.Enabled,
            forageSplit = AnthillSystem.ForageSplit, bloodAmount = Blood.Amount, bloodSize = Blood.SizeScale,
            forcedTier = Evolution.forcedTier, maxDecals = Blood.MaxDecals,
            balanceAnger = Balance.Anger, balancePrices = Balance.Prices,
        };
        if (settings != null)
        {
            v.materializeRadius = settings.materializeRadius;
            v.maxMaterializedAnts = settings.maxMaterializedAnts;
        }
        return v;
    }

    public static void Apply(Values v)
    {
        if (v == null || options == null) return;
        options.noLevelUps = v.noLevelUps;
        options.antsIgnorePlayer = v.antsIgnorePlayer;
        options.turretIgnoresAnts = v.turretIgnoresAnts;
        options.freezeTruck = v.freezeTruck;
        options.invulnerable = v.invulnerable;
        options.showWeaponDebug = v.showWeaponDebug;
        options.antsAsCubes = v.antsAsCubes;
        options.towersHoldFire = v.towersHoldFire;
        options.showIntents = v.showIntents;
        options.infiniteFuel = v.infiniteFuel;
        options.infiniteAmmo = v.infiniteAmmo;
        options.baseInvincible = v.baseInvincible;
        options.antsIgnoreBase = v.antsIgnoreBase;
        NightMods.Enabled = v.nightMods;
        Blood.Enabled = v.bloodEnabled;
        AnthillSystem.ForageSplit = v.forageSplit;
        Blood.Amount = v.bloodAmount;
        Blood.SizeScale = v.bloodSize;
        Blood.MaxDecals = v.maxDecals;
        Evolution.forcedTier = v.forcedTier;
        Balance.Anger = v.balanceAnger > 0f ? v.balanceAnger : 1f;
        Balance.Prices = v.balancePrices > 0f ? v.balancePrices : 1f;
        if (settings != null)
        {
            settings.materializeRadius = v.materializeRadius;
            settings.maxMaterializedAnts = v.maxMaterializedAnts;
        }
    }

    public static void ResetToDefaults() => Apply(defaults);

    public static void Save(int slot)
    {
        if (options == null) return;
        PlayerPrefs.SetString(Key(slot), JsonUtility.ToJson(Capture()));
        PlayerPrefs.Save();
    }

    public static bool Load(int slot)
    {
        if (!HasSlot(slot)) return false;
        Apply(JsonUtility.FromJson<Values>(PlayerPrefs.GetString(Key(slot))));
        return true;
    }
}
