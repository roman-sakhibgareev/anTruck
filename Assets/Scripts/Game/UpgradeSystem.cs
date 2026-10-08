using System.Collections.Generic;
using UnityEngine;

// Turns the local truck's level-ups into "pick 1 of 3" choices. Several level-ups gained at
// once are queued and offered one after another while the game stays paused.
public class UpgradeSystem : MonoBehaviour
{
    public struct Option
    {
        public UpgradeType type;
        public string title;
        public string description;
    }

    static readonly Option[] Catalog =
    {
        new Option { type = UpgradeType.Range, title = "Дальнобойность", description = "к радиусу стрельбы" },
        new Option { type = UpgradeType.Damage, title = "Калибр", description = "к урону" },
        new Option { type = UpgradeType.FireRate, title = "Скорострельность", description = "к скорострельности" },
        new Option { type = UpgradeType.Health, title = "Броня", description = "к здоровью грузовика" },
        new Option { type = UpgradeType.Speed, title = "Мотор", description = "к скорости грузовика" },
        new Option { type = UpgradeType.TurnSpeed, title = "Поворотный механизм", description = "к скорости поворота пушки" },
        new Option { type = UpgradeType.Accuracy, title = "Точность", description = "разброс" },
        new Option { type = UpgradeType.BioRadius, title = "Биомагнит", description = "к радиусу подбора биомассы" },
        new Option { type = UpgradeType.XpRadius, title = "Магнит опыта", description = "к радиусу подбора опыта" },
    };

    // "+3% к урону" / "−4% разброс", from the same table the stats use.
    static string Describe(Option o)
    {
        int pct = Mathf.RoundToInt(TruckStats.CardPercent(o.type) * 100f);
        return o.type == UpgradeType.Accuracy ? $"−{pct}% {o.description}" : $"+{pct}% {o.description}";
    }

    public GameManager game;
    public GameUI ui;
    public int choicesCount = 3;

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

    public static string Title(UpgradeType type)
    {
        foreach (var o in Catalog)
            if (o.type == type) return o.title;
        return type.ToString();
    }

    // Truck died: drop queued level-ups and close the panel.
    public void ResetPending()
    {
        pending = 0;
        showing = false;
        ui.HideLevelUp();
        GameManager.Instance.SetPause(PauseReason.LevelUp, false);
    }

    void ShowNext()
    {
        showing = true;
        GameManager.Instance.SetPause(PauseReason.LevelUp, true);

        var pool = new List<Option>(Catalog);
        choices.Clear();
        for (int i = 0; i < choicesCount && pool.Count > 0; i++)
        {
            int index = rng.Next(0, pool.Count);
            var option = pool[index];
            option.description = Describe(option);
            // Bolted-on pieces weigh the truck down: say how much this level adds.
            int level = Truck.Stats.GetLevel(option.type);
            float kg = TruckUpgradeVisuals.MassAtLevel(option.type, level + 1) - TruckUpgradeVisuals.MassAtLevel(option.type, level);
            if (kg >= 1f) option.description += $"\n+{kg:0} кг";
            choices.Add(option);
            pool.RemoveAt(index);
        }
        ui.ShowLevelUp(choices, Choose);
    }

    void Choose(UpgradeType type)
    {
        if (!showing || GameManager.Instance.IsTruckDead) return;
        Truck.Stats.ApplyUpgrade(type);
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
