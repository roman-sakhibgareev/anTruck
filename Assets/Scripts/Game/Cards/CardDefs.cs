using System;
using UnityEngine;

public enum CardCategory { Firepower, Mobility, Defence }

public enum CardTier { Common, Uncommon, Rare, Epic, Legendary }

// One picked level-up card: which kind, the tier it dropped at and the rolled value (fraction: 0.05 = 5%).
[Serializable]
public struct CardPick
{
    public int type;   // UpgradeType
    public int tier;   // CardTier
    public float value;
    public bool night;   // rolled at night (+2 points on the value, drawn differently); false in old saves

    public CardPick(UpgradeType type, CardTier tier, float value, bool night = false)
    {
        this.night = night;
        this.type = (int)type;
        this.tier = (int)tier;
        this.value = value;
    }

    public UpgradeType Type => (UpgradeType)type;
    public CardTier Tier => (CardTier)tier;
}

// Catalog and rules of the level-up cards: categories, tiers (odds, value ranges, colours), titles.
public static class Cards
{
    public static readonly UpgradeType[] Firepower =
    {
        UpgradeType.Range, UpgradeType.Damage, UpgradeType.FireRate, UpgradeType.ReloadSpeed, UpgradeType.TurnSpeed, UpgradeType.Accuracy,
        UpgradeType.CritChance, UpgradeType.CritDamage,   // DoubleShot (enum id kept for old saves) is no longer offered
    };
    public static readonly UpgradeType[] Mobility =
    {
        UpgradeType.Grip, UpgradeType.Horsepower, UpgradeType.Transmission, UpgradeType.Speed, UpgradeType.BioCapacity,
        UpgradeType.BioRadius, UpgradeType.FuelEfficiency,
    };
    // Kept in the lists (viewer, categories, old picks still count) but never offered (UpgradeSystem.Pool,
    // slot machine). XpRadius is gone for good: it was merged into BioRadius (orb pickup radius), old picks
    // are converted in TruckStats.MigrateCards. BioCapacity is back on: capacity = bio carried before overload slows the truck.
    // Ram: replaced by the garage dozer (DOZER.md); old picks still count in TruckStats.RamMultiplier.
    // Speed (max speed card): removed 2026-11-07, engine upgrades carry the top speed now; owned picks still count.
    public static readonly UpgradeType[] Disabled = { UpgradeType.Range, UpgradeType.Ram, UpgradeType.Transmission, UpgradeType.Speed };
    public static bool IsDisabled(UpgradeType t) => Array.IndexOf(Disabled, t) >= 0;
    public static readonly UpgradeType[] Defence =
    {
        UpgradeType.Health, UpgradeType.Regen, UpgradeType.Plating, UpgradeType.Ram, UpgradeType.XpGain, UpgradeType.Luck,
    };

    public static UpgradeType[] Of(CardCategory c) => c == CardCategory.Firepower ? Firepower : c == CardCategory.Mobility ? Mobility : Defence;

    // Skill cards (SKILLS.md) sit in the category that fits the skill; they are not in the lists above
    // (the level-up pool adds them only for bought skills, see UpgradeSystem.Pool).
    public static readonly UpgradeType[] SkillFirepower =
    {
        UpgradeType.CaltropsCooldown, UpgradeType.CaltropsDamage, UpgradeType.CaltropsDuration,
        UpgradeType.ThunderCooldown, UpgradeType.ThunderDamage, UpgradeType.ThunderRadius,
        UpgradeType.FireCooldown, UpgradeType.FireDamage, UpgradeType.FireRadius, UpgradeType.FireDuration,
        // Ammo cards (conditional on bought ammo kinds, UpgradeSystem.Pool): same lists so the viewer and categories find them.
        UpgradeType.BlastRadius, UpgradeType.DotDuration,
        // Only while a weapon with a magazine is installed (UpgradeSystem.Pool; every truck gun has one).
        UpgradeType.AmmoCapacity,
    };
    public static readonly UpgradeType[] SkillMobility = { UpgradeType.NitroCooldown, UpgradeType.NitroDuration };
    public static readonly UpgradeType[] SkillDefence = { UpgradeType.FrostCooldown, UpgradeType.FrostRadius, UpgradeType.FrostDuration, UpgradeType.PlateDurability };

