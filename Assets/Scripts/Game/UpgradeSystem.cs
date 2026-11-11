using System.Collections.Generic;
using UnityEngine;

// Turns the local truck's level-ups into "pick 1 of 3" choices: three different cards drawn
// from the whole pool (any category mix), each rolled for a tier and a value. Several level-ups gained
// at once are queued and offered one after another while the game stays paused.
public class UpgradeSystem : MonoBehaviour
{
    public struct Option
    {
        public UpgradeType type;
        public CardCategory category;
        public CardTier tier;
        public float value;
        public bool night;
        public int super;   // 1..3 = a level-25 super card (title/description set by hand), 0 = ordinary card
        public string title;
        public string description;

        public CardPick Pick => new CardPick(type, tier, value, night);
    }

    public GameManager game;
    public GameUI ui;

    int pending;
    bool superPending;
    bool showing;
    readonly List<Option> choices = new List<Option>();
    System.Random rng = new System.Random(5);

    TruckEntity Truck => game.LocalTruck;
    public const int SuperLevel = 25, SuperLevel2 = 55;
    bool super2Pending;

    static Option SuperOption(int k, string title, string text) => new Option { super = k, category = CardCategory.Firepower, tier = CardTier.Legendary, title = title, description = text };

    // Level 55: the same three choices again (they stack); with 'Больше выбора' taken earlier a fourth card joins them.
    List<Option> SuperOffer()
    {
        var list = SuperOfferBase();
        if (Truck.State.super2Offered && Truck.State.MoreCards > 0)
            list.Add(SuperOption(4, "Скидка на автомат", "Прокрутка игрового автомата на базе дешевле на 25% до конца игры."));
        return list;
    }

    static List<Option> SuperOfferBase() => new List<Option>
    {
        SuperOption(1, "Ещё один вдох", "Ещё одно спасение от смерти за забег. Копится с купленным перком, сохраняется при смене грузовика."),
        SuperOption(2, "Больше выбора", "Каждое повышение уровня до конца игры предлагает четвёртую карточку на выбор."),
        SuperOption(3, "Прошивающие пули", "Все пули (не ракеты) пробивают ещё одну цель. Огонь, яд, ток и холод действуют на обеих, взрывные пули взрываются на последней."),
    };

    // Start, not OnEnable: TruckEntity finds its Experience in its own Awake, which may run
    // after this component's OnEnable.
    void Start()
    {
        Truck.Experience.LeveledUp += OnLeveledUp;
        grantedMilestone = MilestoneIndex(Truck.Experience.Level);   // a loaded game does not repeat old milestones
    }
    void OnDestroy()
    {
        if (Truck != null && Truck.Experience != null) Truck.Experience.LeveledUp -= OnLeveledUp;
    }

    public void SetSeed(int seed) => rng = new System.Random(seed ^ 0x0C4D);

    void OnLeveledUp()
    {
        if (DebugOptions.NoLevelUps || GameManager.Instance.IsTruckDead) return;
        pending++;
        if (Truck.Experience.Level >= SuperLevel && !Truck.State.superOffered) { Truck.State.superOffered = true; superPending = true; }
        else if (Truck.Experience.Level >= SuperLevel2 && !Truck.State.super2Offered) { Truck.State.super2Offered = true; superPending = true; }
        if (!showing) ShowNext();
    }

    public static string Title(UpgradeType type) => Cards.Title(type);

    // Truck died: drop queued level-ups and close the panel.
    public void ResetPending()
    {
        pending = 0;
        superPending = false;
        showing = false;
        ui.HideLevelUp();
        GameManager.Instance.SetPause(PauseReason.LevelUp, false);
    }

    public static readonly UpgradeType[] AllKinds = BuildAllKinds();

    static UpgradeType[] BuildAllKinds()
    {
        var list = new List<UpgradeType>();
        for (int c = 0; c < 3; c++)
            foreach (var t in Cards.Of((CardCategory)c))
                if (!Cards.IsDisabled(t)) list.Add(t);
        return list.ToArray();
    }

    // Ordinary cards plus the cards of every skill the truck has bought (SKILLS.md).
    public static List<UpgradeType> Pool(TruckEntity truck)
    {
        var pool = new List<UpgradeType>(AllKinds);
        // Ammo cards need the matching ammo kind bought for some weapon (AMMO_BELT.md).
        var ammo = truck != null ? truck.Ammo : null;
        if (ammo != null && ammo.OwnsAny(AmmoType.Explosive)) pool.Add(UpgradeType.BlastRadius);
        if (ammo != null && (ammo.OwnsAny(AmmoType.Poison) || ammo.OwnsAny(AmmoType.Fire))) pool.Add(UpgradeType.DotDuration);
        if (truck != null && truck.Weapons != null && truck.Weapons.HasMagazineWeapon) pool.Add(UpgradeType.AmmoCapacity);
        if (truck != null && truck.Armor != null && truck.Armor.CommittedTier > 0) pool.Add(UpgradeType.PlateDurability);
        var skills = truck != null ? truck.Skills : null;
        if (skills == null) return pool;
        for (int s = 0; s < SkillInfo.Count; s++)
            if (skills.Owns((SkillType)s)) pool.AddRange(SkillInfo.Cards((SkillType)s));
        return pool;
    }

