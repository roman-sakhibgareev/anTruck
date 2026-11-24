using System;
using System.Collections.Generic;
using UnityEngine;

// New kinds are only ever appended: saved card levels are indexed by this enum. Health is the
// "max HP" card, Speed the "max speed" card (see Cards for titles and categories).
public enum UpgradeType
{
    Range, Damage, FireRate, Health, Speed, TurnSpeed, Accuracy, BioRadius, XpRadius,
    DoubleShot, CritChance, CritDamage, Grip, Horsepower, Transmission, BioCapacity, Regen, Plating, Ram, FuelEfficiency, XpGain,
    // Truck skill cards (SKILLS.md): only offered once the skill is bought.
    CaltropsCooldown, CaltropsDamage, CaltropsDuration, FrostCooldown, FrostRadius, FrostDuration,
    ThunderCooldown, ThunderDamage, ThunderRadius, NitroCooldown, NitroDuration,
    FireCooldown, FireDamage, FireRadius, FireDuration,
    // Ammo belt cards (AMMO_BELT.md): only offered while a matching ammo kind is bought for some weapon.
    BlastRadius, DotDuration,
    // Luck: raises the tier odds of dropped cards (Cards.LuckFactor).
    Luck,
    // Weapon magazine reload speed (all magazine weapons of the truck).
    ReloadSpeed,
    // Magazine size of every truck weapon with a magazine (all of them; base tower guns have none).
    AmmoCapacity,
    // Armor plate durability (hits) of the garage armor tiers; only offered while plates are fitted.
    PlateDurability,
}

// Final truck characteristics. Each stat is
//     (base + Σ Flat) × (1 + Σ Percent) × Π Multiply
// over all modifier sources: one source per installed part slot plus one for upgrade cards
// (every picked card carries its own rolled value, see CardPick; stats add the values up as a
// Percent modifier, Accuracy multiplies the spread by 1 - value per card; the other card
// effects are aggregates below). Truck stats take their base from TruckDefinition,
// weapon stats from a WeaponDefinition: Get() uses the primary weapon (mount 0), GetWeapon()
// any weapon — every mounted weapon gets the same cards. Changed fires after a recalculation.
public class TruckStats : MonoBehaviour
{
    public TruckDefinition definition;

    const string CardsSource = "cards";
    static readonly int UpgradeCount = Enum.GetValues(typeof(UpgradeType)).Length;

    readonly Dictionary<string, StatModifier[]> sources = new Dictionary<string, StatModifier[]>();
    readonly float[] values = new float[StatInfo.Count];
    bool initialized;
    TruckEntity entity;

    // Card levels live in TruckState (index = UpgradeType).
    int[] cardLevels
    {
        get
        {
            if (entity == null) entity = GetComponent<TruckEntity>();
            var state = entity.State;
            if (state.cardLevels == null || state.cardLevels.Length != UpgradeCount)
            {
                var levels = new int[UpgradeCount];
                if (state.cardLevels != null) Array.Copy(state.cardLevels, levels, Mathf.Min(levels.Length, state.cardLevels.Length));
                state.cardLevels = levels;
            }
            return state.cardLevels;
        }
    }
    CarController car;

    public event Action Changed;
    public event Action<UpgradeType> Upgraded;

    public float Range => Get(StatType.Range);
    public float Damage => Get(StatType.Damage);
    public float FireRate => Get(StatType.FireRate);
    public float MaxHealth => Get(StatType.MaxHealth);
    public float Capacity => Get(StatType.Capacity);
    public float Grip => Get(StatType.Grip);
    public float Speed => Get(StatType.Speed);
    public float SpeedMultiplier => Speed / definition.speed;
    public float TurnSpeed => Get(StatType.TurnSpeed);
    public float Spread => Get(StatType.Spread);

    // Weapon on mount 0: base of Get(Damage / FireRate / Range / Spread / TurnSpeed).
    public WeaponDefinition PrimaryWeapon
    {
        get => primaryWeapon;
        set
        {
            primaryWeapon = value;
            if (initialized) Recalculate();
        }
    }
    WeaponDefinition primaryWeapon;

