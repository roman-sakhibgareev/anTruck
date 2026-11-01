using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Main menu (shown on scene load, over the living MenuBackdrop) and the Esc pause menu.
// Main menu: Продолжить (the slot saved last, with its level / play time / date), Новая игра and
// Загрузить игру (both open the 3-slot screen), Настройки, Выйти из игры. The pause menu's
// Сохранить / Загрузить use the same slot screen.
public class MenuUI : MonoBehaviour
{
    public GameManager game;

    GameObject mainMenu, pauseMenu, settingsMenu, graphicsMenu, helpMenu, confirmDialog, slotMenu, statsMenu;
    Button continueButton, loadButton, statsButton;
    Text continueLabel, saveNote, confirmText, confirmYesLabel, slotTitle;
    Action confirmAction;
    enum SlotMode { New, Load, Save }
    SlotMode slotMode;
    readonly Button[] slotCards = new Button[SaveSystem.SlotCount];
    readonly Text[] slotLabels = new Text[SaveSystem.SlotCount];
    readonly Button[] slotDeletes = new Button[SaveSystem.SlotCount];
    Text statsLabel, followLabel, fullscreenLabel, resolutionLabel, invertLabel, invertManualLabel;
    Text gfxMasterLabel, gfxShadowsLabel, gfxGrassLabel, gfxAaLabel, gfxStpLabel, gfxSsaoLabel, gfxBloomLabel, gfxBlurLabel, gfxVignetteLabel, gfxFogValue, gfxViewDistValue, gfxDamageNumbersLabel, gfxStreakLabel;
    MenuBackdrop backdrop;

    const float PanelX = 340f;          // centre of the left column
    const float ButtonW = 500f;

    void Awake()
    {
        Sfx.MasterVolume = GameSettings.EffectsVolume;
        Sfx.EngineVolume = GameSettings.EngineVolume;
        var root = UIFactory.Canvas("MenuCanvas", transform, 10);
        BuildMainMenu(root);
        BuildPauseMenu(root);
        BuildSettings(root);
        BuildGraphics(root);
        BuildHelp(root);
        BuildStatsScreen(root);
        BuildSlots(root);
        BuildConfirm(root);

        mainMenu.SetActive(false);
        pauseMenu.SetActive(false);
        settingsMenu.SetActive(false);
        graphicsMenu.SetActive(false);
        helpMenu.SetActive(false);
        statsMenu.SetActive(false);
        slotMenu.SetActive(false);
        confirmDialog.SetActive(false);
    }

