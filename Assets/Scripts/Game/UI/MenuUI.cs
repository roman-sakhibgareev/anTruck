using System;
using UnityEngine;
using UnityEngine.UI;

// Main menu (shown on scene load, over the living MenuBackdrop) and the Esc pause menu.
// Main menu: Продолжить (with the save's level / play time / date), Новая игра (asks before
// replacing a save), Настройки, Выйти из игры.
public class MenuUI : MonoBehaviour
{
    public GameManager game;

    GameObject mainMenu, pauseMenu, settingsMenu, confirmDialog;
    Button continueButton;
    Text continueLabel, saveNote;
    Text sensitivityValue, zoomValue, followLabel, volumeValue, fullscreenLabel;
    MenuBackdrop backdrop;

    const float PanelX = 340f;          // centre of the left column
    const float ButtonW = 500f;

    void Awake()
    {
        Sfx.MasterVolume = GameSettings.MasterVolume;
        var root = UIFactory.Canvas("MenuCanvas", transform, 10);
        BuildMainMenu(root);
        BuildPauseMenu(root);
        BuildSettings(root);
        BuildConfirm(root);

        mainMenu.SetActive(false);
        pauseMenu.SetActive(false);
        settingsMenu.SetActive(false);
        confirmDialog.SetActive(false);
    }

    // Left-aligned button in the menu column, y measured from the screen centre.
    Button Menu(string name, Transform parent, string text, Action onClick, float y, float height = 84f, int size = 34)
    {
        var b = UIFactory.Button(name, parent, onClick, out var label, size);
        label.text = text;
        UIFactory.PlaceCentered((RectTransform)b.transform, new Vector2(0f, 0.5f), new Vector2(PanelX, y), new Vector2(ButtonW, height));
        return b;
    }

    // ---------- Main menu ----------

    void BuildMainMenu(Transform root)
    {
        // Transparent frame: the backdrop shows through; a dark gradient-ish strip holds the column.
        var frame = UIFactory.Image("MainMenu", root, new Color(0f, 0f, 0f, 0f));
        UIFactory.Stretch(frame.rectTransform);
        frame.raycastTarget = false;
        mainMenu = frame.gameObject;

        var strip = UIFactory.Image("Strip", frame.transform, new Color(0.03f, 0.03f, 0.05f, 0.62f));
        UIFactory.Place(strip.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 1f), Vector2.zero, new Vector2(680f, 0f));
        var edge = UIFactory.Image("Edge", frame.transform, new Color(0.85f, 0.25f, 0.2f, 0.9f));
        UIFactory.Place(edge.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(680f, 0f), new Vector2(684f, 0f));

        var title = UIFactory.Text("Title", frame.transform, 84, TextAnchor.MiddleLeft);
        title.text = "<b>ГРУЗОВИК\nПРОТИВ\nМУРАВЬЁВ</b>";
        title.lineSpacing = 0.9f;
        UIFactory.PlaceCentered(title.rectTransform, new Vector2(0f, 0.5f), new Vector2(PanelX + 20f, 310f), new Vector2(580f, 300f));

        continueButton = Menu("Continue", frame.transform, "", () => game.ContinueGame(), 60f, 104f);
        continueLabel = continueButton.GetComponentInChildren<Text>();
        Menu("NewGame", frame.transform, "Новая игра", OnNewGame, -50f);
        Menu("Settings", frame.transform, "Настройки", () => ShowSettings(true), -150f);
        Menu("Quit", frame.transform, "Выйти из игры", () => game.QuitGame(), -250f);