    void Awake() => EnsureInitialized();

    void EnsureInitialized()
    {
        if (initialized) return;
        initialized = true;
        car = GetComponent<CarController>();
        var exp = GetComponent<Experience>();
        if (exp != null) exp.LeveledUp += Recalculate;
        Recalculate();
    }

    public float Get(StatType stat)
    {
        EnsureInitialized();
        return values[(int)stat];
    }

    public void SetModifiers(string source, StatModifier[] modifiers)
    {
        EnsureInitialized();
        if (modifiers == null || modifiers.Length == 0) sources.Remove(source);
        else sources[source] = modifiers;
        Recalculate();
    }

    // Value the stat would have if 'source' used 'replacement' instead of its current modifiers.
    public float Preview(StatType stat, string source, StatModifier[] replacement)
    {
        EnsureInitialized();
        return Evaluate(stat, source, replacement, primaryWeapon);
    }

    // The truck's overall damage modifier (cards, parts, level bonus) as a multiplier on any damage, without a weapon's base value.
    // Used by the command-center warheads (Iskander, cluster).
    public float DamageMultiplier
    {
        get
        {
            EnsureInitialized();
            float flat = 0f, percent = LevelBonus, multiply = 1f;
            foreach (var pair in sources) Accumulate(pair.Value, StatType.Damage, ref flat, ref percent, ref multiply);
            return Mathf.Max(0f, 1f + percent) * multiply;
        }
    }

    // Weapon stat of any weapon with this truck's modifiers (cards, parts).
    public float GetWeapon(WeaponDefinition weapon, StatType stat)
    {
        EnsureInitialized();
        return Evaluate(stat, null, null, weapon);
    }

    // ---------- Upgrade cards ----------

    public int GetLevel(UpgradeType type) => cardLevels[(int)type];

    public int[] CardLevels => (int[])cardLevels.Clone();

    // Every card picked so far, in pick order (the source of truth; cardLevels are the per-type counts).
    public CardPick[] Picks
    {
        get
        {
            EnsureInitialized();
            return (CardPick[])PickArray.Clone();
        }
    }

    CardPick[] PickArray
    {
        get
        {
            if (entity == null) entity = GetComponent<TruckEntity>();
            var state = entity.State;
            if (state.cards == null) state.cards = new CardPick[0];
            return state.cards;
        }
    }

    public void ApplyPick(CardPick pick)
    {
        var state = (entity != null ? entity : entity = GetComponent<TruckEntity>()).State;
        var list = new List<CardPick>(PickArray) { pick };
        state.cards = list.ToArray();
        cardLevels[pick.type]++;
        SessionLog.CardGain(state.truckId, pick);
        RebuildCards();
        Upgraded?.Invoke(pick.Type);
    }

    // Debug / old callers: a Common card of this kind.
    public void ApplyUpgrade(UpgradeType type) => ApplyPick(new CardPick(type, CardTier.Common, Cards.LegacyValue(type)));

    // Sets the per-type counts (null = no cards). Picks are dropped; counts without picks are
    // turned into Common picks by RebuildCards.
    public void SetCardLevels(int[] levels)
    {
        var current = cardLevels;
        Array.Clear(current, 0, current.Length);
        if (levels != null) Array.Copy(levels, current, Mathf.Min(levels.Length, current.Length));
        entity.State.cards = new CardPick[0];
        RebuildCards();
    }

    // Re-applies the cards already stored in the truck state (after loading).
    public void RefreshCards() => RebuildCards();

