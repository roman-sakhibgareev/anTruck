using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

// Garage window, two tabs. "Грузовик": one row per slot with every part for it — price, stat
// changes (current → after install) and a buy button. "База": repair and restore walls,
// gate, towers and HQ (price per health point, total shown; not while ants are inside) and
// the tower upgrade (level, price, stats now → next). Opens with E on the garage pad; the
// game keeps running while it is open (the truck just stands still).
public class GarageUI : MonoBehaviour
{
    public GameManager game;
    public BaseController baseController;
    public PartCatalog catalog;

    // The local player's truck; purchases go through WorldActions.
    TruckEntity Truck => game.LocalTruck;
    TruckLoadout loadout => Truck.Loadout;
    TruckStats stats => Truck.Stats;

    class Card
    {
        public TruckPart part;
        public TruckPart twin;              // weapon cards: the twin upgrade of 'part'
        public Button twinButton;
        public Text twinLabel;
        public Button button;
        public Text buttonLabel;
        public Text body;
        public Image background;
    }

    static readonly Color InstalledColor = new Color(0.2f, 0.35f, 0.25f, 1f);

    GameObject window;
    Text header;
    GameObject truckTab, baseTab, chassisTab;
    Image truckTabButton, baseTabButton, chassisTabButton;

    class ChassisRow
    {
        public TruckSpec spec;
        public Text info;
        public Button select;
        public Text selectLabel;
    }
    readonly List<ChassisRow> chassisRows = new List<ChassisRow>();

    class BaseRow
    {
        public StructureKind kind;
        public Text status;
        public Button repair, rebuild;
        public Text repairLabel, rebuildLabel;
    }
    readonly List<BaseRow> baseRows = new List<BaseRow>();
    Text baseWarning, towerText, upgradeLabel;
    Button upgradeButton;
    readonly List<Card> cards = new List<Card>();
    readonly Dictionary<PartSlot, Text> slotTitles = new Dictionary<PartSlot, Text>();
    readonly StringBuilder sb = new StringBuilder();

    GarageMountView mountView;
    public bool IsOpen => (window != null && window.activeSelf) || (mountView != null && mountView.IsOpen);

    void OpenMountView()
    {
        if (mountView == null)
        {
            mountView = gameObject.AddComponent<GarageMountView>();
            mountView.game = game;
            mountView.catalog = catalog;
            mountView.BackRequested = CloseMountView;
        }
        mountView.cameraFollow = Camera.main != null ? Camera.main.GetComponent<CameraFollow>() : null;
        window.SetActive(false);
        mountView.Open();
    }

    void CloseMountView()
    {
        if (mountView != null) mountView.Close();
        window.SetActive(true);
        Refresh();
    }

    void Awake()
    {
        Build();
        window.SetActive(false);
        ShowTab(0);
    }

    // Opening / closing with E arrives as the truck's Interact action (GameManager).
    void Update()
    {
        if (IsOpen)
        {
            if (!Truck.InGarage) Close();
            else if (window.activeSelf) Refresh();
        }
    }

    public void Open()
    {
        window.SetActive(true);
        game.SetDrivingEnabled(false);
        Refresh();
    }

    public void Close()
    {
        if (!IsOpen) return;
        if (mountView != null) mountView.Close();
        window.SetActive(false);
        game.SetDrivingEnabled(true);
    }

    void Buy(TruckPart part)
    {
        if (game.LocalPlayer != null && WorldActions.TryPurchasePart(game.LocalPlayer.id, part.id, 0)) Refresh();
    }

    void BuyTwin(TruckPart single)
    {
        var twin = catalog.parts.FirstOrDefault(p => p != null && p.upgradeOf == single);
        if (twin != null) Buy(twin);
    }

    // 0 = truck parts, 1 = base, 2 = chassis (unlocked truck models).
    void ShowTab(int tab)
    {
        truckTab.SetActive(tab == 0);
        baseTab.SetActive(tab == 1);
        chassisTab.SetActive(tab == 2);
        truckTabButton.color = tab == 0 ? InstalledColor : UIFactory.PanelColor;
        baseTabButton.color = tab == 1 ? InstalledColor : UIFactory.PanelColor;
        chassisTabButton.color = tab == 2 ? InstalledColor : UIFactory.PanelColor;
        if (IsOpen) Refresh();
    }

    void SelectChassis(string id)
    {
        if (game.LocalPlayer != null && WorldActions.TrySelectChassis(game.LocalPlayer.id, id)) Refresh();
    }