        saveNote = UIFactory.Text("Note", frame.transform, 20, TextAnchor.MiddleLeft);
        UIFactory.PlaceCentered(saveNote.rectTransform, new Vector2(0f, 0.5f), new Vector2(PanelX, -340f), new Vector2(ButtonW, 70f));
    }

    void OnNewGame()
    {
        // Nothing to lose: start right away. Otherwise ask first.
        if (SaveSystem.Exists) confirmDialog.SetActive(true);
        else game.NewGame();
    }

    void BuildConfirm(Transform root)
    {
        var dim = UIFactory.Image("Confirm", root, new Color(0f, 0f, 0f, 0.7f));
        UIFactory.Stretch(dim.rectTransform);
        confirmDialog = dim.gameObject;
        var box = UIFactory.Image("Box", dim.transform, new Color(0.08f, 0.09f, 0.12f, 1f));
        UIFactory.PlaceCentered(box.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(780f, 340f));
        var text = UIFactory.Text("Text", box.transform, 34, TextAnchor.MiddleCenter);
        text.text = "<b>Начать новую игру?</b>\n<size=26>Текущее сохранение будет удалено.</size>";
        UIFactory.PlaceCentered(text.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 70f), new Vector2(700f, 140f));
        var yes = UIFactory.Button("Yes", box.transform, () => { confirmDialog.SetActive(false); game.NewGame(); }, out var yLabel, 32);
        yLabel.text = "Удалить и начать";
        UIFactory.PlaceCentered((RectTransform)yes.transform, new Vector2(0.5f, 0.5f), new Vector2(-190f, -85f), new Vector2(340f, 76f));
        var no = UIFactory.Button("No", box.transform, () => confirmDialog.SetActive(false), out var nLabel, 32);
        nLabel.text = "Отмена";
        UIFactory.PlaceCentered((RectTransform)no.transform, new Vector2(0.5f, 0.5f), new Vector2(190f, -85f), new Vector2(340f, 76f));
    }

    // ---------- Pause menu ----------

    void BuildPauseMenu(Transform root)
    {
        var dim = UIFactory.Image("PauseMenu", root, new Color(0f, 0f, 0f, 0.6f));
        UIFactory.Stretch(dim.rectTransform);
        pauseMenu = dim.gameObject;
        var pTitle = UIFactory.Text("Title", dim.transform, 64, TextAnchor.MiddleCenter);
        pTitle.text = "<b>ПАУЗА</b>";
        UIFactory.PlaceCentered(pTitle.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 250f), new Vector2(800f, 100f));
        PauseButton(dim.transform, "Продолжить (Esc)", () => game.SetPause(PauseReason.Escape, false), 140f);
        PauseButton(dim.transform, "Сохранить игру", () => game.ManualSave(), 50f);
        PauseButton(dim.transform, "Настройки", () => ShowSettings(true), -40f);
        PauseButton(dim.transform, "Выйти в меню", () => game.QuitToMenu(), -130f);
        PauseButton(dim.transform, "Выйти из игры", () => game.QuitGame(), -220f);
    }

    void PauseButton(Transform parent, string text, Action onClick, float y)
    {
        var b = UIFactory.Button(text, parent, onClick, out var label, 32);
        label.text = text;
        UIFactory.PlaceCentered((RectTransform)b.transform, new Vector2(0.5f, 0.5f), new Vector2(0f, y), new Vector2(460f, 76f));
    }

    // ---------- Settings ----------

    const float MultiplierStep = 0.25f, MinMultiplier = 0.25f, MaxMultiplier = 3f;

    void BuildSettings(Transform root)
    {
        var bg = UIFactory.Image("SettingsMenu", root, new Color(0.05f, 0.06f, 0.08f, 0.94f));
        UIFactory.Stretch(bg.rectTransform);
        settingsMenu = bg.gameObject;
        var title = UIFactory.Text("Title", bg.transform, 64, TextAnchor.MiddleCenter);
        title.text = "<b>НАСТРОЙКИ</b>";
        UIFactory.PlaceCentered(title.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 330f), new Vector2(800f, 100f));

        sensitivityValue = StepperRow(bg.transform, "Чувствительность мыши", 200f,
            d => GameSettings.MouseSensitivity = StepMultiplier(GameSettings.MouseSensitivity, d));
        zoomValue = StepperRow(bg.transform, "Скорость зума", 110f,
            d => GameSettings.ZoomSpeed = StepMultiplier(GameSettings.ZoomSpeed, d));
        volumeValue = StepperRow(bg.transform, "Громкость звука", 20f, d =>
        {
            GameSettings.MasterVolume = Mathf.Clamp(Mathf.Round(GameSettings.MasterVolume * 10f + d) / 10f, 0f, 1f);
            Sfx.MasterVolume = GameSettings.MasterVolume;
        });

        ToggleRow(bg.transform, "Камера следует за грузовиком\n<size=20>(через 10 с без движения мыши)</size>", -80f,
            () => GameSettings.CameraFollow = !GameSettings.CameraFollow, out followLabel);
        ToggleRow(bg.transform, "Полный экран", -170f, () => Screen.fullScreen = !Screen.fullScreen, out fullscreenLabel);

        var hint = UIFactory.Text("Hint", bg.transform, 20, TextAnchor.MiddleCenter);
        hint.text = "Камера крутится движением мыши. Зажми Alt, чтобы освободить курсор.";
        UIFactory.PlaceCentered(hint.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -250f), new Vector2(1000f, 40f));

        var back = UIFactory.Button("Back", bg.transform, () => ShowSettings(false), out var bLabel, 32);
        bLabel.text = "Назад";
        UIFactory.PlaceCentered((RectTransform)back.transform, new Vector2(0.5f, 0.5f), new Vector2(0f, -340f), new Vector2(420f, 76f));
    }

    void ToggleRow(Transform parent, string name, float y, Action toggle, out Text valueLabel)
    {
        var label = UIFactory.Text("Name", parent, 30, TextAnchor.MiddleLeft);
        label.text = name;
        UIFactory.PlaceCentered(label.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-170f, y), new Vector2(560f, 80f));
        var button = UIFactory.Button("Toggle", parent, () => { toggle(); RefreshSettings(); }, out valueLabel, 30);
        UIFactory.PlaceCentered((RectTransform)button.transform, new Vector2(0.5f, 0.5f), new Vector2(290f, y), new Vector2(260f, 64f));
    }

    // "Name   [-] value [+]" row; returns the value label.
    Text StepperRow(Transform parent, string name, float y, Action<int> step)
    {
        var label = UIFactory.Text(name, parent, 30, TextAnchor.MiddleLeft);
        label.text = name;
        UIFactory.PlaceCentered(label.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-170f, y), new Vector2(560f, 64f));
        var minus = UIFactory.Button("Minus", parent, () => { step(-1); RefreshSettings(); }, out var mLabel, 34);
        mLabel.text = "−";
        UIFactory.PlaceCentered((RectTransform)minus.transform, new Vector2(0.5f, 0.5f), new Vector2(192f, y), new Vector2(64f, 64f));
        var value = UIFactory.Text("Value", parent, 30, TextAnchor.MiddleCenter);
        UIFactory.PlaceCentered(value.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(290f, y), new Vector2(120f, 64f));
        var plus = UIFactory.Button("Plus", parent, () => { step(1); RefreshSettings(); }, out var pLabel, 34);
        pLabel.text = "+";
        UIFactory.PlaceCentered((RectTransform)plus.transform, new Vector2(0.5f, 0.5f), new Vector2(388f, y), new Vector2(64f, 64f));
        return value;
    }

    static float StepMultiplier(float value, int dir) =>
        Mathf.Clamp(Mathf.Round(value / MultiplierStep + dir) * MultiplierStep, MinMultiplier, MaxMultiplier);

    void RefreshSettings()
    {
        sensitivityValue.text = $"x{GameSettings.MouseSensitivity:0.##}";
        zoomValue.text = $"x{GameSettings.ZoomSpeed:0.##}";
        volumeValue.text = $"{Mathf.RoundToInt(GameSettings.MasterVolume * 100f)}%";
        followLabel.text = GameSettings.CameraFollow ? "Вкл" : "Выкл";
        fullscreenLabel.text = Screen.fullScreen ? "Вкл" : "Выкл";
    }

    void ShowSettings(bool show)
    {
        if (show) RefreshSettings();
        settingsMenu.SetActive(show);
    }

    public bool SettingsOpen => settingsMenu != null && settingsMenu.activeSelf;

    public void CloseSettings() => ShowSettings(false);

    // ---------- Showing ----------

    // incompatibleSave: there is a save file from another version of the game — it can't be
    // continued, "Новая игра" replaces it.
    public void ShowMainMenu(bool hasSave, bool incompatibleSave = false)
    {
        continueButton.interactable = hasSave;
        if (hasSave && SaveSystem.TryGetInfo(out var info))
        {
            var t = TimeSpan.FromSeconds(info.gameTime);
            string when = info.savedAt.Year > 2000 ? $" · {info.savedAt:dd.MM HH:mm}" : "";
            string level = info.level > 0 ? $"Ур. {info.level} · " : "";
            continueLabel.text = $"Продолжить\n<size=20>{level}в игре {(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}{when}</size>";
        }
        else continueLabel.text = "Продолжить\n<size=20>нет сохранения</size>";
        saveNote.text = incompatibleSave
            ? "<color=#ffb060>Сохранение от старой версии игры несовместимо — начните новую игру.</color>"
            : "";
        if (backdrop == null && game.ants != null && game.anthillSettings != null)
            backdrop = MenuBackdrop.Create(transform, game.ants, game.anthillSettings);
        if (backdrop != null) backdrop.Show();
        mainMenu.SetActive(true);
    }

    public void HideMainMenu()
    {
        mainMenu.SetActive(false);
        confirmDialog.SetActive(false);
        if (backdrop != null) backdrop.Hide();
    }

    public void SetPauseMenuVisible(bool visible)
    {
        if (pauseMenu != null) pauseMenu.SetActive(visible);
        if (!visible && settingsMenu != null) settingsMenu.SetActive(false);
    }
}
