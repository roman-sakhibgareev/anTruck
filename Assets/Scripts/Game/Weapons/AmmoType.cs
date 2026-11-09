using UnityEngine;

// Ammunition kinds. Every weapon has an ammo belt of AmmoInfo.BeltSlots slots (TruckAmmo); a slot holds
// Standard or a special kind bought for that weapon in the garage. Docs/Design/AMMO_BELT.md.
public enum AmmoType
{
    Standard = 0,
    Explosive = 1,   // bursts on impact (splash)
    Piercing = 2,    // flies through one ant
    Poison = 3,      // stacking damage over time
    Fire = 4,        // stacking damage over time (hotter, shorter)
    Electric = 5,    // chain lightning to nearby ants (no stun)
    Frozen = 6,      // slows the ant
}

// Numbers and look of every ammo kind in one place (tune here).
public static class AmmoInfo
{
    public const int BeltSlots = 4;        // slots of one weapon's ammo belt: every 4th shot repeats
    public const int Slots = BeltSlots;    // bed pack models on the truck (look only, see AmmoPackVisuals)
    public const int MaxStacks = 3;        // poison / fire
    public const float DotTick = 0.5f;     // seconds between damage ticks

    public const float ExplosiveRadius = 2f;
    // The round hits its target for the full bullet damage, then bursts: every ant in the small radius takes this share
    // of the bullet damage (guns with their own splash keep their splash). Docs/Design/AMMO_BELT.md.
    public const float ExplosiveBlastFactor = 0.2f;
    // A shotgun fires 8 pellets per round: each of them bursts, so each burst is cut again.
    public const float ExplosivePelletFactor = 0.35f;
    public const int PierceTargets = 1;    // ants a piercing round passes through

    // Base numbers; the shooter's damage factor (Damage cards + level bonus, TruckStats.AmmoDamageFactor) multiplies them.
    public const float PoisonDps = 4f;   // per stack, flat part
    public const float PoisonWeaponShare = 0.28f;   // + this share of the hit's damage per second, per stack (hit = base + all bonus damage)
    public const float PoisonSeconds = 6f;
    public const float FireDps = 6f;     // per stack, flat part
    public const float FireWeaponShare = 0.375f;     // + this share of the hit's damage per second, per stack
    public const float FireSeconds = 3f;
    public const float HillBurnSeconds = FireSeconds;   // a burning anthill burns like an ant: stacks, FireDps each

    // Chain lightning: the hit ant takes the full round as ELECTRIC damage, then the charge jumps from ant to ant
    // (always to the nearest one not yet hit), each jump dealing ElectricArcFactor of the previous hit.
    public const float ElectricArcRadius = 5f;     // reach of one jump
    public const int ElectricArcTargets = 3;       // jumps (extra ants)
    public const float ElectricArcFactor = 0.5f;   // each jump hits for this share of the previous one (card: -5% loss => 0.55)

    // Sum of the jump damages as a share of the round (3 jumps at 0.5: 0.5 + 0.25 + 0.125).
    public static float ElectricChainTotal(float jumpFactor = ElectricArcFactor, int jumps = ElectricArcTargets)
    {
        float sum = 0f, k = 1f;
        for (int i = 0; i < jumps; i++) { k *= jumpFactor; sum += k; }
        return sum;
    }

    public const float FrozenSlow = 0.45f;         // speed factor while frozen
    public const float FrozenSeconds = 3f;

    // Types a pack can hold (everything except Standard).
    public static readonly AmmoType[] Special = { AmmoType.Explosive, AmmoType.Piercing, AmmoType.Poison, AmmoType.Fire, AmmoType.Electric, AmmoType.Frozen };

    public static string Name(AmmoType t)
    {
        switch (t)
        {
            case AmmoType.Explosive: return "Фугасные";
            case AmmoType.Piercing: return "Бронебойные";
            case AmmoType.Poison: return "Ядовитые";
            case AmmoType.Fire: return "Зажигательные";
            case AmmoType.Electric: return "Электрические";
            case AmmoType.Frozen: return "Замораживающие";
            default: return "Обычные";
        }
    }

    public static string Description(AmmoType t)
    {
        switch (t)
        {
            case AmmoType.Explosive: return $"Полный урон цели и взрыв: {ExplosiveBlastFactor * 100:0}% урона пули по муравьям в радиусе {ExplosiveRadius:0} м";
            case AmmoType.Piercing: return "Пробивает одного муравья и летит дальше";
            case AmmoType.Poison: return $"Яд: до {MaxStacks} слоёв, {PoisonDps:0} урона/с на слой, {PoisonSeconds:0} с; игнорирует броню, отравленный не лечится";
            case AmmoType.Electric: return $"Электрический урон цели, затем цепная молния на {ElectricArcTargets} ближайших муравьёв, каждый прыжок слабее на {(1f - ElectricArcFactor) * 100:0}%";
            case AmmoType.Frozen: return $"Холод: скорость x{FrozenSlow:0.00} на {FrozenSeconds:0} с";
            case AmmoType.Fire: return $"Огонь: до {MaxStacks} слоёв, {FireDps:0} урона/с на слой, {FireSeconds:0} с";
            default: return "Бесконечные, без особых свойств";
        }
    }

    // Price of loading a base tower with this kind: the belt price, cheaper with survivor quartermasters (TOWNS.md).
    public static int TowerPrice(AmmoType t) => Mathf.RoundToInt(Price(t) * TownSystem.TowerAmmoPriceMul);

    // Biomass price of ONE belt slot of this kind for the weapon on a mount: the kind's base price + 20% of the price of
    // the weapon's first (x1) variant, so x2/x4 versions cost the same ammo as the x1. Same for the 1st..4th slot; see AMMO_BELT.md.
    public const float WeaponPriceShare = 0.2f;
    public const int StockGunPrice = 100;   // stand-in price of the free Maxim
    public static int Price(AmmoType t, TruckPart weapon)
    {
        int basePrice = Price(t);
        if (weapon == null || basePrice == 0) return basePrice;
        int gunPrice = weapon.Root.price;
        if (gunPrice <= 0) gunPrice = StockGunPrice;   // the free starting Maxim is priced as a 100 gun
        return basePrice + Mathf.RoundToInt(gunPrice * WeaponPriceShare);
    }

    // Base (kind-only) price, also what a base tower pays before the quartermaster discount.
    public static int Price(AmmoType t)
    {
        switch (t)
        {
            case AmmoType.Explosive: return 140;
            case AmmoType.Piercing: return 80;
            case AmmoType.Poison: return 120;
            case AmmoType.Fire: return 120;
            case AmmoType.Electric: return 140;
            case AmmoType.Frozen: return 60;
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
            case AmmoType.Electric: return new Color(0.4f, 0.75f, 1f);
            case AmmoType.Frozen: return new Color(0.7f, 0.95f, 1f);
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
            case AmmoType.Electric: return "ЭЛЕКТР";
            case AmmoType.Frozen: return "ЛЁД";
            default: return "ОБЫЧ";
        }
    }
}
