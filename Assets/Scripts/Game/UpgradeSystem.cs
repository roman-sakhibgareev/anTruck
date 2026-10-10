using System.Collections.Generic;
using UnityEngine;

// Turns the local truck's level-ups into "pick 1 of 3" choices: one card from each category
// (firepower / mobility / defence), each rolled for a tier and a value. Several level-ups gained
// at once are queued and offered one after another while the game stays paused.
public class UpgradeSystem : MonoBehaviour
{
    public struct Option
    {
        public UpgradeType type;
        public CardCategory category;
        public CardTier tier;
        public float value;
        public string title;
        public string description;

        public CardPick Pick => new CardPick(type, tier, value);
    }

    public GameManager game;
    public GameUI ui;

    int pending;
    bool showing;
    readonly List<Option> choices = new List<Option>();
    System.Random rng = new System.Random(5);

    TruckEntity Truck => game.LocalTruck;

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
        if (!showing) ShowNext();
    }

    public static string Title(UpgradeType type) => Cards.Title(type);

    // Truck died: drop queued level-ups and close the panel.
    public void ResetPending()
    {
        pending = 0;
        showing = false;
        ui.HideLevelUp();
        GameManager.Instance.SetPause(PauseReason.LevelUp, false);
    }

    // One random card of the category, rolled for tier and value. 'forced' fixes the tier (debug).
    public Option Roll(CardCategory category, CardTier? forced = null)
    {
        var pool = Cards.Of(category);
        var type = pool[rng.Next(0, pool.Length)];
        return Describe(Cards.Roll(rng, type, forced), Truck.Stats);
    }

    public static Option Describe(CardPick pick, TruckStats stats)
    {
        var o = new Option
        {
            type = pick.Type,
            category = Cards.CategoryOf(pick.Type),
            tier = pick.Tier,
            value = pick.value,
            title = Cards.Title(pick.Type),
        };
        // The first auto-repair card switches the repair on; its roll only counts from the second one.
        o.description = pick.Type == UpgradeType.Regen && stats != null && !stats.HasRegen
            ? "Включает ремонт на ходу:\n0,5 HP за 30 с"
            : Cards.Describe(pick.Type, pick.value);
        // Bolted-on pieces weigh the truck down: say how much this level adds.
        if (stats != null)
        {
            int level = stats.GetLevel(pick.Type);
            float kg = TruckUpgradeVisuals.MassAtLevel(pick.Type, level + 1) - TruckUpgradeVisuals.MassAtLevel(pick.Type, level);
            if (kg >= 1f) o.description += $"\n+{kg:0} кг";
        }
        return o;
    }

    void ShowNext()
    {
        showing = true;
        GameManager.Instance.SetPause(PauseReason.LevelUp, true);

        choices.Clear();
        for (int c = 0; c < 3; c++) choices.Add(Roll((CardCategory)c));
        ui.ShowLevelUp(choices, Choose);
    }

    void Choose(int index)
    {
        if (!showing || GameManager.Instance.IsTruckDead || index < 0 || index >= choices.Count) return;
        Truck.Stats.ApplyPick(choices[index].Pick);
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
