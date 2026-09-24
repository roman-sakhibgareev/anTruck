using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Prototype HUD built from code (uGUI): XP, truck health, cargo, storage, timer, stats,
// base/garage hints, toasts, level-up choice panel and the death screen.
public class GameUI : MonoBehaviour
{
    public GameManager game;
    public BaseController baseController;
    public AntManager ants;

    // The HUD shows the local player's truck; it only reads state.
    TruckEntity Truck => game.LocalTruck;
    TruckHealth health => Truck.Health;
    Experience experience => Truck.Experience;
    TruckStats stats => Truck.Stats;
    TruckCargo cargo => Truck.Cargo;

    static readonly Color CargoColor = new Color(0.35f, 0.85f, 0.4f);
    static readonly Color CargoFullColor = new Color(1f, 0.55f, 0.1f);

    GameObject hud;
    RectTransform hpFill, xpFill, cargoFill;
    Image cargoFillImage;
    Text hpText, xpText, cargoText, storageText, timeText, infoText, hintText, toastText, deathText;
    Image damageFlash;
    GameObject levelUpPanel, deathPanel;
    readonly List<Text> choiceTexts = new List<Text>();
    readonly List<GameObject> choiceButtons = new List<GameObject>();

    IReadOnlyList<UpgradeSystem.Option> options;
    Action<UpgradeType> onChoose;
    float lastHealth;
    float flashAlpha;
    float toastTimer;

    void Awake()
    {
        Build();
    }

    void Start()
    {
        lastHealth = health.Current;
    }

