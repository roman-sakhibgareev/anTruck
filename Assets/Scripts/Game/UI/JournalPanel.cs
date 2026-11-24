using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// The journal (L, or the pause menu), built like the base window (BaseWindow.Cards.cs): a plate with a scrolling list
// of cards. Active tasks first (icon plate, title + state badge, detail line, "На карте" and HUD / accept buttons),
// then finished and failed tasks as compact rows. Opens in play (pausing the game); Esc / L close it.
// "На карте" closes the journal and opens the big map centred on the task (MinimapUI.ShowOnMap).
public class JournalPanel : MonoBehaviour
{
    public static JournalPanel Instance { get; private set; }

    const float CardH = 112f, ButtonH = 72f, MapW = 150f, ActW = 220f;
    GameObject root;
    RectTransform content;
    ScrollRect scroll;
    readonly List<TownSystem.TaskLine> lines = new List<TownSystem.TaskLine>();
    bool pausedByMe;
    float refresh;
    string shownSignature;

    public bool IsOpen => root != null && root.activeSelf;

    struct Task
    {
        public string title, detail;
        public int mission;          // index in TownSystem missions, -1 = the opening quest (no map point / HUD toggle)
        public bool hidden, offer;
    }

    void Awake()
    {
        Instance = this;
        Build(UIFactory.Canvas("JournalCanvas", transform, 21));
        root.SetActive(false);
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void Build(Transform canvas)
    {
        var dim = UIFactory.Image("JournalPanel", canvas, SovietUI.Dim);
        UIFactory.Stretch(dim.rectTransform);
        root = dim.gameObject;
        var plate = SovietUI.LargePanel("Plate", dim.transform);
        UIFactory.PlaceCentered(plate.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1180f, 880f));

        var title = SovietUI.Label("Title", plate.transform, SovietUI.Size.Head, TextAnchor.MiddleLeft);
        title.text = "ЖУРНАЛ";
        SovietUI.Fit(title, SovietUI.Size.Row);
        UIFactory.Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(30f, -76f), new Vector2(-300f, -10f));
        var close = SovietUI.FlatButton("Close", plate.transform, () => Close(), out var closeLabel, SovietUI.Size.Row);
        closeLabel.text = "Закрыть (L)";
        SovietUI.Fit(closeLabel, SovietUI.Size.Body);
        UIFactory.Place((RectTransform)close.transform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-270f, -78f), new Vector2(-24f, -10f));

        var viewGo = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D));
        var view = (RectTransform)viewGo.transform;
        view.SetParent(plate.transform, false);
        UIFactory.Place(view, Vector2.zero, Vector2.one, new Vector2(24f, 24f), new Vector2(-50f, -92f));
        viewGo.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0f);
        var contentGo = new GameObject("Content", typeof(RectTransform));
        content = (RectTransform)contentGo.transform;
        content.SetParent(view, false);
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = new Vector2(1f, 1f);
        content.pivot = new Vector2(0.5f, 1f);
        content.sizeDelta = Vector2.zero;
        content.anchoredPosition = Vector2.zero;
        var list = contentGo.AddComponent<VerticalLayoutGroup>();
        list.spacing = 10f;
        list.padding = new RectOffset(6, 6, 4, 14);
        list.childControlWidth = list.childControlHeight = true;
        list.childForceExpandWidth = true;
        list.childForceExpandHeight = false;
        contentGo.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        scroll = viewGo.AddComponent<ScrollRect>();
        scroll.viewport = view;
        scroll.content = content;
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 60f;

        var barImg = UIFactory.Image("ScrollBar", plate.transform, new Color(0f, 0f, 0f, 0.6f));
        UIFactory.Place(barImg.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-42f, 24f), new Vector2(-28f, -92f));
        var barArea = new GameObject("Area", typeof(RectTransform)).GetComponent<RectTransform>();
        barArea.SetParent(barImg.transform, false);
        UIFactory.Stretch(barArea);
        var barHandle = UIFactory.Image("Handle", barArea, SovietUI.Amber);
        UIFactory.Stretch(barHandle.rectTransform);
        var sbar = barImg.gameObject.AddComponent<Scrollbar>();
        sbar.handleRect = barHandle.rectTransform;
        sbar.targetGraphic = barHandle;
        sbar.direction = Scrollbar.Direction.BottomToTop;
        scroll.verticalScrollbar = sbar;
        scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
    }

    void Update()
    {
        var kb = Keyboard.current;
        if (kb != null && !MenuUI.Typing && kb.lKey.wasPressedThisFrame)
        {
            if (IsOpen) { Close(); return; }
            var g = GameManager.Instance;
            if (g == null || !g.IsStarted || g.IsPaused || g.IsTruckDead || (g.garage != null && g.garage.IsOpen)) return;
            Show(true);
        }
        if (IsOpen && (refresh -= Time.unscaledDeltaTime) <= 0f) Refresh();
    }

    public void Show(bool pauseGame)
    {
        root.SetActive(true);
        shownSignature = null;
        Refresh();
        if (pauseGame && GameManager.Instance != null && !pausedByMe)
        {
            pausedByMe = true;
            GameManager.Instance.SetPause(PauseReason.Cards, true);
        }
    }

    public bool Close()
    {
        if (!IsOpen) return false;
        root.SetActive(false);
        if (pausedByMe && GameManager.Instance != null) GameManager.Instance.SetPause(PauseReason.Cards, false);
        pausedByMe = false;
        return true;
    }

    // ---------- Content ----------

    void Refresh()
    {
        refresh = 0.5f;
        var game = GameManager.Instance;
        var towns = TownSystem.Instance;
        Vector3 pos = game != null && game.LocalTruck != null ? game.LocalTruck.transform.position : Vector3.zero;
        var tasks = new List<Task>();
        // The opening quest has its own HUD board (J); it is listed here too.
        if (StartQuest.Active && !StartQuest.Completed) tasks.Add(new Task { title = "Расчистить подступы", detail = (StartQuest.HillDone ? "Гнездо уничтожено" : "Разрушьте гнездо: " + TownSystem.LocationText(pos, StartQuest.TargetPosition)) + " · отбейте отряды захвата и сборщиков (HUD, J)", mission = -1 });
        else if (StartQuest.Active && StartQuest.FollowUpsOpen) tasks.Add(new Task { title = "Цепочка заданий", detail = "Текущее задание на доске HUD (J)", mission = -1 });
        if (towns != null)
        {
            towns.ActiveTasks(lines, pos);
            foreach (var t in lines)
                tasks.Add(new Task { title = t.title, detail = t.timeLeft < 0f ? t.detail : t.detail + $" · осталось {Mathf.Max(0, Mathf.CeilToInt(t.timeLeft / 60f))} мин", mission = t.mission, hidden = t.hidden });
            var offers = towns.Missions;
            for (int i = 0; i < offers.Count; i++)
            {
                if (offers[i].accepted) continue;
                int mins = Mathf.Max(0, Mathf.CeilToInt(towns.MissionTimeLeft(offers[i]) / 60f));
                string location = towns.MissionPoint(i, out var point) ? TownSystem.LocationText(pos, point) + " · " : "";
                tasks.Add(new Task { title = towns.MissionTitle(offers[i]), detail = location + towns.MissionText(offers[i]) + $" · +{offers[i].rewardBio} био, +{offers[i].rewardXp} опыта · {mins} мин", mission = i, offer = true });
            }
        }
        var done = new List<(bool ok, string title, string detail)>();
        if (StartQuest.Active && StartQuest.Completed) done.Add((true, "Расчистить подступы", ""));
        if (towns != null)
        {
            var j = towns.Journal;
            for (int i = j.Count - 1; i >= 0; i--)
                done.Add((j[i].result == 0, j[i].title, j[i].result == 0 ? $"+{j[i].rewardBio} био, +{j[i].rewardXp} опыта" : "провалено"));
        }
        var sb = new StringBuilder();
        foreach (var t in tasks) sb.Append(t.title).Append('|').Append(t.detail).Append('|').Append(t.hidden).Append(t.offer).Append(towns != null ? towns.AcceptedCount : 0).Append(';');
        foreach (var d in done) sb.Append(d.title).Append(d.ok).Append(';');
        string sig = sb.ToString();
        if (sig == shownSignature) return;   // rebuild only on change, so scrolling and presses stay calm
        shownSignature = sig;
        float keep = scroll.verticalNormalizedPosition;

        for (int i = content.childCount - 1; i >= 0; i--) Destroy(content.GetChild(i).gameObject);
        Heading("Активные задания");
        if (tasks.Count == 0) Note("Заданий нет. Новые контракты появляются со временем — здесь же их можно принять.");
        foreach (var t in tasks) TaskCard(t, towns);
        Heading("Выполненные и проваленные");
        if (done.Count == 0) Note("Пока пусто");
        foreach (var d in done) DoneRow(d.ok, d.title, d.detail);
        Canvas.ForceUpdateCanvases();
        scroll.verticalNormalizedPosition = Mathf.Clamp01(keep);
    }

    static void Fit(GameObject go, float width, float height, float flexibleWidth)
    {
        var e = go.GetComponent<LayoutElement>();
        if (e == null) e = go.AddComponent<LayoutElement>();
        if (width > 0f) { e.preferredWidth = width; e.minWidth = width; }
        if (height > 0f) { e.preferredHeight = height; e.minHeight = height; }
        e.flexibleWidth = flexibleWidth;
    }

    void Heading(string text)
    {
        var label = SovietUI.Label("Heading", content, SovietUI.Size.Sub, TextAnchor.LowerLeft, true, SovietUI.Amber);
        label.text = text;
        Fit(label.gameObject, 0f, 44f, 0f);
    }

    void Note(string text)
    {
        var label = SovietUI.Body("Note", content, SovietUI.Size.Body, TextAnchor.UpperLeft, SovietUI.Muted);
        label.text = text;
        label.horizontalOverflow = HorizontalWrapMode.Wrap;
        Fit(label.gameObject, 0f, 40f, 0f);
    }

    static Image Row(Transform parent, float height, Color? tint = null)
    {
        var image = SovietUI.Inset("Card", parent);
        if (tint.HasValue) image.color = tint.Value;
        var row = image.gameObject.AddComponent<HorizontalLayoutGroup>();
        row.padding = new RectOffset(12, 12, 8, 8);
        row.spacing = 12f;
        row.childAlignment = TextAnchor.MiddleLeft;
        row.childControlWidth = row.childControlHeight = true;
        row.childForceExpandWidth = false;
        row.childForceExpandHeight = false;
        Fit(image.gameObject, 0f, height, 0f);
        return image;
    }

    static void Plate(Transform parent, BaseIcon icon, Color color)
    {
        var plate = UIFactory.Image("IconPlate", parent, color);
        plate.raycastTarget = false;
        Fit(plate.gameObject, 76f, 76f, 0f);
        var glyph = UIFactory.Image("Icon", plate.transform, SovietUI.Cream);
        glyph.sprite = BaseIcons.Get(icon);
        glyph.raycastTarget = false;
        UIFactory.Place(glyph.rectTransform, Vector2.zero, Vector2.one, new Vector2(8f, 8f), new Vector2(-8f, -8f));
    }

    Transform Column(Transform card)
    {
        var col = new GameObject("Column", typeof(RectTransform));
        col.transform.SetParent(card, false);
        var v = col.AddComponent<VerticalLayoutGroup>();
        v.spacing = 4f;
        v.childAlignment = TextAnchor.MiddleLeft;
        v.childControlWidth = v.childControlHeight = true;
        v.childForceExpandWidth = true;
        v.childForceExpandHeight = false;
        Fit(col, 0f, 0f, 1f);
        return col.transform;
    }

    void TaskCard(Task t, TownSystem towns)
    {
        var card = Row(content, CardH);
        Color plateColor = t.offer ? new Color(0.42f, 0.31f, 0.10f) : new Color(0.22f, 0.34f, 0.16f);
        Plate(card.transform, BaseIcon.Mission, plateColor);
        var col = Column(card.transform);

        var titleRow = new GameObject("TitleRow", typeof(RectTransform));
        titleRow.transform.SetParent(col, false);
        var h = titleRow.AddComponent<HorizontalLayoutGroup>();
        h.spacing = 8f;
        h.childAlignment = TextAnchor.MiddleLeft;
        h.childControlWidth = h.childControlHeight = true;
        h.childForceExpandWidth = false;
        h.childForceExpandHeight = false;
        Fit(titleRow, 0f, 34f, 0f);
        var name = SovietUI.Label("Title", titleRow.transform, SovietUI.Size.Sub, TextAnchor.MiddleLeft, true, SovietUI.Cream);
        name.text = t.title;
        name.horizontalOverflow = HorizontalWrapMode.Wrap;
        name.verticalOverflow = VerticalWrapMode.Truncate;
        SovietUI.Fit(name, SovietUI.Size.Row);
        name.resizeTextMinSize = Mathf.Min(name.resizeTextMinSize, SovietUI.Size.Small);
        Fit(name.gameObject, 0f, 34f, 1f);
        string badgeText = t.offer ? "ПРЕДЛОЖЕНО" : "ПРИНЯТО";
        var badge = UIFactory.Image("Badge", titleRow.transform, t.offer ? SovietUI.Amber : new Color(0.30f, 0.46f, 0.22f));
        badge.raycastTarget = false;
        Fit(badge.gameObject, Mathf.Max(140f, 13f * badgeText.Length + 28f), 26f, 0f);
        var bt = SovietUI.Body("BadgeText", badge.transform, SovietUI.Size.Small, TextAnchor.MiddleCenter, t.offer ? SovietUI.Ink : SovietUI.Cream);
        bt.text = badgeText;
        bt.horizontalOverflow = HorizontalWrapMode.Overflow;
        bt.verticalOverflow = VerticalWrapMode.Overflow;
        SovietUI.Fit(bt, SovietUI.Size.Hint);
        UIFactory.Stretch(bt.rectTransform);

        var line = SovietUI.Body("Line", col, SovietUI.Size.Body, TextAnchor.UpperLeft, SovietUI.Muted);
        line.text = t.detail;
        line.horizontalOverflow = HorizontalWrapMode.Wrap;
        line.verticalOverflow = VerticalWrapMode.Truncate;
        SovietUI.Fit(line, SovietUI.Size.Small);
        Fit(line.gameObject, 0f, 0f, 1f);

        // Buttons: same two columns on every card, so they line up.
        Vector3 point = Vector3.zero;
        bool hasPoint = towns != null && t.mission >= 0 && towns.MissionPoint(t.mission, out point);
        var map = SovietUI.FlatButton("Map", card.transform, () => { Vector3 p = point; Close(); MinimapUI.ShowOnMap(p); }, out var mapLabel, SovietUI.Size.Body);
        mapLabel.text = "На карте";
        SovietUI.Fit(mapLabel, SovietUI.Size.Small);
        map.interactable = hasPoint;
        Fit(map.gameObject, MapW, ButtonH, 0f);

        int mission = t.mission;
        bool offer = t.offer;
        bool canAct = t.mission >= 0 && (!offer || (towns != null && towns.AcceptedCount < 2));
        var act = SovietUI.FlatButton("Act", card.transform, () =>
        {
            if (towns == null || mission < 0) return;
            if (offer) towns.AcceptMission(mission); else towns.ToggleTaskHidden(mission);
            shownSignature = null;
            Refresh();
        }, out var actLabel, SovietUI.Size.Body);
        actLabel.text = offer ? "Принять" : t.hidden ? "Показать\nна HUD" : "Скрыть\nс HUD";
        SovietUI.Fit(actLabel, SovietUI.Size.Small);
        act.interactable = canAct;
        Fit(act.gameObject, ActW, ButtonH, 0f);
    }

    void DoneRow(bool ok, string title, string detail)
    {
        var card = Row(content, 64f);
        var mark = SovietUI.Label("Mark", card.transform, SovietUI.Size.Sub, TextAnchor.MiddleCenter, true, ok ? SovietUI.Good : SovietUI.Muted);
        mark.text = ok ? "[x]" : "[ ]";
        Fit(mark.gameObject, 40f, 0f, 0f);
        var name = SovietUI.Label("Title", card.transform, SovietUI.Size.Body, TextAnchor.MiddleLeft, true, ok ? SovietUI.Cream : SovietUI.Muted);
        name.text = title;
        name.horizontalOverflow = HorizontalWrapMode.Wrap;
        name.verticalOverflow = VerticalWrapMode.Truncate;
        SovietUI.Fit(name, SovietUI.Size.Small);
        Fit(name.gameObject, 0f, 0f, 1f);
        if (string.IsNullOrEmpty(detail)) return;
        var d = SovietUI.Body("Detail", card.transform, SovietUI.Size.Body, TextAnchor.MiddleRight, SovietUI.Muted);
        d.text = detail;
        d.horizontalOverflow = HorizontalWrapMode.Overflow;
        Fit(d.gameObject, 300f, 0f, 0f);
    }
}
