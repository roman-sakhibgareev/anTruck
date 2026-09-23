using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

// Prototype HUD built entirely from code (uGUI): XP bar, health, timer, stats,
// level-up choice panel and game-over panel.
public class GameUI : MonoBehaviour
{
    public GameManager game;
    public TruckHealth health;
    public Experience experience;
    public TruckStats stats;
    public BugManager bugs;

    static readonly Color PanelColor = new Color(0.16f, 0.18f, 0.22f, 1f);

    Font font;
    RectTransform hpFill, xpFill;
    Text hpText, xpText, timeText, infoText, gameOverText;
    Image damageFlash;
    GameObject levelUpPanel, gameOverPanel;
    readonly List<Text> choiceTexts = new List<Text>();
    readonly List<GameObject> choiceButtons = new List<GameObject>();

    IReadOnlyList<UpgradeSystem.Option> options;
    Action<UpgradeType> onChoose;
    float lastHealth;
    float flashAlpha;

    void Awake()
    {
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        EnsureEventSystem();
        Build();
    }

    void Start()
    {
        lastHealth = health.Current;
    }

    void Update()
    {
        hpFill.anchorMax = new Vector2(health.Max > 0f ? health.Current / health.Max : 0f, 1f);
        hpText.text = $"Броня  {Mathf.CeilToInt(health.Current)} / {Mathf.CeilToInt(health.Max)}";

        xpFill.anchorMax = new Vector2((float)experience.Xp / experience.XpToNext, 1f);
        xpText.text = $"Уровень {experience.Level}    {experience.Xp} / {experience.XpToNext}";

        var time = TimeSpan.FromSeconds(game.SurvivalTime);
        timeText.text = $"{(int)time.TotalMinutes:00}:{time.Seconds:00}";

        infoText.text =
            $"Убито жуков: {game.Kills}\n" +
            $"Жуков на карте: {bugs.AliveCount}\n\n" +
            $"Радиус: {stats.Range:0.#} м\n" +
            $"Урон: {stats.Damage:0.#}\n" +
            $"Выстрелов/с: {stats.FireRate:0.#}\n" +
            $"Скорость: x{stats.SpeedMultiplier:0.#}";

        if (health.Current < lastHealth) flashAlpha = 0.35f;
        lastHealth = health.Current;
        flashAlpha = Mathf.MoveTowards(flashAlpha, 0f, Time.unscaledDeltaTime * 1.2f);
        damageFlash.color = new Color(0.8f, 0f, 0f, flashAlpha);

        var kb = Keyboard.current;
        if (kb != null && levelUpPanel.activeSelf)
        {
            if (kb.digit1Key.wasPressedThisFrame || kb.numpad1Key.wasPressedThisFrame) Choose(0);
            else if (kb.digit2Key.wasPressedThisFrame || kb.numpad2Key.wasPressedThisFrame) Choose(1);
            else if (kb.digit3Key.wasPressedThisFrame || kb.numpad3Key.wasPressedThisFrame) Choose(2);
        }
    }

    public void ShowLevelUp(IReadOnlyList<UpgradeSystem.Option> choices, Action<UpgradeType> callback)
    {
        options = new List<UpgradeSystem.Option>(choices);
        onChoose = callback;
        for (int i = 0; i < choiceButtons.Count; i++)
        {
            bool used = i < options.Count;
            choiceButtons[i].SetActive(used);
            if (!used) continue;
            var o = options[i];
            int level = stats.GetLevel(o.type);
            choiceTexts[i].text =
                $"<size=22>[{i + 1}]</size>\n\n<size=34><b>{o.title}</b></size>\n\n{o.description}\n\n<size=20>ур. {level} → {level + 1}</size>";
        }
        levelUpPanel.SetActive(true);
    }

    public void HideLevelUp()
    {
        levelUpPanel.SetActive(false);
    }

    public void ShowGameOver(float survivalTime, int kills, int level)
    {
        var time = TimeSpan.FromSeconds(survivalTime);
        gameOverText.text =
            $"<size=64><b>ГРУЗОВИК УНИЧТОЖЕН</b></size>\n\n" +
            $"Продержались: {(int)time.TotalMinutes:00}:{time.Seconds:00}\n" +
            $"Убито жуков: {kills}\n" +
            $"Уровень: {level}";
        gameOverPanel.SetActive(true);
    }

    void Choose(int index)
    {
        if (options == null || index >= options.Count) return;
        onChoose?.Invoke(options[index].type);
    }

    // ---------- Construction ----------

