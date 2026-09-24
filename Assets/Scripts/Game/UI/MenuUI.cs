using UnityEngine;
using UnityEngine.UI;

// Main menu (shown on scene load) and the Esc pause menu.
public class MenuUI : MonoBehaviour
{
    public GameManager game;

    GameObject mainMenu;
    GameObject pauseMenu;
    GameObject settingsMenu;
    Button continueButton;
    Text saveNote;
    Text sensitivityValue, zoomValue, followLabel;

    void Awake()
    {
        var root = UIFactory.Canvas("MenuCanvas", transform, 10);

        var bg = UIFactory.Image("MainMenu", root, new Color(0.05f, 0.06f, 0.08f, 0.85f));
        UIFactory.Stretch(bg.rectTransform);
        mainMenu = bg.gameObject;
        var title = UIFactory.Text("Title", bg.transform, 80, TextAnchor.MiddleCenter);
        title.text = "<b>ГРУЗОВИК ПРОТИВ МУРАВЬЁВ</b>";
        UIFactory.PlaceCentered(title.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 220f), new Vector2(1400f, 120f));

        continueButton = UIFactory.Button("Continue", bg.transform, () => game.ContinueGame(), out var cLabel, 34);
        cLabel.text = "Продолжить";
        UIFactory.PlaceCentered((RectTransform)continueButton.transform, new Vector2(0.5f, 0.5f), new Vector2(0f, 40f), new Vector2(420f, 80f));

        var newGame = UIFactory.Button("NewGame", bg.transform, () => game.NewGame(), out var nLabel, 34);
        nLabel.text = "Новая игра";
        UIFactory.PlaceCentered((RectTransform)newGame.transform, new Vector2(0.5f, 0.5f), new Vector2(0f, -60f), new Vector2(420f, 80f));

        var mSettings = UIFactory.Button("Settings", bg.transform, () => ShowSettings(true), out var msLabel, 34);
        msLabel.text = "Настройки";
        UIFactory.PlaceCentered((RectTransform)mSettings.transform, new Vector2(0.5f, 0.5f), new Vector2(0f, -160f), new Vector2(420f, 80f));

        saveNote = UIFactory.Text("Note", bg.transform, 20, TextAnchor.MiddleCenter);
        UIFactory.PlaceCentered(saveNote.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -240f), new Vector2(1000f, 60f));

        var dim = UIFactory.Image("PauseMenu", root, new Color(0f, 0f, 0f, 0.6f));
        UIFactory.Stretch(dim.rectTransform);
        pauseMenu = dim.gameObject;
        var pTitle = UIFactory.Text("Title", dim.transform, 64, TextAnchor.MiddleCenter);
        pTitle.text = "<b>ПАУЗА</b>";
        UIFactory.PlaceCentered(pTitle.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 160f), new Vector2(800f, 100f));
        var resume = UIFactory.Button("Resume", dim.transform, () => game.SetPause(PauseReason.Escape, false), out var rLabel, 32);
        rLabel.text = "Продолжить (Esc)";
        UIFactory.PlaceCentered((RectTransform)resume.transform, new Vector2(0.5f, 0.5f), new Vector2(0f, 30f), new Vector2(420f, 76f));
        var pSettings = UIFactory.Button("Settings", dim.transform, () => ShowSettings(true), out var psLabel, 32);
        psLabel.text = "Настройки";
        UIFactory.PlaceCentered((RectTransform)pSettings.transform, new Vector2(0.5f, 0.5f), new Vector2(0f, -70f), new Vector2(420f, 76f));
        var quit = UIFactory.Button("QuitToMenu", dim.transform, () => game.QuitToMenu(), out var qLabel, 32);
        qLabel.text = "Выйти в меню";
        UIFactory.PlaceCentered((RectTransform)quit.transform, new Vector2(0.5f, 0.5f), new Vector2(0f, -170f), new Vector2(420f, 76f));

        BuildSettings(root);

        mainMenu.SetActive(false);
        pauseMenu.SetActive(false);
        settingsMenu.SetActive(false);
    }

    // ---------- Settings ----------

    const float MultiplierStep = 0.25f, MinMultiplier = 0.25f, MaxMultiplier = 3f;

    void BuildSettings(Transform root)
    {
        var bg = UIFactory.Image("SettingsMenu", root, new Color(0.05f, 0.06f, 0.08f, 1f));
        UIFactory.Stretch(bg.rectTransform);
        settingsMenu = bg.gameObject;
        var title = UIFactory.Text("Title", bg.transform, 64, TextAnchor.MiddleCenter);
        title.text = "<b>НАСТРОЙКИ</b>";
        UIFactory.PlaceCentered(title.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 260f), new Vector2(800f, 100f));

        sensitivityValue = StepperRow(bg.transform, "Чувствительность мыши", 120f,
            d => GameSettings.MouseSensitivity = StepMultiplier(GameSettings.MouseSensitivity, d));
        zoomValue = StepperRow(bg.transform, "Скорость зума", 20f,
            d => GameSettings.ZoomSpeed = StepMultiplier(GameSettings.ZoomSpeed, d));

        var followName = UIFactory.Text("FollowName", bg.transform, 30, TextAnchor.MiddleLeft);
        followName.text = "Камера следует за грузовиком\n<size=20>(через 10 с без движения мыши)</size>";
        UIFactory.PlaceCentered(followName.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-170f, -80f), new Vector2(560f, 80f));
        var follow = UIFactory.Button("Follow", bg.transform, () => { GameSettings.CameraFollow = !GameSettings.CameraFollow; RefreshSettings(); }, out followLabel, 30);
        UIFactory.PlaceCentered((RectTransform)follow.transform, new Vector2(0.5f, 0.5f), new Vector2(290f, -80f), new Vector2(260f, 64f));

        var hint = UIFactory.Text("Hint", bg.transform, 20, TextAnchor.MiddleCenter);
        hint.text = "Камера крутится движением мыши. Зажми Alt, чтобы освободить курсор.";
        UIFactory.PlaceCentered(hint.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -170f), new Vector2(1000f, 40f));

        var back = UIFactory.Button("Back", bg.transform, () => ShowSettings(false), out var bLabel, 32);
        bLabel.text = "Назад";
        UIFactory.PlaceCentered((RectTransform)back.transform, new Vector2(0.5f, 0.5f), new Vector2(0f, -260f), new Vector2(420f, 76f));
    }

    // "Name   [-] value [+]" row; returns the value label.
    Text StepperRow(Transform parent, string name, float y, System.Action<int> step)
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
        followLabel.text = GameSettings.CameraFollow ? "Вкл" : "Выкл";
    }

    void ShowSettings(bool show)
    {
        if (show) RefreshSettings();
        settingsMenu.SetActive(show);
    }

    public bool SettingsOpen => settingsMenu != null && settingsMenu.activeSelf;

    public void CloseSettings() => ShowSettings(false);

    // incompatibleSave: there is a save file from another version of the game — it can't be
    // continued, "Новая игра" replaces it.
    public void ShowMainMenu(bool hasSave, bool incompatibleSave = false)
    {
        continueButton.interactable = hasSave;
        saveNote.text = incompatibleSave
            ? "<color=#ffb060>Сохранение от старой версии игры несовместимо — начните новую игру.</color>"
            : "«Новая игра» удаляет сохранение";
        mainMenu.SetActive(true);
    }

    public void HideMainMenu() => mainMenu.SetActive(false);

    public void SetPauseMenuVisible(bool visible)
    {
        if (pauseMenu != null) pauseMenu.SetActive(visible);
        if (!visible && settingsMenu != null) settingsMenu.SetActive(false);
    }
}