    public static UpgradeType[] SkillsOf(CardCategory c) => c == CardCategory.Firepower ? SkillFirepower : c == CardCategory.Mobility ? SkillMobility : SkillDefence;

    public static CardCategory CategoryOf(UpgradeType t)
    {
        if (Array.IndexOf(SkillFirepower, t) >= 0) return CardCategory.Firepower;
        if (Array.IndexOf(SkillMobility, t) >= 0) return CardCategory.Mobility;
        if (Array.IndexOf(SkillDefence, t) >= 0) return CardCategory.Defence;
        if (Array.IndexOf(Firepower, t) >= 0) return CardCategory.Firepower;
        return Array.IndexOf(Mobility, t) >= 0 ? CardCategory.Mobility : CardCategory.Defence;
    }

    public static string CategoryName(CardCategory c) => c == CardCategory.Firepower ? "ОГНЕВАЯ МОЩЬ" : c == CardCategory.Mobility ? "МОБИЛЬНОСТЬ" : "ЗАЩИТА";

    public static Color CategoryColor(CardCategory c) =>
        c == CardCategory.Firepower ? new Color(0.88f, 0.3f, 0.25f) : c == CardCategory.Mobility ? new Color(0.35f, 0.75f, 0.35f) : new Color(0.35f, 0.55f, 0.92f);

    // Darker poster-ink version of the category colour for card headers (cream title text on top).
    public static Color HeaderColor(CardCategory c) =>
        c == CardCategory.Firepower ? new Color(0.64f, 0.10f, 0.07f) : c == CardCategory.Mobility ? new Color(0.17f, 0.45f, 0.16f) : new Color(0.14f, 0.30f, 0.62f);

    // ---------- Tiers ----------

    public const int TierCount = 5;
    static readonly float[] TierMin = { 0.01f, 0.03f, 0.06f, 0.10f, 0.14f };
    static readonly float[] TierMax = { 0.03f, 0.06f, 0.10f, 0.14f, 0.25f };
    // Tiers are rolled one after another, rarest first: Legendary 0.03%, then Epic 0.6%, Rare 1.5%, Uncommon 3%
    // (each only if the previous roll failed); no hit = Common. Percent per roll, indexed by CardTier.
    static readonly float[] TierChance = { 0f, 3f, 1.5f, 0.6f, 0.03f };
    static readonly string[] TierNames = { "Обычная", "Необычная", "Редкая", "Эпическая", "Легендарная" };
    static readonly Color[] TierColors =
    {
        new Color(0.95f, 0.95f, 0.95f), new Color(0.4f, 0.85f, 0.4f), new Color(0.35f, 0.6f, 1f),
        new Color(0.72f, 0.4f, 0.95f), new Color(1f, 0.68f, 0.12f),
    };

    public static string TierName(CardTier t) => TierNames[(int)t];
    public static Color TierColor(CardTier t) => TierColors[(int)t];
    public static float TierChancePercent(CardTier t) => RiggedChancePercent(t, 1f);

    // Luck card: every roll above is (1 + 2 * luck) times likelier (luck = summed card value, 0.1 = +10%), each capped at 95%.
    public static float LuckFactor(float luck) => 1f + 2f * Mathf.Max(0f, luck);

    static float RollChance(CardTier t, float scale) => Mathf.Min(95f, TierChance[(int)t] * scale);

    public static CardTier RollTier(System.Random rng, float luck = 0f) => RollTierRigged(rng, 1f, luck);

    // Real drop chance in percent of a tier after the sequential rolls. Slot machine: every roll is `divisor`
    // times less likely.
    public static float RiggedChancePercent(CardTier t, float divisor, float luck = 0f, float boost = 1f)
    {
        float scale = LuckFactor(luck) * boost / divisor, left = 100f;
        for (int i = TierCount - 1; i >= 1; i--)
        {
            float hit = left * RollChance((CardTier)i, scale) / 100f;
            if (i == (int)t) return hit;
            left -= hit;
        }
        return left;   // Common
    }

    public static CardTier RollTierRigged(System.Random rng, float divisor, float luck = 0f, float boost = 1f)
    {
        float scale = LuckFactor(luck) * boost / divisor;
        for (int i = TierCount - 1; i >= 1; i--)
            if (rng.NextDouble() * 100.0 < RollChance((CardTier)i, scale)) return (CardTier)i;
        return CardTier.Common;
    }

