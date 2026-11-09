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
    public const int SuperLevel = 25;

    static Option SuperOption(int k, string title, string text) => new Option { super = k, category = CardCategory.Firepower, tier = CardTier.Legendary, title = title, description = text };

    static List<Option> SuperOffer() => new List<Option>
    {
        SuperOption(1, "Ещё один вдох", "Ещё одно спасение от смерти за забег. Копится с купленным перком, сохраняется при смене грузовика."),
        SuperOption(2, "Больше выбора", "Каждое повышение уровня до конца игры предлагает четвёртую карточку на выбор."),
        SuperOption(3, "Прошивающие пули", "Все пули (не ракеты) пробивают ещё одну цель. Огонь, яд, ток и холод действуют на обеих, взрывные пули взрываются на последней."),
    };

    // Start, not OnEnable: TruckEntity finds its Experience in its own Awake, which may run
    // after this component's OnEnable.
    void Start() => Truck.Experience.LeveledUp += OnLeveledUp;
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
        var skills = truck != null ? truck.Skills : null;
        if (skills == null) return pool;
        for (int s = 0; s < SkillInfo.Count; s++)
            if (skills.Owns((SkillType)s)) pool.AddRange(SkillInfo.Cards((SkillType)s));
        if (skills.Owns(SkillType.FrostNova) || skills.Owns(SkillType.Thunder) || skills.Owns(SkillType.FireNova)) pool.Add(UpgradeType.SkillRadius);
        return pool;
    }

    // A level-up offer: 'count' different kinds drawn freely from every category (so 3 of one
    // category, 2+1 or 1+1+1 are all possible), each rolled for tier and value. 'forced' fixes the tier (debug).
    public List<Option> RollOffer(int count = 3, CardTier? forced = null)
    {
        var pool = Pool(Truck);
        var result = new List<Option>(count);
        for (int i = 0; i < count && pool.Count > 0; i++)
        {
            int k = rng.Next(0, pool.Count);
            result.Add(Describe(Cards.Roll(rng, pool[k], forced, Truck.Stats != null ? Truck.Stats.Luck : 0f), Truck.Stats));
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
            choices.AddRange(RollOffer(Truck.State.superCard == 2 ? 4 : 3));   // super card 2: a fourth card at every level-up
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
            Truck.State.superCard = picked.super;
            if (picked.super == 1) Truck.State.superBreath = 1;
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
