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
    BestiaryScreen bestiary;
    ChangelogScreen changelog;
    Button continueButton, loadButton, statsButton;
    Text continueLabel, saveNote, confirmText, confirmYesLabel, slotTitle;
    Action confirmAction;
    enum SlotMode { New, Load, Save }
    SlotMode slotMode;
    Text followLabel, fullscreenLabel, invertLabel, invertManualLabel;
    Text gfxMasterLabel, gfxStpLabel, gfxSsaoLabel, gfxBloomLabel, gfxBlurLabel, gfxVignetteLabel, gfxDamageNumbersLabel, gfxStreakLabel, gfxGiantHpLabel;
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
        bestiary = new BestiaryScreen(root, r => { var ar = game != null && game.ants != null ? game.ants.Role(r) : null; return ar != null && !string.IsNullOrEmpty(ar.displayName) ? ar.displayName : r.ToString(); }, () => game != null && game.anthills != null ? game.anthills.settings : null);
        changelog = new ChangelogScreen(root);
        gameObject.AddComponent<BestiaryTracker>();
        BuildSlots(root);
        BuildConfirm(root);
        BuildRename(root);

        mainMenu.SetActive(false);
        pauseMenu.SetActive(false);
        settingsMenu.SetActive(false);
        graphicsMenu.SetActive(false);
        helpMenu.SetActive(false);
        statsMenu.SetActive(false);
        slotMenu.SetActive(false);
        confirmDialog.SetActive(false);
        renameDialog.SetActive(false);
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
        Menu("NewGame", frame.transform, "Новая игра", () => ShowSlots(SlotMode.New), -16f, 66f);
        loadButton = Menu("Load", frame.transform, "Загрузить игру", () => ShowSlots(SlotMode.Load), -88f, 66f);
        statsButton = Menu("Stats", frame.transform, "Статистика", ShowStatsFromSave, -160f, 66f);
        Menu("Bestiary", frame.transform, "Бестиарий", () => bestiary.Show(), -232f, 66f);
        Menu("Changelog", frame.transform, "Список изменений", () => changelog.Show(), -304f, 66f);
        Menu("Settings", frame.transform, "Настройки", () => ShowSettings(true), -376f, 66f);
        Menu("Quit", frame.transform, "Выйти из игры", () => game.QuitGame(), -448f, 66f);

        VersionLabel(frame.transform);

        saveNote = SovietUI.Label("Note", frame.transform, 20, TextAnchor.MiddleLeft, false);
        UIFactory.PlaceCentered(saveNote.rectTransform, new Vector2(0f, 0.5f), new Vector2(PanelX, -508f), new Vector2(ButtonW, 70f));

        // Ants walk over the plate and its buttons (a layer above them, same rect as the plate).
        var antArea = new GameObject("AntArea", typeof(RectTransform)).GetComponent<RectTransform>();
        antArea.SetParent(frame.transform, false);
        UIFactory.Place(antArea, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0f), new Vector2(660f, 0f));
        SovietUI.Ants(antArea, 9);
    }

    // Build/version stamp in the bottom-right corner (see BuildInfo).
    public static void VersionLabel(Transform parent)
    {
        var v = SovietUI.Label("Version", parent, 20, TextAnchor.LowerRight, false);
        v.text = BuildInfo.Label;
        v.raycastTarget = false;
        UIFactory.Place(v.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-520f, 12f), new Vector2(-16f, 44f));
    }

    // ---------- Confirm dialog ----------

    // Death screen: start over in the current slot (its save is replaced).
    public void ConfirmNewGame()
        => Confirm("Начать новую игру?", "Текущая игра в этом слоте будет удалена, прогресс потерян.", "Начать заново", () => game.NewGame(SaveSystem.ManualTarget(), Difficulty.Current));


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
    // Plate sized from the canvas (capped), banner on top, scrollable list of 10 manual slots + 2 autosaves
    // (autosaves only in Load mode), footer with difficulty (New mode) and Back.

    const float SlotRowH = 108f;
    RectTransform slotPlate, slotContent, slotFooterDiff, slotFooterBack;
    ScrollRect slotScroll;
    GameObject autoHeader, renameDialog;
    static GameObject renameDialogRef;
    // True while the save-name field is open: letter hotkeys (C, L, ...) must not fire.
    public static bool Typing => renameDialogRef != null && renameDialogRef.activeInHierarchy;
    InputField renameInput;
    int renameSlot;
    readonly GameObject[] slotRows = new GameObject[SaveSystem.TotalSlots];
    readonly Button[] slotCards = new Button[SaveSystem.TotalSlots];
    readonly Text[] slotLabels = new Text[SaveSystem.TotalSlots];
    readonly Button[] slotRenames = new Button[SaveSystem.TotalSlots];
    readonly Button[] slotDeletes = new Button[SaveSystem.TotalSlots];

    void BuildSlots(Transform root)
    {
        var bg = UIFactory.Image("SlotMenu", root, SovietUI.Dim);
        UIFactory.Stretch(bg.rectTransform);
        slotMenu = bg.gameObject;
        var plate = SovietUI.LargePanel("Plate", bg.transform);
        slotPlate = plate.rectTransform;
        UIFactory.PlaceCentered(slotPlate, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1400f, 900f)); // resized in FitSlotPlate

        var banner = SovietUI.RedPlate("Banner", plate.transform);
        UIFactory.Place(banner.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(-330f, -112f), new Vector2(330f, -24f));
        slotTitle = SovietUI.Label("Title", banner.transform, SovietUI.Size.Big, TextAnchor.MiddleCenter);
        UIFactory.Stretch(slotTitle.rectTransform);
        SovietUI.Fit(slotTitle, SovietUI.Size.Head);

        // Scroll area between the banner and the footer.
        var inset = SovietUI.Inset("ListBack", plate.transform);
        UIFactory.Place(inset.rectTransform, Vector2.zero, Vector2.one, new Vector2(40f, 118f), new Vector2(-40f, -126f));
        var viewImg = UIFactory.Image("View", inset.transform, new Color(0f, 0f, 0f, 0f));
        viewImg.gameObject.AddComponent<RectMask2D>();
        var view = viewImg.rectTransform;
        UIFactory.Place(view, Vector2.zero, Vector2.one, new Vector2(0f, 0f), new Vector2(-30f, 0f)); // right gutter = scrollbar
        var content = new GameObject("Content", typeof(RectTransform)).GetComponent<RectTransform>();
        content.SetParent(view, false);
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = new Vector2(1f, 1f);
        content.pivot = new Vector2(0.5f, 1f);
        content.sizeDelta = Vector2.zero;
        content.anchoredPosition = Vector2.zero;
        slotContent = content;
        var vlg = content.gameObject.AddComponent<VerticalLayoutGroup>();
        vlg.padding = new RectOffset(16, 16, 14, 14);
        vlg.spacing = 12f;
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;
        content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        slotScroll = viewImg.gameObject.AddComponent<ScrollRect>();
        slotScroll.viewport = view;
        slotScroll.content = content;
        slotScroll.horizontal = false;
        slotScroll.vertical = true;
        slotScroll.movementType = ScrollRect.MovementType.Clamped;
        slotScroll.scrollSensitivity = 40f;

        var bar = UIFactory.Image("Bar", inset.transform, new Color(0f, 0f, 0f, 0.6f));
        UIFactory.Place(bar.rectTransform, new Vector2(1f, 0f), Vector2.one, new Vector2(-22f, 8f), new Vector2(-8f, -8f));
        var area = new GameObject("Area", typeof(RectTransform)).GetComponent<RectTransform>();
        area.SetParent(bar.transform, false);
        UIFactory.Stretch(area);
        var handle = UIFactory.Image("Handle", area, SovietUI.Amber);
        UIFactory.Stretch(handle.rectTransform);
        var sb = bar.gameObject.AddComponent<Scrollbar>();
        sb.handleRect = handle.rectTransform;
        sb.targetGraphic = handle;
        sb.direction = Scrollbar.Direction.BottomToTop;
        slotScroll.verticalScrollbar = sb;
        slotScroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;

        for (int slot = 1; slot <= SaveSystem.ManualSlots; slot++) BuildSlotRow(content, slot);
        var head = SovietUI.Label("AutoHeader", content, SovietUI.Size.Row, TextAnchor.LowerLeft, true, SovietUI.Muted);
        head.text = "АВТОСОХРАНЕНИЯ";
        head.gameObject.AddComponent<LayoutElement>().preferredHeight = 44f;
        autoHeader = head.gameObject;
        for (int slot = SaveSystem.ManualSlots + 1; slot <= SaveSystem.TotalSlots; slot++) BuildSlotRow(content, slot);

        // Footer: difficulty (New mode) + Back, pinned to the bottom of the plate.
        var footer = new GameObject("Footer", typeof(RectTransform)).GetComponent<RectTransform>();
        footer.SetParent(plate.transform, false);
        UIFactory.Place(footer, Vector2.zero, new Vector2(1f, 0f), new Vector2(40f, 24f), new Vector2(-40f, 94f));
        difficultyButton = SovietUI.Button("Difficulty", footer, () =>
        {
            newDifficulty = Difficulty.Next(newDifficulty);
            RefreshDifficulty();
        }, out difficultyLabel, SovietUI.Size.Sub, false);
        slotFooterDiff = (RectTransform)difficultyButton.transform;
        var back = SovietUI.Button("Back", footer, () => slotMenu.SetActive(false), out var bLabel, SovietUI.Size.Sub, false);
        bLabel.text = "Назад";
        slotFooterBack = (RectTransform)back.transform;
        SovietUI.Ants(plate.transform, 6);
    }

    void BuildSlotRow(Transform parent, int slot)
    {
        bool auto = SaveSystem.IsAuto(slot);
        var rowRt = new GameObject("Row" + slot, typeof(RectTransform), typeof(LayoutElement)).GetComponent<RectTransform>();
        rowRt.SetParent(parent, false);
        var le = rowRt.GetComponent<LayoutElement>();
        le.minHeight = le.preferredHeight = SlotRowH;
        slotRows[slot - 1] = rowRt.gameObject;

        const float delW = 190f, renW = 170f, gap = 10f;
        float right = delW + gap + (auto ? 0f : renW + gap);
        var card = SovietUI.Button("Slot" + slot, rowRt, () => OnSlotClicked(slot), out slotLabels[slot - 1], SovietUI.Size.Row, false);
        slotCards[slot - 1] = card;
        UIFactory.Place((RectTransform)card.transform, Vector2.zero, Vector2.one, Vector2.zero, new Vector2(-right, 0f));
        var lbl = slotLabels[slot - 1];
        lbl.alignment = TextAnchor.MiddleLeft;
        lbl.horizontalOverflow = HorizontalWrapMode.Wrap;
        lbl.verticalOverflow = VerticalWrapMode.Truncate;
        UIFactory.Place(lbl.rectTransform, Vector2.zero, Vector2.one, new Vector2(22f, 6f), new Vector2(-18f, -6f));

        if (!auto)
        {
            var ren = SovietUI.Button("Rename" + slot, rowRt, () => OpenRename(slot), out var rLabel, SovietUI.Size.Row, false, 1, 0.6f);
            rLabel.text = "Имя";
            slotRenames[slot - 1] = ren;
            UIFactory.Place((RectTransform)ren.transform, new Vector2(1f, 0f), Vector2.one, new Vector2(-(delW + gap + renW), 0f), new Vector2(-(delW + gap), 0f));
        }
        var del = SovietUI.Button("Delete" + slot, rowRt, () => OnSlotDelete(slot), out var dLabel, SovietUI.Size.Row, false, 1, 0.6f);
        dLabel.text = "Удалить";
        slotDeletes[slot - 1] = del;
        UIFactory.Place((RectTransform)del.transform, new Vector2(1f, 0f), Vector2.one, new Vector2(-delW, 0f), Vector2.zero);
    }

    Button difficultyButton;
    Text difficultyLabel;
    GameDifficulty newDifficulty = GameDifficulty.Standard;

    void RefreshDifficulty() => difficultyLabel.text = $"Сложность:  {SovietUI.Rich.Hi(Difficulty.Name(newDifficulty))}";

    // Plate = canvas minus margins, capped for big screens.
    void FitSlotPlate()
    {
        var canvasRect = (RectTransform)slotMenu.transform;
        float w = canvasRect.rect.width, h = canvasRect.rect.height;
        if (w < 10f || h < 10f) return;
        slotPlate.sizeDelta = new Vector2(Mathf.Min(1400f, w - 80f), Mathf.Min(900f, h - 60f));
    }

    void ShowSlots(SlotMode mode)
    {
        slotMode = mode;
        slotTitle.text = mode == SlotMode.New ? "НОВАЯ ИГРА" : mode == SlotMode.Load ? "ЗАГРУЗИТЬ ИГРУ" : "СОХРАНИТЬ ИГРУ";
        RefreshDifficulty();
        bool isNew = mode == SlotMode.New;
        difficultyButton.gameObject.SetActive(isNew);
        // Difficulty on the left, Back on the right; Back alone is centred.
        if (isNew)
        {
            UIFactory.Place(slotFooterDiff, Vector2.zero, new Vector2(0.64f, 1f), Vector2.zero, new Vector2(-8f, 0f));
            UIFactory.Place(slotFooterBack, new Vector2(0.64f, 0f), Vector2.one, new Vector2(8f, 0f), Vector2.zero);
        }
        else UIFactory.Place(slotFooterBack, new Vector2(0.33f, 0f), new Vector2(0.67f, 1f), Vector2.zero, Vector2.zero);
        slotMenu.SetActive(true);
        FitSlotPlate();
        RefreshSlots();
        ScrollSlotsToCurrent();
    }

    string SlotName(int slot) =>
        SaveSystem.DisplayName(slot, SaveSystem.TryGetInfo(slot, out var info) ? info.name : "");

    void RefreshSlots()
    {
        bool showAuto = slotMode == SlotMode.Load;
        autoHeader.SetActive(showAuto);
        for (int slot = 1; slot <= SaveSystem.TotalSlots; slot++)
        {
            int i = slot - 1;
            bool auto = SaveSystem.IsAuto(slot);
            slotRows[i].SetActive(!auto || showAuto);
            var state = SaveSystem.GetState(slot);
            string mark = slot == SaveSystem.CurrentSlot && game.IsStarted ? "  " + SovietUI.Rich.Hi("● текущий") : "";
            string detail, name = SaveSystem.DisplayName(slot, "");
            string ver = "";
            if (state == SaveSystem.SlotState.Valid && SaveSystem.TryGetInfo(slot, out var info))
            {
                name = SaveSystem.DisplayName(slot, info.name);
                var t = TimeSpan.FromSeconds(info.gameTime);
                string when = info.savedAt.Year > 2000 ? $" · {info.savedAt:dd.MM.yyyy HH:mm}" : "";
                string level = info.level > 0 ? $"Ур. {info.level} · " : "";
                detail = $"{level}{Difficulty.Name(info.difficulty)} · в игре {(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}{when}";
                ver = "  " + SovietUI.Rich.Mute(string.IsNullOrEmpty(info.gameVersion) ? "v?" : "v" + info.gameVersion);
            }
            else if (state == SaveSystem.SlotState.Incompatible) detail = SovietUI.Rich.Hi("сохранение от другой версии игры");
            else detail = SovietUI.Rich.Mute("пусто");
            slotLabels[i].text = $"{name}{mark}{ver}\n<size={SovietUI.Size.Body}>{detail}</size>";
            // Loading needs a valid save; new game / save can use any manual slot.
            slotCards[i].interactable = slotMode != SlotMode.Load || state == SaveSystem.SlotState.Valid;
            if (slotRenames[i] != null) slotRenames[i].gameObject.SetActive(state == SaveSystem.SlotState.Valid);
            slotDeletes[i].gameObject.SetActive(state != SaveSystem.SlotState.Empty);
        }
    }

    // Brings the running game's slot (or the newest save in Load mode) into view.
    void ScrollSlotsToCurrent()
    {
        int target = 0;
        if (slotMode == SlotMode.Load) target = SaveSystem.LatestSlot();
        else if (slotMode == SlotMode.Save && game.IsStarted && !SaveSystem.IsAuto(SaveSystem.CurrentSlot)) target = SaveSystem.CurrentSlot;
        Canvas.ForceUpdateCanvases();
        LayoutRebuilder.ForceRebuildLayoutImmediate(slotContent);
        var viewH = slotScroll.viewport.rect.height;
        float contentH = slotContent.rect.height;
        if (target < 1 || contentH <= viewH) { slotScroll.verticalNormalizedPosition = 1f; return; }
        var row = (RectTransform)slotRows[target - 1].transform;
        float top = -row.anchoredPosition.y;                 // row top, measured down from the content top
        float want = top - (viewH - SlotRowH) * 0.5f;        // centre the row
        slotScroll.verticalNormalizedPosition = 1f - Mathf.Clamp01(want / (contentH - viewH));
    }

    void OnSlotClicked(int slot)
    {
        var state = SaveSystem.GetState(slot);
        string name = SlotName(slot);
        switch (slotMode)
        {
            case SlotMode.New:
                if (state == SaveSystem.SlotState.Empty) game.NewGame(slot, newDifficulty);
                else Confirm("Начать новую игру?", $"Сохранение «{name}» будет заменено.", "Заменить и начать", () => game.NewGame(slot, newDifficulty));
                break;
            case SlotMode.Load:
                if (game.IsStarted)
                    Confirm("Загрузить игру?", "Несохранённый прогресс будет потерян.", "Загрузить", () => game.LoadSlot(slot));
                else game.ContinueGame(slot);
                break;
            case SlotMode.Save:
                if (state == SaveSystem.SlotState.Empty || slot == SaveSystem.CurrentSlot) SaveTo(slot);
                else Confirm("Перезаписать слот?", $"Сохранение «{name}» будет заменено.", "Перезаписать", () => SaveTo(slot));
                break;
        }
    }

    void SaveTo(int slot)
    {
        game.SaveToSlot(slot);
        RefreshSlots();
        RefreshMainButtons();
    }

    void OnSlotDelete(int slot)
    {
        Confirm("Удалить сохранение?", $"«{SlotName(slot)}» будет удалено без возможности восстановления.", "Удалить", () =>
        {
            // The running game's slot would just be rewritten by the next save.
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

    // ---------- Rename dialog ----------

    void OpenRename(int slot)
    {
        renameSlot = slot;
        SaveSystem.TryGetInfo(slot, out var info);
        renameInput.text = info.name ?? "";
        ((Text)renameInput.placeholder).text = SaveSystem.DisplayName(slot, "");
        renameDialog.SetActive(true);
        renameInput.ActivateInputField();
        renameInput.Select();
    }

    void ApplyRename()
    {
        renameDialog.SetActive(false);
        SaveSystem.Rename(renameSlot, renameInput.text);
        RefreshSlots();
        RefreshMainButtons();
    }

    void BuildRename(Transform root)
    {
        var dim = UIFactory.Image("RenameDialog", root, SovietUI.Dim);
        UIFactory.Stretch(dim.rectTransform);
        renameDialog = dim.gameObject;
        renameDialogRef = renameDialog;
        var box = SovietUI.LargePanel("Box", dim.transform);
        UIFactory.PlaceCentered(box.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(820f, 400f));
        var title = SovietUI.Label("Title", box.transform, SovietUI.Size.Title, TextAnchor.MiddleCenter);
        title.text = "Название сохранения";
        UIFactory.Place(title.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(40f, -110f), new Vector2(-40f, -30f));
        SovietUI.Fit(title, SovietUI.Size.Sub);

        var field = SovietUI.Inset("Field", box.transform);
        field.color = new Color(0.03f, 0.04f, 0.02f, 0.85f);
        field.raycastTarget = true;
        UIFactory.PlaceCentered(field.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 20f), new Vector2(700f, 70f));
        var text = SovietUI.Body("Text", field.transform, SovietUI.Size.Sub, TextAnchor.MiddleLeft);
        UIFactory.Place(text.rectTransform, Vector2.zero, Vector2.one, new Vector2(16f, 4f), new Vector2(-16f, -4f));
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Truncate;
        var ph = SovietUI.Body("Placeholder", field.transform, SovietUI.Size.Sub, TextAnchor.MiddleLeft, SovietUI.Muted);
        UIFactory.Place(ph.rectTransform, Vector2.zero, Vector2.one, new Vector2(16f, 4f), new Vector2(-16f, -4f));
        ph.fontStyle = FontStyle.Italic;
        ph.horizontalOverflow = HorizontalWrapMode.Overflow;
        renameInput = field.gameObject.AddComponent<InputField>();
        renameInput.textComponent = text;
        renameInput.placeholder = ph;
        renameInput.targetGraphic = field;
        renameInput.characterLimit = SaveSystem.MaxNameLength;
        renameInput.lineType = InputField.LineType.SingleLine;
        renameInput.onSubmit.AddListener(_ => ApplyRename());

        var hint = SovietUI.Body("Hint", box.transform, SovietUI.Size.Small, TextAnchor.MiddleCenter, SovietUI.Muted);
        hint.text = "Пустое имя — название по умолчанию";
        UIFactory.PlaceCentered(hint.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -45f), new Vector2(700f, 30f));
        var ok = SovietUI.Button("Ok", box.transform, ApplyRename, out var okLabel, SovietUI.Size.Row, false);
        okLabel.text = "Готово";
        UIFactory.PlaceCentered((RectTransform)ok.transform, new Vector2(0.5f, 0.5f), new Vector2(-190f, -120f), new Vector2(340f, 76f));
        var no = SovietUI.Button("Cancel", box.transform, () => renameDialog.SetActive(false), out var nLabel, SovietUI.Size.Row, false);
        nLabel.text = "Отмена";
        UIFactory.PlaceCentered((RectTransform)no.transform, new Vector2(0.5f, 0.5f), new Vector2(190f, -120f), new Vector2(340f, 76f));
        SovietUI.Ants(box.transform, 3);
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
        UIFactory.PlaceCentered(plate.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 15f), new Vector2(610f, 946f));
        var banner = SovietUI.RedPlate("Banner", plate.transform);
        UIFactory.PlaceCentered(banner.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 378f), new Vector2(470f, 92f));
        var pTitle = SovietUI.Label("Title", banner.transform, 58, TextAnchor.MiddleCenter);
        pTitle.text = "ПАУЗА";
        UIFactory.Stretch(pTitle.rectTransform);
        pauseDifficulty = SovietUI.Label("Difficulty", plate.transform, 24, TextAnchor.MiddleCenter, false);
        UIFactory.PlaceCentered(pauseDifficulty.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 316f), new Vector2(470f, 30f));

        PauseButton(plate.transform, "Продолжить (Esc)", () => game.SetPause(PauseReason.Escape, false), 263f);
        PauseButton(plate.transform, "Сохранить игру", () => ShowSlots(SlotMode.Save), 203f);
        PauseButton(plate.transform, "Загрузить игру", () => ShowSlots(SlotMode.Load), 143f);
        PauseButton(plate.transform, "Новая игра", () => ShowSlots(SlotMode.New), 83f);
        PauseButton(plate.transform, "Карточки (C)", () => CardsPanel.Instance?.Show(game.LocalTruck.Stats.Picks, "КАРТОЧКИ ГРУЗОВИКА", false), 23f);
        PauseButton(plate.transform, "Журнал (L)", () => JournalPanel.Instance?.Show(false), -37f);
        PauseButton(plate.transform, "Бестиарий", () => bestiary.Show(), -97f);
        PauseButton(plate.transform, "Статистика", () => ShowStats(game.Stats, game.GameTime, $"Текущая игра · {Difficulty.Name(Difficulty.Current)}"), -157f);
        PauseButton(plate.transform, "Настройки", () => ShowSettings(true), -217f);
        PauseButton(plate.transform, "Помощь", () => helpMenu.SetActive(true), -277f);
        PauseButton(plate.transform, "Выйти в меню", () => game.QuitToMenu(), -337f);
        PauseButton(plate.transform, "Выйти из игры", () => game.QuitGame(), -397f);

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
        UIFactory.PlaceCentered((RectTransform)b.transform, new Vector2(0.5f, 0.5f), new Vector2(0f, y), new Vector2(480f, 56f));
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

        ChoiceSliderRow(t, "Статистика (верх справа, клавиша I)", y -= pitch, 3,
            () => GameSettings.StatsPanel, v => GameSettings.StatsPanel = v, GameUI.StatsModeName);
        ToggleRow(t, "Камера следует за грузовиком\n<size=20>(через 10 с без движения мыши)</size>", y -= pitch,
            () => GameSettings.CameraFollow = !GameSettings.CameraFollow, out followLabel);
        ToggleRow(t, "Инвертировать вертикаль (обзор)", y -= pitch,
            () => GameSettings.InvertVertical = !GameSettings.InvertVertical, out invertLabel);
        ToggleRow(t, "Инвертировать вертикаль (ручной огонь)", y -= pitch,
            () => GameSettings.InvertVerticalManual = !GameSettings.InvertVerticalManual, out invertManualLabel);
        ToggleRow(t, "Полный экран", y -= pitch, () => { ScreenSetup.ToggleFullscreen(); RefreshScreenLater(); }, out fullscreenLabel);
        ResolutionSlider(t, "Разрешение экрана", y -= pitch);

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
        "WASD / стрелки — езда\nSpace — ручник\nF — автогаз вперёд (вкл/выкл; S или Space отключают)\nR / Enter — возрождение\n" +
        "H — фары\nX — ночное видение (куплено в гараже)\nE — действие (гараж, буксир, отцепить)\nQ — сесть за руль найденного грузовика (подъехать вплотную)\nВорота базы и ангара открываются сами издалека, если рядом нет врагов\nМышь — камера (Alt — курсор)\nКолесо — зум\n0 — скорость игры x2 (вкл / выкл)\nИгровой автомат на базе: подъехать, E — открыть, Enter — крутить, Enter снова — пропустить анимацию (50 био)\n";
    static readonly string HelpCombat =
        SovietUI.Rich.Hi("Бой") + "\n" +
        "R — досрочная перезарядка магазинов (ракетные установки)\nT — ручной огонь (ЛКМ — выстрел из всех орудий; 1–9 — выстрел из одного орудия сразу)\nЛента патронов (4 слота на орудие) настраивается в гараже\nTab — сменить цель (ближайшая → следующая)\nCtrl+1 / Ctrl+2 / Ctrl+3 — режим автоприцела: ближайший / самый жирный / слабый\n1 / 2 / 3 — выбор карты на экранах улучшений\n(красная — огонь, зелёная — мобильность, синяя — защита)\nУмения (покупка в гараже): Z — шипы, V — ледяная волна, G — гром, B — нитро, N — огненная волна, Ё — магнит-притяжка (сферы в радиусе 80 м, 10 с)\nВсегда доступны: Y — ремонт дефектов кузова (только стоя; улучшается в гараже), U — вытащить застрявший грузовик (5 с)";
    static readonly string HelpInterface =
        SovietUI.Rich.Hi("Интерфейс") + "\n" +
        "M — карта (колесо / + − — масштаб, ЛКМ-перетаскивание — сдвиг, Home — к грузовику)\nI — панель статистики\nC — мои карточки\nJ — показать / скрыть задание\nL — обзор всей карты радаром П-18 (перезарядка 5 минут)\nO — полоски прочности повреждённых стен и башен базы\nP — камеры базы (если установлены): переключение по кругу, после последней — к грузовику; мышь — осмотр, колесо — зум\nK — пуск ракеты с базы (с узлом полевой связи — из любой точки): выбор цели на карте (нужны штаб и боеголовка; ЛКМ — цель, кнопка ПУСК); во время полёта K — камера ракеты (мышь — поворот, колесо — дальность)\nГараж: колесо над списком — прокрутка\nEsc — пауза";
    // Shown only when the developer tools are on (DevMode: Editor, Development build or -dev).
    static readonly string HelpDebug =
        "\n" + SovietUI.Rich.Hi("Отладка") + "\n" +
        "F1 — меню отладки\nF2 — скорость времени\nF3 — настройка езды\nF4 — замедление времени (x2, x5, x10)\nF5 — координаты машины\nF6 — директор муравьёв (отладка)\nF7 — проверка интерфейса (вылезающий текст, размеры); на открытой карте F7 — телепорт грузовика в точку под курсором";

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
        ShowStats(data.stats ?? new WorldStats(), data.gameTime, $"{SaveSystem.DisplayName(slot, data.name)} · {Difficulty.Name(data.difficulty)}");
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
            Row("Игровой день", DayNightCycle.DayAt(gameTime).ToString()) +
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
    static readonly string[] FxNames = { "Простые", "Богатые" };
    static readonly string[] AaNames = { "Выкл", "SMAA", "TAA" };

    void BuildGraphics(Transform root)
    {
        var bg = UIFactory.Image("GraphicsMenu", root, SovietUI.Dim);
        UIFactory.Stretch(bg.rectTransform);
        graphicsMenu = bg.gameObject;
        var plate = SovietUI.LargePanel("Plate", bg.transform);
        UIFactory.PlaceCentered(plate.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1160f, 900f));
        var banner = SovietUI.RedPlate("Banner", plate.transform);
        UIFactory.PlaceCentered(banner.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 390f), new Vector2(620f, 84f));
        var title = SovietUI.Label("Title", banner.transform, 54, TextAnchor.MiddleCenter);
        title.text = "ГРАФИКА";
        UIFactory.Stretch(title.rectTransform);
        var t = plate.transform;

        const float pitch = 36f;
        float y = 316f;
        ToggleRow(t, "Улучшенная графика (общий выключатель)", y, () => GameSettings.GfxEnhanced = !GameSettings.GfxEnhanced, out gfxMasterLabel);
        ChoiceSliderRow(t, "Ограничение FPS", y -= pitch, GameSettings.MaxFpsLimit + 1,
            () => GameSettings.FpsLimit, v => GameSettings.FpsLimit = v, v => GameSettings.FpsLimitNames[v]);
        ChoiceSliderRow(t, "Тени (дальность)", y -= pitch, GameSettings.MaxShadowQuality + 1,
            () => GameSettings.ShadowQuality, v => GameSettings.ShadowQuality = v, v => ShadowNames[v]);
        ChoiceSliderRow(t, "Трава (дальность и густота)", y -= pitch, GameSettings.MaxGrassQuality + 1,
            () => GameSettings.GrassQuality, v => GameSettings.GrassQuality = v, v => GrassNames[v]);
        ChoiceSliderRow(t, "Эффекты умений и кислоты", y -= pitch, GameSettings.MaxFxQuality + 1,
            () => GameSettings.FxQuality, v => GameSettings.FxQuality = v, v => FxNames[v]);
        ChoiceSliderRow(t, "Сглаживание", y -= pitch, GameSettings.MaxAntiAliasing + 1,
            () => GameSettings.AntiAliasing, v => GameSettings.AntiAliasing = v, v => AaNames[v]);
        ToggleRow(t, "Апскейлер STP", y -= pitch, () => GameSettings.UpscalerStp = !GameSettings.UpscalerStp, out gfxStpLabel);
        ToggleRow(t, "Затенение углов (SSAO)", y -= pitch, () => GameSettings.Ssao = !GameSettings.Ssao, out gfxSsaoLabel);
        ToggleRow(t, "Свечение (Bloom)", y -= pitch, () => GameSettings.Bloom = !GameSettings.Bloom, out gfxBloomLabel);
        ToggleRow(t, "Размытие движения", y -= pitch, () => GameSettings.MotionBlur = !GameSettings.MotionBlur, out gfxBlurLabel);
        ToggleRow(t, "Виньетка", y -= pitch, () => GameSettings.Vignette = !GameSettings.Vignette, out gfxVignetteLabel);
        ChoiceSliderRow(t, "Туман и дымка", y -= pitch, 5,
            () => GameSettings.FogHalves, v => GameSettings.FogHalves = v, v => v == 0 ? "нет" : $"x{v * 0.5f:0.#}");
        ChoiceSliderRow(t, "Дальность видимости днём", y -= pitch, 7,
            () => GameSettings.ViewDistHalves - 2, v => GameSettings.ViewDistHalves = v + 2,
            v => v == 5 ? "гига x3.6" : v == 6 ? "супаШмупа x4.3" : $"x{(v + 2) * 0.5f:0.#}");
        ToggleRow(t, "Цифры урона", y -= pitch, () => GameSettings.DamageNumbers = !GameSettings.DamageNumbers, out gfxDamageNumbersLabel);
        ToggleRow(t, "Серия убийств", y -= pitch, () => GameSettings.KillStreakHud = !GameSettings.KillStreakHud, out gfxStreakLabel);
        ToggleRow(t, "Полоски здоровья великанов", y -= pitch, () => GameSettings.GiantHpPlates = !GameSettings.GiantHpPlates, out gfxGiantHpLabel);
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

    // Screen.SetResolution takes effect a frame or two later; refresh the labels once it has.
    void RefreshScreenLater() { StartCoroutine(RefreshScreenRoutine()); }
    System.Collections.IEnumerator RefreshScreenRoutine()
    {
        for (int i = 0; i < 4; i++) { yield return null; RefreshSettings(); }
    }

    // Monitor resolutions as a slider (smallest left); applied when the handle is let go.
    void ResolutionSlider(Transform parent, string name, float y)
    {
        var list = ScreenSetup.Resolutions();
        list.Sort((a, b) => (a.x * a.y).CompareTo(b.x * b.y));
        if (list.Count == 0) list.Add(new Vector2Int(Screen.width, Screen.height));
        int Current()
        {
            int best = 0, bestD = int.MaxValue;
            for (int i = 0; i < list.Count; i++)
            {
                int d = Mathf.Abs(list[i].x - Screen.width) + Mathf.Abs(list[i].y - Screen.height);
                if (d < bestD) { bestD = d; best = i; }
            }
            return best;
        }
        SliderRow(parent, name, y, 0f, Mathf.Max(1, list.Count - 1), 1f, () => Current(), v =>
        {
            var r = list[Mathf.Clamp(Mathf.RoundToInt(v), 0, list.Count - 1)];
            if (r.x == Screen.width && r.y == Screen.height) return;
            Screen.SetResolution(r.x, r.y, Screen.fullScreenMode);
            RefreshScreenLater();
        }, v => { var r = list[Mathf.Clamp(Mathf.RoundToInt(v), 0, list.Count - 1)]; return $"{r.x}x{r.y}"; }, true);
    }

    // A setting with a few named options, as a stepped slider (0..count-1). Stored only when the step changes.
    void ChoiceSliderRow(Transform parent, string name, float y, int count, Func<int> get, Action<int> set, Func<int, string> format)
    {
        SliderRow(parent, name, y, 0f, Mathf.Max(1, count - 1), 1f, () => get(), v =>
        {
            int i = Mathf.Clamp(Mathf.RoundToInt(v), 0, count - 1);
            if (i != get()) set(i);
        }, v => format(Mathf.Clamp(Mathf.RoundToInt(v), 0, count - 1)));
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
        UIFactory.PlaceCentered(value.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(425f, y), new Vector2(170f, 54f));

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
        foreach (var sync in sliderSyncs) sync();
        followLabel.text = GameSettings.CameraFollow ? "Вкл" : "Выкл";
        invertManualLabel.text = GameSettings.InvertVerticalManual ? "Вкл" : "Выкл";
        invertLabel.text = GameSettings.InvertVertical ? "Вкл" : "Выкл";
        fullscreenLabel.text = Screen.fullScreenMode != FullScreenMode.Windowed ? "Вкл" : "Выкл";

        string OnOff(bool v) => v ? "Вкл" : "Выкл";
        gfxMasterLabel.text = OnOff(GameSettings.GfxEnhanced);
        gfxStpLabel.text = OnOff(GameSettings.UpscalerStp);
        gfxSsaoLabel.text = OnOff(GameSettings.Ssao);
        gfxBloomLabel.text = OnOff(GameSettings.Bloom);
        gfxBlurLabel.text = OnOff(GameSettings.MotionBlur);
        gfxVignetteLabel.text = OnOff(GameSettings.Vignette);
        gfxDamageNumbersLabel.text = OnOff(GameSettings.DamageNumbers);
        gfxStreakLabel.text = OnOff(GameSettings.KillStreakHud);
        gfxGiantHpLabel.text = OnOff(GameSettings.GiantHpPlates);
    }

    void ShowSettings(bool show)
    {
        if (show) RefreshSettings();
        settingsMenu.SetActive(show);
    }

    public bool SettingsOpen => (settingsMenu != null && settingsMenu.activeSelf) || (graphicsMenu != null && graphicsMenu.activeSelf);

    public void CloseSettings() { graphicsMenu.SetActive(false); ShowSettings(false); }

    // Esc: closes the topmost sub-screen; false if none was open.
    public bool CloseTopScreen()
    {
        if (renameDialog.activeSelf) renameDialog.SetActive(false);
        else if (confirmDialog.activeSelf) confirmDialog.SetActive(false);
        else if (slotMenu.activeSelf) slotMenu.SetActive(false);
        else if (helpMenu.activeSelf) helpMenu.SetActive(false);
        else if (bestiary != null && bestiary.IsOpen) bestiary.Hide();
        else if (changelog != null && changelog.IsOpen) changelog.Hide();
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
            continueLabel.text = $"Продолжить\n<size=20>{SaveSystem.DisplayName(latest, info.name)} · {level}{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}{when}</size>";
        }
        else continueLabel.text = "Продолжить\n<size=20>нет сохранения</size>";
    }

    public void HideMainMenu()
    {
        mainMenu.SetActive(false);
        confirmDialog.SetActive(false);
        renameDialog.SetActive(false);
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
        if (!visible && bestiary != null) bestiary.Hide();
        if (!visible && changelog != null) changelog.Hide();
        if (!visible && slotMenu != null) slotMenu.SetActive(false);
        if (!visible && confirmDialog != null) confirmDialog.SetActive(false);
        if (!visible && renameDialog != null) renameDialog.SetActive(false);
    }
}