    static string BonusText(TruckSpec s)
    {
        var sbl = new StringBuilder();
        void Add(string name, float v)
        {
            if (v == 0f) return;
            if (sbl.Length > 0) sbl.Append("   ");
            sbl.Append(name).Append(' ').Append(v > 0f ? "+" : "").Append(Mathf.RoundToInt(v * 100f)).Append('%');
        }
        Add("Прочность", s.healthBonus);
        Add("Скорость", s.speedBonus);
        Add("Кузов", s.capacityBonus);
        Add("Сцепление", s.gripBonus);
        return sbl.Length > 0 ? sbl.ToString() : "базовые характеристики";
    }

    void RefreshChassis()
    {
        string current = Truck.Chassis != null ? Truck.Chassis.Current : TruckSpecs.StartingTruck;
        foreach (var row in chassisRows)
        {
            bool unlocked = baseController.IsTruckUnlocked(row.spec.id);
            bool installed = row.spec.id == current;
            row.info.text = unlocked
                ? $"<b>{row.spec.name}</b>\n<size=18>{BonusText(row.spec)}</size>"
                : $"<color=#808080><b>{row.spec.name}</b>\n<size=18>не найден — ищи под укрытиями на карте и притащи на базу буксиром</size></color>";
            row.select.interactable = unlocked && !installed;
            row.selectLabel.text = installed ? "Установлено" : unlocked ? "Выбрать" : "Закрыто";
            row.select.GetComponent<Image>().color = installed ? InstalledColor : new Color(0.28f, 0.32f, 0.4f, 1f);
        }
    }

