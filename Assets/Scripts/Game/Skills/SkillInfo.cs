using UnityEngine;

// The four truck skills bought in the garage ("Умения") and used with a hotkey. All numbers live here
// (first guesses, see Docs/Design/SKILLS.md). TruckSkills runs them.
public enum SkillType { Caltrops, FrostNova, Thunder, Nitro, FireNova }

public static class SkillInfo
{
    public const int Count = 5;

    // ---------- Shared with the ant side (AntManager statuses) ----------
    public const float BleedDps = 2f;           // bleeding debuff of the caltrops
    public const float BleedSeconds = 5f;
    public const float DazeSpeed = 0.5f;        // dazed ants walk at half speed

    // ---------- Caltrops ----------
    public const float CaltropsDropSeconds = 5f;    // the truck drops caltrops for this long
    public const float CaltropsPatchLife = 10f;     // each patch stays this long
    public const float CaltropsPatchRadius = 1.6f;
    public const float CaltropsSpacing = 1.8f;      // metres of travel between two patches
    public const float CaltropsDps = 2f;            // damage per second to an ant standing on a patch
    public const float CaltropsTick = 0.5f;

    // ---------- Frost nova ----------
    public const float FrostRadius = 5.2f;          // about one truck length (diameter = 2 lengths)
    public const float FrostStun = 2f;
    public const float FrostSlow = 5f;              // after the stun

    // ---------- Fire nova ----------
    public const float FireNovaRadius = 5.2f;       // same circle as the frost nova
    public const float FireNovaSeconds = 5f;        // burn time (fire ammo burns 3 s); damage per second = AmmoInfo.FireDps (1 stack)
    public const float FireNovaCooldownFactor = 1.25f;   // x the frost nova cooldown
    public const float FireNovaPriceFactor = 1.25f;      // x the frost nova price

    // ---------- Truck thunder ----------
    public const float ThunderRadius = 15.6f;       // about three truck lengths
    public const float ThunderDamage = 100f;
    public const float ThunderStun = 1f;
    public const float ThunderDaze = 2f;

    // ---------- Nitro ----------
    public const float NitroSeconds = 5f;
    public const float NitroPower = 1.3f;           // engine power factor (gearing top speed and torque curve, see CarController); limiters are off meanwhile

    public static string Name(SkillType t)
    {
        switch (t)
        {
            case SkillType.Caltrops: return "Шипы-«ежи»";
            case SkillType.FrostNova: return "Ледяная волна";
            case SkillType.Thunder: return "Грузовой гром";
            case SkillType.FireNova: return "Огненная волна";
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
            default: return "B";
        }
    }

    public static int Price(SkillType t)
    {
        switch (t)
        {
            case SkillType.Caltrops: return 450;
            case SkillType.FrostNova: return 800;
            case SkillType.Thunder: return 1600;
            case SkillType.FireNova: return Mathf.RoundToInt(Price(SkillType.FrostNova) * FireNovaPriceFactor);
            default: return 350;
        }
    }

    public static float BaseCooldown(SkillType t) => t == SkillType.Thunder ? 240f : t == SkillType.FireNova ? 120f * FireNovaCooldownFactor : 120f;

    public static Color Color(SkillType t)
    {
        switch (t)
        {
            case SkillType.Caltrops: return new Color(0.85f, 0.35f, 0.25f);
            case SkillType.FrostNova: return new Color(0.5f, 0.85f, 1f);
            case SkillType.Thunder: return new Color(0.75f, 0.7f, 1f);
            case SkillType.FireNova: return new Color(1f, 0.4f, 0.1f);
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