    // Old saves stored only a level per type: give each missing pick a Common card of the old fixed value.
    // XpRadius picks (old "Магнит опыта") become BioRadius picks: both magnets are one orb-radius card now.
    void MigrateCards()
    {
        var levels = cardLevels;
        bool changed = false;
        int xp = (int)UpgradeType.XpRadius, bio = (int)UpgradeType.BioRadius;
        if (levels[xp] > 0)
        {
            levels[bio] += levels[xp];
            levels[xp] = 0;
        }
        var counts = new int[UpgradeCount];
        var list = new List<CardPick>();
        foreach (var src in PickArray)
        {
            var p = src;
            if (p.type < 0 || p.type >= UpgradeCount) continue;
            if (p.type == xp)
            {
                p.type = bio;
                changed = true;
            }
            counts[p.type]++;
            list.Add(p);
        }
        if (list.Count != PickArray.Length) changed = true;
        for (int i = 0; i < UpgradeCount; i++)
        {
            for (int n = counts[i]; n < levels[i]; n++)
            {
                list.Add(new CardPick((UpgradeType)i, CardTier.Common, Cards.LegacyValue((UpgradeType)i)));
                changed = true;
            }
            levels[i] = Mathf.Max(levels[i], counts[i]);
        }
        if (changed) entity.State.cards = list.ToArray();
    }

    // ---------- Card aggregates ----------

    readonly float[] cardSums = new float[UpgradeCount];
    readonly float[] cardKeep = Ones(UpgradeCount);        // Π(1 − value)
    static float[] Ones(int n)
    {
        var a = new float[n];
        for (int i = 0; i < n; i++) a[i] = 1f;
        return a;
    }
    float regenFirstValue;
    int regenCount;

    public float CardSum(UpgradeType t) => cardSums[(int)t];

    // Orb pickup radius (bio and XP orbs alike): the "Магнит сфер" cards (UpgradeType.BioRadius, which
    // absorbed XpRadius) times the garage factor. The garage upgrade sets OrbRadiusGarageMultiplier.
    public float OrbRadiusCardMultiplier => 1f + CardSum(UpgradeType.BioRadius);
    public float OrbRadiusGarageMultiplier { get; set; } = 1f;
    // Garage "Усилитель умений": one factor on the radius of every area skill (TruckSkills).
    public float SkillRadiusGarageMultiplier { get; set; } = 1f;
    public float OrbPickupRadiusMultiplier => OrbRadiusCardMultiplier * OrbRadiusGarageMultiplier;

    // Crit chance is a total over 3 levels: 0-100% rolls x1.5, 100-200% means every hit crits x1.5 and the
    // extra fraction rolls x2, 200-300% means every hit crits x2 and the extra rolls x2.5 (cap 300%).
    public float CritChance => Mathf.Clamp(CardSum(UpgradeType.CritChance), 0f, 3f);
    public float CritMultiplier => 1.5f * (1f + CardSum(UpgradeType.CritDamage));
    // Expected value of RollCrit, including its second and third crit levels.
    public float ExpectedCritMultiplier
    {
        get
        {
            float c = CritChance, scale = 1f + CardSum(UpgradeType.CritDamage);
            return c <= 1f ? 1f + c * (1.5f * scale - 1f) : (1.5f + 0.5f * (c - 1f)) * scale;
        }
    }

    static readonly float[] CritLevelBase = { 1.5f, 2f, 2.5f };

    /// <summary>Rolls one shot's crit. Returns 1 when no crit, otherwise the damage multiplier (level base x crit-damage cards).</summary>
    public float RollCrit(System.Random rng)
    {
        float c = CritChance;
        if (c <= 0f) return 1f;
        int level = Mathf.Min((int)c, 2);
        float frac = c - level;
        if (frac < 1f && rng.NextDouble() >= frac)
        {
            if (level == 0) return 1f;
            level--;
        }
        return CritLevelBase[level] * (1f + CardSum(UpgradeType.CritDamage));
    }
    public float DamageTakenMultiplier => Mathf.Max(0.4f, cardKeep[(int)UpgradeType.Plating]);
    // Skill cooldown cards: Π(1 − value), at most 60% shorter.
    public float SkillCooldownFactor(UpgradeType card) => Mathf.Max(0.4f, cardKeep[(int)card]);
    public float FuelBurnMultiplier => Mathf.Max(0.3f, cardKeep[(int)UpgradeType.FuelEfficiency]) * Tire.fuelMul * Engine.fuel;

    // Garage engine upgrades (TruckEngine / ENGINE_UPGRADES.md): torque and top speed multipliers join the card ones.
    public EngineBoost Engine { get; private set; } = EngineBoost.None;

    public void SetEngine(EngineBoost engine)
    {
        Engine = engine;
        Recalculate();
    }