    // Left-aligned button in the menu column, y measured from the screen centre.
    Button Menu(string name, Transform parent, string text, Action onClick, float y, float height = 84f, int size = 34)
    {
        var b = SovietUI.Button(name, parent, onClick, out var label, size, false);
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

        // Tall metal plate down the left edge: title banner, buttons, ants. The 3D backdrop shows to its right.
        var strip = SovietUI.SidePanel("Strip", frame.transform);
        strip.color = new Color(1f, 1f, 1f, 0f);   // transparent: the buttons sit straight on the 3D backdrop
        UIFactory.Place(strip.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(-30f, -30f), new Vector2(680f, 30f));

        var banner = SovietUI.RedPlate("TitlePlate", frame.transform);
        UIFactory.PlaceCentered(banner.rectTransform, new Vector2(0f, 0.5f), new Vector2(PanelX, 250f), new Vector2(440f, 160f));
        var title = SovietUI.Label("Title", banner.transform, 84, TextAnchor.MiddleCenter);
        title.text = "anTruck";
        title.lineSpacing = 0.85f;
        UIFactory.Place(title.rectTransform, Vector2.zero, Vector2.one, new Vector2(10f, 10f), new Vector2(-10f, -10f));

        continueButton = Menu("Continue", frame.transform, "", () => game.ContinueLatest(), 70f, 104f);
        continueLabel = continueButton.GetComponentInChildren<Text>();
        Menu("NewGame", frame.transform, "Новая игра", () => ShowSlots(SlotMode.New), -30f, 80f);
        loadButton = Menu("Load", frame.transform, "Загрузить игру", () => ShowSlots(SlotMode.Load), -120f, 80f);
        statsButton = Menu("Stats", frame.transform, "Статистика", ShowStatsFromSave, -210f, 80f);
        Menu("Settings", frame.transform, "Настройки", () => ShowSettings(true), -300f, 80f);
        Menu("Quit", frame.transform, "Выйти из игры", () => game.QuitGame(), -390f, 80f);

        VersionLabel(frame.transform);

        saveNote = SovietUI.Label("Note", frame.transform, 20, TextAnchor.MiddleLeft, false);
        UIFactory.PlaceCentered(saveNote.rectTransform, new Vector2(0f, 0.5f), new Vector2(PanelX, -470f), new Vector2(ButtonW, 70f));

        // Ants walk over the plate and its buttons (a layer above them, same rect as the plate).
        var antArea = new GameObject("AntArea", typeof(RectTransform)).GetComponent<RectTransform>();
        antArea.SetParent(frame.transform, false);
        UIFactory.Place(antArea, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0f), new Vector2(660f, 0f));
        SovietUI.Ants(antArea, 9);
    }

    // Build/version stamp in the bottom-right corner (see BuildInfo).
    static void VersionLabel(Transform parent)
    {
        var v = SovietUI.Label("Version", parent, 20, TextAnchor.LowerRight, false);
        v.text = BuildInfo.Label;
        v.raycastTarget = false;
        UIFactory.Place(v.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-520f, 12f), new Vector2(-16f, 44f));
    }

    // ---------- Confirm dialog ----------

    void Confirm(string title, string detail, string yesText, Action onYes)
    {
        confirmText.text = $"{title}\n<size=26>{detail}</size>";
        confirmYesLabel.text = yesText;
        confirmAction = onYes;
        confirmDialog.SetActive(true);
    }

    void BuildConfirm(Transform root)
    {
        var dim = UIFactory.Image("Confirm", root, SovietUI.Dim);
        UIFactory.Stretch(dim.rectTransform);
        confirmDialog = dim.gameObject;
        var box = SovietUI.LargePanel("Box", dim.transform);
        UIFactory.PlaceCentered(box.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(820f, 380f));
        confirmText = SovietUI.Label("Text", box.transform, 40, TextAnchor.MiddleCenter);
        UIFactory.PlaceCentered(confirmText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 70f), new Vector2(720f, 170f));
        var yes = SovietUI.Button("Yes", box.transform, () => { confirmDialog.SetActive(false); confirmAction?.Invoke(); }, out confirmYesLabel, 32);
        UIFactory.PlaceCentered((RectTransform)yes.transform, new Vector2(0.5f, 0.5f), new Vector2(-190f, -105f), new Vector2(340f, 76f));
        var no = SovietUI.Button("No", box.transform, () => confirmDialog.SetActive(false), out var nLabel, 32);
        nLabel.text = "Отмена";
        UIFactory.PlaceCentered((RectTransform)no.transform, new Vector2(0.5f, 0.5f), new Vector2(190f, -105f), new Vector2(340f, 76f));
        SovietUI.Ants(box.transform, 3);
    }

    // ---------- Slot screen (new game / load / save) ----------

    void BuildSlots(Transform root)
    {
        var bg = UIFactory.Image("SlotMenu", root, SovietUI.Dim);
        UIFactory.Stretch(bg.rectTransform);
        slotMenu = bg.gameObject;
        var plate = SovietUI.LargePanel("Plate", bg.transform);
        UIFactory.PlaceCentered(plate.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1240f, 800f));
        var banner = SovietUI.RedPlate("Banner", plate.transform);
        UIFactory.PlaceCentered(banner.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 320f), new Vector2(760f, 96f));
        slotTitle = SovietUI.Label("Title", banner.transform, 58, TextAnchor.MiddleCenter);
        UIFactory.Stretch(slotTitle.rectTransform);

        for (int i = 0; i < SaveSystem.SlotCount; i++)
        {
            int slot = i + 1;
            float y = 170f - i * 140f;
            slotCards[i] = SovietUI.Button("Slot" + slot, plate.transform, () => OnSlotClicked(slot), out slotLabels[i], 32, false);
            UIFactory.PlaceCentered((RectTransform)slotCards[i].transform, new Vector2(0.5f, 0.5f), new Vector2(-130f, y), new Vector2(800f, 118f));
            slotDeletes[i] = SovietUI.Button("Delete" + slot, plate.transform, () => OnSlotDelete(slot), out var dLabel, 28);
            dLabel.text = "Удалить";
            UIFactory.PlaceCentered((RectTransform)slotDeletes[i].transform, new Vector2(0.5f, 0.5f), new Vector2(430f, y), new Vector2(240f, 118f));
        }

        // New game only: which difficulty the new game starts on.
        difficultyButton = SovietUI.Button("Difficulty", plate.transform, () =>
        {
            newDifficulty = Difficulty.Next(newDifficulty);
            RefreshDifficulty();
        }, out difficultyLabel, 30);
        UIFactory.PlaceCentered((RectTransform)difficultyButton.transform, new Vector2(0.5f, 0.5f), new Vector2(0f, -240f), new Vector2(640f, 66f));

        var back = SovietUI.Button("Back", plate.transform, () => slotMenu.SetActive(false), out var bLabel, 32);
        bLabel.text = "Назад";
        UIFactory.PlaceCentered((RectTransform)back.transform, new Vector2(0.5f, 0.5f), new Vector2(0f, -320f), new Vector2(420f, 76f));
        SovietUI.Ants(plate.transform, 6);
    }

    Button difficultyButton;
    Text difficultyLabel;
    GameDifficulty newDifficulty = GameDifficulty.Standard;

    void RefreshDifficulty() => difficultyLabel.text = $"Сложность:  {SovietUI.Rich.Hi(Difficulty.Name(newDifficulty))}";

    void ShowSlots(SlotMode mode)
    {
        slotMode = mode;
        slotTitle.text = mode == SlotMode.New ? "НОВАЯ ИГРА" : mode == SlotMode.Load ? "ЗАГРУЗИТЬ ИГРУ" : "СОХРАНИТЬ ИГРУ";
        RefreshSlots();
        RefreshDifficulty();
        difficultyButton.gameObject.SetActive(mode == SlotMode.New);
        slotMenu.SetActive(true);
    }

    void RefreshSlots()
    {
        for (int i = 0; i < SaveSystem.SlotCount; i++)
        {
            int slot = i + 1;
            var state = SaveSystem.GetState(slot);
            string mark = slot == SaveSystem.CurrentSlot && game.IsStarted ? "  " + SovietUI.Rich.Hi("● текущий") : "";
            string detail;
            if (state == SaveSystem.SlotState.Valid && SaveSystem.TryGetInfo(slot, out var info))
            {
                var t = TimeSpan.FromSeconds(info.gameTime);
                string when = info.savedAt.Year > 2000 ? $" · {info.savedAt:dd.MM.yyyy HH:mm}" : "";
                string level = info.level > 0 ? $"Ур. {info.level} · " : "";
                detail = $"{level}{Difficulty.Name(info.difficulty)} · в игре {(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}{when}";
            }
            else if (state == SaveSystem.SlotState.Incompatible) detail = SovietUI.Rich.Hi("сохранение от другой версии игры");
            else detail = "пусто";
            slotLabels[i].text = $"Слот {slot}{mark}\n<size=22>{detail}</size>";
            // Loading needs a valid save; new game / save can use any slot.
            slotCards[i].interactable = slotMode != SlotMode.Load || state == SaveSystem.SlotState.Valid;
            slotDeletes[i].gameObject.SetActive(state != SaveSystem.SlotState.Empty);
        }
    }

    void OnSlotClicked(int slot)
    {
        var state = SaveSystem.GetState(slot);
        switch (slotMode)
        {
            case SlotMode.New:
                if (state == SaveSystem.SlotState.Empty) game.NewGame(slot, newDifficulty);
                else Confirm("Начать новую игру?", $"Сохранение в слоте {slot} будет заменено.", "Заменить и начать", () => game.NewGame(slot, newDifficulty));
                break;
            case SlotMode.Load:
                if (game.IsStarted)
                    Confirm("Загрузить игру?", "Несохранённый прогресс будет потерян.", "Загрузить", () => game.LoadSlot(slot));
                else game.ContinueGame(slot);
                break;
            case SlotMode.Save:
                if (state == SaveSystem.SlotState.Empty || slot == SaveSystem.CurrentSlot) SaveTo(slot);
                else Confirm("Перезаписать слот?", $"Сохранение в слоте {slot} будет заменено.", "Перезаписать", () => SaveTo(slot));
                break;
        }
    }

    void SaveTo(int slot)
    {
        game.SaveToSlot(slot);
        RefreshSlots();
    }

    void OnSlotDelete(int slot)
    {
        Confirm("Удалить сохранение?", $"Слот {slot} будет очищен без возможности восстановления.", "Удалить", () =>
        {
            // The running game's slot would just be rewritten by the next autosave.
            if (game.IsStarted && slot == SaveSystem.CurrentSlot)
            {
                game.ui.ShowToast("Это слот текущей игры: сохраните в другой слот или выйдите в меню");
                return;
            }
            SaveSystem.Delete(slot);
            RefreshSlots();
            RefreshMainButtons();
        });
    }

    // ---------- Pause menu ----------

    void BuildPauseMenu(Transform root)
    {
        var dim = UIFactory.Image("PauseMenu", root, SovietUI.Dim);
        UIFactory.Stretch(dim.rectTransform);
        pauseMenu = dim.gameObject;
        VersionLabel(dim.transform);

        // Central metal plate with the buttons; the ants live on it.
        var plate = SovietUI.Panel("Plate", dim.transform);
        UIFactory.PlaceCentered(plate.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 15f), new Vector2(610f, 820f));
        var banner = SovietUI.RedPlate("Banner", plate.transform);
        UIFactory.PlaceCentered(banner.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 345f), new Vector2(470f, 92f));
        var pTitle = SovietUI.Label("Title", banner.transform, 58, TextAnchor.MiddleCenter);
        pTitle.text = "ПАУЗА";
        UIFactory.Stretch(pTitle.rectTransform);
        pauseDifficulty = SovietUI.Label("Difficulty", plate.transform, 24, TextAnchor.MiddleCenter, false);
        UIFactory.PlaceCentered(pauseDifficulty.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 283f), new Vector2(470f, 30f));

        PauseButton(plate.transform, "Продолжить (Esc)", () => game.SetPause(PauseReason.Escape, false), 230f);
        PauseButton(plate.transform, "Сохранить игру", () => ShowSlots(SlotMode.Save), 160f);
        PauseButton(plate.transform, "Загрузить игру", () => ShowSlots(SlotMode.Load), 90f);
        PauseButton(plate.transform, "Карточки (C)", () => CardsPanel.Instance?.Show(game.LocalTruck.Stats.Picks, "КАРТОЧКИ ГРУЗОВИКА", false), 20f);
        PauseButton(plate.transform, "Статистика", () => ShowStats(game.Stats, game.GameTime, $"Текущая игра · {Difficulty.Name(Difficulty.Current)}"), -50f);
        PauseButton(plate.transform, "Настройки", () => ShowSettings(true), -120f);
        PauseButton(plate.transform, "Помощь", () => helpMenu.SetActive(true), -190f);
        PauseButton(plate.transform, "Выйти в меню", () => game.QuitToMenu(), -260f);
        PauseButton(plate.transform, "Выйти из игры", () => game.QuitGame(), -330f);
        SovietUI.Ants(plate.transform, 7);

        // Small panel, top right: which mounted weapons go manual when T is pressed.
        var panel = SovietUI.Slab("ManualWeapons", dim.transform);
        manualPanel = panel.rectTransform;
        UIFactory.PlaceCentered(manualPanel, new Vector2(1f, 1f), new Vector2(-250f, -150f), new Vector2(460f, 260f));
        var head = SovietUI.Label("Title", panel.transform, 26, TextAnchor.MiddleCenter);
        head.text = "Режим оружия (в ручном режиме T)";
        UIFactory.PlaceCentered(head.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -30f), new Vector2(430f, 44f));

        // Below it: bullets damaging the player's own base walls, gate and towers.
        var ff = SovietUI.Button("FriendlyFire", dim.transform, () => { }, out var ffLabel, 24);
        void SetFf() => ffLabel.text = $"Огонь по своей базе:  {(ProjectileSystem.FriendlyFire ? SovietUI.Rich.Hi("ВКЛ") : "выкл")}";
        ff.onClick.AddListener(() => { ProjectileSystem.FriendlyFire = !ProjectileSystem.FriendlyFire; SetFf(); });
        SetFf();
        UIFactory.PlaceCentered((RectTransform)ff.transform, new Vector2(1f, 1f), new Vector2(-250f, -380f), new Vector2(460f, 56f));
    }

    Text pauseDifficulty;
    RectTransform manualPanel;
    readonly List<GameObject> manualRows = new List<GameObject>();

    // One switch per mount of the local truck; rebuilt each time the pause menu opens.
    void RefreshManualPanel()
    {
        foreach (var row in manualRows) Destroy(row);
        manualRows.Clear();
        var weapons = game != null && game.LocalTruck != null ? game.LocalTruck.Weapons : null;
        int count = weapons != null ? weapons.MountCount : 0;
        manualPanel.sizeDelta = new Vector2(460f, 66f + Mathf.Max(1, count) * 60f);
        if (count == 0) return;
        for (int i = 0; i < count; i++)
        {
            int mount = i;
            var def = weapons.GetSlot(i).weapon;
            string name = def != null ? def.displayName : "пусто";
            var b = SovietUI.Button("Mount" + i, manualPanel, () => { }, out var label, 24);
            void Set()
            {
                bool on = weapons.IsManualMountOf(mount);
                label.text = $"{mount + 1}. {name}:  режим — {(on ? SovietUI.Rich.Hi("РУЧНОЙ") : "АВТО")}";
            }
            b.onClick.AddListener(() => { weapons.SetManualMountOf(mount, !weapons.IsManualMountOf(mount)); Set(); });
            Set();
            UIFactory.PlaceCentered((RectTransform)b.transform, new Vector2(0.5f, 1f), new Vector2(0f, -78f - i * 60f), new Vector2(420f, 52f));
            manualRows.Add(b.gameObject);
        }
    }

    void PauseButton(Transform parent, string text, Action onClick, float y)
    {
        var b = SovietUI.Button(text, parent, onClick, out var label, 34);
        label.text = text;
        UIFactory.PlaceCentered((RectTransform)b.transform, new Vector2(0.5f, 0.5f), new Vector2(0f, y), new Vector2(480f, 64f));
    }

    // ---------- Settings ----------

    const float MultiplierStep = 0.25f, MinMultiplier = 0.25f, MaxMultiplier = 3f;

    void BuildSettings(Transform root)
    {
        var bg = UIFactory.Image("SettingsMenu", root, SovietUI.Dim);
        UIFactory.Stretch(bg.rectTransform);
        settingsMenu = bg.gameObject;
        var plate = SovietUI.LargePanel("Plate", bg.transform);
        UIFactory.PlaceCentered(plate.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1160f, 960f));
        var banner = SovietUI.RedPlate("Banner", plate.transform);
        UIFactory.PlaceCentered(banner.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 416f), new Vector2(620f, 84f));
        var title = SovietUI.Label("Title", banner.transform, 54, TextAnchor.MiddleCenter);
        title.text = "НАСТРОЙКИ";
        UIFactory.Stretch(title.rectTransform);
        var t = plate.transform;

        const float pitch = 49f;
        float y = 276f;
        Func<float, string> mult = v => $"x{v:0.##}";
        Func<float, string> percent = v => $"{Mathf.RoundToInt(v * 100f)}%";
        SliderRow(t, "Чувствительность (обзор)", y, MinMultiplier, MaxMultiplier, MultiplierStep,
            () => GameSettings.MouseSensitivity, v => GameSettings.MouseSensitivity = v, mult);
        SliderRow(t, "Чувствительность (ручной огонь)", y -= pitch, MinMultiplier, MaxMultiplier, MultiplierStep,
            () => GameSettings.MouseSensitivityManual, v => GameSettings.MouseSensitivityManual = v, mult);
        SliderRow(t, "Скорость зума", y -= pitch, MinMultiplier, MaxMultiplier, MultiplierStep,
            () => GameSettings.ZoomSpeed, v => GameSettings.ZoomSpeed = v, mult);
        SliderRow(t, "Громкость эффектов", y -= pitch, 0f, 1f, 0.01f,
            () => GameSettings.EffectsVolume,
            v => { GameSettings.EffectsVolume = v; Sfx.MasterVolume = v; }, percent);
        SliderRow(t, "Громкость двигателя", y -= pitch, 0f, 1f, 0.01f,
            () => GameSettings.EngineVolume,
            v => { GameSettings.EngineVolume = v; Sfx.EngineVolume = v; }, percent);
        SliderRow(t, "Громкость музыки", y -= pitch, 0f, 1f, 0.01f,
            () => GameSettings.MusicVolume,
            v => { GameSettings.MusicVolume = v; MusicManager.Volume = v; }, percent);
        SliderRow(t, "Размер интерфейса", y -= pitch, GameSettings.MinUiScale, GameSettings.MaxUiScale, 0.1f,
            () => GameSettings.UiScale, v => GameSettings.UiScale = v, percent, true);

        ToggleRow(t, "Статистика (верх справа, клавиша I)", y -= pitch,
            () => GameSettings.StatsPanel = (GameSettings.StatsPanel + 1) % 3, out statsLabel);
        ToggleRow(t, "Камера следует за грузовиком\n<size=20>(через 10 с без движения мыши)</size>", y -= pitch,
            () => GameSettings.CameraFollow = !GameSettings.CameraFollow, out followLabel);
        ToggleRow(t, "Инвертировать вертикаль (обзор)", y -= pitch,
            () => GameSettings.InvertVertical = !GameSettings.InvertVertical, out invertLabel);
        ToggleRow(t, "Инвертировать вертикаль (ручной огонь)", y -= pitch,
            () => GameSettings.InvertVerticalManual = !GameSettings.InvertVerticalManual, out invertManualLabel);
        ToggleRow(t, "Полный экран", y -= pitch, () => { ScreenSetup.ToggleFullscreen(); RefreshScreenLater(); }, out fullscreenLabel);
        ResolutionDropdown(t, "Разрешение экрана", y -= pitch);

        var hint = SovietUI.Label("Hint", t, 20, TextAnchor.MiddleCenter, false);
        hint.text = "Камера крутится движением мыши. Зажми Alt, чтобы освободить курсор.";
        UIFactory.PlaceCentered(hint.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, y - 56f), new Vector2(1000f, 36f));

        var gfx = SovietUI.Button("Graphics", t, () => ShowGraphics(true), out var gLabel, 32);
        gLabel.text = "Графика";
        UIFactory.PlaceCentered((RectTransform)gfx.transform, new Vector2(0.5f, 0.5f), new Vector2(-230f, y - 124f), new Vector2(420f, 70f));
        var back = SovietUI.Button("Back", t, () => ShowSettings(false), out var bLabel, 32);
        bLabel.text = "Назад";
        UIFactory.PlaceCentered((RectTransform)back.transform, new Vector2(0.5f, 0.5f), new Vector2(230f, y - 124f), new Vector2(420f, 70f));
        SovietUI.Ants(t, 6);
    }

    // ---------- Help page: every key binding (moved here from the old always-on HUD line) ----------

    static readonly string HelpDriving =
        SovietUI.Rich.Hi("Езда") + "\n" +
        "WASD / стрелки — езда\nSpace — ручник\nF — поставить на колёса\nR / Enter — возрождение\n" +
        "H — фары\nX — ночное видение (куплено в гараже)\nE — действие (гараж, отцепить)\nВорота базы и ангара открываются сами издалека, если рядом нет врагов\nМышь — камера (Alt — курсор)\nКолесо — зум\nИгровой автомат на базе: подъехать, E — открыть, Enter — крутить (50 био)\n";
    static readonly string HelpCombat =
        SovietUI.Rich.Hi("Бой") + "\n" +
        "R — досрочная перезарядка магазинов (ракетные установки)\nT — ручной огонь (ЛКМ — выстрел)\nЛента патронов (4 слота на орудие) настраивается в гараже\nTab — сменить цель (ближайшая → следующая)\nCtrl+1 / Ctrl+2 / Ctrl+3 — режим автоприцела: ближайший / самый жирный / слабый\n1 / 2 / 3 — выбор карты на экранах улучшений\n(красная — огонь, зелёная — мобильность, синяя — защита)\nУмения (покупка в гараже): Z — шипы, V — ледяная волна, G — гром, B — нитро, N — огненная волна\nВсегда доступны: Y — ремонт дефектов кузова (только стоя; улучшается в гараже), U — вытащить застрявший грузовик (5 с)";
    static readonly string HelpInterface =
        SovietUI.Rich.Hi("Интерфейс") + "\n" +
        "M — карта (колесо / + − — масштаб, ЛКМ-перетаскивание — сдвиг, Home — к грузовику)\nI — панель статистики\nC — мои карточки\nJ — показать / скрыть задание\nK — пуск ракеты с базы: выбор цели на карте (нужны штаб и боеголовка; ЛКМ — цель, кнопка ПУСК)\nГараж: колесо над списком — прокрутка\nEsc — пауза";
    // Shown only when the developer tools are on (DevMode: Editor, Development build or -dev).
    static readonly string HelpDebug =
        "\n" + SovietUI.Rich.Hi("Отладка") + "\n" +
        "F1 — меню отладки\nF2 — скорость времени\nF3 — настройка езды\nF4 — замедление времени (x2, x5, x10)\nF5 — координаты машины";

    void BuildHelp(Transform root)
    {
        var bg = UIFactory.Image("HelpMenu", root, SovietUI.Dim);
        UIFactory.Stretch(bg.rectTransform);
        helpMenu = bg.gameObject;
        var plate = SovietUI.LargePanel("Plate", bg.transform);
        UIFactory.PlaceCentered(plate.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1680f, 860f));
        var banner = SovietUI.RedPlate("Banner", plate.transform);
        UIFactory.PlaceCentered(banner.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 366f), new Vector2(620f, 84f));
        var title = SovietUI.Label("Title", banner.transform, 54, TextAnchor.MiddleCenter);
        title.text = "ПОМОЩЬ";
        UIFactory.Stretch(title.rectTransform);
        var t = plate.transform;

        void Column(string name, string text, float x, float y, float h)
        {
            var l = SovietUI.Label(name, t, 24, TextAnchor.UpperLeft, false);
            l.text = text;
            l.horizontalOverflow = HorizontalWrapMode.Wrap;
            UIFactory.PlaceCentered(l.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(x, y), new Vector2(520f, h));
        }
        // Three columns (the combat page grew with the skill keys).
        Column("Driving", HelpDriving, -560f, -10f, 640f);
        Column("Combat", HelpCombat, 0f, -10f, 640f);
        Column("Interface", DevMode.Enabled ? HelpInterface + HelpDebug : HelpInterface, 560f, -10f, 640f);

        var back = SovietUI.Button("Back", t, () => helpMenu.SetActive(false), out var bLabel, 32);
        bLabel.text = "Назад";
        UIFactory.PlaceCentered((RectTransform)back.transform, new Vector2(0.5f, 0.5f), new Vector2(0f, -360f), new Vector2(420f, 70f));
        SovietUI.Ants(t, 6);
    }

    // ---------- Stats page (lifetime totals kept in the save: WorldStats, see STATS_SCREEN.md) ----------

    Text statsTotals, statsKills, statsSource;

    void BuildStatsScreen(Transform root)
    {
        var bg = UIFactory.Image("StatsMenu", root, SovietUI.Dim);
        UIFactory.Stretch(bg.rectTransform);
        statsMenu = bg.gameObject;
        var plate = SovietUI.LargePanel("Plate", bg.transform);
        UIFactory.PlaceCentered(plate.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1160f, 860f));
        var banner = SovietUI.RedPlate("Banner", plate.transform);
        UIFactory.PlaceCentered(banner.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 366f), new Vector2(620f, 84f));
        var title = SovietUI.Label("Title", banner.transform, 54, TextAnchor.MiddleCenter);
        title.text = "СТАТИСТИКА";
        UIFactory.Stretch(title.rectTransform);
        var t = plate.transform;

        statsSource = SovietUI.Label("Source", t, 22, TextAnchor.MiddleCenter, false);
        UIFactory.PlaceCentered(statsSource.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 300f), new Vector2(1000f, 36f));
        statsTotals = SovietUI.Label("Totals", t, 28, TextAnchor.UpperLeft, false);
        statsTotals.horizontalOverflow = HorizontalWrapMode.Wrap;
        UIFactory.PlaceCentered(statsTotals.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-290f, 20f), new Vector2(520f, 560f));
        statsKills = SovietUI.Label("Kills", t, 28, TextAnchor.UpperLeft, false);
        statsKills.horizontalOverflow = HorizontalWrapMode.Wrap;
        UIFactory.PlaceCentered(statsKills.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(290f, 20f), new Vector2(520f, 560f));

        var back = SovietUI.Button("Back", t, () => statsMenu.SetActive(false), out var bLabel, 32);
        bLabel.text = "Назад";
        UIFactory.PlaceCentered((RectTransform)back.transform, new Vector2(0.5f, 0.5f), new Vector2(0f, -360f), new Vector2(420f, 70f));
        SovietUI.Ants(t, 6);
    }

    // Main menu: totals of the slot that Continue would load.
    void ShowStatsFromSave()
    {
        int slot = SaveSystem.LatestSlot();
        if (slot == 0 || !SaveSystem.TryLoad(slot, out SaveData data)) return;
        ShowStats(data.stats ?? new WorldStats(), data.gameTime, $"Слот {slot} · {Difficulty.Name(data.difficulty)}");
    }

    static string Dur(float seconds)
    {
        var d = TimeSpan.FromSeconds(seconds);
        return $"{(int)d.TotalHours}:{d.Minutes:00}:{d.Seconds:00}";
    }

    void ShowStats(WorldStats s, float gameTime, string source)
    {
        statsSource.text = source;
        string Row(string name, string value) => $"{name}: {SovietUI.Rich.Hi(value)}\n";
        statsTotals.text =
            Row("Времени в игре", Dur(gameTime)) +
            Row("Смертей", s.deaths.ToString()) +
            Row("Лучший заезд", Dur(s.longestLife)) +
            Row("Высший уровень", Mathf.Max(1, s.bestLevel).ToString()) +
            Row("Лучшая серия убийств", Mathf.Max(0, s.bestStreak).ToString()) +
            Row("Проехано", s.distanceM >= 1000f ? $"{s.distanceM / 1000f:0.0} км" : $"{s.distanceM:0} м") +
            Row("Собрано биомассы", s.bioCollected.ToString("N0")) +
            Row("Собрано опыта", s.xpCollected.ToString("N0")) +
            Row("Королев убито", s.queensKilled.ToString());
        var sb = new System.Text.StringBuilder();
        sb.Append($"Убито муравьёв: {SovietUI.Rich.Hi(s.antsKilled.ToString("N0"))}\n\n");
        for (int i = 0; i < AntRole.Count; i++)
        {
            int n = s.KillsOf(i);
            if (n <= 0) continue;
            var role = game.ants != null ? game.ants.Role((AntRoleType)i) : null;
            string name = role != null && !string.IsNullOrEmpty(role.displayName) ? role.displayName : ((AntRoleType)i).ToString();
            sb.Append($"{name}: {n:N0}\n");
        }
        statsKills.text = sb.ToString();
        statsMenu.SetActive(true);
    }

    // ---------- Graphics page (see GraphicsApplier / Docs/Design/GRAPHICS_OPTIONS.md) ----------

    static readonly string[] ShadowNames = { "Низкие", "Средние", "Высокие" };
    static readonly string[] GrassNames = { "Выкл", "Низкая", "Средняя", "Высокая", "Ультра" };
    static readonly string[] AaNames = { "Выкл", "SMAA", "TAA" };

    void BuildGraphics(Transform root)
    {
        var bg = UIFactory.Image("GraphicsMenu", root, SovietUI.Dim);
        UIFactory.Stretch(bg.rectTransform);
        graphicsMenu = bg.gameObject;
        var plate = SovietUI.LargePanel("Plate", bg.transform);
        UIFactory.PlaceCentered(plate.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1160f, 900f));
        var banner = SovietUI.RedPlate("Banner", plate.transform);
        UIFactory.PlaceCentered(banner.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 376f), new Vector2(620f, 84f));
        var title = SovietUI.Label("Title", banner.transform, 54, TextAnchor.MiddleCenter);
        title.text = "ГРАФИКА";
        UIFactory.Stretch(title.rectTransform);
        var t = plate.transform;

        const float pitch = 43f;
        float y = 334f;
        ToggleRow(t, "Улучшенная графика (общий выключатель)", y, () => GameSettings.GfxEnhanced = !GameSettings.GfxEnhanced, out gfxMasterLabel);
        ToggleRow(t, "Тени (дальность)", y -= pitch, () => GameSettings.ShadowQuality = (GameSettings.ShadowQuality + 1) % (GameSettings.MaxShadowQuality + 1), out gfxShadowsLabel);
        ToggleRow(t, "Трава (дальность и густота)", y -= pitch, () => GameSettings.GrassQuality = (GameSettings.GrassQuality + 1) % (GameSettings.MaxGrassQuality + 1), out gfxGrassLabel);
        ToggleRow(t, "Сглаживание", y -= pitch, () => GameSettings.AntiAliasing = (GameSettings.AntiAliasing + 1) % (GameSettings.MaxAntiAliasing + 1), out gfxAaLabel);
        ToggleRow(t, "Апскейлер STP", y -= pitch, () => GameSettings.UpscalerStp = !GameSettings.UpscalerStp, out gfxStpLabel);
        ToggleRow(t, "Затенение углов (SSAO)", y -= pitch, () => GameSettings.Ssao = !GameSettings.Ssao, out gfxSsaoLabel);
        ToggleRow(t, "Свечение (Bloom)", y -= pitch, () => GameSettings.Bloom = !GameSettings.Bloom, out gfxBloomLabel);
        ToggleRow(t, "Размытие движения", y -= pitch, () => GameSettings.MotionBlur = !GameSettings.MotionBlur, out gfxBlurLabel);
        ToggleRow(t, "Виньетка", y -= pitch, () => GameSettings.Vignette = !GameSettings.Vignette, out gfxVignetteLabel);
        gfxFogValue = StepperRow(t, "Туман и дымка", y -= pitch, d => GameSettings.FogHalves += d);
        gfxViewDistValue = StepperRow(t, "Дальность видимости днём", y -= pitch, d => GameSettings.ViewDistHalves += d);
        ToggleRow(t, "Цифры урона", y -= pitch, () => GameSettings.DamageNumbers = !GameSettings.DamageNumbers, out gfxDamageNumbersLabel);
        ToggleRow(t, "Серия убийств", y -= pitch, () => GameSettings.KillStreakHud = !GameSettings.KillStreakHud, out gfxStreakLabel);
        SliderRow(t, "Дальность видимости врагов", y -= pitch, GameSettings.MinAntView, GameSettings.MaxAntView, 1f,
            () => GameSettings.AntViewRaw, v => GameSettings.AntViewRaw = Mathf.RoundToInt(v), v => $"x{Mathf.RoundToInt(v)}");

        var hint = SovietUI.Label("Hint", t, 20, TextAnchor.MiddleCenter, false);
        hint.text = "Стиль PS1 всегда включён: фиксированное разрешение, без сглаживания, свечения и размытия.";
        UIFactory.PlaceCentered(hint.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, y - 56f), new Vector2(1060f, 36f));

        var back = SovietUI.Button("Back", t, () => ShowGraphics(false), out var bLabel, 32);
        bLabel.text = "Назад";
        UIFactory.PlaceCentered((RectTransform)back.transform, new Vector2(0.5f, 0.5f), new Vector2(0f, y - 124f), new Vector2(420f, 70f));
    }

    void ShowGraphics(bool show)
    {
        if (show) RefreshSettings();
        graphicsMenu.SetActive(show);
    }

    void ToggleRow(Transform parent, string name, float y, Action toggle, out Text valueLabel)
    {
        var label = SovietUI.Label("Name", parent, 28, TextAnchor.MiddleLeft);
        label.text = name;
        UIFactory.PlaceCentered(label.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-170f, y), new Vector2(560f, 60f));
        var button = SovietUI.Button("Toggle", parent, () => { toggle(); RefreshSettings(); }, out valueLabel, 28);
        UIFactory.PlaceCentered((RectTransform)button.transform, new Vector2(0.5f, 0.5f), new Vector2(290f, y), new Vector2(260f, 54f));
    }

    GameObject resolutionList;

    // Screen.SetResolution takes effect a frame or two later; refresh the labels once it has.
    void RefreshScreenLater() { StartCoroutine(RefreshScreenRoutine()); }
    System.Collections.IEnumerator RefreshScreenRoutine()
    {
        for (int i = 0; i < 4; i++) { yield return null; RefreshSettings(); }
    }

    // "Name   [current v]" row; the button opens a list of monitor resolutions above it.
    void ResolutionDropdown(Transform parent, string name, float y)
    {
        var label = SovietUI.Label("Name", parent, 28, TextAnchor.MiddleLeft);
        label.text = name;
        UIFactory.PlaceCentered(label.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-170f, y), new Vector2(560f, 60f));
        var button = SovietUI.Button("Resolution", parent, () => ToggleResolutionList(parent, y), out resolutionLabel, 28);
        UIFactory.PlaceCentered((RectTransform)button.transform, new Vector2(0.5f, 0.5f), new Vector2(290f, y), new Vector2(260f, 54f));
    }

    void ToggleResolutionList(Transform parent, float rowY)
    {
        if (resolutionList != null) { Destroy(resolutionList); resolutionList = null; return; }
        var list = ScreenSetup.Resolutions();
        list.Reverse();
        const float item = 42f;
        const int maxVisible = 6;
        var box = SovietUI.Panel("ResolutionList", parent);
        resolutionList = box.gameObject;
        float viewH = Mathf.Min(list.Count, maxVisible) * item;
        float h = viewH + 16f;
        UIFactory.PlaceCentered(box.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(290f, rowY + 27f + h * 0.5f), new Vector2(260f, h));

        var viewGo = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D));
        var view = (RectTransform)viewGo.transform;
        view.SetParent(box.transform, false);
        UIFactory.PlaceCentered(view, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(250f, viewH));
        var contentGo = new GameObject("Content", typeof(RectTransform));
        var content = (RectTransform)contentGo.transform;
        content.SetParent(view, false);
        content.anchorMin = new Vector2(0f, 1f); content.anchorMax = new Vector2(1f, 1f); content.pivot = new Vector2(0.5f, 1f);
        content.anchoredPosition = Vector2.zero;
        content.sizeDelta = new Vector2(0f, list.Count * item);
        var scroll = viewGo.AddComponent<ScrollRect>();
        scroll.viewport = view; scroll.content = content;
        scroll.horizontal = false; scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = item;

        for (int i = 0; i < list.Count; i++)
        {
            var r = list[i];
            var b = SovietUI.Button("Res", content, () =>
            {
                Screen.SetResolution(r.x, r.y, Screen.fullScreenMode);
                Destroy(resolutionList); resolutionList = null;
                RefreshScreenLater();
            }, out var l, 26);
            l.text = $"{r.x}x{r.y}";
            UIFactory.PlaceCentered((RectTransform)b.transform, new Vector2(0.5f, 1f), new Vector2(0f, -item * (i + 0.5f)), new Vector2(230f, item - 4f));
        }
        // Start scrolled to the current resolution.
        int cur = list.IndexOf(new Vector2Int(Screen.width, Screen.height));
        if (cur > 0) content.anchoredPosition = new Vector2(0f, Mathf.Clamp(item * cur - viewH * 0.5f, 0f, Mathf.Max(0f, list.Count * item - viewH)));
    }

    // "Name   [-] value [+]" row; returns the value label.
    Text StepperRow(Transform parent, string name, float y, Action<int> step)
    {
        var label = SovietUI.Label(name, parent, 28, TextAnchor.MiddleLeft);
        label.text = name;
        UIFactory.PlaceCentered(label.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-170f, y), new Vector2(560f, 54f));
        var minus = SovietUI.Button("Minus", parent, () => { step(-1); RefreshSettings(); }, out var mLabel, 34);
        mLabel.text = "−";
        UIFactory.PlaceCentered((RectTransform)minus.transform, new Vector2(0.5f, 0.5f), new Vector2(192f, y), new Vector2(56f, 54f));
        var value = SovietUI.Label("Value", parent, 28, TextAnchor.MiddleCenter);
        UIFactory.PlaceCentered(value.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(290f, y), new Vector2(120f, 54f));
        var plus = SovietUI.Button("Plus", parent, () => { step(1); RefreshSettings(); }, out var pLabel, 34);
        pLabel.text = "+";
        UIFactory.PlaceCentered((RectTransform)plus.transform, new Vector2(0.5f, 0.5f), new Vector2(388f, y), new Vector2(56f, 54f));
        return value;
    }

    // "Name   ----o----  value" row. `get` reads the stored setting (used to sync the handle when the
    // page opens), `set` stores it; `format` makes the value text. step snaps the value (0 = free).
    // applyOnRelease: the setting is stored when the handle is let go (UI size rescales the very
    // menu being dragged, so applying live would make the handle run away from the cursor).
    void SliderRow(Transform parent, string name, float y, float min, float max, float step,
        Func<float> get, Action<float> set, Func<float, string> format, bool applyOnRelease = false)
    {
        var label = SovietUI.Label(name, parent, 28, TextAnchor.MiddleLeft);
        label.text = name;
        UIFactory.PlaceCentered(label.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-170f, y), new Vector2(560f, 54f));
        var value = SovietUI.Label("Value", parent, 28, TextAnchor.MiddleCenter);
        UIFactory.PlaceCentered(value.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(410f, y), new Vector2(120f, 54f));

        var go = new GameObject("Slider", typeof(RectTransform), typeof(Slider));
        go.transform.SetParent(parent, false);
        UIFactory.PlaceCentered((RectTransform)go.transform, new Vector2(0.5f, 0.5f), new Vector2(215f, y), new Vector2(250f, 30f));
        // Invisible hit area over the whole row so a click anywhere on it jumps the handle there.
        var hit = UIFactory.Image("Hit", go.transform, new Color(0f, 0f, 0f, 0f));
        UIFactory.Place(hit.rectTransform, Vector2.zero, Vector2.one, new Vector2(-4f, -12f), new Vector2(4f, 12f));
        var track = UIFactory.Image("Track", go.transform, SovietUI.Ink);
        UIFactory.Place(track.rectTransform, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0f, -5f), new Vector2(0f, 5f));
        var fillArea = new GameObject("Fill Area", typeof(RectTransform));
        fillArea.transform.SetParent(go.transform, false);
        UIFactory.Place((RectTransform)fillArea.transform, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0f, -5f), new Vector2(0f, 5f));
        var fill = UIFactory.Image("Fill", fillArea.transform, SovietUI.Amber);
        fill.rectTransform.anchorMin = Vector2.zero;
        fill.rectTransform.anchorMax = new Vector2(0f, 1f);
        fill.rectTransform.offsetMin = fill.rectTransform.offsetMax = Vector2.zero;
        var handleArea = new GameObject("Handle Slide Area", typeof(RectTransform));
        handleArea.transform.SetParent(go.transform, false);
        UIFactory.Place((RectTransform)handleArea.transform, Vector2.zero, Vector2.one, new Vector2(10f, 0f), new Vector2(-10f, 0f));
        var handle = UIFactory.Image("Handle", handleArea.transform, SovietUI.Cream);
        handle.rectTransform.anchorMin = Vector2.zero;
        handle.rectTransform.anchorMax = new Vector2(0f, 1f);
        handle.rectTransform.sizeDelta = new Vector2(20f, 0f);

        var slider = go.GetComponent<Slider>();
        slider.fillRect = fill.rectTransform;
        slider.handleRect = handle.rectTransform;
        slider.targetGraphic = handle;
        slider.direction = Slider.Direction.LeftToRight;
        slider.minValue = min;
        slider.maxValue = max;

        float Snap(float v) => Mathf.Clamp(step > 0f ? Mathf.Round(v / step) * step : v, min, max);
        slider.onValueChanged.AddListener(v =>
        {
            if (syncingSliders) return;
            v = Snap(v);
            value.text = format(v);
            if (!applyOnRelease) set(v);
        });
        if (applyOnRelease)
        {
            var trig = go.AddComponent<UnityEngine.EventSystems.EventTrigger>();
            var up = new UnityEngine.EventSystems.EventTrigger.Entry { eventID = UnityEngine.EventSystems.EventTriggerType.PointerUp };
            up.callback.AddListener(_ => { set(Snap(slider.value)); RefreshSettings(); });
            trig.triggers.Add(up);
        }
        sliderSyncs.Add(() =>
        {
            syncingSliders = true;
            slider.value = get();
            syncingSliders = false;
            value.text = format(get());
        });
    }

    bool syncingSliders;
    readonly List<Action> sliderSyncs = new List<Action>();

    void RefreshSettings()
    {
        statsLabel.text = GameUI.StatsModeName(GameSettings.StatsPanel);
        foreach (var sync in sliderSyncs) sync();
        followLabel.text = GameSettings.CameraFollow ? "Вкл" : "Выкл";
        invertManualLabel.text = GameSettings.InvertVerticalManual ? "Вкл" : "Выкл";
        invertLabel.text = GameSettings.InvertVertical ? "Вкл" : "Выкл";
        fullscreenLabel.text = Screen.fullScreenMode != FullScreenMode.Windowed ? "Вкл" : "Выкл";
        resolutionLabel.text = $"{Screen.width}x{Screen.height}";

        string OnOff(bool v) => v ? "Вкл" : "Выкл";
        gfxMasterLabel.text = OnOff(GameSettings.GfxEnhanced);
        gfxShadowsLabel.text = ShadowNames[GameSettings.ShadowQuality];
        gfxGrassLabel.text = GrassNames[GameSettings.GrassQuality];
        gfxAaLabel.text = AaNames[GameSettings.AntiAliasing];
        gfxStpLabel.text = OnOff(GameSettings.UpscalerStp);
        gfxSsaoLabel.text = OnOff(GameSettings.Ssao);
        gfxBloomLabel.text = OnOff(GameSettings.Bloom);
        gfxBlurLabel.text = OnOff(GameSettings.MotionBlur);
        gfxVignetteLabel.text = OnOff(GameSettings.Vignette);
        gfxDamageNumbersLabel.text = OnOff(GameSettings.DamageNumbers);
        gfxStreakLabel.text = OnOff(GameSettings.KillStreakHud);
        gfxViewDistValue.text = $"x{GameSettings.ViewDistHalves * 0.5f:0.#}";
        gfxFogValue.text = GameSettings.FogHalves == 0 ? "нет" : $"x{GameSettings.FogHalves * 0.5f:0.#}";
    }

    void ShowSettings(bool show)
    {
        if (resolutionList != null) resolutionList.SetActive(false);
        if (show) RefreshSettings();
        settingsMenu.SetActive(show);
    }

    public bool SettingsOpen => (settingsMenu != null && settingsMenu.activeSelf) || (graphicsMenu != null && graphicsMenu.activeSelf);

    public void CloseSettings() { graphicsMenu.SetActive(false); ShowSettings(false); }

    // Esc: closes the topmost sub-screen; false if none was open.
    public bool CloseTopScreen()
    {
        if (confirmDialog.activeSelf) confirmDialog.SetActive(false);
        else if (slotMenu.activeSelf) slotMenu.SetActive(false);
        else if (helpMenu.activeSelf) helpMenu.SetActive(false);
        else if (statsMenu.activeSelf) statsMenu.SetActive(false);
        else if (graphicsMenu.activeSelf) graphicsMenu.SetActive(false);
        else if (settingsMenu.activeSelf) settingsMenu.SetActive(false);
        else return false;
        return true;
    }

    // ---------- Showing ----------

    // incompatibleSave: there is a save file from another version of the game — it can't be
    // continued, "Новая игра" replaces it.
    public void ShowMainMenu(bool hasSave, bool incompatibleSave = false)
    {
        RefreshMainButtons();
        saveNote.text = incompatibleSave
            ? SovietUI.Rich.Hi("Сохранение от старой версии игры несовместимо — начните новую игру.")
            : "";
        if (backdrop == null && game.ants != null && game.anthillSettings != null)
            backdrop = MenuBackdrop.Create(transform, game.ants, game.anthillSettings);
        if (backdrop != null) backdrop.Show();
        mainMenu.SetActive(true);
    }

    // Continue shows the slot saved last; Load needs at least one valid save.
    void RefreshMainButtons()
    {
        int latest = SaveSystem.LatestSlot();
        continueButton.interactable = latest != 0;
        loadButton.interactable = latest != 0;
        statsButton.interactable = latest != 0;
        if (latest != 0 && SaveSystem.TryGetInfo(latest, out var info))
        {
            var t = TimeSpan.FromSeconds(info.gameTime);
            string when = info.savedAt.Year > 2000 ? $" · {info.savedAt:dd.MM HH:mm}" : "";
            string level = info.level > 0 ? $"Ур. {info.level} · " : "";
            continueLabel.text = $"Продолжить\n<size=20>Слот {latest} · {level}{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}{when}</size>";
        }
        else continueLabel.text = "Продолжить\n<size=20>нет сохранения</size>";
    }

    public void HideMainMenu()
    {
        mainMenu.SetActive(false);
        confirmDialog.SetActive(false);
        slotMenu.SetActive(false);
        if (backdrop != null) backdrop.Hide();
    }

    public void SetPauseMenuVisible(bool visible)
    {
        if (pauseMenu != null) pauseMenu.SetActive(visible);
        if (visible && pauseDifficulty != null) pauseDifficulty.text = $"Сложность: {SovietUI.Rich.Hi(Difficulty.Name(Difficulty.Current))}";
        if (visible && manualPanel != null) RefreshManualPanel();
        if (!visible && settingsMenu != null) { settingsMenu.SetActive(false); graphicsMenu.SetActive(false); }
        if (!visible && helpMenu != null) helpMenu.SetActive(false);
        if (!visible && statsMenu != null) statsMenu.SetActive(false);
        if (!visible && slotMenu != null) slotMenu.SetActive(false);
        if (!visible && confirmDialog != null) confirmDialog.SetActive(false);
    }
}
