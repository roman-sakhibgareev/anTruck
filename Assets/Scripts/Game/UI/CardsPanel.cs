using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Overview of the level-up cards a truck holds: three category columns, one row per card kind with
// a coloured square per pick (tier colour). C opens it in play (pausing the game), the pause menu
// and the death screen open it too (read-only snapshot, the truck is gone by then). Esc / C close it.
public class CardsPanel : MonoBehaviour
{
    public static CardsPanel Instance { get; private set; }

    GameObject root;
    Text title, footer;
    readonly Text[] columns = new Text[3];
    readonly ScrollRect[] scrolls = new ScrollRect[3];
    bool pausedByMe;
    readonly System.Action[] autoLabels = new System.Action[3];

    public bool IsOpen => root != null && root.activeSelf;

    void Awake()
    {
        Instance = this;
        Build(UIFactory.Canvas("CardsCanvas", transform, 20));
        root.SetActive(false);
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void Build(Transform canvas)
    {
        var dim = UIFactory.Image("CardsPanel", canvas, SovietUI.Dim);
        UIFactory.Stretch(dim.rectTransform);
        root = dim.gameObject;
        var plate = SovietUI.LargePanel("Plate", dim.transform);
        UIFactory.PlaceCentered(plate.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1600f, 860f));
        var banner = SovietUI.RedPlate("Banner", plate.transform);
        UIFactory.PlaceCentered(banner.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 366f), new Vector2(760f, 84f));
        title = SovietUI.Label("Title", banner.transform, 50, TextAnchor.MiddleCenter);
        UIFactory.Stretch(title.rectTransform);

        for (int c = 0; c < 3; c++)
        {
            var cat = (CardCategory)c;
            float x = (c - 1) * 520f;
            var head = UIFactory.Image("Head" + c, plate.transform, Cards.CategoryColor(cat) * 0.8f);
            head.raycastTarget = false;
            UIFactory.PlaceCentered(head.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(x, 290f), new Vector2(490f, 54f));
            var headText = SovietUI.Label("HeadText", head.transform, 34, TextAnchor.MiddleCenter);
            headText.text = Cards.CategoryName(cat);
            UIFactory.Stretch(headText.rectTransform);

            var back = SovietUI.Inset("Back" + c, plate.transform);
            UIFactory.PlaceCentered(back.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(x, -2f), new Vector2(490f, 490f));
            // Scrollable column: a masked viewport with the text as content that grows with the card list.
            var viewImg = UIFactory.Image("View" + c, plate.transform, new Color(0f, 0f, 0f, 0f));
            viewImg.gameObject.AddComponent<RectMask2D>();
            var view = viewImg.rectTransform;
            UIFactory.PlaceCentered(view, new Vector2(0.5f, 0.5f), new Vector2(x - 8f, -2f), new Vector2(450f, 470f));
            columns[c] = SovietUI.Label("Rows" + c, view, 26, TextAnchor.UpperLeft, false);
            columns[c].supportRichText = true;
            columns[c].horizontalOverflow = HorizontalWrapMode.Wrap;
            columns[c].verticalOverflow = VerticalWrapMode.Overflow;
            var rows = columns[c].rectTransform;
            rows.anchorMin = new Vector2(0f, 1f);
            rows.anchorMax = new Vector2(1f, 1f);
            rows.pivot = new Vector2(0.5f, 1f);
            rows.sizeDelta = Vector2.zero;
            rows.anchoredPosition = Vector2.zero;
            columns[c].gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var sr = viewImg.gameObject.AddComponent<ScrollRect>();
            sr.viewport = view;
            sr.content = rows;
            sr.horizontal = false;
            sr.vertical = true;
            sr.movementType = ScrollRect.MovementType.Clamped;
            sr.scrollSensitivity = 40f;
            scrolls[c] = sr;

            // A visible scrollbar (groove + amber handle on the right edge); hidden while the list fits.
            var bar = UIFactory.Image("Bar" + c, plate.transform, new Color(0f, 0f, 0f, 0.6f));
            UIFactory.PlaceCentered(bar.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(x + 232f, -2f), new Vector2(14f, 470f));
            var area = new GameObject("Area", typeof(RectTransform)).GetComponent<RectTransform>();
            area.SetParent(bar.transform, false);
            UIFactory.Stretch(area);
            var handle = UIFactory.Image("Handle", area, SovietUI.Amber);
            UIFactory.Stretch(handle.rectTransform);
            var sb = bar.gameObject.AddComponent<Scrollbar>();
            sb.handleRect = handle.rectTransform;
            sb.targetGraphic = handle;
            sb.direction = Scrollbar.Direction.BottomToTop;
            sr.verticalScrollbar = sb;
            sr.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;

            // Auto-pick switch for this category (same setting as on the level-up screen; needed here because
            // with auto-pick on the level-up screen no longer opens, so it could not be turned off there).
            int bit = 1 << c;
            var toggle = SovietUI.Button("AutoPick" + c, plate.transform, () => { }, out var tLabel, 22);
            void SetLabel() => tLabel.text = $"автовыбор: {((GameSettings.CardAutoPickMask & bit) != 0 ? SovietUI.Rich.Hi("ВКЛ") : "выкл")}";
            toggle.onClick.AddListener(() => { GameSettings.CardAutoPickMask ^= bit; SetLabel(); });
            SetLabel();
            var tImg = toggle.GetComponent<Image>();
            if (tImg != null) tImg.color = Color.Lerp(Color.white, Cards.CategoryColor(cat), 0.45f);
            UIFactory.PlaceCentered((RectTransform)toggle.transform, new Vector2(0.5f, 0.5f), new Vector2(x, -272f), new Vector2(380f, 40f));
            autoLabels[c] = SetLabel;
        }

