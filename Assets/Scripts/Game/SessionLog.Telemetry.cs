using System;
using System.Collections.Generic;
using UnityEngine;

public static partial class SessionLog
{
    // Value-type scope survives nested explosions/status calls without per-hit allocations.
    public static string SourceKind { get; private set; }
    public static string SourceId { get; private set; }
    public readonly struct SourceScope : IDisposable
    {
        readonly string kind, id;
        public SourceScope(string nextKind, string nextId)
        {
            kind = SourceKind; id = SourceId;
            SourceKind = nextKind; SourceId = nextId;
        }
        public void Dispose() { SourceKind = kind; SourceId = id; }
    }
    public static SourceScope Source(string kind, string id) => new SourceScope(kind, id);
    struct CombatKey : IEquatable<CombatKey>
    {
        public string kind, id;
        public int owner, role, tier;
        public bool Equals(CombatKey b) => kind == b.kind && id == b.id && owner == b.owner && role == b.role && tier == b.tier;
        public override bool Equals(object b) => b is CombatKey key && Equals(key);
        public override int GetHashCode() => HashCode.Combine(kind, id, owner, role, tier);
    }
    sealed class CombatTotal { public float hp, shell, overkill; public int hits, kills; }
    static readonly Dictionary<CombatKey, CombatTotal> combat = new Dictionary<CombatKey, CombatTotal>();
    static float combatFrom;
    public static void AntDamage(AntManager.Ant ant, float amount, float shell, int owner, bool ram)
    {
        var game = GameManager.Instance;
        if ((amount <= 0f && shell <= 0f) || !Enabled || ant.dummy || game == null || !game.IsStarted || !Open()) return;
        lastTime = game.GameTime;
        if (lastTime - combatFrom >= SnapInterval || combat.Count >= 256) FlushCombat();
        var key = new CombatKey { kind = SourceKind ?? (ram ? "ram" : "other"), id = SourceId ?? "unknown",
            owner = owner, role = (int)ant.Role, tier = ant.tier };
        if (!combat.TryGetValue(key, out var total)) combat.Add(key, total = new CombatTotal());
        float hp = Mathf.Min(Mathf.Max(0f, ant.health), Mathf.Max(0f, amount));
        total.hp += hp; total.shell += shell; total.overkill += Mathf.Max(0f, amount - hp);
        total.hits++;
        if (hp > 0f && amount >= ant.health) total.kills++;
    }
    static float rawXp, grantedXp;
    public static void XpGain(int owner, int raw, int granted)
    {
        var game = GameManager.Instance;
        if (!Enabled || game == null || !game.IsStarted || game.LocalTruck == null || game.LocalTruck.Id != owner || !Open()) return;
        lastTime = game.GameTime; rawXp += raw; grantedXp += granted;
    }
    static void FlushCombat()
    {
        if (rawXp != 0f || grantedXp != 0f) Write("xp_gain", "from", combatFrom, "raw", rawXp, "granted", grantedXp);
        rawXp = grantedXp = 0f;
        foreach (var pair in combat)
        {
            var k = pair.Key; var v = pair.Value;
            Write("combat", "from", combatFrom, "dt", Mathf.Max(0f, lastTime - combatFrom),
                "kind", k.kind, "source", k.id, "owner", k.owner,
                "role", ((AntRoleType)k.role).ToString(), "tier", k.tier,
                "hp", v.hp, "shell", v.shell, "overkill", v.overkill, "hits", v.hits, "kills", v.kills);
        }
        combat.Clear(); combatFrom = lastTime;
    }

