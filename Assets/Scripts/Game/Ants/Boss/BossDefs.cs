using System;
using System.Collections.Generic;
using UnityEngine;

// Ant bosses (Docs/Design/BOSSES.md). Boss N is born when the global evolution reaches tier N (green, blue, yellow, red, black, white).
// Ids are append-only (saved as int).
public enum BossKind { Ironback = 0, Spitter = 1, Matron = 2, Weaver = 3, Reaper = 4, Leviathan = 5 }

// What a boss attack looks like and how it is resolved (BossActor.Attacks).
public enum AtkShape
{
    Circles,    // ground circles (telegraphed), hit what stands in them when the timer ends
    Line,       // straight strip from the boss (or a point) in a direction
    Cone,       // sector in front of the boss
    Ring,       // expanding ring wave from the boss
    Charge,     // boss runs along a telegraphed line, hitting what it overruns
    Leap,       // boss jumps onto a telegraphed circle
    Blink,      // boss vanishes and reappears behind the target, then slashes
    Summon,     // escort ants appear
    Roar,       // radial pulse around the boss (push + daze)
}

public enum AtkPattern { OnTarget, Leading, Around, Ring, OnBoss, Cross }

public enum AtkEffect { None, Knock, Acid, Web, Poison, Daze }

// How the model poses for an attack (BossRig).
public enum AtkPose { None, RearUp, Lunge, ArmsUp, Crouch, Spit, Sweep }

public class BossAttack
{
    public string name;                 // shown as a warning line (Russian)
    public AtkShape shape;
    public AtkPattern pattern = AtkPattern.OnTarget;
    public AtkEffect effect = AtkEffect.None;
    public AtkPose pose = AtkPose.None;
    public int minPhase;                // first phase it is used in (0 = from the start)
    public float weight = 1f;
    public float cooldown = 6f;
    public float minRange, maxRange = 200f;   // distance to the target it is chosen at
    public float windup = 1.5f;         // telegraph time
    public float damage = 0.15f;        // share of the truck's max health
    public float radius = 6f;           // circle radius / strip half width
    public float length = 30f;          // line / cone length, ring max radius
    public float angle = 90f;           // cone opening, degrees
    public int count = 1;               // circles / summoned ants
    public float speed = 20f;           // charge speed / ring speed
    public float effectTime = 6f;       // puddle / web lifetime, daze seconds
    public string needModule;           // attack disabled while this module is broken
    public int summonRole;              // unused: Summon draws from BossDefs.EscortPool
    public float recover = 0.8f;        // pause after the strike
    public bool stunsSelf;              // charge: boss is stunned if it hits nothing
    public BossAttack Copy() => (BossAttack)MemberwiseClone();
}

public class BossModuleDef
{
    public string node;                 // model node name (Mod_...)
    public string label;                // Russian name for the HUD
    public float hpShare;               // share of the boss's total module HP
    public float halfAngle = 50f;       // sector half-width, degrees
    public float armor = 1f;            // damage taken multiplier while intact
    public float exposed = 1.25f;       // core damage multiplier from this sector once broken
    public bool burst;                  // breaking it bursts a circle of damage at the module (acid sac, egg pod)
    public Color burstColor = new Color(0.4f, 1f, 0.2f);
}

[System.Flags]
public enum GuardPart { None = 0, Plates = 1, Plate = 2, Horn = 4, Sac = 8, EggPod = 16, Crown = 32, SpiderLegs = 64, Eyes = 128, Scythes = 256, BoneSpikes = 512 }

// A boss guard kind: an existing ant body re-coloured, with boss parts attached (BossGuardLook).
public class BossGuardDef
{
    public string nameRu;
    public AntRoleType role;
    public Color tint;          // body colour
    public Color accent;        // colour of the attached parts
    public float scale = 1f;
    public GuardPart parts;
}