    void Build()
    {
        var canvasGo = new GameObject("HUD", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasGo.transform.SetParent(transform, false);
        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        var root = canvasGo.transform;

        damageFlash = CreateImage("DamageFlash", root, new Color(0.8f, 0f, 0f, 0f));
        Stretch(damageFlash.rectTransform);
        damageFlash.raycastTarget = false;

        xpFill = CreateBar("XpBar", root, new Color(0.3f, 0.65f, 1f), out xpText);
        Place(xpFill.parent.parent as RectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(20f, -48f), new Vector2(-20f, -14f));

        hpFill = CreateBar("HpBar", root, new Color(0.85f, 0.2f, 0.2f), out hpText);
        Place(hpFill.parent.parent as RectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(20f, -96f), new Vector2(440f, -60f));

        timeText = CreateText("Timer", root, 44, TextAnchor.UpperCenter);
        Place(timeText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(-150f, -120f), new Vector2(150f, -58f));

        infoText = CreateText("Info", root, 22, TextAnchor.UpperRight);
        Place(infoText.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-440f, -300f), new Vector2(-20f, -60f));

        var help = CreateText("Help", root, 20, TextAnchor.LowerLeft);
        help.text = "WASD — езда    Space — тормоз    F — поставить на колёса    ПКМ + мышь — камера    Колесо — зум    F1 — отладка    F2 — скорость времени";
        Place(help.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(20f, 16f), new Vector2(-20f, 60f));

        BuildLevelUpPanel(root);
        BuildGameOverPanel(root);
    }

    void BuildLevelUpPanel(Transform root)
    {
        var dim = CreateImage("LevelUpPanel", root, new Color(0f, 0f, 0f, 0.7f));
        Stretch(dim.rectTransform);
        levelUpPanel = dim.gameObject;

        var title = CreateText("Title", dim.transform, 60, TextAnchor.MiddleCenter);
        title.text = "<b>НОВЫЙ УРОВЕНЬ!</b>\n<size=26>Выберите улучшение (мышь или 1 / 2 / 3)</size>";
        Place(title.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-700f, 190f), new Vector2(700f, 360f));

        for (int i = 0; i < 3; i++)
        {
            int index = i;
            float x = (i - 1) * 420f;
            var button = CreateButton($"Choice{i + 1}", dim.transform, () => Choose(index), out var label);
            Place((RectTransform)button.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(x - 190f, -170f), new Vector2(x + 190f, 150f));
            label.fontSize = 26;
            choiceButtons.Add(button.gameObject);
            choiceTexts.Add(label);
        }
        levelUpPanel.SetActive(false);
    }

    void BuildGameOverPanel(Transform root)
    {
        var dim = CreateImage("GameOverPanel", root, new Color(0.1f, 0f, 0f, 0.8f));
        Stretch(dim.rectTransform);
        gameOverPanel = dim.gameObject;

        gameOverText = CreateText("Text", dim.transform, 34, TextAnchor.MiddleCenter);
        Place(gameOverText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-700f, -40f), new Vector2(700f, 300f));

        var button = CreateButton("Restart", dim.transform, () => game.Restart(), out var label);
        label.text = "<b>Заново</b>  (R)";
        label.fontSize = 34;
        Place((RectTransform)button.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-180f, -180f), new Vector2(180f, -90f));
        gameOverPanel.SetActive(false);
    }

    RectTransform CreateBar(string name, Transform parent, Color fillColor, out Text label)
    {
        var bg = CreateImage(name, parent, new Color(0f, 0f, 0f, 0.6f));
        var inner = new GameObject("Inner", typeof(RectTransform)).GetComponent<RectTransform>();
        inner.SetParent(bg.transform, false);
        Place(inner, Vector2.zero, Vector2.one, new Vector2(3f, 3f), new Vector2(-3f, -3f));

        var fill = CreateImage("Fill", inner, fillColor);
        Place(fill.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

        label = CreateText("Label", bg.transform, 20, TextAnchor.MiddleCenter);
        Stretch(label.rectTransform);
        return fill.rectTransform;
    }

    Button CreateButton(string name, Transform parent, Action onClick, out Text label)
    {
        var image = CreateImage(name, parent, PanelColor);
        var button = image.gameObject.AddComponent<Button>();
        var colors = button.colors;
        colors.highlightedColor = new Color(1.5f, 1.5f, 1.5f, 1f);
        colors.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
        button.colors = colors;
        button.onClick.AddListener(() => onClick());

        label = CreateText("Label", image.transform, 24, TextAnchor.MiddleCenter);
        Place(label.rectTransform, Vector2.zero, Vector2.one, new Vector2(16f, 16f), new Vector2(-16f, -16f));
        return button;
    }

    Image CreateImage(string name, Transform parent, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var image = go.GetComponent<Image>();
        image.color = color;
        return image;
    }

    Text CreateText(string name, Transform parent, int size, TextAnchor anchor)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Text), typeof(Outline));
        go.transform.SetParent(parent, false);
        var text = go.GetComponent<Text>();
        text.font = font;
        text.fontSize = size;
        text.alignment = anchor;
        text.color = Color.white;
        text.supportRichText = true;
        text.raycastTarget = false;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        go.GetComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.8f);
        return text;
    }

    static void Place(RectTransform rt, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
    {
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.offsetMin = offsetMin;
        rt.offsetMax = offsetMax;
    }

    static void Stretch(RectTransform rt) => Place(rt, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

    static void EnsureEventSystem()
    {
        if (FindAnyObjectByType<EventSystem>() != null) return;
        var go = new GameObject("EventSystem", typeof(EventSystem));
        var module = go.AddComponent<InputSystemUIInputModule>();
        module.AssignDefaultActions();
    }
}
