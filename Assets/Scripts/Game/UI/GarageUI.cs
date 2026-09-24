using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Garage window: one row per slot with every part for it — price, stat changes
// (current → after install) and a buy button. Opens with E on the garage pad; the game keeps
// running while it is open (the truck just stands still).
public class GarageUI : MonoBehaviour
{
    public GameManager game;
    public BaseController baseController;
    public TruckLoadout loadout;
    public TruckStats stats;
    public PartCatalog catalog;

    class Card
    {
        public TruckPart part;
        public Button button;
        public Text buttonLabel;
        public Text body;
        public Image background;
    }

    static readonly Color InstalledColor = new Color(0.2f, 0.35f, 0.25f, 1f);

    GameObject window;
    Text header;
    readonly List<Card> cards = new List<Card>();
    readonly Dictionary<PartSlot, Text> slotTitles = new Dictionary<PartSlot, Text>();
    readonly StringBuilder sb = new StringBuilder();

    public bool IsOpen => window != null && window.activeSelf;

    void Awake()
    {
        Build();
        window.SetActive(false);
    }

    void Update()
    {
        var kb = Keyboard.current;
        if (kb != null && kb.eKey.wasPressedThisFrame && !game.IsPaused)
        {
            if (IsOpen) Close();
            else if (baseController.TruckInGarage) Open();
        }
        if (IsOpen)
        {
            if (!baseController.TruckInGarage) Close();
            else Refresh();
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
        window.SetActive(false);
        game.SetDrivingEnabled(true);
    }

    void Buy(TruckPart part)
    {
        if (loadout.Get(part.slot) == part || !baseController.TrySpend(part.price)) return;
        loadout.Install(part);
        game.Save();
        Refresh();
    }

    void Refresh()
    {
        header.text = $"<b>ГАРАЖ</b>     Склад: <b>{baseController.Storage}</b> био";
        foreach (var pair in slotTitles)
        {
            var current = loadout.Get(pair.Key);
            pair.Value.text = $"<b>{TruckPart.SlotName(pair.Key)}</b>\n<size=18>сейчас: {(current != null ? current.displayName : "—")}</size>";
        }
        foreach (var card in cards)
        {
            bool installed = loadout.Get(card.part.slot) == card.part;
            card.body.text = Describe(card.part, installed);
            card.background.color = installed ? InstalledColor : UIFactory.PanelColor;
            card.button.interactable = !installed && baseController.Storage >= card.part.price;
            card.buttonLabel.text = installed ? "Установлено" : card.part.price > 0 ? $"Купить — {card.part.price} био" : "Установить";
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
        UIFactory.Place(header.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(30f, -70f), new Vector2(-260f, -10f));

        var close = UIFactory.Button("Close", panel.transform, Close, out var closeLabel, 24);
        closeLabel.text = "Закрыть (E / Esc)";
        UIFactory.Place((RectTransform)close.transform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-250f, -64f), new Vector2(-20f, -16f));

        const float top = -84f;
        const float left = 260f, right = 1480f;
        int maxCards = 1;
        foreach (PartSlot slot in Enum.GetValues(typeof(PartSlot))) maxCards = Mathf.Max(maxCards, catalog.ForSlot(slot).Count);
        float cardStep = (right - left) / maxCards;
        float y = top;
        foreach (PartSlot slot in Enum.GetValues(typeof(PartSlot)))
        {
            // Weapon cards list five stats: that row is taller.
            float rowHeight = slot == PartSlot.Weapon ? 230f : 170f;
            var title = UIFactory.Text("Slot" + slot, panel.transform, 26, TextAnchor.MiddleLeft);
            UIFactory.Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(30f, y - rowHeight + 10f), new Vector2(250f, y));
            slotTitles[slot] = title;

            var parts = catalog.ForSlot(slot);
            for (int i = 0; i < parts.Count; i++)
            {
                float x = left + i * cardStep;
                cards.Add(BuildCard(panel.transform, parts[i], new Vector2(x, y - rowHeight + 10f), new Vector2(x + cardStep - 10f, y)));
            }
            y -= rowHeight;
        }
    }

    Card BuildCard(Transform parent, TruckPart part, Vector2 min, Vector2 max)
    {
        var bg = UIFactory.Image("Part_" + part.id, parent, UIFactory.PanelColor);
        UIFactory.Place(bg.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), min, max);

        var body = UIFactory.Text("Body", bg.transform, 20, TextAnchor.UpperLeft);
        UIFactory.Place(body.rectTransform, Vector2.zero, Vector2.one, new Vector2(12f, 52f), new Vector2(-12f, -8f));

        var button = UIFactory.Button("Buy", bg.transform, () => Buy(part), out var label, 20);
        button.GetComponent<Image>().color = new Color(0.28f, 0.32f, 0.4f, 1f);
        UIFactory.Place((RectTransform)button.transform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(10f, 8f), new Vector2(-10f, 46f));

        return new Card { part = part, button = button, buttonLabel = label, body = body, background = bg };
    }
}