public class BossDef
{
    public BossKind kind;
    public int tier;                    // evolution tier that spawns it (1..6)
    public string nameRu, nameEn, title;
    public string model;                // FBX name under Assets/Models/Bosses
    public float coreHp;                     // set by BossDefs.Scaled (CoreHp formula), not per boss
    public float moduleHpFactor = 0.45f;     // total module HP = coreHp * this
    public float walkSpeed, runSpeed;
    public float hitRadius, hitHalfLength, centerHeight, bodyScale = 1f;
    public float collisionRadius;       // keeps ants/trucks out of the body
    public float arenaRadius = 75f;
    public float engageRange = 80f;     // a truck this close catches the boss's attention and starts the arena
    public float ramDamage = 0.18f;     // contact damage to a truck, share of max health
    public float structureDamage = 120f;
    public float[] phaseAt = { 0.66f, 0.33f };
    public float kiteDistance;          // > 0: prefers to stay about this far from the target (artillery bosses)
    public int escortBase = 6;          // escort ants at hatch (+2 per phase)
    public Color tint = Color.white;    // theme colour (HUD, telegraph accents)
    public BossModuleDef[] modules = new BossModuleDef[0];
    public BossAttack[] attacks = new BossAttack[0];
    public string intro;                // warning line at the birth
    public string lore;                 // bestiary text
    public int xp, bio;                 // kill payout (orbs)
    public BossDef Copy() => (BossDef)MemberwiseClone();
}

public static class BossDefs
{
    static BossDef[] all;
    public static BossDef[] All { get { if (all == null) Build(); return all; } }
    public const int Count = 6;
    public static BossDef Get(BossKind k) => All[(int)k];

    // Boss guards: each boss brings its own brood (escorts, phase roars and summon calls draw from it, cycling the list).
    // An existing ant body in the boss tint with procedural boss parts on it (BossGuardLook); same AI as a normal ant.
    static BossGuardDef[][] guards;
    public static BossGuardDef[] Guards(BossKind k)
    {
        if (guards == null) BuildGuards();
        return guards[(int)k];
    }

    static BossGuardDef G(string name, AntRoleType role, Color tint, float scale, GuardPart parts, Color accent)
        => new BossGuardDef { nameRu = name, role = role, tint = tint, scale = scale, parts = parts, accent = accent };

    static void BuildGuards()
    {
        guards = new BossGuardDef[Count][];
        Color green = new Color(0.32f, 0.55f, 0.22f), greenPlate = new Color(0.22f, 0.4f, 0.16f);
        var beetle = G("Бронежучок", AntRoleType.Soldier, green, 1.15f, GuardPart.Plates | GuardPart.Horn, greenPlate);
        guards[(int)BossKind.Ironback] = new[] { beetle, beetle, G("Щитоносец Бронежука", AntRoleType.Shield, green, 1f, GuardPart.None, greenPlate) };
        guards[(int)BossKind.Spitter] = new[] { G("Пузырник", AntRoleType.Spitter, new Color(0.3f, 0.45f, 0.85f), 1f, GuardPart.Sac, new Color(0.55f, 0.8f, 1f)) };
        var eggs = G("Яйценос", AntRoleType.Soldier, new Color(0.85f, 0.62f, 0.2f), 1.1f, GuardPart.EggPod | GuardPart.Crown, new Color(1f, 0.95f, 0.8f));
        guards[(int)BossKind.Matron] = new[] { eggs, eggs, G("Личинка", AntRoleType.Worker, new Color(1f, 0.92f, 0.65f), 0.85f, GuardPart.None, Color.white) };
        guards[(int)BossKind.Weaver] = new[] { G("Паучок", AntRoleType.Hopper, new Color(0.75f, 0.18f, 0.15f), 1f, GuardPart.SpiderLegs | GuardPart.Eyes, new Color(0.35f, 0.06f, 0.05f)) };
        guards[(int)BossKind.Reaper] = new[] { G("Серпень", AntRoleType.Leafcutter, new Color(0.12f, 0.1f, 0.12f), 1.05f, GuardPart.Scythes, new Color(0.85f, 0.15f, 0.15f)) };
        Color bone = new Color(0.92f, 0.9f, 0.82f), boneDark = new Color(0.7f, 0.66f, 0.55f);
        var bones = G("Костяной", AntRoleType.Soldier, bone, 1.3f, GuardPart.BoneSpikes, boneDark);
        guards[(int)BossKind.Leviathan] = new[] { bones, G("Костяной щитоносец", AntRoleType.Shield, bone, 1.1f, GuardPart.None, boneDark), bones, G("Костяной взрывник", AntRoleType.Exploder, bone, 1f, GuardPart.None, boneDark) };
    }
    // One HP formula for every boss (any boss can be picked for any tier): base * evolution stage + truck DPS * fight length,
    // times ant anger (Director pressure, F1 anger slider). Evaluated when the boss is born.
    public const float BaseHp = 10000f, FightSeconds = 25f;
    public static float CoreHp(int tier)
    {
        var gm = GameManager.Instance;
        float dps = gm != null ? AnthillSystem.TruckDps(gm.LocalTruck) : 0f;
        var hills = AnthillSystem.Instance;
        float pressure = hills != null && Difficulty.Directed ? hills.Pressure : 0.5f;
        float anger = Mathf.Lerp(0.85f, 1.25f, pressure) * Mathf.Sqrt(Balance.Anger);
        return (BaseHp * Evolution.HpMult(tier) + dps * FightSeconds) * anger;
    }