    // Cards rolled at night get +2 percentage points on top of their tier range.
    public const float NightBonus = 0.02f;

    public static bool IsNightRoll => NightMods.Factor > 0.5f;

    public static float RollValue(System.Random rng, CardTier tier)
    {
        float v = Mathf.Lerp(TierMin[(int)tier], TierMax[(int)tier], (float)rng.NextDouble());
        if (IsNightRoll) v += NightBonus;
        return Mathf.Round(v * 1000f) / 1000f; // 0.1%
    }

    public static CardPick Roll(System.Random rng, UpgradeType type, CardTier? forced = null, float luck = 0f)
    {
        var tier = forced ?? RollTier(rng, luck);
        return new CardPick(type, tier, RollValue(rng, tier), IsNightRoll);
    }

    // Value of a card picked before tiers existed (old saves only stored a level per type).
    public static float LegacyValue(UpgradeType t)
    {
        switch (t)
        {
            case UpgradeType.Range: case UpgradeType.Damage: case UpgradeType.FireRate: case UpgradeType.ReloadSpeed: return 0.03f;
            case UpgradeType.Health: case UpgradeType.TurnSpeed: case UpgradeType.BioRadius: case UpgradeType.XpRadius: return 0.05f;
            case UpgradeType.Accuracy: return 0.04f;
            default: return 0.02f;
        }
    }

    // ---------- Text ----------

    public static string Title(UpgradeType t)
    {
        switch (t)
        {
            case UpgradeType.Range: return "Дальнобойность";
            case UpgradeType.Damage: return "Калибр";
            case UpgradeType.FireRate: return "Скорострельность";
            case UpgradeType.ReloadSpeed: return "Быстрая перезарядка";
            case UpgradeType.TurnSpeed: return "Поворотный механизм";
            case UpgradeType.Accuracy: return "Точность";
            case UpgradeType.DoubleShot: return "Двойной выстрел";
            case UpgradeType.CritChance: return "Шанс крита";
            case UpgradeType.CritDamage: return "Урон крита";
            case UpgradeType.Grip: return "Сцепление";
            case UpgradeType.Horsepower: return "Лошадиные силы";
            case UpgradeType.Transmission: return "Трансмиссия";
            case UpgradeType.Speed: return "Макс. скорость";
            case UpgradeType.BioCapacity: return "Ёмкость кузова";
            case UpgradeType.BioRadius: return "Магнит сфер";
            case UpgradeType.XpRadius: return "Магнит опыта (старая)";
            case UpgradeType.FuelEfficiency: return "Экономия топлива";
            case UpgradeType.Health: return "Прочность корпуса";
            case UpgradeType.Regen: return "Авторемонт";
            case UpgradeType.Plating: return "Бронеплиты";
            case UpgradeType.Ram: return "Таран";
            case UpgradeType.XpGain: return "Бонус к опыту";
            case UpgradeType.Luck: return "Удача";
            case UpgradeType.CaltropsCooldown: return "Шипы: перезарядка";
            case UpgradeType.CaltropsDamage: return "Шипы: урон";
            case UpgradeType.CaltropsDuration: return "Шипы: длительность";
            case UpgradeType.FrostCooldown: return "Лёд: перезарядка";
            case UpgradeType.FrostRadius: return "Лёд: радиус";
            case UpgradeType.FrostDuration: return "Лёд: длительность";
            case UpgradeType.ThunderCooldown: return "Гром: перезарядка";
            case UpgradeType.ThunderDamage: return "Гром: урон";
            case UpgradeType.ThunderRadius: return "Гром: радиус";
            case UpgradeType.NitroCooldown: return "Нитро: перезарядка";
            case UpgradeType.NitroDuration: return "Нитро: длительность";
            case UpgradeType.FireCooldown: return "Огонь: перезарядка";
            case UpgradeType.FireDamage: return "Огонь: урон";
            case UpgradeType.FireRadius: return "Огонь: радиус";
            case UpgradeType.FireDuration: return "Огонь: длительность";
            case UpgradeType.BlastRadius: return "Радиус взрыва";
            case UpgradeType.DotDuration: return "Яд и огонь: длительность";
            case UpgradeType.AmmoCapacity: return "Ёмкость боекомплекта";
            case UpgradeType.PlateDurability: return "Прочность плит";
            default: return t.ToString();
        }
    }