    // Installed tire (Wheels slot); drives the car's soft-ground grip and the slow resistance.
    public TireProfile Tire { get; private set; } = TireProfile.None;
    TireProfile installedTire = TireProfile.None, chassisTire;

    public void SetTire(TireProfile tire)
    {
        installedTire = tire ?? TireProfile.None;
        Tire = chassisTire ?? installedTire;
        Recalculate();
    }

    // A crawler chassis (secret vehicles) brings its own tracks, whatever tire is fitted; null = the fitted tire counts.
    public void SetChassisTire(TireProfile tire)
    {
        chassisTire = tire;
        Tire = chassisTire ?? installedTire;
        Recalculate();
    }
    public float XpGainMultiplier => 1f + CardSum(UpgradeType.XpGain);
    public float Luck => CardSum(UpgradeType.Luck);
    public float ReloadSpeed => 1f + CardSum(UpgradeType.ReloadSpeed);
    public float PlateDurabilityFactor => 1f + CardSum(UpgradeType.PlateDurability);
    public float MagazineFactor => 1f + CardSum(UpgradeType.AmmoCapacity);
    public float RamMultiplier => 1f + CardSum(UpgradeType.Ram);
    // Diminishing returns: linear up to 'knee', then an exponential approach to knee + room (DRIVING_FIXES.md).
    public static float SoftCap(float v, float knee, float room) => v <= knee ? v : knee + room * (1f - Mathf.Exp(-(v - knee) / room));
    // Cards alone: speed x1.5 knee, never above x2.0; torque x1.6 knee, never above x2.6. The engine multiplies on top.
    public float TorqueCardMult => SoftCap(1f + CardSum(UpgradeType.Horsepower), 1.6f, 1f) * Engine.torque;
    public float TopSpeedCardMult => SoftCap(1f + CardSum(UpgradeType.Speed), 1.5f, 0.5f) * Engine.speed;
    public float ShiftCardMult => 1f + CardSum(UpgradeType.Transmission);
    // Max speed as the HUD shows it: the Speed stat (chassis, parts) with the max-speed cards.
    // The gearing's top speed comes from the truck model's factory figure (TruckSpec.topSpeedKmh), scaled by the Speed stat.
    public float TopSpeed => Mathf.Min((car != null ? car.Profile.topSpeed * SpeedMultiplier : Speed) * TopSpeedCardMult, CarController.MaxSpeedMs);

    // Repair on the go heals a fixed HP amount, independent of chassis and max-HP upgrades. A card's roll counts RegenCardScale times
    // (a Common +1-3% roll is +5-15% of the base rate, a Legendary one +70-125%).
    public const float RegenBasePerSecond = 0.1f;   // HP per second (2 HP per 20 s)
    public const float RegenCardScale = 5f;
    public bool HasRegen => regenCount > 0;
    // The first Regen card unlocks the base rate; every further one raises it by its value.
    public float RegenPerSecond => regenCount > 0 ? RegenBasePerSecond * (1f + RegenCardScale * (CardSum(UpgradeType.Regen) - regenFirstValue)) : 0f;
    // Rate after taking one more Regen card of this value (the first one only unlocks the base rate).
    public float RegenPerSecondWith(float value) => regenCount > 0 ? RegenPerSecond + RegenBasePerSecond * RegenCardScale * value : RegenBasePerSecond;
    // Damage factor of the truck skills (caltrops, thunder, fire nova): the weapon damage card ("Калибр")
    // plus any old skill-damage picks (those cards are no longer offered).
    // Damage factor of the damage-over-time ammo (poison / fire): the same cards and level bonus as the weapons, whichever gun fires.
    public float AmmoDamageFactor => 1f + CardSum(UpgradeType.Damage) + LevelBonus;
    public float SkillDamageFactor(UpgradeType oldSkillCard) =>
        (1f + CardSum(UpgradeType.Damage) + CardSum(oldSkillCard) + LevelBonus)
        * (1f + SkillInfo.DamagePerLevel * LevelBonus / LevelBonusPerLevel);