        footer = SovietUI.Label("Footer", plate.transform, 24, TextAnchor.MiddleCenter, false);
        footer.supportRichText = true;
        UIFactory.PlaceCentered(footer.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -322f), new Vector2(1500f, 40f));

        var close = SovietUI.Button("Close", plate.transform, () => Close(), out var label, 30);
        label.text = "Закрыть  (C / Esc)";
        UIFactory.PlaceCentered((RectTransform)close.transform, new Vector2(0.5f, 0.5f), new Vector2(0f, -385f), new Vector2(460f, 62f));
    }

    void Update()
    {
        var kb = Keyboard.current;
        if (kb == null || MenuUI.Typing || !kb.cKey.wasPressedThisFrame) return;
        if (IsOpen)
        {
            Close();
            return;
        }
        var g = GameManager.Instance;
        if (g == null || !g.IsStarted || g.IsPaused || g.IsTruckDead || (g.garage != null && g.garage.IsOpen) || g.LocalTruck == null) return;
        Show(g.LocalTruck.Stats.Picks, "КАРТОЧКИ ГРУЗОВИКА", true);
    }

    // pauseGame: stop the game while open (C in play). Menus and the death screen already have it stopped.
    public void Show(CardPick[] picks, string heading, bool pauseGame)
    {
        title.text = heading;
        for (int c = 0; c < 3; c++)
        {
            columns[c].text = ColumnText((CardCategory)c, picks);
            scrolls[c].verticalNormalizedPosition = 1f;
        }
        footer.text = Tally(picks);
        foreach (var refresh in autoLabels) refresh?.Invoke();
        root.SetActive(true);
        if (pauseGame && GameManager.Instance != null && !pausedByMe)
        {
            pausedByMe = true;
            GameManager.Instance.SetPause(PauseReason.Cards, true);
        }
    }

    // Returns true if the panel was open.
    public bool Close()
    {
        if (SlotMachine.CloseOpen()) return true; // Esc also leaves the slot machine screen
        if (!IsOpen) return false;
        root.SetActive(false);
        if (pausedByMe && GameManager.Instance != null) GameManager.Instance.SetPause(PauseReason.Cards, false);
        pausedByMe = false;
        return true;
    }

    static string Hex(Color c) => ColorUtility.ToHtmlStringRGB(c);

    static string ColumnText(CardCategory cat, CardPick[] picks)
    {
        var sb = new StringBuilder();
        var kinds = new System.Collections.Generic.List<UpgradeType>(Cards.Of(cat));
        kinds.AddRange(Cards.SkillsOf(cat));
        foreach (var type in kinds)
        {
            int n = 0;
            float sum = 0f, first = 0f;
            var best = CardTier.Common;
            var dots = new StringBuilder();
            foreach (var p in picks)
            {
                if (p.type != (int)type) continue;
                if (n++ == 0) first = p.value;
                sum += p.value;
                if (p.tier > (int)best) best = p.Tier;
                dots.Append("<color=#").Append(Hex(Cards.TierColor(p.Tier))).Append(">■</color>");
                if (p.night) dots.Append("<color=#8fa8ff>+</color>");   // rolled at night
            }
            if (n == 0) continue;
            sb.Append("<color=#").Append(Hex(Cards.TierColor(best))).Append('>').Append(Cards.Title(type)).Append("</color>  ×").Append(n)
              .Append("  <size=18>").Append(dots).Append("</size>\n");
            string effect = type == UpgradeType.Regen
                ? (n == 1 ? Cards.RegenRate(TruckStats.RegenBasePerSecond)
                          : Cards.RegenRate(TruckStats.RegenBasePerSecond * (1f + TruckStats.RegenCardScale * (sum - first))) + " (" + Cards.Describe(type, sum - first) + ")")
                : Cards.Describe(type, sum);
            sb.Append(SovietUI.Rich.Mute(SovietUI.Rich.Small(effect))).Append('\n');
        }
        return sb.Length == 0 ? SovietUI.Rich.Mute("— пока нет карточек —") : sb.ToString().TrimEnd('\n');
    }

    static string Tally(CardPick[] picks)
    {
        var counts = new int[Cards.TierCount];
        foreach (var p in picks) counts[p.tier]++;
        var sb = new StringBuilder($"Всего карточек: {picks.Length}");
        for (int t = 0; t < Cards.TierCount; t++)
            sb.Append("     <color=#").Append(Hex(Cards.TierColor((CardTier)t))).Append('>').Append(Cards.TierName((CardTier)t)).Append(": ").Append(counts[t]).Append("</color>");
        sb.Append("     ").Append(SovietUI.Rich.Mute("Колесо мыши — прокрутка списков"));
        return sb.ToString();
    }
}
