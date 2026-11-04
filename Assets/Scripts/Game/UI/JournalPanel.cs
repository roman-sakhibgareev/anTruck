using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// The journal (L, or the pause menu): active tasks on the left, each with a button that shows / hides it in the
// HUD tracker (TaskTrackerHud); finished and failed tasks on the right, newest first. Opens in play (pausing the
// game); Esc / L close it.
public class JournalPanel : MonoBehaviour
{
    public static JournalPanel Instance { get; private set; }

    const int Rows = 5;
    GameObject root;
    Text activeEmpty, doneText;
    readonly Text[] rowText = new Text[Rows];
    readonly Button[] rowButton = new Button[Rows];
    readonly Text[] rowButtonLabel = new Text[Rows];
    readonly int[] rowMission = new int[Rows];
    readonly bool[] rowOffer = new bool[Rows];   // an offered (not yet accepted) contract: the button accepts it
    readonly List<TownSystem.TaskLine> lines = new List<TownSystem.TaskLine>();
    bool pausedByMe;
    float refresh;

    public bool IsOpen => root != null && root.activeSelf;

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
        UIFactory.PlaceCentered(plate.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1600f, 860f));
        var banner = SovietUI.RedPlate("Banner", plate.transform);
        UIFactory.PlaceCentered(banner.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 366f), new Vector2(760f, 84f));
        var title = SovietUI.Label("Title", banner.transform, SovietUI.Size.Title, TextAnchor.MiddleCenter);
        title.text = "ЖУРНАЛ";
        UIFactory.Stretch(title.rectTransform);

        Head(plate.transform, "АКТИВНЫЕ ЗАДАНИЯ", -400f);
        Head(plate.transform, "ВЫПОЛНЕННЫЕ И ПРОВАЛЕННЫЕ", 400f);

        var leftBack = SovietUI.Inset("ActiveBack", plate.transform);
        UIFactory.PlaceCentered(leftBack.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-400f, -20f), new Vector2(740f, 560f));
        var rightBack = SovietUI.Inset("DoneBack", plate.transform);
        UIFactory.PlaceCentered(rightBack.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(400f, -20f), new Vector2(740f, 560f));

        activeEmpty = SovietUI.Label("Empty", plate.transform, SovietUI.Size.Body, TextAnchor.UpperLeft, false, SovietUI.Muted, false);
        activeEmpty.text = "Заданий нет. Новые контракты появляются со временем — здесь же их можно принять.";
        UIFactory.PlaceCentered(activeEmpty.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-400f, 220f), new Vector2(700f, 100f));

        for (int i = 0; i < Rows; i++)
        {
            float y = 230f - i * 108f;
            rowText[i] = SovietUI.Label("Row" + i, plate.transform, SovietUI.Size.Body, TextAnchor.UpperLeft, false);
            rowText[i].supportRichText = true;
            rowText[i].horizontalOverflow = HorizontalWrapMode.Wrap;
            UIFactory.PlaceCentered(rowText[i].rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-480f, y), new Vector2(540f, 104f));
            int slot = i;
            rowButton[i] = SovietUI.Button("Hud" + i, plate.transform, () => ToggleRow(slot), out rowButtonLabel[i], SovietUI.Size.Small);
            UIFactory.PlaceCentered((RectTransform)rowButton[i].transform, new Vector2(0.5f, 0.5f), new Vector2(-130f, y - 14f), new Vector2(180f, 54f));
            rowText[i].gameObject.SetActive(false);
            rowButton[i].gameObject.SetActive(false);
        }

        doneText = SovietUI.Label("Done", plate.transform, SovietUI.Size.Body, TextAnchor.UpperLeft, false);
        doneText.supportRichText = true;
        doneText.horizontalOverflow = HorizontalWrapMode.Wrap;
        UIFactory.PlaceCentered(doneText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(400f, -20f), new Vector2(700f, 530f));

        var close = SovietUI.Button("Close", plate.transform, () => Close(), out var label, SovietUI.Size.Sub);
        label.text = "Закрыть  (L / Esc)";
        UIFactory.PlaceCentered((RectTransform)close.transform, new Vector2(0.5f, 0.5f), new Vector2(0f, -385f), new Vector2(460f, 62f));
    }

    static void Head(Transform parent, string text, float x)
    {
        var head = UIFactory.Image("Head", parent, SovietUI.Amber * 0.6f);
        head.raycastTarget = false;
        UIFactory.PlaceCentered(head.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(x, 290f), new Vector2(740f, 54f));
        var l = SovietUI.Label("HeadText", head.transform, SovietUI.Size.Row, TextAnchor.MiddleCenter);
        l.text = text;
        UIFactory.Stretch(l.rectTransform);
    }

    void ToggleRow(int slot)
    {
        var towns = TownSystem.Instance;
        if (towns == null || rowMission[slot] == -1) return;
        if (rowOffer[slot]) towns.AcceptMission(rowMission[slot]);
        else towns.ToggleTaskHidden(rowMission[slot]);
        Refresh();
    }

    void Update()
    {
        var kb = Keyboard.current;
        if (kb != null && kb.lKey.wasPressedThisFrame)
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

    void Refresh()
    {
        refresh = 0.5f;
        var game = GameManager.Instance;
        var towns = TownSystem.Instance;
        Vector3 pos = game != null && game.LocalTruck != null ? game.LocalTruck.transform.position : Vector3.zero;
        var tasks = new List<(string title, string detail, int mission, bool hidden, bool offer)>();
        // The opening quest has its own HUD board (J); it is listed here too.
        if (StartQuest.Active && !StartQuest.Completed) tasks.Add(("Расчистить подступы", "разрушьте гнездо и отбейте отряды захвата и сборщиков (доска на HUD, J)", -1, false, false));
        else if (StartQuest.Active && StartQuest.FollowUpsOpen) tasks.Add(("Оборона и месть", "разбивайте рейды у базы и разрушайте муравейники (доска на HUD, J)", -1, false, false));
        if (towns != null)
        {
            towns.ActiveTasks(lines, pos);
            foreach (var t in lines)
                tasks.Add((t.title, t.timeLeft < 0f ? t.detail : t.detail + $" · осталось {Mathf.Max(0, Mathf.CeilToInt(t.timeLeft / 60f))} мин", t.mission, t.hidden, false));
            // Contracts on offer: accepted right here (the base window's tab does the same).
            var offers = towns.Missions;
            for (int i = 0; i < offers.Count; i++)
            {
                if (offers[i].accepted) continue;
                int mins = Mathf.Max(0, Mathf.CeilToInt(towns.MissionTimeLeft(offers[i]) / 60f));
                tasks.Add(("Предложено: " + towns.MissionTitle(offers[i]), towns.MissionText(offers[i]) + $" · +{offers[i].rewardBio} био, +{offers[i].rewardXp} опыта · {mins} мин", i, false, true));
            }
        }
        activeEmpty.gameObject.SetActive(tasks.Count == 0);
        for (int i = 0; i < Rows; i++)
        {
            bool has = i < tasks.Count;
            rowText[i].gameObject.SetActive(has);
            rowButton[i].gameObject.SetActive(has && tasks[i].mission != -1 && (!tasks[i].offer || towns.AcceptedCount < 2));
            rowMission[i] = has ? tasks[i].mission : -1;
            rowOffer[i] = has && tasks[i].offer;
            if (!has) continue;
            rowText[i].text = SovietUI.Rich.Hi(tasks[i].title) + "\n" + SovietUI.Rich.Mute(SovietUI.Rich.Small(tasks[i].detail, SovietUI.Size.Small));
            rowButtonLabel[i].text = tasks[i].offer ? "Принять" : tasks[i].hidden ? "показать на HUD" : "скрыть с HUD";
        }
        var sb = new StringBuilder();
        if (StartQuest.Active && StartQuest.Completed) sb.Append(SovietUI.Rich.Ok("[x] Расчистить подступы")).Append('\n');
        if (towns != null)
        {
            var j = towns.Journal;
            if (j.Count == 0 && sb.Length == 0) sb.Append(SovietUI.Rich.Mute("Пока пусто"));
            for (int i = j.Count - 1; i >= 0; i--)
            {
                var e = j[i];
                sb.Append(e.result == 0 ? SovietUI.Rich.Ok("[x] " + e.title) : SovietUI.Rich.Mute("[ ] " + e.title + " — провалено")).Append('\n');
                if (e.result == 0) sb.Append(SovietUI.Rich.Mute(SovietUI.Rich.Small($"    +{e.rewardBio} био, +{e.rewardXp} опыта", SovietUI.Size.Small))).Append('\n');
            }
        }
        doneText.text = sb.ToString();
    }
}