    // A level-up offer: 'count' different kinds drawn freely from every category (so 3 of one
    // category, 2+1 or 1+1+1 are all possible), each rolled for tier and value. 'forced' fixes the tier (debug).
    // Milestone levels guarantee the tier of every offered card: 15 uncommon, 30 rare, 50 epic, 100 legendary
    // (the highest milestone reached; ordinary rolls can still beat the floor).
    // Only ONE offer per milestone gets the guarantee (the first offer rolled once the level is reached).
    static readonly int[] MilestoneLevels = { 15, 30, 50, 100 };
    static readonly CardTier[] MilestoneTiers = { CardTier.Uncommon, CardTier.Rare, CardTier.Epic, CardTier.Legendary };
    int grantedMilestone = -1;   // index of the highest milestone already used; set from the level in Start

    static int MilestoneIndex(int level)
    {
        int r = -1;
        for (int i = 0; i < MilestoneLevels.Length; i++) if (level >= MilestoneLevels[i]) r = i;
        return r;
    }

    public static CardTier? GuaranteedTier(int level)
    {
        int i = MilestoneIndex(level);
        return i < 0 ? (CardTier?)null : MilestoneTiers[i];
    }

    CardTier? TakeMilestoneFloor()
    {
        int i = MilestoneIndex(Truck.Experience != null ? Truck.Experience.Level : 1);
        if (i <= grantedMilestone) return null;
        grantedMilestone = i;
        return MilestoneTiers[i];
    }

    public List<Option> RollOffer(int count = 3, CardTier? forced = null)
    {
        var pool = Pool(Truck);
        var floor = forced == null ? TakeMilestoneFloor() : null;
        var result = new List<Option>(count);
        for (int i = 0; i < count && pool.Count > 0; i++)
        {
            int k = rng.Next(0, pool.Count);
            var pick = Cards.Roll(rng, pool[k], forced, Truck.Stats != null ? Truck.Stats.Luck : 0f);
            if (floor.HasValue && pick.Tier < floor.Value) pick = Cards.Roll(rng, pool[k], floor.Value, 0f);
            result.Add(Describe(pick, Truck.Stats));
            pool.RemoveAt(k);
        }
        return result;
    }

    public static Option Describe(CardPick pick, TruckStats stats)
    {
        var o = new Option
        {
            type = pick.Type,
            category = Cards.CategoryOf(pick.Type),
            tier = pick.Tier,
            value = pick.value,
            night = pick.night,
            title = Cards.Title(pick.Type),
        };
        // The first auto-repair card switches the repair on; its roll only counts from the second one.
        if (pick.Type == UpgradeType.Regen && stats != null)
            o.description = !stats.HasRegen
                ? "Включает ремонт на ходу:\n" + Cards.RegenRate(TruckStats.RegenBasePerSecond)
                : Cards.Describe(pick.Type, pick.value) + "\n" + Cards.RegenRate(stats.RegenPerSecond) + " → " + Cards.RegenRate(stats.RegenPerSecondWith(pick.value));
        else
            o.description = Cards.Describe(pick.Type, pick.value);
        return o;
    }

    // Auto-pick: the best offered card of a ticked category (highest tier, then a night card, then the roll); -1 = none.
    public static int AutoPickIndex(IReadOnlyList<Option> offer, int mask)
    {
        int best = -1;
        for (int i = 0; i < offer.Count; i++)
        {
            var o = offer[i];
            if ((mask & (1 << (int)o.category)) == 0) continue;
            if (best < 0) { best = i; continue; }
            var b = offer[best];
            if (o.tier != b.tier ? o.tier > b.tier : o.night != b.night ? o.night : o.value > b.value) best = i;
        }
        return best;
    }

    void ShowNext()
    {
        // Offers with a card of an auto-picked category are taken on the spot, without pausing.
        if (superPending && pending > 0)
        {
            choices.Clear();
            choices.AddRange(SuperOffer());
            showing = true;
            GameManager.Instance.SetPause(PauseReason.LevelUp, true);
            ui.ShowLevelUp(choices, Choose, pending);
            return;
        }
        while (pending > 0)
        {
            choices.Clear();
            choices.AddRange(RollOffer(3 + Truck.State.MoreCards));   // super card 2: a fourth card at every level-up
            int auto = AutoPickIndex(choices, GameSettings.CardAutoPickMask);
            if (auto < 0) break;
            var o = choices[auto];
            Truck.Stats.ApplyPick(o.Pick);
            pending--;
            ui.ShowToast($"Автовыбор: {o.title} ({Cards.TierName(o.tier)})");
        }
        if (pending <= 0)
        {
            showing = false;
            ui.HideLevelUp();
            GameManager.Instance.SetPause(PauseReason.LevelUp, false);
            return;
        }
        showing = true;
        GameManager.Instance.SetPause(PauseReason.LevelUp, true);
        ui.ShowLevelUp(choices, Choose, pending);
    }

    void Choose(int index)
    {
        if (!showing || GameManager.Instance.IsTruckDead || index < 0 || index >= choices.Count) return;
        var picked = choices[index];
        if (picked.super > 0)
        {
            // Level 25 sets superCard (old saves keep working); the level-55 repeat adds on top.
            bool second = Truck.State.super2Offered;
            if (picked.super == 4) Truck.State.slotDiscount = true;
            else if (!second) Truck.State.superCard = picked.super;
            else if (picked.super == 2) Truck.State.superMore++;
            else if (picked.super == 3) Truck.State.superPierce++;
            if (picked.super == 1) Truck.State.superBreath++;
            superPending = false;
            ShowNext();
            return;
        }
        Truck.Stats.ApplyPick(picked.Pick);
        pending--;
        if (pending > 0)
        {
            ShowNext();
            return;
        }
        showing = false;
        ui.HideLevelUp();
        GameManager.Instance.SetPause(PauseReason.LevelUp, false);
    }
}
