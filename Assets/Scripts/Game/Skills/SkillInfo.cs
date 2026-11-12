using UnityEngine;

// The four truck skills bought in the garage ("Умения") and used with a hotkey. All numbers live here
// (first guesses, see Docs/Design/SKILLS.md). TruckSkills runs them.
public enum SkillType { Caltrops, FrostNova, Thunder, Nitro, FireNova, Repair, Unstuck, Magnet }

public static class SkillInfo
{
    public const int Count = 8;

    // Repair and Unstuck are always available (never bought, never in the level-up card pool). Docs/Design/SKILLS.md.
    public static bool AlwaysOwned(SkillType t) => t == SkillType.Repair || t == SkillType.Unstuck;

    // ---------- Shared with the ant side (AntManager statuses) ----------
    public const float BleedDps = 5f;           // bleeding debuff of the caltrops
    public const float BleedSeconds = 5f;
    public const float DazeSpeed = 0.5f;        // dazed ants walk at half speed

    // ---------- Caltrops ----------
    public const float CaltropsDropSeconds = 5f;    // the truck drops caltrops for this long
    public const float CaltropsPatchLife = 10f;     // each patch stays this long
    public const float CaltropsPatchRadius = 2.4f;     // x1.5 (2026-11-12)
    public const float CaltropsSpacing = 1.8f;      // metres of travel between two patches
    public const float CaltropsDps = 8f;            // damage per second to an ant standing on a patch
    public const float CaltropsTick = 0.5f;

    // ---------- Frost nova ----------
    public const float FrostRadius = 7.8f;          // x1.5 (2026-11-12), was 5.2
    public const float FrostStun = 2f;
    public const float FrostSlow = 5f;              // after the stun

    // ---------- Fire nova ----------
    public const float FireNovaRadius = 7.8f;       // same circle as the frost nova
    public const float FireNovaSeconds = 5f;        // burn time (fire ammo burns 3 s); damage per second = AmmoInfo.FireDps (1 stack)
    public const float FireNovaCooldownFactor = 1.25f;   // x the frost nova cooldown
    public const float FireNovaPriceFactor = 1.25f;      // x the frost nova price

    // ---------- Truck thunder ----------
    public const float ThunderRadius = 23.4f;       // x1.5 (2026-11-12), was 15.6
    public const float ThunderDamage = 100f;
    public const float ThunderStun = 1f;
    public const float ThunderDaze = 2f;

    // ---------- Repair (garage levels 1..4) ----------
    public const int RepairMaxLevel = 4;
    static readonly float[] RepairSeconds = { 20f, 15f, 10f, 5f };      // use time per level
    static readonly float[] RepairCooldowns = { 60f, 45f, 30f, 15f };
    static readonly int[] RepairPrices = { 0, 450, 1125, 2625 };        // price of reaching level 1..4
    public const float RepairMoveLimit = 0.6f;      // m/s: it only works (and keeps working) while the truck stands still
    public static float RepairUseSeconds(int level) => RepairSeconds[Mathf.Clamp(level, 1, RepairMaxLevel) - 1];
    public static float RepairCooldown(int level) => RepairCooldowns[Mathf.Clamp(level, 1, RepairMaxLevel) - 1];
    public static int RepairPrice(int level) => Balance.Price(RepairPrices[Mathf.Clamp(level, 1, RepairMaxLevel) - 1]);

    // ---------- Unstuck ----------
    public const float UnstuckSeconds = 5f;         // no cooldown, no upgrades
    public const float UnstuckSide = 3.2f;          // metres to the right (else left) of the stuck truck
    public const float UnstuckLift = 1.2f;          // dropped this far above the ground

    // ---------- Nitro ----------
    public const float NitroSeconds = 5f;
    public const float NitroPower = 1.3f;           // engine power factor (gearing top speed and torque curve, see CarController); limiters are off meanwhile