    void BuildChassisTab(Transform tab)
    {
        var note = UIFactory.Text("Note", tab, 22, TextAnchor.MiddleLeft);
        note.text = "Другой грузовик меняет кузов и характеристики. Оружие переносится на новую платформу, платформы нужно покупать заново.";
        UIFactory.Place(note.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(30f, -126f), new Vector2(-30f, -84f));
        float y = -130f;
        foreach (var spec in TruckSpecs.All)
        {
            var bg = UIFactory.Image("Chassis_" + spec.id, tab, UIFactory.PanelColor);
            UIFactory.Place(bg.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(30f, y - 74f), new Vector2(1470f, y));
            var row = new ChassisRow { spec = spec };
            row.info = UIFactory.Text("Info", bg.transform, 24, TextAnchor.MiddleLeft);
            UIFactory.Place(row.info.rectTransform, Vector2.zero, new Vector2(1f, 1f), new Vector2(16f, 0f), new Vector2(-340f, 0f));
            string id = spec.id;
            row.select = UIFactory.Button("Select", bg.transform, () => SelectChassis(id), out row.selectLabel, 22);
            UIFactory.Place((RectTransform)row.select.transform, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-320f, 12f), new Vector2(-20f, -12f));
            chassisRows.Add(row);
            y -= 80f;
        }
    }

    static string KindName(StructureKind kind)
    {
        switch (kind)
        {
            case StructureKind.Wall: return "Стены";
            case StructureKind.Gate: return "Ворота";
            case StructureKind.Tower: return "Башни";
            default: return "Штаб";
        }
    }

    void RefreshBase()
    {
        var defense = baseController.defense;
        if (defense == null) return;
        bool invaded = defense.Invaded;
        int storage = baseController.Storage;
        baseWarning.text = invaded ? "<color=#ff6050><b>Муравьи на базе — ремонт недоступен</b></color>" : "Ремонт — за биомассу со склада";
        foreach (var row in baseRows)
        {
            int hp = defense.TotalHealth(row.kind, out float max);
            int repairCost = defense.RepairCost(row.kind, out float missing, out int damaged);
            int rebuildCost = defense.RebuildCost(row.kind, out int destroyed);
            row.status.text = $"<b>{KindName(row.kind)}</b>\n<size=18>прочность {hp} / {Mathf.RoundToInt(max)}" +
                              (destroyed > 0 ? $", <color=#ff8070>разрушено: {destroyed}</color>" : "") + "</size>";
            row.repair.interactable = !invaded && damaged > 0 && storage >= repairCost;
            row.repairLabel.text = damaged > 0 ? $"Починить {Mathf.RoundToInt(missing)} HP — {repairCost} био" : "Целы";
            row.rebuild.interactable = !invaded && destroyed > 0 && storage >= rebuildCost;
            row.rebuildLabel.text = destroyed > 0 ? $"Восстановить ({destroyed}) — {rebuildCost} био" : "Нечего восстанавливать";
        }

        var towers = defense.Towers;
        if (towers == null) return;
        int lvl = towers.Level;
        sb.Clear();
        sb.Append($"<b>Башни: уровень {lvl} / {towers.MaxLevel}</b>  (общий для всех четырёх)\n");
        StatType[] stats = { StatType.Damage, StatType.FireRate, StatType.Range, StatType.TurnSpeed, StatType.Spread };
        bool maxed = lvl >= towers.MaxLevel;
        foreach (var stat in stats)
        {
            float now = towers.StatAt(lvl, stat);
            sb.Append("<size=19>").Append(StatInfo.Name(stat)).Append(": ").Append(StatInfo.Format(stat, now));
            if (!maxed)
            {
                float next = towers.StatAt(lvl + 1, stat);
                string color = (next > now) != StatInfo.LowerIsBetter(stat) ? "#90ff90" : "#ff9090";
                sb.Append(" → <color=").Append(color).Append('>').Append(StatInfo.Format(stat, next)).Append("</color>");
            }
            sb.Append("</size>\n");
        }
        towerText.text = sb.ToString();
        int price = maxed ? 0 : towers.settings.towerLevels[lvl].price;
        upgradeButton.interactable = !maxed && storage >= price;
        upgradeLabel.text = maxed ? "Максимальный уровень" : $"Улучшить до {lvl + 1} — {price} био";
    }

    void RepairBase(StructureKind kind, bool rebuild)
    {
        if (game.LocalPlayer != null && WorldActions.TryRepairBase(game.LocalPlayer.id, kind, rebuild)) Refresh();
    }

    void UpgradeTowers()
    {
        if (game.LocalPlayer != null && WorldActions.TryUpgradeTowers(game.LocalPlayer.id)) Refresh();
    }

    void Refresh()
    {
        header.text = $"<b>ГАРАЖ</b>     Склад: <b>{baseController.Storage}</b> био";
        if (baseTab.activeSelf)
        {
            RefreshBase();
            return;
        }
        if (chassisTab.activeSelf)
        {
            RefreshChassis();
            return;
        }
        foreach (var pair in slotTitles)
        {
            var current = loadout.Get(pair.Key);
            pair.Value.text = $"<b>{TruckPart.SlotName(pair.Key)}</b>\n<size=18>сейчас: {(current != null ? current.displayName : "—")}</size>";
        }
        foreach (var card in cards)
        {
            var current = loadout.Get(card.part.slot);
            bool single = current == card.part;
            bool twinInstalled = card.twin != null && current == card.twin;
            if (card.twin != null)
            {
                card.twinButton.interactable = single && baseController.Storage >= card.twin.price;
                card.twinLabel.text = twinInstalled ? "Сдвоенное установлено" : single ? $"Сдвоенное — {card.twin.price} био" : "Сдвоенное (нужно одиночное)";
            }
            card.body.text = Describe(twinInstalled ? card.twin : card.part, single || twinInstalled);
            card.background.color = single || twinInstalled ? InstalledColor : UIFactory.PanelColor;
            card.button.interactable = !single && baseController.Storage >= card.part.price;
            card.buttonLabel.text = single ? "Установлено" : card.part.price > 0 ? $"Купить — {card.part.price} био" : "Установить";
        }
    }

    static readonly StatType[] WeaponStats = { StatType.Damage, StatType.FireRate, StatType.Range, StatType.Spread, StatType.TurnSpeed };

    string Describe(TruckPart part, bool installed)
    {
        sb.Clear();
        sb.Append("<b>").Append(part.displayName).Append("</b>\n");
        if (part.weapon != null) return DescribeWeapon(part.weapon, installed);
        string key = TruckLoadout.SourceKey(part.slot);
        bool any = false;
        for (int i = 0; i < StatInfo.Count; i++)
        {
            var stat = (StatType)i;
            float now = stats.Get(stat);
            float after = stats.Preview(stat, key, part.modifiers);
            if (Mathf.Abs(after - now) < 0.001f) continue;
            any = true;
            string color = (after > now) != StatInfo.LowerIsBetter(stat) ? "#90ff90" : "#ff9090";
            sb.Append("<size=17>").Append(StatInfo.Name(stat)).Append(": ")
              .Append(StatInfo.Format(stat, now)).Append(" → <color=").Append(color).Append('>')
              .Append(StatInfo.Format(stat, after)).Append("</color></size>\n");
        }
        if (!any) sb.Append(installed ? "<size=17>установлено</size>" : "<size=17>без изменений</size>");
        return sb.ToString();
    }

    // Weapon card: its stats with this truck's cards, compared with the installed weapon.
    string DescribeWeapon(WeaponDefinition weapon, bool installed)
    {
        var current = stats.PrimaryWeapon;
        foreach (var stat in WeaponStats)
        {
            float value = stats.GetWeapon(weapon, stat);
            string text = StatInfo.Format(stat, value);
            if (stat == StatType.Damage && weapon.pellets > 1) text += $" ×{weapon.pellets}";
            string color = "#ffffff";
            if (!installed && current != null)
            {
                float now = stats.GetWeapon(current, stat);
                if (stat == StatType.Damage) { value *= weapon.pellets; now *= current.pellets; }
                if (Mathf.Abs(value - now) > 0.001f) color = (value > now) != StatInfo.LowerIsBetter(stat) ? "#90ff90" : "#ff9090";
            }
            sb.Append("<size=17>").Append(StatInfo.Name(stat)).Append(": <color=").Append(color).Append('>').Append(text).Append("</color></size>\n");
        }
        if (weapon.splashRadius > 0f) sb.Append($"<size=17>Разрыв: {weapon.splashRadius:0.#} м</size>\n");
        if (weapon.falloffMinFactor < 1f) sb.Append($"<size=17>Урон {weapon.falloffMinFactor * 100f:0}% на {weapon.falloffEnd:0} м</size>\n");
        return sb.ToString();
    }

    void Build()
    {
        var root = UIFactory.Canvas("GarageCanvas", transform, 5);
        var panel = UIFactory.Image("Garage", root, new Color(0.06f, 0.07f, 0.09f, 0.95f));
        UIFactory.PlaceCentered(panel.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1500f, 840f));
        window = panel.gameObject;

        header = UIFactory.Text("Header", panel.transform, 36, TextAnchor.MiddleLeft);
        UIFactory.Place(header.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(30f, -70f), new Vector2(-760f, -10f));

        var baseButton = UIFactory.Button("TabBase", panel.transform, () => ShowTab(1), out var bl, 24);
        bl.text = "База";
        UIFactory.Place((RectTransform)baseButton.transform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-450f, -64f), new Vector2(-260f, -16f));
        baseTabButton = baseButton.GetComponent<Image>();
        var truckButton = UIFactory.Button("TabTruck", panel.transform, () => ShowTab(0), out var tl, 24);
        tl.text = "Грузовик";
        UIFactory.Place((RectTransform)truckButton.transform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-650f, -64f), new Vector2(-460f, -16f));
        truckTabButton = truckButton.GetComponent<Image>();
        var chassisButton = UIFactory.Button("TabChassis", panel.transform, () => ShowTab(2), out var cl, 24);
        cl.text = "Шасси";
        UIFactory.Place((RectTransform)chassisButton.transform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-850f, -64f), new Vector2(-660f, -16f));
        chassisTabButton = chassisButton.GetComponent<Image>();

        var mountButton = UIFactory.Button("Mounts3D", panel.transform, OpenMountView, out var ml, 22);
        ml.text = "Монтаж 3D";
        UIFactory.Place((RectTransform)mountButton.transform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-1050f, -64f), new Vector2(-860f, -16f));

        truckTab = new GameObject("TruckTab", typeof(RectTransform));
        truckTab.transform.SetParent(panel.transform, false);
        UIFactory.Stretch((RectTransform)truckTab.transform);
        baseTab = new GameObject("BaseTab", typeof(RectTransform));
        baseTab.transform.SetParent(panel.transform, false);
        UIFactory.Stretch((RectTransform)baseTab.transform);
        BuildBaseTab(baseTab.transform);
        chassisTab = new GameObject("ChassisTab", typeof(RectTransform));
        chassisTab.transform.SetParent(panel.transform, false);
        UIFactory.Stretch((RectTransform)chassisTab.transform);
        BuildChassisTab(chassisTab.transform);

        var close = UIFactory.Button("Close", panel.transform, Close, out var closeLabel, 24);
        closeLabel.text = "Закрыть (E / Esc)";
        UIFactory.Place((RectTransform)close.transform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-250f, -64f), new Vector2(-20f, -16f));

        const float top = -84f;
        const float left = 260f, right = 1480f;
        int maxCards = 1;
        foreach (PartSlot slot in Enum.GetValues(typeof(PartSlot))) maxCards = Mathf.Max(maxCards, BaseParts(slot).Count);
        float cardStep = (right - left) / maxCards;
        float y = top;
        foreach (PartSlot slot in Enum.GetValues(typeof(PartSlot)))
        {
            // Weapon cards list five stats: that row is taller.
            float rowHeight = slot == PartSlot.Weapon ? 290f : 150f;
            var title = UIFactory.Text("Slot" + slot, truckTab.transform, 26, TextAnchor.MiddleLeft);
            UIFactory.Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(30f, y - rowHeight + 10f), new Vector2(250f, y));
            slotTitles[slot] = title;

            var parts = BaseParts(slot);
            for (int i = 0; i < parts.Count; i++)
            {
                float x = left + i * cardStep;
                var card = BuildCard(truckTab.transform, parts[i], new Vector2(x, y - rowHeight + 10f), new Vector2(x + cardStep - 10f, y));
                card.twin = catalog.parts.FirstOrDefault(p => p != null && p.upgradeOf == parts[i]);
                if (card.twin == null)
                {
                    card.twinButton.gameObject.SetActive(false);
                    ((RectTransform)card.body.transform).offsetMin = new Vector2(12f, 52f);
                }
                cards.Add(card);
            }
            y -= rowHeight;
        }
    }

    // Parts that get their own card: upgrades live on the card of the part they replace.
    List<TruckPart> BaseParts(PartSlot slot) => catalog.ForSlot(slot).Where(p => p.upgradeOf == null).ToList();

    void BuildBaseTab(Transform tab)
    {
        baseWarning = UIFactory.Text("Warning", tab, 24, TextAnchor.MiddleLeft);
        UIFactory.Place(baseWarning.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(30f, -130f), new Vector2(-30f, -84f));
        StructureKind[] kinds = { StructureKind.Wall, StructureKind.Gate, StructureKind.Tower, StructureKind.Headquarters };
        float y = -140f;
        foreach (var kind in kinds)
        {
            var bg = UIFactory.Image("Row_" + kind, tab, UIFactory.PanelColor);
            UIFactory.Place(bg.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(30f, y - 80f), new Vector2(1470f, y));
            var row = new BaseRow { kind = kind };
            row.status = UIFactory.Text("Status", bg.transform, 24, TextAnchor.MiddleLeft);
            UIFactory.Place(row.status.rectTransform, Vector2.zero, new Vector2(0f, 1f), new Vector2(16f, 0f), new Vector2(560f, 0f));
            var k = kind;
            row.repair = UIFactory.Button("Repair", bg.transform, () => RepairBase(k, false), out row.repairLabel, 20);
            UIFactory.Place((RectTransform)row.repair.transform, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-880f, 12f), new Vector2(-460f, -12f));
            row.rebuild = UIFactory.Button("Rebuild", bg.transform, () => RepairBase(k, true), out row.rebuildLabel, 20);
            UIFactory.Place((RectTransform)row.rebuild.transform, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-440f, 12f), new Vector2(-20f, -12f));
            baseRows.Add(row);
            y -= 92f;
        }

        var towerBg = UIFactory.Image("TowerUpgrade", tab, UIFactory.PanelColor);
        UIFactory.Place(towerBg.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(30f, y - 230f), new Vector2(1470f, y - 10f));
        towerText = UIFactory.Text("Stats", towerBg.transform, 24, TextAnchor.UpperLeft);
        UIFactory.Place(towerText.rectTransform, Vector2.zero, Vector2.one, new Vector2(16f, 10f), new Vector2(-460f, -10f));
        upgradeButton = UIFactory.Button("Upgrade", towerBg.transform, UpgradeTowers, out upgradeLabel, 22);
        UIFactory.Place((RectTransform)upgradeButton.transform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-440f, 20f), new Vector2(-20f, 90f));
    }

    Card BuildCard(Transform parent, TruckPart part, Vector2 min, Vector2 max)
    {
        var bg = UIFactory.Image("Part_" + part.id, parent, UIFactory.PanelColor);
        UIFactory.Place(bg.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), min, max);

        var body = UIFactory.Text("Body", bg.transform, 20, TextAnchor.UpperLeft);
        UIFactory.Place(body.rectTransform, Vector2.zero, Vector2.one, new Vector2(12f, 98f), new Vector2(-12f, -8f));

        var twinButton = UIFactory.Button("Twin", bg.transform, () => BuyTwin(part), out var twinLabel, 18);
        twinButton.GetComponent<Image>().color = new Color(0.4f, 0.32f, 0.2f, 1f);
        UIFactory.Place((RectTransform)twinButton.transform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(10f, 52f), new Vector2(-10f, 90f));

        var button = UIFactory.Button("Buy", bg.transform, () => Buy(part), out var label, 20);
        button.GetComponent<Image>().color = new Color(0.28f, 0.32f, 0.4f, 1f);
        UIFactory.Place((RectTransform)button.transform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(10f, 8f), new Vector2(-10f, 46f));

        return new Card { part = part, twinButton = twinButton, twinLabel = twinLabel, button = button, buttonLabel = label, body = body, background = bg };
    }
}