    static StatType? CardStat(UpgradeType type)
    {
        switch (type)
        {
            case UpgradeType.Damage: return StatType.Damage;
            case UpgradeType.FireRate: return StatType.FireRate;
            case UpgradeType.Health: return StatType.MaxHealth;
            case UpgradeType.TurnSpeed: return StatType.TurnSpeed;
            case UpgradeType.Grip: return StatType.Grip;
            case UpgradeType.BioCapacity: return StatType.Capacity;
            default: return null;
        }
    }

    void RebuildCards()
    {
        MigrateCards();
        Array.Clear(cardSums, 0, cardSums.Length);
        for (int i = 0; i < cardKeep.Length; i++) cardKeep[i] = 1f;
        regenCount = 0;
        regenFirstValue = 0f;
        foreach (var p in PickArray)
        {
            cardSums[p.type] += p.value;
            cardKeep[p.type] *= 1f - Mathf.Clamp(p.value, 0f, 0.95f);
            if (p.Type == UpgradeType.Regen && regenCount++ == 0) regenFirstValue = p.value;
        }

        var mods = new List<StatModifier>();
        for (int i = 0; i < UpgradeCount; i++)
        {
            var type = (UpgradeType)i;
            if (type == UpgradeType.Accuracy)
            {
                if (cardKeep[i] < 1f) mods.Add(new StatModifier(StatType.Spread, ModifierKind.Multiply, cardKeep[i]));
                continue;
            }
            var stat = CardStat(type);
            if (stat != null && cardSums[i] != 0f) mods.Add(new StatModifier(stat.Value, ModifierKind.Percent, cardSums[i]));
        }
        SetModifiers(CardsSource, mods.ToArray());
    }

    // ---------- Evaluation ----------

    void Recalculate()
    {
        for (int i = 0; i < values.Length; i++) values[i] = Evaluate((StatType)i, null, null, primaryWeapon);
        if (car != null)
        {
            car.powerMultiplier = SpeedMultiplier;
            car.SetGrip(Grip);
            car.SetTire(Tire);
            car.cardTorque = TorqueCardMult;
            car.cardTopSpeed = TopSpeedCardMult;
            car.cardShift = ShiftCardMult;
        }
        Changed?.Invoke();
    }

    // Every level above 1 gives +0.7% weapon damage, +0.7% skill damage and +0.7% max HP (Docs/Design/LEVEL_BONUS.md).
    public const float LevelBonusPerLevel = 0.007f;
    Experience levelSource;
    public float LevelBonus
    {
        get
        {
            if (levelSource == null) levelSource = GetComponent<Experience>();
            return levelSource != null ? LevelBonusPerLevel * Mathf.Max(0, levelSource.LevelSafe - 1) : 0f;
        }
    }

    float Evaluate(StatType stat, string overrideSource, StatModifier[] overrideModifiers, WeaponDefinition weapon)
    {
        float flat = 0f, percent = 0f, multiply = 1f;
        if (stat == StatType.Damage || stat == StatType.MaxHealth) percent += LevelBonus;
        bool overridden = false;
        foreach (var pair in sources)
        {
            var mods = pair.Value;
            if (pair.Key == overrideSource)
            {
                mods = overrideModifiers;
                overridden = true;
            }
            Accumulate(mods, stat, ref flat, ref percent, ref multiply);
        }
        if (!overridden && overrideSource != null) Accumulate(overrideModifiers, stat, ref flat, ref percent, ref multiply);
        float baseValue = StatInfo.IsWeaponStat(stat) ? (weapon != null ? weapon.BaseStat(stat) : 0f) : definition.Get(stat);
        return (baseValue + flat) * Mathf.Max(0f, 1f + percent) * multiply;
    }

    static void Accumulate(StatModifier[] mods, StatType stat, ref float flat, ref float percent, ref float multiply)
    {
        if (mods == null) return;
        foreach (var m in mods)
        {
            if (m.stat != stat) continue;
            switch (m.kind)
            {
                case ModifierKind.Flat: flat += m.value; break;
                case ModifierKind.Percent: percent += m.value; break;
                case ModifierKind.Multiply: multiply *= m.value; break;
            }
        }
    }
}