    // ---------- Magnet pull ----------
    public const float MagnetRadius = 80f;          // every orb inside this radius flies to the truck
    public const float MagnetSeconds = 15f;
    public const float MagnetPullSpeed = 3f;        // x the normal orb attract speed while it is active

    public static string Name(SkillType t)
    {
        switch (t)
        {
            case SkillType.Caltrops: return "Шипы-«ежи»";
            case SkillType.FrostNova: return "Ледяная волна";
            case SkillType.Thunder: return "Грузовой гром";
            case SkillType.FireNova: return "Огненная волна";
            case SkillType.Repair: return "Ремонт дефектов";
            case SkillType.Unstuck: return "Вытащить грузовик";
            case SkillType.Magnet: return "Магнит-притяжка";
            default: return "Нитро";
        }
    }

    // Short HUD name.
    public static string Short(SkillType t)
    {
        switch (t)
        {
            case SkillType.Caltrops: return "ШИПЫ";
            case SkillType.FrostNova: return "ЛЁД";
            case SkillType.Thunder: return "ГРОМ";
            case SkillType.FireNova: return "ОГОНЬ";
            case SkillType.Repair: return "РЕМОНТ";
            case SkillType.Unstuck: return "ЗАСТРЯЛ";
            case SkillType.Magnet: return "МАГНИТ";
            default: return "НИТРО";
        }
    }

    public static string KeyName(SkillType t)
    {
        switch (t)
        {
            case SkillType.Caltrops: return "Z";
            case SkillType.FrostNova: return "V";
            case SkillType.Thunder: return "G";
            case SkillType.FireNova: return "N";
            case SkillType.Repair: return "Y";
            case SkillType.Unstuck: return "U";
            case SkillType.Magnet: return "Ё";
            default: return "B";
        }
    }

    public static int Price(SkillType t) => Balance.Price(BasePrice(t));

    static int BasePrice(SkillType t)
    {
        switch (t)
        {
            case SkillType.Caltrops: return 340;
            case SkillType.FrostNova: return 600;
            case SkillType.Thunder: return 1200;
            case SkillType.Repair: return RepairPrices[1];   // price of the first upgrade; see WorldActions.TryUpgradeRepair
            case SkillType.Unstuck: return 0;
            case SkillType.Magnet: return 450;
            case SkillType.FireNova: return Mathf.RoundToInt(BasePrice(SkillType.FrostNova) * FireNovaPriceFactor);
            default: return 265;
        }
    }

    public static float BaseCooldown(SkillType t) => t == SkillType.Repair ? RepairCooldown(1) : t == SkillType.Unstuck ? 0f : t == SkillType.Thunder ? 240f : t == SkillType.Magnet ? 90f : t == SkillType.FireNova ? 120f * FireNovaCooldownFactor : 120f;

    public static Color Color(SkillType t)
    {
        switch (t)
        {
            case SkillType.Caltrops: return new Color(0.85f, 0.35f, 0.25f);
            case SkillType.FrostNova: return new Color(0.5f, 0.85f, 1f);
            case SkillType.Thunder: return new Color(0.75f, 0.7f, 1f);
            case SkillType.FireNova: return new Color(1f, 0.4f, 0.1f);
            case SkillType.Repair: return new Color(0.45f, 0.9f, 0.5f);
            case SkillType.Unstuck: return new Color(0.9f, 0.9f, 0.45f);
            case SkillType.Magnet: return new Color(0.4f, 0.95f, 0.75f);
            default: return new Color(1f, 0.6f, 0.15f);
        }
    }