    // Kill payout by evolution tier only (the same for every boss): bio grows with the tier; XP is a share of the current level's
    // need, so it is a fraction of a level early on and never trivial or a flood late (the old per-boss numbers gave ~4 levels at tier 1).
    public static void Payout(int tier, TruckEntity truck, out int bio, out int xp)
    {
        tier = Mathf.Clamp(tier, 1, Evolution.MaxTier);
        bio = Mathf.RoundToInt(150f * Evolution.HpMult(tier));
        int need = truck != null && truck.Experience != null ? truck.Experience.XpToNext : 100;
        xp = Mathf.Max(20, Mathf.RoundToInt(need * (0.35f + 0.15f * tier)));
    }

    // A copy of the boss tuned for the evolution tier it is born at. Numbers in the definitions are for the boss's native tier;
    // HP / damage follow the ant multipliers of Evolution, cast times and speed shrink as the ants get faster (BOSSES.md).
    public static BossDef Scaled(BossDef d, int tier)
    {
        tier = Mathf.Clamp(tier, 1, Evolution.MaxTier);
        int n = Mathf.Clamp(d.tier, 1, Evolution.MaxTier);
        float hp = Evolution.HpMult(tier) / Evolution.HpMult(n);
        float dmg = Evolution.DamageMult(tier) / Evolution.DamageMult(n);
        float spd = Evolution.SpeedMult(n) / Evolution.SpeedMult(tier);      // < 1 at a higher tier: faster casts
        float rew = Evolution.RewardMult(tier) / Evolution.RewardMult(n);
        var c = d.Copy();
        c.tier = tier;
        c.coreHp = CoreHp(tier);
        c.ramDamage = Mathf.Min(0.45f, d.ramDamage * dmg);
        c.structureDamage = d.structureDamage * dmg;
        c.walkSpeed = d.walkSpeed * Mathf.Clamp(1f / spd, 0.85f, 1.25f);
        c.runSpeed = d.runSpeed * Mathf.Clamp(1f / spd, 0.85f, 1.25f);
        c.escortBase = Mathf.Max(2, Mathf.RoundToInt(d.escortBase * Mathf.Clamp(0.5f * (1f + hp), 0.6f, 1.6f)));
        c.xp = Mathf.RoundToInt(d.xp * rew);
        c.bio = Mathf.RoundToInt(d.bio * rew);
        c.attacks = new BossAttack[d.attacks.Length];
        for (int i = 0; i < c.attacks.Length; i++)
        {
            var a = d.attacks[i].Copy();
            a.damage = Mathf.Min(0.45f, a.damage * dmg);
            a.windup = Mathf.Clamp(a.windup * spd, a.windup * 0.65f, a.windup * 1.3f);
            a.cooldown *= Mathf.Clamp(spd, 0.6f, 1.4f);
            a.recover *= Mathf.Clamp(spd, 0.6f, 1.4f);
            c.attacks[i] = a;
        }
        return c;
    }