    void Update()
    {
        hud.SetActive(game.IsStarted);
        if (!game.IsStarted) return;

        hpFill.anchorMax = new Vector2(health.Max > 0f ? health.Current / health.Max : 0f, 1f);
        hpText.text = $"Прочность  {Mathf.CeilToInt(health.Current)} / {Mathf.CeilToInt(health.Max)}";

        xpFill.anchorMax = new Vector2((float)experience.Xp / experience.XpToNext, 1f);
        xpText.text = $"Уровень {experience.Level}    {experience.Xp} / {experience.XpToNext}";

        bool full = cargo.IsFull;
        cargoFill.anchorMax = new Vector2(cargo.Capacity > 0 ? Mathf.Clamp01((float)cargo.Amount / cargo.Capacity) : 0f, 1f);
        cargoFillImage.color = full ? CargoFullColor : CargoColor;
        cargoText.text = full ? $"КУЗОВ ПОЛОН  {cargo.Amount} / {cargo.Capacity}" : $"Кузов  {cargo.Amount} / {cargo.Capacity}";
        storageText.text = $"Склад базы: {baseController.Storage} био";

        var time = TimeSpan.FromSeconds(game.GameTime);
        timeText.text = $"{(int)time.TotalMinutes:00}:{time.Seconds:00}";

        infoText.text =
            $"Убито муравьёв: {game.Kills}\n\n" +
            $"{(stats.PrimaryWeapon != null ? stats.PrimaryWeapon.displayName : "Без оружия")}\n" +
            $"Радиус: {stats.Range:0.#} м\n" +
            $"Урон: {stats.Damage:0.#}{(stats.PrimaryWeapon != null && stats.PrimaryWeapon.pellets > 1 ? $" ×{stats.PrimaryWeapon.pellets}" : "")}\n" +
            $"Выстрелов/с: {stats.FireRate:0.#}\n" +
            $"Разброс: {stats.Spread:0.#}°\n" +
            $"Поворот: {stats.TurnSpeed:0}°/с\n" +
            $"Скорость: {stats.Speed * 3.6f:0} км/ч\n" +
            $"Сцепление: x{stats.Grip:0.##}";

        if (Truck.InGarage) hintText.text = "<b>E</b> — открыть гараж";
        else if (Truck.AtBase) hintText.text = health.Current < health.Max ? "На базе — ремонт" : "На базе";
        else hintText.text = "";

        toastTimer -= Time.unscaledDeltaTime;
        toastText.color = new Color(1f, 1f, 1f, Mathf.Clamp01(toastTimer));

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

    public void ShowToast(string message)
    {
        toastText.text = message;
        toastTimer = 3f;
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

    public void HideLevelUp() => levelUpPanel.SetActive(false);

    public void ShowDeath(GameManager.DeathReport r)
    {
        var time = TimeSpan.FromSeconds(r.lifetime);
        string cards = r.cards.Count > 0 ? string.Join(", ", r.cards) : "нет";
        string parts = r.parts.Count > 0 ? string.Join(", ", r.parts) : "только стартовые";
        deathText.text =
            "<size=60><b>ГРУЗОВИК УНИЧТОЖЕН</b></size>\n" +
            $"<size=24>прожил {(int)time.TotalMinutes:00}:{time.Seconds:00}, убил муравьёв: {r.kills}</size>\n\n" +
            "<color=#ff8080><b>Потеряно:</b></color>\n" +
            $"Уровень {r.level}\n" +
            $"Карточки: {cards}\n" +
            $"Детали: {parts}\n" +
            $"Биомасса в кузове: {r.cargo}\n\n" +
            "<color=#80ff90><b>Осталось:</b></color>\n" +
            $"Биомасса на складе: {r.storage}";
        deathPanel.SetActive(true);
    }

    public void HideDeath() => deathPanel.SetActive(false);

    void Choose(int index)
    {
        if (options == null || index >= options.Count) return;
        onChoose?.Invoke(options[index].type);
    }

    // ---------- Construction ----------

    void Build()
    {
        var root = UIFactory.Canvas("HUD", transform, 0);
        hud = new GameObject("Hud", typeof(RectTransform));
        hud.transform.SetParent(root, false);
        UIFactory.Stretch((RectTransform)hud.transform);
        var h = hud.transform;

        damageFlash = UIFactory.Image("DamageFlash", h, new Color(0.8f, 0f, 0f, 0f));
        UIFactory.Stretch(damageFlash.rectTransform);
        damageFlash.raycastTarget = false;

        xpFill = UIFactory.Bar("XpBar", h, new Color(0.3f, 0.65f, 1f), out xpText, out _);
        UIFactory.Place(xpFill.parent.parent as RectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(20f, -48f), new Vector2(-20f, -14f));

        hpFill = UIFactory.Bar("HpBar", h, new Color(0.85f, 0.2f, 0.2f), out hpText, out _);
        UIFactory.Place(hpFill.parent.parent as RectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(20f, -96f), new Vector2(440f, -60f));

        cargoFill = UIFactory.Bar("CargoBar", h, CargoColor, out cargoText, out cargoFillImage);
        UIFactory.Place(cargoFill.parent.parent as RectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(20f, -134f), new Vector2(440f, -104f));

        storageText = UIFactory.Text("Storage", h, 22, TextAnchor.UpperLeft);
        UIFactory.Place(storageText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(22f, -172f), new Vector2(440f, -140f));

        timeText = UIFactory.Text("Timer", h, 44, TextAnchor.UpperCenter);
        UIFactory.Place(timeText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(-150f, -120f), new Vector2(150f, -58f));

        infoText = UIFactory.Text("Info", h, 22, TextAnchor.UpperRight);
        UIFactory.Place(infoText.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-440f, -300f), new Vector2(-20f, -60f));

        hintText = UIFactory.Text("Hint", h, 30, TextAnchor.MiddleCenter);
        UIFactory.Place(hintText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(-400f, 150f), new Vector2(400f, 200f));

        toastText = UIFactory.Text("Toast", h, 32, TextAnchor.MiddleCenter);
        UIFactory.Place(toastText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(-400f, 210f), new Vector2(400f, 260f));

        var help = UIFactory.Text("Help", h, 20, TextAnchor.LowerLeft);
        help.text = "WASD — езда    Space — тормоз    F — на колёса    Мышь — камера (Alt — курсор)    Колесо — зум    Esc — пауза    F1 — отладка    F2 — скорость";
        UIFactory.Place(help.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(20f, 16f), new Vector2(-20f, 60f));

        BuildLevelUpPanel(h);
        BuildDeathPanel(h);
    }

    void BuildLevelUpPanel(Transform root)
    {
        var dim = UIFactory.Image("LevelUpPanel", root, new Color(0f, 0f, 0f, 0.7f));
        UIFactory.Stretch(dim.rectTransform);
        levelUpPanel = dim.gameObject;

        var title = UIFactory.Text("Title", dim.transform, 60, TextAnchor.MiddleCenter);
        title.text = "<b>НОВЫЙ УРОВЕНЬ!</b>\n<size=26>Выберите улучшение (мышь или 1 / 2 / 3)</size>";
        UIFactory.Place(title.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-700f, 190f), new Vector2(700f, 360f));

        for (int i = 0; i < 3; i++)
        {
            int index = i;
            float x = (i - 1) * 420f;
            var button = UIFactory.Button($"Choice{i + 1}", dim.transform, () => Choose(index), out var label, 26);
            UIFactory.Place((RectTransform)button.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(x - 190f, -170f), new Vector2(x + 190f, 150f));
            choiceButtons.Add(button.gameObject);
            choiceTexts.Add(label);
        }
        levelUpPanel.SetActive(false);
    }

    void BuildDeathPanel(Transform root)
    {
        var dim = UIFactory.Image("DeathPanel", root, new Color(0.1f, 0f, 0f, 0.8f));
        UIFactory.Stretch(dim.rectTransform);
        deathPanel = dim.gameObject;

        deathText = UIFactory.Text("Text", dim.transform, 30, TextAnchor.MiddleCenter);
        UIFactory.Place(deathText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-700f, -60f), new Vector2(700f, 400f));

        var button = UIFactory.Button("NewTruck", dim.transform, () => game.RespawnTruck(), out var label, 34);
        label.text = "<b>Новый грузовик</b>  (Enter)";
        UIFactory.Place((RectTransform)button.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-230f, -220f), new Vector2(230f, -130f));
        deathPanel.SetActive(false);
    }
}