    // Auto-repair rate in absolute HP, shared by offers and the owned-card viewer.
    public static string RegenRate(float perSecond) => (perSecond * 20f).ToString("0.00").Replace('.', ',') + " HP за 20 с";

    static string Pct(float v) => (v * 100f).ToString("0.#");

    // "+7.4% к урону" for one rolled value (or the summed value of several picks).
    public static string Describe(UpgradeType t, float v)
    {
        string p = Pct(v);
        switch (t)
        {
            case UpgradeType.Range: return $"+{p}% к радиусу стрельбы";
            case UpgradeType.Damage: return $"+{p}% к урону (оружие и умения)";
            case UpgradeType.FireRate: return $"+{p}% к скорострельности";
            case UpgradeType.ReloadSpeed: return $"+{p}% к скорости перезарядки оружия";
            case UpgradeType.TurnSpeed: return $"+{p}% к скорости поворота пушки";
            case UpgradeType.Accuracy: return $"−{p}% разброса";
            case UpgradeType.DoubleShot: return $"+{p}% шанс двойного выстрела";
            case UpgradeType.CritChance: return $"+{p}% к шансу крита";
            case UpgradeType.CritDamage: return $"+{p}% к урону крита";
            case UpgradeType.Grip: return $"+{p}% к сцеплению колёс";
            case UpgradeType.Horsepower: return $"+{p}% к мощности двигателя";
            case UpgradeType.Transmission: return $"+{p}% к скорости переключения передач";
            case UpgradeType.Speed: return $"+{p}% к максимальной скорости";
            case UpgradeType.BioCapacity: return $"+{p}% к ёмкости кузова";
            case UpgradeType.BioRadius: return $"+{p}% к радиусу подбора сфер (биомасса и опыт)";
            case UpgradeType.XpRadius: return $"+{p}% к радиусу подбора опыта";
            case UpgradeType.FuelEfficiency: return $"−{p}% расхода топлива";
            case UpgradeType.Health: return $"+{p}% к прочности грузовика";
            case UpgradeType.Regen: return $"+{Pct(v * TruckStats.RegenCardScale)}% к скорости ремонта";
            case UpgradeType.Plating: return $"−{p}% получаемого урона";
            case UpgradeType.Ram: return $"+{p}% к урону тарана";
            case UpgradeType.XpGain: return $"+{p}% к получаемому опыту";
            case UpgradeType.Luck: return $"+{p}% к шансу выпадения редких карт (×{(1f + 2f * v).ToString("0.##").Replace('.', ',')} к шансу)";
            case UpgradeType.CaltropsCooldown: case UpgradeType.FrostCooldown: case UpgradeType.ThunderCooldown: case UpgradeType.NitroCooldown: case UpgradeType.FireCooldown:
                return $"−{p}% времени перезарядки умения";
            case UpgradeType.CaltropsDamage: return $"+{p}% к урону шипов и кровотечения (старая)";
            case UpgradeType.ThunderDamage: return $"+{p}% к урону грома (старая)";
            case UpgradeType.CaltropsDuration: return $"+{p}% ко времени сброса шипов";
            case UpgradeType.FrostRadius: return $"+{p}% к радиусу ледяной волны";
            case UpgradeType.ThunderRadius: return $"+{p}% к радиусу грома";
            case UpgradeType.FrostDuration: return $"+{p}% ко времени заморозки и замедления";
            case UpgradeType.NitroDuration: return $"+{p}% ко времени действия нитро";
            case UpgradeType.FireDamage: return $"+{p}% к урону горения огненной волны (старая)";
            case UpgradeType.FireRadius: return $"+{p}% к радиусу огненной волны";
            case UpgradeType.FireDuration: return $"+{p}% ко времени горения";
            case UpgradeType.BlastRadius: return $"+{p}% к радиусу взрыва фугасных патронов";
            case UpgradeType.DotDuration: return $"+{p}% ко времени действия яда и огня патронов";
            case UpgradeType.AmmoCapacity: return $"+{p}% к ёмкости магазина оружия";
            case UpgradeType.PlateDurability: return $"+{p}% к числу ударов, которые держат плиты брони (из улучшений брони)";
            default: return $"+{p}%";
        }
    }
}