    public static BossDef ForTier(int tier) => All[Mathf.Clamp(tier, 1, Count) - 1];

    static BossAttack A(string name, AtkShape shape, float windup, float damage, Action<BossAttack> setup = null)
    {
        var a = new BossAttack { name = name, shape = shape, windup = windup, damage = damage };
        setup?.Invoke(a);
        return a;
    }

    static BossModuleDef M(string node, string label, float share, float half, float armor, float exposed = 1.25f, bool burst = false)
        => new BossModuleDef { node = node, label = label, hpShare = share, halfAngle = half, armor = armor, exposed = exposed, burst = burst };

    static void Build()
    {
        // Numbers: core HP follows the player's expected DPS at the tier (about 500 / 900 / 1500 / 2200 / 3500 / 5000 effective) for a
        // 2-3 minute fight; attack damage is a share of the target truck's max HP so it scales with armor, levels and chassis.
        all = new BossDef[Count];

        all[0] = new BossDef
        {
            kind = BossKind.Ironback, tier = 1, nameRu = "Бронежук", nameEn = "Ironback", title = "Зелёный страж",
            model = "B1_Ironback", walkSpeed = 4.2f, runSpeed = 5.5f,
            hitRadius = 2.9f, hitHalfLength = 2.6f, centerHeight = 1.6f, collisionRadius = 3.6f, arenaRadius = 70f, engageRange = 75f,
            ramDamage = 0.2f, structureDamage = 160f, escortBase = 6, tint = new Color(0.45f, 0.95f, 0.35f),
            intro = "Зелёное логово проснулось: Бронежук идёт на базу!",
            lore = "Жук-таран в наслоённой броне. Лоб почти не пробить: заходите с боков и сзади, ломайте щиты и рог.",
            xp = 600, bio = 450,
            modules = new[]
            {
                M("Mod_PlateFront", "Лобовой щит", 0.34f, 60f, 0.35f),
                M("Mod_Horn", "Рог", 0.14f, 20f, 0.6f),
                M("Mod_PlateL", "Левая броня", 0.18f, 50f, 0.8f),
                M("Mod_PlateR", "Правая броня", 0.18f, 50f, 0.8f),
                M("Mod_Elytra", "Надкрылья", 0.16f, 70f, 1.2f, 1.6f),
            },
            attacks = new[]
            {
                A("Топот!", AtkShape.Circles, 1.5f, 0.16f, a => { a.pattern = AtkPattern.OnBoss; a.radius = 8f; a.effect = AtkEffect.Knock; a.pose = AtkPose.RearUp; a.cooldown = 4f; a.maxRange = 22f; }),
                A("Таран!", AtkShape.Charge, 1.7f, 0.27f, a => { a.length = 60f; a.radius = 4.5f; a.speed = 24f; a.effect = AtkEffect.Knock; a.cooldown = 9f; a.minRange = 18f; a.stunsSelf = true; a.pose = AtkPose.Crouch; a.weight = 1.3f; }),
                A("Удар щитом!", AtkShape.Cone, 1.1f, 0.2f, a => { a.minPhase = 1; a.angle = 110f; a.length = 17f; a.effect = AtkEffect.Knock; a.cooldown = 6f; a.maxRange = 20f; a.needModule = "Mod_PlateFront"; a.pose = AtkPose.Lunge; }),
                A("Дрожь земли!", AtkShape.Ring, 1.3f, 0.14f, a => { a.minPhase = 2; a.speed = 13f; a.length = 26f; a.radius = 3f; a.cooldown = 8f; a.maxRange = 26f; a.pose = AtkPose.RearUp; }),
            },
        };

        all[1] = new BossDef
        {
            kind = BossKind.Spitter, tier = 2, nameRu = "Плеватель", nameEn = "Spitter", title = "Синяя язва",
            model = "B2_Spitter", walkSpeed = 4.6f, runSpeed = 6f,
            hitRadius = 3.0f, hitHalfLength = 2.6f, centerHeight = 2.6f, collisionRadius = 3.4f, arenaRadius = 85f, engageRange = 95f,
            ramDamage = 0.16f, structureDamage = 200f, kiteDistance = 38f, escortBase = 8, tint = new Color(0.4f, 0.6f, 1f),
            intro = "Синее логово проснулось: Плеватель ползёт к базе!",
            lore = "Раздутая кислотная туша на длинной шее. Плюёт издалека, мешки на спине лопаются кислотой. Сблизьтесь и ломайте мешки.",
            xp = 1200, bio = 800,
            modules = new[]
            {
                M("Mod_Head", "Голова", 0.22f, 40f, 0.9f, 1.4f),
                M("Mod_SacL", "Левый мешок", 0.2f, 55f, 0.9f, 1.3f, true),
                M("Mod_SacR", "Правый мешок", 0.2f, 55f, 0.9f, 1.3f, true),
                M("Mod_SacBack", "Задний мешок", 0.38f, 80f, 0.9f, 1.5f, true),
            },
            attacks = new[]
            {
                A("Плевок кислоты!", AtkShape.Circles, 1.8f, 0.14f, a => { a.pattern = AtkPattern.Leading; a.count = 3; a.radius = 6f; a.effect = AtkEffect.Acid; a.effectTime = 8f; a.cooldown = 5f; a.minRange = 14f; a.pose = AtkPose.Spit; a.needModule = "Mod_Head"; }),
                A("Кислотный дождь!", AtkShape.Circles, 2.2f, 0.12f, a => { a.minPhase = 1; a.pattern = AtkPattern.Around; a.count = 7; a.radius = 5f; a.effect = AtkEffect.Acid; a.effectTime = 7f; a.cooldown = 8f; a.pose = AtkPose.Spit; a.weight = 1.2f; }),
                A("Струя кислоты!", AtkShape.Line, 1.6f, 0.3f, a => { a.minPhase = 1; a.length = 50f; a.radius = 3.2f; a.effect = AtkEffect.Acid; a.effectTime = 5f; a.cooldown = 9f; a.pose = AtkPose.Spit; a.needModule = "Mod_Head"; }),
                A("Кислотное кольцо!", AtkShape.Circles, 2.4f, 0.14f, a => { a.minPhase = 2; a.pattern = AtkPattern.Ring; a.count = 8; a.radius = 6.5f; a.length = 18f; a.effect = AtkEffect.Acid; a.effectTime = 8f; a.cooldown = 10f; a.pose = AtkPose.Crouch; }),
            },
        };

        all[2] = new BossDef
        {
            kind = BossKind.Matron, tier = 3, nameRu = "Королева-мать", nameEn = "Matron", title = "Жёлтая матка",
            model = "B3_Matron", walkSpeed = 3.2f, runSpeed = 4f,
            hitRadius = 3.6f, hitHalfLength = 3.2f, centerHeight = 2.4f, collisionRadius = 4.2f, arenaRadius = 90f, engageRange = 95f,
            ramDamage = 0.2f, structureDamage = 240f, escortBase = 10, tint = new Color(1f, 0.85f, 0.25f),
            intro = "Жёлтое логово проснулось: Королева-мать выводит рой на базу!",
            lore = "Огромная матка со вторым уродливым ртом. Постоянно рожает рой. Мешки и выводок можно подорвать.",
            xp = 2200, bio = 1400,
            modules = new[]
            {
                M("Mod_Crown", "Корона", 0.12f, 35f, 0.6f, 1.3f),
                M("Mod_Head2", "Вторая голова", 0.16f, 60f, 0.9f, 1.4f),
                M("Mod_SacL", "Левый мешок", 0.22f, 55f, 0.9f, 1.3f, true),
                M("Mod_SacR", "Правый мешок", 0.22f, 55f, 0.9f, 1.3f, true),
                M("Mod_Brood", "Выводок", 0.28f, 80f, 1f, 1.5f, true),
            },
            attacks = new[]
            {
                A("Зов роя!", AtkShape.Summon, 1.6f, 0f, a => { a.count = 6; a.summonRole = 1; a.cooldown = 14f; a.pose = AtkPose.ArmsUp; a.weight = 1.4f; a.needModule = "Mod_Brood"; }),
                A("Икринки!", AtkShape.Circles, 2f, 0.1f, a => { a.pattern = AtkPattern.Around; a.count = 5; a.radius = 4.5f; a.cooldown = 7f; a.pose = AtkPose.Spit; a.effect = AtkEffect.Poison; a.effectTime = 3f; }),
                A("Крушение!", AtkShape.Circles, 1.5f, 0.22f, a => { a.pattern = AtkPattern.OnBoss; a.radius = 14f; a.effect = AtkEffect.Knock; a.cooldown = 8f; a.maxRange = 22f; a.pose = AtkPose.RearUp; }),
                A("Феромонный рёв!", AtkShape.Roar, 1.8f, 0.1f, a => { a.minPhase = 1; a.length = 34f; a.effect = AtkEffect.Daze; a.effectTime = 4f; a.cooldown = 13f; a.pose = AtkPose.ArmsUp; }),
                A("Кладка!", AtkShape.Circles, 2.6f, 0.12f, a => { a.minPhase = 2; a.pattern = AtkPattern.Around; a.count = 9; a.radius = 5f; a.cooldown = 10f; a.pose = AtkPose.Spit; a.effect = AtkEffect.Poison; a.effectTime = 3f; }),
            },
        };

        all[3] = new BossDef
        {
            kind = BossKind.Weaver, tier = 4, nameRu = "Ткач", nameEn = "Weaver", title = "Красный паук-муравей",
            model = "B4_Weaver", walkSpeed = 8f, runSpeed = 10f,
            hitRadius = 2.6f, hitHalfLength = 2.3f, centerHeight = 2.4f, collisionRadius = 3f, arenaRadius = 85f, engageRange = 90f,
            ramDamage = 0.2f, structureDamage = 260f, escortBase = 8, tint = new Color(1f, 0.35f, 0.3f),
            intro = "Красное логово проснулось: Ткач плетёт сети на пути к базе!",
            lore = "Паукообразный муравей с лезвиями на лапах. Опутывает паутиной, прыгает на цель. Горящие патроны сжигают паутину.",
            xp = 3600, bio = 2200,
            modules = new[]
            {
                M("Mod_FangL", "Левый клык", 0.14f, 35f, 0.8f, 1.3f),
                M("Mod_FangR", "Правый клык", 0.14f, 35f, 0.8f, 1.3f),
                M("Mod_LegL2", "Левая лапа-лезвие", 0.17f, 60f, 0.9f),
                M("Mod_LegR3", "Правая лапа-лезвие", 0.17f, 60f, 0.9f),
                M("Mod_SpinL", "Левая паутинная железа", 0.19f, 60f, 1f, 1.5f),
                M("Mod_SpinR", "Правая паутинная железа", 0.19f, 60f, 1f, 1.5f),
            },
            attacks = new[]
            {
                A("Паутинный залп!", AtkShape.Circles, 1.2f, 0.08f, a => { a.pattern = AtkPattern.Leading; a.count = 2; a.radius = 8f; a.effect = AtkEffect.Web; a.effectTime = 9f; a.cooldown = 5f; a.pose = AtkPose.Spit; a.minRange = 10f; }),
                A("Прыжок!", AtkShape.Leap, 1.4f, 0.26f, a => { a.radius = 8f; a.effect = AtkEffect.Knock; a.cooldown = 7f; a.minRange = 12f; a.pose = AtkPose.Crouch; a.weight = 1.3f; }),
                A("Укус!", AtkShape.Cone, 0.9f, 0.2f, a => { a.angle = 70f; a.length = 15f; a.cooldown = 4.5f; a.maxRange = 16f; a.pose = AtkPose.Lunge; }),
                A("Паутинные нити!", AtkShape.Line, 1.6f, 0.16f, a => { a.minPhase = 1; a.pattern = AtkPattern.Cross; a.count = 3; a.length = 70f; a.radius = 3f; a.effect = AtkEffect.Web; a.effectTime = 6f; a.cooldown = 9f; a.pose = AtkPose.ArmsUp; }),
                A("Кокон!", AtkShape.Circles, 2.6f, 0.12f, a => { a.minPhase = 2; a.pattern = AtkPattern.OnTarget; a.radius = 22f; a.effect = AtkEffect.Web; a.effectTime = 7f; a.cooldown = 12f; a.pose = AtkPose.ArmsUp; }),
            },
        };

        all[4] = new BossDef
        {
            kind = BossKind.Reaper, tier = 5, nameRu = "Жнец", nameEn = "Reaper", title = "Чёрная коса",
            model = "B5_Reaper", walkSpeed = 9f, runSpeed = 12f,
            hitRadius = 2.2f, hitHalfLength = 2.0f, centerHeight = 3.4f, collisionRadius = 2.8f, arenaRadius = 80f, engageRange = 85f,
            ramDamage = 0.22f, structureDamage = 600f, escortBase = 4, tint = new Color(0.55f, 0.1f, 0.2f),
            phaseAt = new[] { 0.66f, 0.5f, 0.25f },
            intro = "Чёрное логово проснулось: Жнец идёт косить базу!",
            lore = "Высокий богомол-муравей. Косы режут стену за два удара. На половине здоровья впадает в ярость.",
            xp = 5600, bio = 3400,
            modules = new[]
            {
                M("Mod_BladeL", "Левая коса", 0.24f, 55f, 0.8f),
                M("Mod_BladeR", "Правый коготь", 0.2f, 55f, 0.8f),
                M("Mod_Head", "Голова", 0.2f, 45f, 0.9f, 1.5f),
                M("Mod_WingL", "Левое крыло", 0.18f, 60f, 1f, 1.4f),
                M("Mod_WingR", "Правое крыло", 0.18f, 60f, 1f, 1.4f),
            },
            attacks = new[]
            {
                A("Рывок!", AtkShape.Blink, 1.1f, 0.25f, a => { a.radius = 7f; a.angle = 100f; a.length = 13f; a.cooldown = 6f; a.minRange = 8f; a.pose = AtkPose.Lunge; a.weight = 1.3f; }),
                A("Взмах косы!", AtkShape.Cone, 1.0f, 0.24f, a => { a.angle = 140f; a.length = 19f; a.effect = AtkEffect.Knock; a.cooldown = 4.5f; a.maxRange = 22f; a.pose = AtkPose.Sweep; a.needModule = "Mod_BladeL"; }),
                A("Крест!", AtkShape.Line, 1.7f, 0.3f, a => { a.minPhase = 1; a.pattern = AtkPattern.Cross; a.count = 2; a.length = 55f; a.radius = 3.5f; a.cooldown = 8f; a.pose = AtkPose.ArmsUp; }),
                A("Вихрь!", AtkShape.Circles, 1.2f, 0.12f, a => { a.minPhase = 2; a.pattern = AtkPattern.OnBoss; a.count = 3; a.radius = 17f; a.cooldown = 9f; a.effect = AtkEffect.Knock; a.pose = AtkPose.Sweep; a.maxRange = 26f; }),
                A("Жатва!", AtkShape.Line, 1.4f, 0.4f, a => { a.minPhase = 3; a.pattern = AtkPattern.Cross; a.count = 4; a.length = 60f; a.radius = 3f; a.cooldown = 10f; a.pose = AtkPose.ArmsUp; }),
            },
        };

        all[5] = new BossDef
        {
            kind = BossKind.Leviathan, tier = 6, nameRu = "Левиафан", nameEn = "Leviathan", title = "Белый колосс",
            model = "B6_Leviathan", walkSpeed = 2.6f, runSpeed = 3.2f,
            hitRadius = 6.5f, hitHalfLength = 6.5f, centerHeight = 5f, collisionRadius = 8f, arenaRadius = 110f, engageRange = 120f,
            ramDamage = 0.3f, structureDamage = 1500f, escortBase = 14, tint = new Color(0.95f, 0.95f, 1f),
            intro = "Белое логово проснулось: Левиафан поднимается из земли!",
            lore = "Колосс размером с холм, с живым муравейником на спине. Медленный и неудержимый. Ломайте суставы ног, затем добивайте.",
            xp = 12000, bio = 7000,
            modules = new[]
            {
                M("Mod_LegL1", "Левая передняя нога", 0.17f, 55f, 0.9f),
                M("Mod_LegR1", "Правая передняя нога", 0.17f, 55f, 0.9f),
                M("Mod_LegL3", "Левая задняя нога", 0.17f, 55f, 0.9f),
                M("Mod_LegR3", "Правая задняя нога", 0.17f, 55f, 0.9f),
                M("Mod_Head", "Голова", 0.14f, 45f, 0.8f, 1.5f),
                M("Mod_Hill", "Холм на спине", 0.18f, 85f, 1f, 1.4f),
            },
            attacks = new[]
            {
                A("Землетрясение!", AtkShape.Ring, 1.8f, 0.2f, a => { a.speed = 14f; a.length = 80f; a.radius = 5f; a.cooldown = 7f; a.pose = AtkPose.RearUp; }),
                A("Раздавить!", AtkShape.Circles, 1.8f, 0.3f, a => { a.pattern = AtkPattern.Leading; a.radius = 14f; a.effect = AtkEffect.Knock; a.cooldown = 6f; a.maxRange = 50f; a.pose = AtkPose.RearUp; }),
                A("Рой из холма!", AtkShape.Summon, 2f, 0f, a => { a.count = 10; a.summonRole = 1; a.cooldown = 15f; a.pose = AtkPose.ArmsUp; a.needModule = "Mod_Hill"; a.weight = 1.3f; }),
                A("Споровые бомбы!", AtkShape.Circles, 2.4f, 0.16f, a => { a.minPhase = 1; a.pattern = AtkPattern.Around; a.count = 6; a.radius = 7f; a.effect = AtkEffect.Poison; a.effectTime = 3f; a.cooldown = 9f; a.pose = AtkPose.Spit; }),
                A("Размах ногой!", AtkShape.Cone, 1.8f, 0.36f, a => { a.minPhase = 1; a.angle = 180f; a.length = 32f; a.effect = AtkEffect.Knock; a.cooldown = 8f; a.maxRange = 34f; a.pose = AtkPose.Sweep; }),
                A("Сейсмическая волна!", AtkShape.Line, 2.2f, 0.42f, a => { a.minPhase = 2; a.length = 110f; a.radius = 10f; a.cooldown = 11f; a.pose = AtkPose.RearUp; }),
            },
        };
    }
}