    public static string Description(SkillType t)
    {
        switch (t)
        {
            case SkillType.Caltrops:
                return $"{CaltropsDropSeconds:0} с грузовик сбрасывает сзади шипы — след из «ежей». Каждый лежит {CaltropsPatchLife:0} с. " +
                       $"Муравей на шипах: {CaltropsDps:0} урона/с и кровотечение ещё {BleedDps:0} урона/с на {BleedSeconds:0} с. Перезарядка {BaseCooldown(t) / 60f:0} мин.";
            case SkillType.FrostNova:
                return $"Вмораживает в землю муравьёв вокруг (радиус {FrostRadius:0.#} м, диаметр ≈ 2 длины грузовика): " +
                       $"{FrostStun:0} с не могут двигаться, затем {FrostSlow:0} с замедлены. Перезарядка {BaseCooldown(t) / 60f:0} мин.";
            case SkillType.FireNova:
                return $"Поджигает муравьёв вокруг (радиус {FireNovaRadius:0.#} м, как у ледяной волны): горение {AmmoInfo.FireDps:0} урона/с на {FireNovaSeconds:0} с, как у огненных патронов. Перезарядка {BaseCooldown(t) / 60f:0.##} мин.";
            case SkillType.Thunder:
                return $"Молния бьёт по муравьям в радиусе {ThunderRadius:0} м (≈ 3 грузовика): {ThunderDamage:0} урона сразу, " +
                       $"оглушение {ThunderStun:0} с, ошеломление (медленнее ×{DazeSpeed:0.#}) {ThunderDaze:0} с. Перезарядка {BaseCooldown(t) / 60f:0} мин.";
            case SkillType.Repair:
                return $"Чинит вмятины и повреждения кузова от столкновений (очки здоровья не лечит). Работает, пока грузовик стоит: тронулся — ремонт прерывается. " +
                       $"Уровень 1: {RepairUseSeconds(1):0} с, перезарядка {RepairCooldown(1):0} с; уровень 4: {RepairUseSeconds(4):0} с и {RepairCooldown(4):0} с. Улучшается в гараже.";
            case SkillType.Unstuck:
                return $"{UnstuckSeconds:0} с, затем грузовик переносится на {UnstuckSide:0.#} м вправо (или влево) и чуть приподнимается над землёй. Без перезарядки и улучшений.";
            case SkillType.Magnet:
                return $"{MagnetSeconds:0} с все сферы биомассы и опыта в радиусе {MagnetRadius:0} м сами летят к грузовику (быстрее обычного ×{MagnetPullSpeed:0}). Перезарядка {BaseCooldown(t) / 60f:0.#} мин.";
            default:
                return $"{NitroSeconds:0} с: мощность двигателя +{(NitroPower - 1f) * 100f:0}%, ограничители скорости и оборотов сняты. Перезарядка {BaseCooldown(t) / 60f:0} мин.";
        }
    }

    // Level-up cards a bought skill adds to the pool (only where they make sense). No damage cards: skill
    // damage scales with the weapon damage card (TruckStats.SkillDamageFactor).
    public static UpgradeType[] Cards(SkillType t)
    {
        switch (t)
        {
            case SkillType.Caltrops: return new[] { UpgradeType.CaltropsCooldown, UpgradeType.CaltropsDuration };
            case SkillType.FrostNova: return new[] { UpgradeType.FrostCooldown, UpgradeType.FrostRadius, UpgradeType.FrostDuration };
            case SkillType.Thunder: return new[] { UpgradeType.ThunderCooldown, UpgradeType.ThunderRadius };
            case SkillType.FireNova: return new[] { UpgradeType.FireCooldown, UpgradeType.FireRadius, UpgradeType.FireDuration };
            case SkillType.Repair:
            case SkillType.Unstuck:
            case SkillType.Magnet: return new UpgradeType[0];
            default: return new[] { UpgradeType.NitroCooldown, UpgradeType.NitroDuration };
        }
    }

    // Which skill a skill card belongs to (false for the ordinary cards).
    public static bool SkillOfCard(UpgradeType card, out SkillType skill)
    {
        for (int s = 0; s < Count; s++)
            foreach (var c in Cards((SkillType)s))
                if (c == card) { skill = (SkillType)s; return true; }
        skill = SkillType.Caltrops;
        return false;
    }
}
