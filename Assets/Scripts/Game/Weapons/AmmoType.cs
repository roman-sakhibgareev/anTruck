using UnityEngine;

// Ammunition kinds. Standard is infinite; the others are carried in ammo packs (TruckAmmo) bought
// and installed in the garage. See Docs/Design/AMMO_PACKS.md.
public enum AmmoType
{
    Standard = 0,
    Explosive = 1,   // bursts on impact (splash)
    Piercing = 2,    // flies through one ant
    Poison = 3,      // stacking damage over time
    Fire = 4,        // stacking damage over time (hotter, shorter)
}

// Numbers and look of every ammo kind in one place (tune here).
public static class AmmoInfo
{
    public const int Slots = 4;            // ammo packs on the truck
    public const int PackRounds = 250;     // rounds in one pack
    public const int MaxStacks = 3;        // poison / fire
    public const float DotTick = 0.5f;     // seconds between damage ticks

    public const float ExplosiveRadius = 2f;
    // A shotgun fires 8 pellets per round: each of them bursts, so their damage is cut.
    public const float ExplosivePelletFactor = 0.35f;
    public const int PierceTargets = 1;    // ants a piercing round passes through

    public const float PoisonDps = 3f;     // per stack
    public const float PoisonSeconds = 5f;
    public const float FireDps = 6f;       // per stack
    public const float FireSeconds = 3f;

    // Types a pack can hold (everything except Standard).
    public static readonly AmmoType[] Special = { AmmoType.Explosive, AmmoType.Piercing, AmmoType.Poison, AmmoType.Fire };

    public static string Name(AmmoType t)
    {
        switch (t)
        {
            case AmmoType.Explosive: return "Фугасные";
            case AmmoType.Piercing: return "Бронебойные";
            case AmmoType.Poison: return "Ядовитые";
            case AmmoType.Fire: return "Зажигательные";
            default: return "Обычные";
        }
    }

    public static string Description(AmmoType t)
    {
        switch (t)
        {
            case AmmoType.Explosive: return "Взрыв при попадании, урон по площади";
            case AmmoType.Piercing: return "Пробивает одного муравья и летит дальше";
            case AmmoType.Poison: return $"Яд: до {MaxStacks} слоёв, {PoisonDps:0} урона/с на слой, {PoisonSeconds:0} с";
            case AmmoType.Fire: return $"Огонь: до {MaxStacks} слоёв, {FireDps:0} урона/с на слой, {FireSeconds:0} с";
            default: return "Бесконечные, без особых свойств";
        }
    }

    // Biomass price of one pack of PackRounds rounds.
    public static int Price(AmmoType t)
    {
        switch (t)
        {
            case AmmoType.Explosive: return 120;
            case AmmoType.Piercing: return 80;
            case AmmoType.Poison: return 100;
            case AmmoType.Fire: return 100;
            default: return 0;
        }
    }

    public static Color Tint(AmmoType t)
    {
        switch (t)
        {
            case AmmoType.Explosive: return new Color(1f, 0.82f, 0.2f);
            case AmmoType.Piercing: return new Color(0.85f, 0.9f, 1f);
            case AmmoType.Poison: return new Color(0.45f, 0.95f, 0.25f);
            case AmmoType.Fire: return new Color(1f, 0.45f, 0.1f);
            default: return new Color(0.8f, 0.8f, 0.8f);
        }
    }

    // Short HUD tag.
    public static string Tag(AmmoType t)
    {
        switch (t)
        {
            case AmmoType.Explosive: return "ФУГ";
            case AmmoType.Piercing: return "БРОН";
            case AmmoType.Poison: return "ЯД";
            case AmmoType.Fire: return "ОГОНЬ";
            default: return "ОБЫЧ";
        }
    }
}