    [Serializable] sealed class CardSummary
    {
        public string type;
        public int tier, count, night;
        public float value;
    }
    [Serializable] sealed class BuildData
    {
        public int truck, skills, repairLevel, engine, mountSet, trailers, superCard, superMore, superPierce, superBreath;
        public bool slotDiscount, convoyEscaping;
        public int supa55;
        public string model;
        public string[] parts, weapons, trailerWeapons, ammoKeys, opticsKeys, stockIds;
        public int[] ammoBelt, ammoOwned, opticsLevels, engineStages, trailerArmor, stockCounts;
        public CardSummary[] cards;
    }
    static string lastBuild, lastConditions;
    static BuildData Build(TruckState state)
    {
        var cards = new Dictionary<(int, int), CardSummary>();
        if (state.cards != null) foreach (var c in state.cards)
        {
            var key = (c.type, c.tier);
            if (!cards.TryGetValue(key, out var sum)) cards.Add(key, sum = new CardSummary { type = c.Type.ToString(), tier = c.tier });
            sum.count++; sum.value += c.value; if (c.night) sum.night++;
        }
        var list = new List<CardSummary>(cards.Values);
        list.Sort((a, b) => { int cmp = string.CompareOrdinal(a.type, b.type); return cmp != 0 ? cmp : a.tier.CompareTo(b.tier); });
        return new BuildData { truck = state.truckId, model = state.modelId, parts = state.parts, weapons = state.weapons,
            trailerWeapons = state.trailerWeapons, mountSet = state.mountSet, trailers = state.trailers,
            skills = state.skillsOwned, repairLevel = state.repairLevel, engine = state.engineIndex, engineStages = state.engineStages,
            ammoBelt = state.ammoBelt, ammoKeys = state.ammoOwnKeys, ammoOwned = state.ammoOwnPacked,
            opticsKeys = state.opticsKeys, opticsLevels = state.opticsLevels, trailerArmor = state.trailerArmor,
            stockIds = state.weaponStockIds, stockCounts = state.weaponStockCounts, cards = list.ToArray(),
            superCard = state.superCard, superMore = state.superMore, superPierce = state.superPierce,
            superBreath = state.superBreath, slotDiscount = state.slotDiscount, supa55 = state.supa55, convoyEscaping = state.convoyEscaping };
    }
    // Called on the existing five-second snapshot cadence, including while the truck is dead.
    public static void Tick(TruckEntity truck)
    {
        var game = GameManager.Instance;
        if (!Enabled || game == null || !game.IsStarted || !Open()) return;
        lastTime = game.GameTime;
        FlushHurt(); FlushCombat();
        string conditions = Difficulty.Current + ":" + Evolution.forcedTier + ":" + Balance.Anger + ":" + Balance.Prices
            + ":" + BaseController.FreeUpgrade + ":" + DebugOptions.NoLevelUps + ":" + DebugOptions.Invulnerable
            + ":" + DebugOptions.InfiniteFuel + ":" + DebugOptions.AntsIgnorePlayer + ":" + DebugOptions.BaseInvincible
            + ":" + DebugOptions.AntsIgnoreBase + ":" + DebugOptions.TowersHoldFire + ":" + DebugOptions.TurretIgnoresAnts
            + ":" + (game.anthills != null && game.anthills.Extermination) + ":" + StartQuest.Active + ":" + StartQuest.KillOpen + ":" + StartQuest.AllDone;
        if (conditions != lastConditions)
        {
            lastConditions = conditions;
            Event("conditions", "difficulty", Difficulty.Current.ToString(), "forcedTier", Evolution.forcedTier,
                "anger", Balance.Anger, "prices", Balance.Prices, "freeUpgrade", BaseController.FreeUpgrade,
                "noLevelUps", DebugOptions.NoLevelUps, "invulnerable", DebugOptions.Invulnerable, "test", testMode, "infiniteFuel", DebugOptions.InfiniteFuel,
                "antsIgnorePlayer", DebugOptions.AntsIgnorePlayer, "baseInvincible", DebugOptions.BaseInvincible,
                "antsIgnoreBase", DebugOptions.AntsIgnoreBase, "towersHoldFire", DebugOptions.TowersHoldFire, "turretIgnoresAnts", DebugOptions.TurretIgnoresAnts,
                "extermination", game.anthills != null && game.anthills.Extermination, "questActive", StartQuest.Active,
                "killQuestOpen", StartQuest.KillOpen, "questAllDone", StartQuest.AllDone);
        }
        if (truck == null || truck.State == null || truck.Stats == null) return;
        var data = Build(truck.State);
        string build = JsonUtility.ToJson(data);
        if (build != lastBuild)
        {
            lastBuild = build;
            Event("build", "data", new Json(data));
        }
        Event("progress", "maxHp", truck.Stats.MaxHealth, "level", truck.State.level, "xp", truck.State.xp,
            "nextXp", truck.Experience != null ? truck.Experience.XpToNext : 0,
            "xpGain", truck.Stats.XpGainMultiplier, "luck", truck.Stats.Luck,
            "damage", truck.Stats.DamageMultiplier, "thunderDamage", truck.Stats.SkillDamageFactor(UpgradeType.ThunderDamage),
            "fireDamage", truck.Stats.SkillDamageFactor(UpgradeType.FireDamage), "caltropsDamage", truck.Stats.SkillDamageFactor(UpgradeType.CaltropsDamage),
            "regen", truck.Stats.RegenPerSecond, "damageTaken", truck.Stats.DamageTakenMultiplier,
            "evolution", Evolution.Tier, "evolutionName", Evolution.Name(Evolution.Tier), "rawKills", Evolution.Kills,
            "effectiveKills", Evolution.EffectiveKills, "hillKills", Evolution.HillKills, "evolutionHeld", Evolution.Held);
    }
    [Serializable] sealed class OfferCard
    {
        public string type, tier;
        public float value;
        public int super;
        public bool night;
    }
    [Serializable] sealed class OfferData { public OfferCard[] cards; }
    static int offerSequence;
    public static int CardOffer(IReadOnlyList<UpgradeSystem.Option> options, TruckEntity truck)
    {
        if (!Enabled) return 0;
        int id = ++offerSequence;
        var cards = new OfferCard[options.Count];
        for (int i = 0; i < cards.Length; i++)
        {
            var o = options[i];
            cards[i] = new OfferCard { type = o.type.ToString(), tier = o.tier.ToString(), value = o.value, night = o.night, super = o.super };
        }
        Event("card_offer", "offer", id, "level", truck.State.level, "luck", truck.Stats.Luck,
            "xpGain", truck.Stats.XpGainMultiplier, "data", new Json(new OfferData { cards = cards }));
        return id;
    }
    public static void CardChoice(int offer, int index, bool auto) => Event("card_choice", "offer", offer, "index", index, "auto", auto);
    public static void CardGain(int truck, CardPick pick) => Event("card_gain", "truck", truck,
        "type", pick.Type.ToString(), "tier", pick.Tier.ToString(), "value", pick.value, "night", pick.night);
    public static void SkillCast(SkillType skill, int truck, float cooldown) => Event("skill_cast", "skill", skill.ToString(), "truck", truck, "cooldown", cooldown);
    static void ResetTelemetry()
    {
        combat.Clear(); rawXp = grantedXp = 0f; combatFrom = 0f; lastBuild = lastConditions = null; offerSequence = 0;
        SourceKind = SourceId = null;
    }
}
