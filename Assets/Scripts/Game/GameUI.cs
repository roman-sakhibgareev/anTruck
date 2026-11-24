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
    KillStreakHud streakHud;
    StartQuestHud questHud;
    TaskTrackerHud taskHud;
    DriveGauges gauges;
    RectTransform hpFill, xpFill, cargoFill;
    Image cargoFillImage;
    Text hpText, xpText, cargoText, storageText, timeText, infoText, hintText, toastText, deathText, deathTitle, ammoText;
    readonly System.Text.StringBuilder ammoBuilder = new System.Text.StringBuilder();
    Image damageFlash;
    Text crosshair, aimModeText;
    GameObject levelUpPanel, deathPanel, defeatPanel, victoryPanel;
    Text victoryText;
    Text levelUpHint, levelUpTitle;
    RectTransform hqFill;
    Text hqText, defeatText, defeatTitle, alertText;
    float lastAttackSeen = -999f;
    // Health bars over queens near the local truck.
    readonly List<RectTransform> queenBars = new List<RectTransform>();
    readonly List<RectTransform> queenFills = new List<RectTransform>();
    readonly List<Text> queenTexts = new List<Text>();
    RectTransform hudRect;
    public float queenBarDistance = 90f;
    // Health bars over the anthills near the truck.
    readonly List<RectTransform> hillBars = new List<RectTransform>();
    readonly List<RectTransform> hillFills = new List<RectTransform>();
    readonly List<Text> hillTexts = new List<Text>();
    // Brood bar under each hill bar: soldiers the store can still pay for, and the next wave (AnthillSystem.Brood).
    readonly List<RectTransform> broodBars = new List<RectTransform>();
    readonly List<RectTransform> broodFills = new List<RectTransform>();
    readonly List<Text> broodTexts = new List<Text>();
    readonly List<int> broodKeys = new List<int>();
    public float hillBarDistance = 120f;
    float alertTimer;
    RectTransform infoRect, ammoRect;
    Text targetModeText;
    int appliedStats = -1;
    readonly List<Text> choiceTexts = new List<Text>();
    readonly List<Text> choiceTitles = new List<Text>();
    readonly List<Text> choiceStamps = new List<Text>();
    readonly List<GameObject> choiceButtons = new List<GameObject>();

    IReadOnlyList<UpgradeSystem.Option> options;
    Action<int> onChoose;
    readonly List<Image> choiceImages = new List<Image>();
    readonly List<Outline> choiceOutlines = new List<Outline>();
    readonly List<Text> choiceTiers = new List<Text>();
    readonly List<Image> choiceHeaders = new List<Image>();
    CardPick[] deathCards = new CardPick[0];
    Text deathCardsLabel;
    Text angerText;   // ants' anger (AnthillSystem.Anger 0..1) under the timer
    float lastHealth;
    float flashAlpha;
    float toastTimer;
    CanvasGroup toastGroup;
    bool toastFlash;

    void Awake()
    {
        Build();
        var cards = new GameObject("CardsPanel");
        cards.transform.SetParent(transform, false);
        cards.AddComponent<CardsPanel>();
        var journalGo = new GameObject("JournalPanel");
        journalGo.transform.SetParent(transform, false);
        journalGo.AddComponent<JournalPanel>();
    }

    // Context hint under the HUD (first match wins).
    string HintText()
    {
        bool inBaseArea = baseController.IsInside(Truck.transform.position);
        if (!string.IsNullOrEmpty(SecretVehicle.Hint)) return SecretVehicle.Hint;
        if (!string.IsNullOrEmpty(HiddenTruckSystem.Hint)) return HiddenTruckSystem.Hint;
        else if (!string.IsNullOrEmpty(SlotMachine.Hint)) return SlotMachine.Hint;
        else if (!string.IsNullOrEmpty(TownSystem.Hint)) return TownSystem.Hint;
        else if (baseController.GatePromptFor(Truck) == BaseController.GatePrompt.CanOpen)
            return SovietUI.Rich.Hi("E") + " — открыть ворота (враги рядом)";
        else if (baseController.hangar != null && baseController.hangar.CanManualOpen(Truck))
            return SovietUI.Rich.Hi("E") + " — открыть ангар (враги рядом)";
        else if (baseController.Invaded && inBaseArea && health.Current < health.Max && !Truck.InGarage)
            return SovietUI.Rich.Bad("Враги на базе — ремонт недоступен");
        else if (Truck.Fuel != null && Truck.Fuel.Refueling) return $"Заправка…  {Truck.Fuel.Amount:0} / {Truck.Fuel.Capacity:0} л";
        else if (Truck.InGarage || TestPolygon.Contains(Truck.transform.position)) return SovietUI.Rich.Hi("E") + " — открыть гараж";
        else if (Truck.AtBase) return health.Current < health.Max ? (baseController.Invaded ? SovietUI.Rich.Bad("Враги на базе — ремонт недоступен") : "На базе — ремонт") : "На базе";
        return "";
    }

    const float HudTextInterval = 0.1f;
    float hudTextTimer;

    void Start()
    {
        lastHealth = health.Current;
    }

    void Update()
    {
        // The garage view has its own panels: no driving HUD under them.
        bool garage = game.garage != null && game.garage.IsOpen;
        hud.SetActive(game.IsStarted && !garage);
        if (!game.IsStarted || garage) return;

        if (streakHud != null) { if (game.Streak != null) streakHud.Bind(game.Streak); streakHud.Update(); }
        if (questHud != null) questHud.Update(game.anthills, game.LocalTruck != null ? game.LocalTruck.transform.position : Vector3.zero);
        if (taskHud != null) taskHud.Update(game.LocalTruck != null ? game.LocalTruck.transform.position : Vector3.zero);
        // Text is rebuilt at 10 Hz (bars stay per frame): formatting ~10 strings every frame was steady GC garbage.
        hudTextTimer -= Time.unscaledDeltaTime;
        bool refreshText = hudTextTimer <= 0f;
        if (refreshText) hudTextTimer = HudTextInterval;

        hpFill.anchorMax = new Vector2(health.Max > 0f ? health.Current / health.Max : 0f, 1f);
        if (refreshText)
        {
            string status = Truck != null ? (Truck.Venomed ? "  " + SovietUI.Rich.Ok("ЯД") : "") + (Truck.Slowed ? "  " + SovietUI.Rich.Hi("ЗАМЕДЛЕН") : "") : "";
            hpText.text = $"Прочность  {Mathf.CeilToInt(health.Current)} / {Mathf.CeilToInt(health.Max)}{status}" + (health.Breaths > 0 ? "  " + SovietUI.Rich.Hi("Дыхание x" + health.Breaths) : "");
        }
        UpdateTrailerBars();

        xpFill.anchorMax = new Vector2((float)experience.Xp / experience.XpToNext, 1f);
        if (refreshText) xpText.text = $"Уровень {experience.Level}    {experience.Xp} / {experience.XpToNext}";

        bool full = cargo.Overloaded;
        cargoFill.anchorMax = new Vector2(cargo.Capacity > 0 ? Mathf.Clamp01((float)cargo.Amount / cargo.Capacity) : 0f, 1f);
        cargoFillImage.color = full ? CargoFullColor : CargoColor;
        if (refreshText)
        {
            cargoText.text = full ? $"ПЕРЕГРУЗ  {cargo.Amount} / {cargo.Capacity}" : $"Кузов  {cargo.Amount} / {cargo.Capacity}";
            storageText.text = $"Склад базы: {baseController.Storage} био";

            var time = TimeSpan.FromSeconds(game.GameTime);
            timeText.text = $"{(int)time.TotalMinutes:00}:{time.Seconds:00}";
            if (angerText != null && game.anthills != null)
            {
                float anger = game.anthills.Anger;
                angerText.text = $"Ярость муравьёв: {Mathf.RoundToInt(anger * 100f)}%";
                angerText.color = Color.Lerp(new Color(0.95f, 0.9f, 0.55f), new Color(1f, 0.25f, 0.15f), anger);
            }
        }

        ApplyStatsLayout();
        HideRightColumnUnderMap();
        int statsMode = GameSettings.StatsPanel;
        if (statsMode != 0 && refreshText)
        {
            string clock = DayNightCycle.Instance != null && WeatherSystem.Instance != null
                ? $"День {DayNightCycle.DayAt(game.GameTime)}  {DayNightCycle.Clock(DayNightCycle.Instance.Hour)}  {WeatherSystem.Label(WeatherSystem.Instance.Current)}" : "";
            string weapon = stats.PrimaryWeapon != null ? stats.PrimaryWeapon.displayName : "Без оружия";
            string damage = $"{stats.Damage:0.#}{(stats.PrimaryWeapon != null && stats.PrimaryWeapon.pellets > 1 ? $" ×{stats.PrimaryWeapon.pellets}" : "")}";
            if (statsMode == 1)
            {
                infoText.text =
                    $"Убито: {game.Kills}" + (clock.Length > 0 ? $"\n{clock}" : "") + "\n" +
                    $"{weapon}\n" +
                    $"{stats.Range:0.#} м · урон {damage} · {stats.FireRate:0.#}/с";
            }
            else
            {
                infoText.text =
                    $"Убито муравьёв: {game.Kills}\n\n" +
                    $"{weapon}\n" +
                    $"Радиус: {stats.Range:0.#} м\n" +
                    $"Урон: {damage}\n" +
                    $"Выстрелов/с: {stats.FireRate:0.#}\n" +
                    $"Разброс: {stats.Spread:0.#}°\n" +
                    $"Поворот: {stats.TurnSpeed:0}°/с\n" +
                    $"Макс. скорость: {stats.TopSpeed * 3.6f:0} км/ч\n" +
                    $"Сцепление: x{stats.Grip:0.##}" +
                    (clock.Length > 0 ? $"\n\n{clock}\nФары (H): {DayNightCycle.HeadlightLabel(DayNightCycle.Instance.Headlights)}" : "");
            }
        }

        var defense = baseController.defense;
        if (refreshText) hintText.text = HintText();

        bool manualAim = TruckWeapons.ManualAim;
        crosshair.enabled = manualAim;
        if (manualAim)
        {
            float since = Time.unscaledTime - ProjectileSystem.LastAntHitTime;
            float k = Mathf.Clamp01(1f - since / 0.18f);
            crosshair.color = Color.Lerp(Color.white, ProjectileSystem.LastAntHitKill ? new Color(1f, 0.25f, 0.2f) : new Color(1f, 0.85f, 0.3f), k);
            crosshair.rectTransform.localScale = Vector3.one * (1f + 0.5f * k);
        }
        if (refreshText) aimModeText.text = manualAim ? SovietUI.Rich.Hi("РУЧНОЙ ОГОНЬ") + "  ЛКМ — стрелять из всех,  1-9 — выстрел из одного орудия,  ПКМ — прицел,  T — автоприцел" : "";

        gauges.Update(Truck.Car, Truck.Fuel, Truck.Armor);
        WatchFuel();
        UpdateTargetMode();
        UpdateAmmo();
        UpdateBase(defense);
        UpdateQueenBars();
        UpdateHillBars();
        UpdateEliteMarkers();
        // Bars and elite names are created lazily and land above the level-up cards: keep the cards on top.
        if (levelUpPanel != null && levelUpPanel.activeSelf) levelUpPanel.transform.SetAsLastSibling();

        toastTimer -= Time.unscaledDeltaTime;
        if (toastTimer <= 0f && toastQueue.Count > 0) { var next = toastQueue.Dequeue(); ShowToast(next.Key, next.Value); }
        var toastCol = toastFlash ? SovietUI.Danger : SovietUI.Cream;
        float toastA = Mathf.Clamp01(toastTimer);
        if (toastFlash) toastA *= Mathf.Repeat(Time.unscaledTime, 0.7f) < 0.4f ? 1f : 0.15f;
        // Fade the whole label: rich-text <color> spans ("Второе дыхание!") ignore the Text colour's alpha and never faded.
        toastText.color = new Color(toastCol.r, toastCol.g, toastCol.b, 1f);
        toastGroup.alpha = toastA;

        // no red screen flash when the truck is hit (removed on request); the DamageFlash image stays at alpha 0
        lastHealth = health.Current;
        flashAlpha = Mathf.MoveTowards(flashAlpha, 0f, Time.unscaledDeltaTime * 1.2f);
        damageFlash.color = new Color(0.8f, 0f, 0f, flashAlpha);

        var kb = Keyboard.current;
        if (kb != null && kb.iKey.wasPressedThisFrame && !levelUpPanel.activeSelf)
        {
            GameSettings.StatsPanel = (GameSettings.StatsPanel + 1) % 3;
            ShowToast("Статистика: " + StatsModeName(GameSettings.StatsPanel));
        }
        if (kb != null && levelUpPanel.activeSelf)
        {
            if (kb.digit1Key.wasPressedThisFrame || kb.numpad1Key.wasPressedThisFrame) Choose(0);
            else if (kb.digit2Key.wasPressedThisFrame || kb.numpad2Key.wasPressedThisFrame) Choose(1);
            else if (kb.digit3Key.wasPressedThisFrame || kb.numpad3Key.wasPressedThisFrame) Choose(2);
            else if (kb.digit4Key.wasPressedThisFrame || kb.numpad4Key.wasPressedThisFrame) Choose(3);
            else if (kb.digit5Key.wasPressedThisFrame || kb.numpad5Key.wasPressedThisFrame) Choose(4);
        }
    }

    // One toast per threshold and fill-up: 50% (plain), 25% and 10% (flashing red), empty (flashing red). Refuelling re-arms them.
    int fuelWarning;
    void WatchFuel()
    {
        var fuel = Truck.Fuel;
        if (fuel == null || !Truck.IsAlive) return;
        float f = fuel.Fraction;
        int level = fuel.IsEmpty ? 4 : f <= 0.10f ? 3 : f <= 0.25f ? 2 : f <= 0.50f ? 1 : 0;
        if (level > fuelWarning)
        {
            switch (level)
            {
                case 1: ShowToast("Топливо: половина бака"); break;
                case 2: ShowAlert("Топливо: 25% — пора на заправку", 5f); break;
                case 3: ShowAlert("Топливо: 10%! Почти пусто", 5f); break;
                default: ShowAlert("Бак пуст! Двигатель встал, едем на морковке", 5f); break;
            }
        }
        fuelWarning = level;
    }

    // Ammo strip under the weapon plate: a magazine bar for every magazine weapon, and the ammo belt of every weapon that has a special kind on it, one pip per slot
    // (kind colour, grey = standard), the slot that fires next is bigger. Hidden while all belts are standard (AMMO_BELT.md).
    void UpdateAmmo()
    {
        var ammo = Truck.Ammo;
        var weapons = Truck.Weapons;
        if (ammo == null || weapons == null) return;
        int mounts = weapons.MountCount;
        var sb = ammoBuilder;
        sb.Clear();
        int beltLines = 0;
        for (int m = 0; m < mounts; m++)
        {
            var slot = weapons.GetSlot(m);
            if (slot == null || slot.weapon == null) continue;
            var ctrl = slot.controller;
            bool belt = ammo.SpecialCount(m) > 0;
            bool mag = ctrl != null && ctrl.HasMagazine;
            string num = "";   // each gun gets a name heading instead of a number prefix
            int groupStart = sb.Length;
            if (belt)
            {
                beltLines++;
                if (sb.Length > 0) sb.Append("\n");
                sb.Append(num);
                for (int i = 0; i < AmmoInfo.BeltSlots; i++)
                {
                    var type = ammo.Effective(m, i);
                    bool next = i == ammo.NextSlot(m);
                    Color c = type == AmmoType.Standard ? new Color(0.55f, 0.55f, 0.5f) : AmmoInfo.Tint(type);
                    sb.Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(c)).Append("><size=").Append(next ? 42 : 30).Append(">").Append(next ? "■" : "▪").Append("</size></color> ");
                }
            }
            if (mag)
            {
                int barrels = ctrl.BarrelCount;
                if (barrels <= 1)
                {
                    beltLines++;
                    if (sb.Length > 0) sb.Append("\n");
                    sb.Append(num);
                    AppendMagazine(sb, ctrl);
                }
                else
                    for (int k = 0; k < barrels; k++)   // x2 / x4: every barrel shows its own share of the magazine
                    {
                        beltLines++;
                        if (sb.Length > 0) sb.Append("\n");
                        sb.Append(num).Append("<size=18>").Append(k + 1).Append("</size> ");
                        AppendBar(sb, ctrl.BarrelReload(k), ctrl.BarrelLeft(k), ctrl.BarrelCapacity(k), true);
                    }
            }
            // Coaxial PKTs (ZU-23): their own belt and reload.
            if (ctrl != null && ctrl.HasCoax)
            {
                int guns = ctrl.CoaxGuns;
                for (int k = 0; k < guns; k++)
                {
                    beltLines++;
                    if (sb.Length > 0) sb.Append("\n");
                    sb.Append(num).Append("<size=18>ПКТ").Append(guns > 1 ? " " + (k + 1) : "").Append("</size> ");
                    AppendBar(sb, ctrl.CoaxReloadProgress, ctrl.CoaxLeftOf(k), ctrl.CoaxSizeOf, guns > 1);
                }
            }
            if (sb.Length > groupStart)
            {
                string title = slot.weapon.displayName;
                sb.Insert(groupStart + (groupStart > 0 ? 1 : 0), "<size=18><color=#E8B040>" + (title ?? "").ToUpper() + "</color></size>\n");
            }
        }
        ammoText.text = sb.ToString();
        ammoText.transform.parent.gameObject.SetActive(sb.Length > 0);
        if (sb.Length > 0 && ammoRect != null)
        {
            // Fit the plate to the text (no empty strip right or below).
            var gen = ammoText.cachedTextGeneratorForLayout;
            var settings = ammoText.GetGenerationSettings(new Vector2(10000f, 10000f));
            float scale = ammoText.pixelsPerUnit;
            float w = gen.GetPreferredWidth(ammoText.text, settings) / scale + 34f;
            float h = gen.GetPreferredHeight(ammoText.text, settings) / scale + 24f;
            ammoRect.offsetMin = new Vector2(ammoRect.offsetMax.x - w, ammoRect.offsetMax.y - h);
        }
    }

    // Magazine readout: a ten-cell bar and "left / size"; while reloading the bar fills amber with the percentage.
    static void AppendMagazine(System.Text.StringBuilder sb, WeaponController ctrl) => AppendBar(sb, ctrl.ReloadProgress, ctrl.MagazineLeft, ctrl.MagazineSize);

    static void AppendBar(System.Text.StringBuilder sb, float reload, int left, int size, bool compact = false)
    {
        int cells = compact ? 6 : 10;
        bool reloading = reload >= 0f;
        float fill = reloading ? reload : size > 0 ? (float)left / size : 0f;
        int lit = Mathf.Clamp(Mathf.CeilToInt(fill * cells - 0.001f), 0, cells);
        string on = reloading ? "E8B040" : fill <= 0.2f ? "E0553A" : "D8D4C0";
        sb.Append("<color=#").Append(on).Append("><size=24>");
        for (int i = 0; i < lit; i++) sb.Append('■');
        sb.Append("</size></color><color=#55554C><size=24>");
        for (int i = lit; i < cells; i++) sb.Append('▪');
        sb.Append("</size></color>  ");
        if (reloading) sb.Append("<size=20><color=#E8B040>перезарядка</color></size>");
        else sb.Append("<size=22>").Append(left).Append("<size=17> / ").Append(size).Append("</size></size>");
    }

    public static string StatsModeName(int mode) => mode == 0 ? "скрыта" : mode == 1 ? "кратко" : "полная";

    // Size/visibility of the top-right stats plate for the chosen mode; the ammo strip sits under it.
    void ApplyStatsLayout()
    {
        int mode = GameSettings.StatsPanel;
        if (mode == appliedStats) return;
        appliedStats = mode;
        infoRect.gameObject.SetActive(mode != 0);
        float w = 350f, h = mode == 2 ? 350f : 128f;
        UIFactory.Place(infoRect, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-20f - w, -60f - h), new Vector2(-20f, -60f));
        infoText.fontSize = mode == 2 ? 21 : 19;
        float top = mode == 0 ? -60f : -70f - h;
        UIFactory.Place(targetModeText.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-450f, top - 34f), new Vector2(-20f, top));
        top -= 36f;
        UIFactory.Place(ammoRect, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-450f, top - 120f), new Vector2(-20f, top));
    }

    // The big map's side column covers the top-right HUD (stats, target mode, ammo): hide them so they don't show through.
    bool rightColumnHidden;
    void HideRightColumnUnderMap()
    {
        bool hide = MinimapUI.BigMapOpen;
        if (hide == rightColumnHidden) return;
        rightColumnHidden = hide;
        foreach (var rt in new RectTransform[] { infoRect, targetModeText.rectTransform, ammoRect })
        {
            var group = rt.GetComponent<CanvasGroup>();
            if (group == null) group = rt.gameObject.AddComponent<CanvasGroup>();
            group.alpha = hide ? 0f : 1f;
        }
    }

    // Small label under the stats plate: the auto-target mode and its keys; flashes on change.
    int shownTargetVersion;
    float targetFlash;
    void UpdateTargetMode()
    {
        if (shownTargetVersion != TargetModes.Version)
        {
            shownTargetVersion = TargetModes.Version;
            targetFlash = 1f;
        }
        targetFlash = Mathf.MoveTowards(targetFlash, 0f, Time.unscaledDeltaTime);
        string name = TargetModes.Name(TargetModes.Current);
        string head = "ЦЕЛЬ: " + (targetFlash > 0f ? SovietUI.Rich.Hi(name) : name);
        targetModeText.text = head + "  <size=14>Ctrl+1/2/3</size>";
        targetModeText.fontSize = targetFlash > 0f && ((int)(targetFlash * 6f) & 1) == 0 ? 24 : 20;
    }

    readonly Queue<KeyValuePair<string, float>> toastQueue = new Queue<KeyValuePair<string, float>>();

    // Several messages one after another: the first now, the rest as each one fades.
    public void ShowToastQueue(IList<string> messages, float secondsEach)
    {
        toastQueue.Clear();
        for (int i = 0; i < messages.Count; i++)
        {
            if (i == 0) ShowToast(messages[i], secondsEach);
            else toastQueue.Enqueue(new KeyValuePair<string, float>(messages[i], secondsEach));
        }
    }

    public void ShowToast(string message, float seconds = 3f)
    {
        toastText.text = message;
        toastTimer = seconds;
        toastFlash = false;
    }

    // Same toast line, flashing red.
    public void ShowAlert(string message, float seconds = 5f)
    {
        ShowToast(message, seconds);
        toastFlash = true;
    }

    public void ShowLevelUp(IReadOnlyList<UpgradeSystem.Option> choices, Action<int> callback, int pendingLevels = 1)
    {
        if (levelUpTitle != null) levelUpTitle.text = pendingLevels > 1 ? $"НОВЫХ УРОВНЕЙ: {pendingLevels}" : "НОВЫЙ УРОВЕНЬ";
        options = new List<UpgradeSystem.Option>(choices);
        onChoose = callback;
        bool specialOffer = options.Count > 0 && options[0].super > 0;
        for (int c = 0; c < 3; c++)
        {
            var toggle = levelUpPanel.transform.Find("AutoPick" + c);
            if (toggle != null) toggle.gameObject.SetActive(!specialOffer);
        }
        for (int i = 0; i < choiceButtons.Count; i++)
        {
            bool used = i < options.Count;
            choiceButtons[i].SetActive(used);
            if (!used) continue;
            float spacing = options.Count > 4 ? 340f : 420f;
            float halfWidth = options.Count > 4 ? 160f : 190f;
            float cx = (i - (options.Count - 1) * 0.5f) * spacing;
            bool special = options[i].super > 0;
            UIFactory.Place((RectTransform)choiceButtons[i].transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(cx - halfWidth, special ? -230f : -170f), new Vector2(cx + halfWidth, special ? 190f : 150f));
            var o = options[i];
            var tierColor = Cards.TierColor(o.tier);
            // Paper tinted by category; a coloured frame and tier name for anything above Common.
            choiceImages[i].color = Color.Lerp(Color.white, Cards.CategoryColor(o.category), 0.5f);
            // Night cards: moonlit blue paper, always framed, marked in the label.
            if (o.night) choiceImages[i].color = Color.Lerp(choiceImages[i].color, new Color(0.45f, 0.52f, 0.85f), 0.5f);
            choiceHeaders[i].color = Cards.HeaderColor(o.category);
            choiceOutlines[i].enabled = o.tier != CardTier.Common || o.night;
            choiceOutlines[i].effectColor = o.tier == CardTier.Common && o.night ? new Color(0.6f, 0.7f, 1f) : tierColor;
            choiceTiers[i].text = $"{(o.night ? "НОЧНАЯ · " : "")}{Cards.CategoryName(o.category)} · {Cards.TierName(o.tier).ToUpperInvariant()}";
            if (special) choiceTiers[i].text = "СУПЕР-КАРТА · УРОВЕНЬ " + (o.super >= 4 ? "55" : "25");
            choiceTiers[i].color = tierColor;
            choiceTitles[i].text = o.title.ToUpperInvariant();
            choiceTitles[i].fontSize = special ? SovietUI.Size.Sub : SovietUI.Size.Head;
            choiceTitles[i].resizeTextForBestFit = !special;
            choiceTexts[i].text = CardBody(o.description);
            choiceTexts[i].fontSize = special ? SovietUI.Size.Body : SovietUI.Size.Row;
            choiceTexts[i].resizeTextForBestFit = !special;
            choiceStamps[i].text = OnTruckStamp(o);
            choiceStamps[i].fontSize = special ? SovietUI.Size.Body : SovietUI.Size.Row;
            choiceStamps[i].resizeTextForBestFit = !special;
        }
        // The level itself gives a free bonus (LEVEL_BONUS.md): say how much.
        var experience = game.LocalTruck != null ? game.LocalTruck.Experience : null;
        if (levelUpHint != null)
        {
            int lvl = experience != null ? experience.Level : 1;
            levelUpHint.text = $"Уровень {lvl}: +{TruckStats.LevelBonusPerLevel * 100f:0.#}% урона и +{TruckStats.LevelBonusPerLevel * 100f:0.#}% здоровья (всего +{stats.LevelBonus * 100f:0.#}%)  ·  выберите " + (options.Count > 4 ? "1 / 2 / 3 / 4 / 5" : options.Count > 3 ? "1 / 2 / 3 / 4" : "1 / 2 / 3");
        }
        levelUpPanel.SetActive(true);
    }

    public void HideLevelUp() => levelUpPanel.SetActive(false);

    // Card body: the headline number big ("+7,4%"), the rest of the first line as its caption, extra lines small.
    static string CardBody(string s)
    {
        if (string.IsNullOrEmpty(s) || (s[0] != '+' && s[0] != '−' && s[0] != '-')) return s;
        int nl = s.IndexOf('\n');
        string first = nl >= 0 ? s.Substring(0, nl) : s;
        string rest = nl >= 0 ? "\n" + SovietUI.Rich.Small(s.Substring(nl + 1), 20) : "";
        int sp = first.IndexOf(' ');
        if (sp < 0) return "<size=40>" + first + "</size>" + rest;
        return "<size=40>" + first.Substring(0, sp) + "</size>\n" + first.Substring(sp + 1) + rest;
    }

    // Bottom line of a level-up card: what this card type gives the truck right now (not after this pick).
    string OnTruckStamp(UpgradeSystem.Option o)
    {
        if (o.super > 0)
        {
            return o.super >= 4 ? "Супер-карта (уровень 55)\nодин раз за игру" : "Супер-карта (уровень 25)\nодин раз за игру";
        }
        int n = 0;
        float sum = 0f;
        foreach (var p in stats.Picks)
        {
            if (p.type != (int)o.type) continue;
            n++;
            sum += p.value;
        }
        if (n == 0) return "Сейчас: нет\nВзято: 0";
        string now = Cards.Describe(o.type, sum);
        int sp = now.IndexOf(' ');
        if (sp > 0) now = now.Substring(0, sp);
        return "Сейчас: " + now + "\nВзято: " + n;
    }

    public void ShowDeath(GameManager.DeathReport r)
    {
        var time = TimeSpan.FromSeconds(r.lifetime);
        deathCards = r.cards;
        deathCardsLabel.text = r.cards.Length > 0 ? $"Карточки ({r.cards.Length})" : "Карточки: нет";
        string cards = r.cards.Length > 0 ? r.cards.Length.ToString() : "нет";
        string parts = r.parts.Count > 0 ? string.Join(", ", r.parts) : "только стартовые";
        deathText.text =
            $"<size=24>прожил {(int)time.TotalMinutes:00}:{time.Seconds:00}, убил муравьёв: {r.kills}</size>\n\n" +
            SovietUI.Rich.Bad("Потеряно:") + "\n" +
            $"Детали: {parts}\n" +
            $"Оружие на машине: {(r.weaponsLost.Count > 0 ? string.Join(", ", r.weaponsLost) : "только стартовое")}\n" +
            $"Биомасса в кузове: {r.cargo}\n\n" +
            SovietUI.Rich.Ok("Осталось:") + "\n" +
            $"Уровень {r.level}, опыт и карточки: {cards}\n" +
            $"Оружие на складе: {(r.weaponsKept.Count > 0 ? string.Join(", ", r.weaponsKept) : "нет")}\n" +
            $"Биомасса на складе: {r.storage}";
        deathPanel.SetActive(true);
    }

    public void HideDeath()
    {
        if (CardsPanel.Instance != null) CardsPanel.Instance.Close();
        deathPanel.SetActive(false);
    }

    void UpdateQueenBars()
    {
        int used = 0;
        var cam = Camera.main;
        var antManager = AntManager.Instance;
        if (cam != null && antManager != null)
        {
            Vector3 truck = Truck.transform.position;
            foreach (var a in antManager.Alive)
            {
                if (a.Role != AntRoleType.Queen || Vector3.Distance(a.position, truck) > queenBarDistance) continue;
                Vector3 screen = cam.WorldToScreenPoint(a.position + Vector3.up * (a.role.Height + a.yOffset + 1.5f));
                if (screen.z <= 0f) continue;
                if (used == queenBars.Count) AddQueenBar();
                var bar = queenBars[used];
                RectTransformUtility.ScreenPointToLocalPointInRectangle(hudRect, screen, null, out Vector2 local);
                bar.anchoredPosition = local;
                queenFills[used].anchorMax = new Vector2(Mathf.Clamp01(a.health / Mathf.Max(1f, a.maxHealth)), 1f);
                queenTexts[used].text = a.group is Anthill qh && AnthillSystem.Instance != null
                    ? $"Королева  {Mathf.CeilToInt(a.health)} / {Mathf.CeilToInt(a.maxHealth)}  ·  кладка {AnthillSystem.Instance.QueenBroodLeft(qh)}{(qh.queenFleeing ? "  ·  бежит" : "")}"
                    : $"Королева  {Mathf.CeilToInt(a.health)} / {Mathf.CeilToInt(a.maxHealth)}";
                if (!bar.gameObject.activeSelf) bar.gameObject.SetActive(true);
                used++;
            }
        }
        for (int i = used; i < queenBars.Count; i++)
            if (queenBars[i].gameObject.activeSelf) queenBars[i].gameObject.SetActive(false);
    }

    // Name, health and affix icons over the elites near the truck.
    EliteMarkers eliteMarkers;
    public float eliteMarkerDistance = 170f;

    void UpdateEliteMarkers()
    {
        if (eliteMarkers == null) eliteMarkers = new EliteMarkers(hud.transform, hudRect);
        eliteMarkers.Refresh(Camera.main, Truck != null ? Truck.transform.position : Vector3.zero, eliteMarkerDistance);
    }

    void UpdateHillBars()
    {
        int used = 0;
        var cam = Camera.main;
        var system = AnthillSystem.Instance;
        if (cam != null && system != null && Truck != null)
        {
            Vector3 truck = Truck.transform.position;
            foreach (var h in system.Anthills)
            {
                if (h.IsRuins || h.removed || h.view == null) continue;
                if (Vector3.Distance(h.position, truck) > hillBarDistance + h.radius) continue;
                Vector3 screen = cam.WorldToScreenPoint(h.position + Vector3.up * (h.view.Height + 3f));
                if (screen.z <= 0f) continue;
                if (used == hillBars.Count) AddHillBar();
                var bar = hillBars[used];
                RectTransformUtility.ScreenPointToLocalPointInRectangle(hudRect, screen, null, out Vector2 local);
                bar.anchoredPosition = local;
                hillFills[used].anchorMax = new Vector2(Mathf.Clamp01(h.health / Mathf.Max(1f, h.maxHealth)), 1f);
                hillTexts[used].text = $"{(h.abomination ? "Мерзость" : $"Муравейник ур.{h.level}")}  {Mathf.CeilToInt(h.health)} / {Mathf.CeilToInt(h.maxHealth)}";
                UpdateBroodBar(used, h, system);
                if (!bar.gameObject.activeSelf) bar.gameObject.SetActive(true);
                used++;
            }
        }
        for (int i = used; i < hillBars.Count; i++)
            if (hillBars[i].gameObject.activeSelf) hillBars[i].gameObject.SetActive(false);
    }

    void AddHillBar()
    {
        var fill = SovietUI.Bar("HillBar", hud.transform, new Color(0.85f, 0.5f, 0.2f), out var label, out _);
        var bar = (RectTransform)fill.parent.parent;
        bar.anchorMin = bar.anchorMax = new Vector2(0.5f, 0.5f);
        bar.sizeDelta = new Vector2(240f, 22f);
        label.fontSize = 15;
        hillBars.Add(bar);
        hillFills.Add(fill);
        hillTexts.Add(label);

        var broodFill = SovietUI.Bar("BroodBar", bar, new Color(0.9f, 0.85f, 0.55f), out var broodLabel, out _);
        var broodBar = (RectTransform)broodFill.parent.parent;
        broodBar.anchorMin = broodBar.anchorMax = new Vector2(0.5f, 0f);
        broodBar.pivot = new Vector2(0.5f, 1f);
        broodBar.anchoredPosition = new Vector2(0f, -2f);
        broodBar.sizeDelta = new Vector2(240f, 20f);
        broodLabel.fontSize = 13;
        broodBars.Add(broodBar);
        broodFills.Add(broodFill);
        broodTexts.Add(broodLabel);
        broodKeys.Add(int.MinValue);
    }

    // "Выводок N" = soldiers the hill can still lay under fire; "волна через N с" while the next wave is
    // counting down; "иссяк" once the store is empty. Text is rebuilt only when the numbers change.
    void UpdateBroodBar(int i, Anthill h, AnthillSystem system)
    {
        bool show = system.UsesBroodWaves(h);
        var bar = broodBars[i];
        if (bar.gameObject.activeSelf != show) bar.gameObject.SetActive(show);
        if (!show) return;
        // The queen is dead or got away: the hill lays nothing any more.
        if (!h.hasQueen)
        {
            broodFills[i].anchorMax = new Vector2(0f, 1f);
            if (broodKeys[i] != -2) { broodKeys[i] = -2; broodTexts[i].text = "Нет королевы — не плодится"; }
            return;
        }
        broodFills[i].anchorMax = new Vector2(Mathf.Clamp01(h.food / Mathf.Max(1f, system.FoodCap(h))), 1f);
        int left = system.BroodLeft(h);
        float waveIn = system.BroodWaveIn(h);
        int secs = waveIn < 0f ? -1 : Mathf.CeilToInt(waveIn);
        int key = left * 1000 + secs + 1;
        if (key == broodKeys[i]) return;
        broodKeys[i] = key;
        broodTexts[i].text = left <= 0 ? "Выводок иссяк"
            : secs >= 0 ? $"Выводок {left}  ·  волна через {secs} с"
            : $"Выводок {left}";
    }

    void AddQueenBar()
    {
        var fill = SovietUI.Bar("QueenBar", hud.transform, new Color(0.8f, 0.3f, 0.95f), out var label, out _);
        var bar = (RectTransform)fill.parent.parent;
        bar.anchorMin = bar.anchorMax = new Vector2(0.5f, 0.5f);
        bar.sizeDelta = new Vector2(240f, 24f);
        label.fontSize = 16;
        queenBars.Add(bar);
        queenFills.Add(fill);
        queenTexts.Add(label);
    }

    // Garage (base objective) health bar and the "base under attack" alert with direction and distance.
    void UpdateBase(BaseDefense defense)
    {
        if (defense == null || defense.Headquarters == null) return;
        var hq = defense.Headquarters;
        hqFill.anchorMax = new Vector2(hq.Fraction, 1f);
        // Base HP is only worth showing once it is damaged (or the garage is gone).
        bool hqShown = hq.destroyed || hq.Fraction < 0.999f;
        var hqBar = hqFill.parent.parent.gameObject;
        if (hqBar.activeSelf != hqShown) hqBar.SetActive(hqShown);
        hqText.text = hq.destroyed ? "Гараж разрушен" : $"Гараж  {Mathf.CeilToInt(hq.health)} / {Mathf.CeilToInt(hq.maxHealth)}";

        if (defense.LastAttackTime > lastAttackSeen + 30f)
        {
            // New attack (or the first hit after a quiet half minute).
            lastAttackSeen = defense.LastAttackTime;
            alertTimer = 6f;
        }
        else if (defense.LastAttackTime > lastAttackSeen)
        {
            lastAttackSeen = defense.LastAttackTime;
        }
        bool underAttack = game.GameTime - defense.LastAttackTime < 10f || defense.Invaded;
        alertTimer -= Time.unscaledDeltaTime;
        if (underAttack && (alertTimer > 0f || !baseController.IsInside(Truck.transform.position)))
        {
            Vector3 to = defense.Center - Truck.transform.position;
            to.y = 0f;
            alertText.text = $"БАЗА АТАКОВАНА!  {Arrow(to)} {to.magnitude:0} м";
            float pulse = 0.65f + 0.35f * Mathf.Sin(Time.unscaledTime * 6f);
            alertText.color = new Color(SovietUI.Danger.r, SovietUI.Danger.g, SovietUI.Danger.b, underAttack ? pulse : 0f);
        }
        else
        {
            alertText.text = "";
        }
    }

    // Direction to the base relative to where the camera looks, as an arrow.
    string Arrow(Vector3 worldDir)
    {
        var cam = Camera.main;
        Vector3 fwd = cam != null ? Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up) : Vector3.forward;
        float angle = Vector3.SignedAngle(fwd, worldDir, Vector3.up);
        string[] arrows = { "↑", "↗", "→", "↘", "↓", "↙", "←", "↖" };
        int i = Mathf.RoundToInt(Mathf.Repeat(angle, 360f) / 45f) % 8;
        return arrows[i];
    }

    public void ShowDefeat(string stats)
    {
        defeatText.text = "<size=26>Муравьи разрушили гараж</size>\n\n" + stats;
        levelUpPanel.SetActive(false);
        deathPanel.SetActive(false);
        defeatPanel.SetActive(true);
    }

    public void ShowVictory(string stats)
    {
        victoryText.text = "<size=26>Колония уничтожена. Ни одного муравья не осталось.</size>\n\n" + stats;
        levelUpPanel.SetActive(false);
        deathPanel.SetActive(false);
        victoryPanel.SetActive(true);
    }

    void BuildVictoryPanel(Transform root)
    {
        var dim = UIFactory.Image("VictoryPanel", root, new Color(0.02f, 0.08f, 0.03f, 0.88f));
        UIFactory.Stretch(dim.rectTransform);
        victoryPanel = dim.gameObject;
        var plate = SovietUI.LargePanel("Plate", dim.transform);
        UIFactory.PlaceCentered(plate.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1240f, 760f));
        var banner = SovietUI.RedPlate("Banner", plate.transform);
        UIFactory.PlaceCentered(banner.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 290f), new Vector2(980f, 120f));
        var title = SovietUI.Label("Title", banner.transform, 72, TextAnchor.MiddleCenter);
        title.text = "ПОБЕДА";
        UIFactory.Stretch(title.rectTransform);
        victoryText = SovietUI.Label("Text", plate.transform, 30, TextAnchor.MiddleCenter, false);
        UIFactory.Place(victoryText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-560f, -130f), new Vector2(560f, 210f));
        var cont = SovietUI.Button("Continue", plate.transform, () => { victoryPanel.SetActive(false); game.ContinueAfterVictory(); }, out var l1, 34);
        l1.text = "Продолжить игру";
        UIFactory.PlaceCentered((RectTransform)cont.transform, new Vector2(0.5f, 0.5f), new Vector2(-250f, -230f), new Vector2(460f, 84f));
        var menuBtn = SovietUI.Button("ToMenu", plate.transform, () => game.QuitToMenu(), out var l2, 34);
        l2.text = "В главное меню";
        UIFactory.PlaceCentered((RectTransform)menuBtn.transform, new Vector2(0.5f, 0.5f), new Vector2(250f, -230f), new Vector2(460f, 84f));
        SovietUI.Ants(plate.transform, 6);
        victoryPanel.SetActive(false);
    }

    void Choose(int index)
    {
        if (options == null || index >= options.Count) return;
        onChoose?.Invoke(index);
    }

    // ---------- Trailers ----------

    static readonly Color TrailerColor = new Color(0.85f, 0.45f, 0.15f), TrailerLowColor = new Color(0.95f, 0.15f, 0.1f);
    readonly RectTransform[] trailerFill = new RectTransform[TruckTrailers.Max];
    readonly Text[] trailerText = new Text[TruckTrailers.Max];
    readonly Image[] trailerFillImage = new Image[TruckTrailers.Max];
    readonly GameObject[] trailerBar = new GameObject[TruckTrailers.Max];
    TruckLoadout trailerLoadout;

    void UpdateTrailerBars()
    {
        var truck = Truck;
        var tr = truck != null ? truck.Trailers : null;
        // "Trailer destroyed" toast: bound to the current local truck's loadout.
        var loadout = truck != null ? truck.Loadout : null;
        if (loadout != trailerLoadout)
        {
            if (trailerLoadout != null) trailerLoadout.TrailerLost -= OnTrailerLost;
            trailerLoadout = loadout;
            if (trailerLoadout != null) trailerLoadout.TrailerLost += OnTrailerLost;
        }
        for (int i = 0; i < TruckTrailers.Max; i++)
        {
            bool on = tr != null && i < tr.Count && !truck.Loadout.Previewing;
            if (trailerBar[i].activeSelf != on) trailerBar[i].SetActive(on);
            if (!on) continue;
            float max = tr.MaxHealthOf(i), hp = Mathf.Max(0f, tr.HealthOf(i));
            float k = max > 0f ? hp / max : 0f;
            trailerFill[i].anchorMax = new Vector2(k, 1f);
            // Below 35% the bar blinks (the trailer smokes too).
            trailerFillImage[i].color = k < 0.35f && Mathf.Repeat(Time.unscaledTime, 0.8f) < 0.4f ? TrailerLowColor : TrailerColor;
            string label = tr.KindOf(i) == TruckTrailers.Kind.Heavy ? "Тяжёлый" : "Прицеп " + (i + 1);
            trailerText[i].text = $"{label}  {Mathf.CeilToInt(hp)}/{Mathf.CeilToInt(max)}";
        }
    }

    void OnTrailerLost(string gun, Vector3 at)
    {
        ShowToast(gun != null ? $"Прицеп уничтожен вместе с орудием: {gun}" : "Прицеп уничтожен");
    }

    // ---------- Construction ----------

    void Build()
    {
        var root = UIFactory.Canvas("HUD", transform, 0);
        MenuUI.VersionLabel(root);   // always visible (not only in the menus), so screenshots / reports name the build
        hud = new GameObject("Hud", typeof(RectTransform));
        hud.transform.SetParent(root, false);
        UIFactory.Stretch((RectTransform)hud.transform);
        hudRect = (RectTransform)hud.transform;
        var h = hud.transform;

        damageFlash = UIFactory.Image("DamageFlash", h, new Color(0.8f, 0f, 0f, 0f));
        UIFactory.Stretch(damageFlash.rectTransform);
        damageFlash.raycastTarget = false;

        xpFill = SovietUI.Bar("XpBar", h, new Color(0.3f, 0.65f, 1f), out xpText, out _);
        UIFactory.Place(xpFill.parent.parent as RectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(20f, -48f), new Vector2(-20f, -14f));

        hpFill = SovietUI.Bar("HpBar", h, new Color(0.85f, 0.2f, 0.2f), out hpText, out _);
        UIFactory.Place(hpFill.parent.parent as RectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(20f, -96f), new Vector2(440f, -60f));

        // Trailer health (TRAILERS.md): one bar per trailer right of the truck's, shown only while it has trailers.
        for (int i = 0; i < TruckTrailers.Max; i++)
        {
            trailerFill[i] = SovietUI.Bar("TrailerBar" + (i + 1), h, TrailerColor, out trailerText[i], out trailerFillImage[i]);
            trailerBar[i] = trailerFill[i].parent.parent.gameObject;
            float x0 = 450f + i * 205f;   // two bars end at 850, short of the centred timer plate
            UIFactory.Place(trailerBar[i].transform as RectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x0, -96f), new Vector2(x0 + 195f, -60f));
            trailerBar[i].SetActive(false);
        }

        cargoFill = SovietUI.Bar("CargoBar", h, CargoColor, out cargoText, out cargoFillImage);
        UIFactory.Place(cargoFill.parent.parent as RectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(20f, -134f), new Vector2(440f, -104f));

        storageText = SovietUI.Label("Storage", h, 24, TextAnchor.UpperLeft);
        UIFactory.Place(storageText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(22f, -172f), new Vector2(440f, -140f));

        var timerPlate = SovietUI.RedPlate("TimerPlate", h);
        timerPlate.raycastTarget = false;
        UIFactory.PlaceCentered(timerPlate.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -92f), new Vector2(190f, 66f));
        timeText = SovietUI.Label("Timer", timerPlate.transform, 46, TextAnchor.MiddleCenter);
        UIFactory.Stretch(timeText.rectTransform);

        angerText = SovietUI.Label("Anger", h, 22, TextAnchor.MiddleCenter);
        angerText.raycastTarget = false;
        UIFactory.PlaceCentered(angerText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -144f), new Vector2(300f, 30f));

        var infoPlate = SovietUI.Slab("InfoPlate", h);
        infoPlate.raycastTarget = false;
        infoRect = infoPlate.rectTransform;
        infoPlate.color = new Color(1f, 1f, 1f, 0.5f);   // 50% see-through; the text stays solid
        UIFactory.Place(infoPlate.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-450f, -350f), new Vector2(-20f, -60f));
        var infoBack = UIFactory.Image("Back", infoPlate.transform, new Color(0.03f, 0.04f, 0.02f, 0.38f));
        infoBack.raycastTarget = false;
        UIFactory.Place(infoBack.rectTransform, Vector2.zero, Vector2.one, new Vector2(10f, 10f), new Vector2(-10f, -10f));
        infoText = SovietUI.Label("Info", infoPlate.transform, 21, TextAnchor.UpperLeft, false, null, true);
        UIFactory.Place(infoText.rectTransform, Vector2.zero, Vector2.one, new Vector2(20f, 14f), new Vector2(-14f, -14f));

        targetModeText = SovietUI.Label("TargetMode", h, 20, TextAnchor.MiddleRight);
        targetModeText.raycastTarget = false;
        targetModeText.supportRichText = true;

        // Ammo strip: only shown once the truck carries special ammo packs.
        var ammoPlate = SovietUI.Slab("AmmoPlate", h);
        ammoPlate.raycastTarget = false;
        ammoRect = ammoPlate.rectTransform;
        ammoPlate.color = new Color(1f, 1f, 1f, 0.5f);
        UIFactory.Place(ammoPlate.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-450f, -480f), new Vector2(-20f, -360f));
        var ammoBack = UIFactory.Image("Back", ammoPlate.transform, new Color(0.03f, 0.04f, 0.02f, 0.38f));
        ammoBack.raycastTarget = false;
        UIFactory.Place(ammoBack.rectTransform, Vector2.zero, Vector2.one, new Vector2(10f, 10f), new Vector2(-10f, -10f));
        ammoText = SovietUI.Label("Ammo", ammoPlate.transform, 20, TextAnchor.UpperLeft, false, null, true);
        UIFactory.Place(ammoText.rectTransform, Vector2.zero, Vector2.one, new Vector2(20f, 12f), new Vector2(-14f, -12f));

        hintText = SovietUI.Label("Hint", h, 32, TextAnchor.MiddleCenter);
        UIFactory.Place(hintText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(-400f, 150f), new Vector2(400f, 200f));

        toastText = SovietUI.Label("Toast", h, 34, TextAnchor.MiddleCenter);
        UIFactory.Place(toastText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(-400f, 210f), new Vector2(400f, 260f));
        toastGroup = toastText.gameObject.AddComponent<CanvasGroup>();
        toastGroup.alpha = 0f;
        toastGroup.blocksRaycasts = false;

        crosshair = SovietUI.Label("Crosshair", h, 40, TextAnchor.MiddleCenter);
        crosshair.text = "+";
        UIFactory.Place(crosshair.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-30f, -30f), new Vector2(30f, 30f));

        aimModeText = SovietUI.Label("AimMode", h, 26, TextAnchor.MiddleCenter);
        UIFactory.Place(aimModeText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(-520f, 100f), new Vector2(520f, 140f));

        streakHud = new KillStreakHud(h);
        questHud = new StartQuestHud(h);
        if (h.gameObject.GetComponent<StructureHpBars>() == null) h.gameObject.AddComponent<StructureHpBars>();
        if (h.gameObject.GetComponent<GiantHpPlates>() == null) h.gameObject.AddComponent<GiantHpPlates>();
        taskHud = new TaskTrackerHud(h);
        gauges = new DriveGauges(h);
        BuildLevelUpPanel(h);
        BuildDeathPanel(h);
        BuildBaseHud(h);
        BuildDefeatPanel(h);
        BuildVictoryPanel(h);
    }

    void BuildLevelUpPanel(Transform root)
    {
        var dim = UIFactory.Image("LevelUpPanel", root, SovietUI.Dim);
        UIFactory.Stretch(dim.rectTransform);
        levelUpPanel = dim.gameObject;

        var banner = SovietUI.RedPlate("Banner", dim.transform);
        UIFactory.PlaceCentered(banner.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 275f), new Vector2(880f, 150f));
        // Two separate labels (one multi-line label with a <size> tag sat off-centre): heading in the
        // upper part, hint in the lower part, both middle-centred so padding is equal at any UI scale.
        var title = SovietUI.Label("Title", banner.transform, SovietUI.Size.Big, TextAnchor.MiddleCenter);
        title.text = "НОВЫЙ УРОВЕНЬ";
        levelUpTitle = title;
        UIFactory.Place(title.rectTransform, new Vector2(0f, 0.42f), Vector2.one, new Vector2(16f, 0f), new Vector2(-16f, -12f));
        var hint = SovietUI.Label("Hint", banner.transform, SovietUI.Size.Row, TextAnchor.MiddleCenter);
        hint.text = "Выберите улучшение (мышь или 1 / 2 / 3)";
        levelUpHint = hint;
        UIFactory.Place(hint.rectTransform, Vector2.zero, new Vector2(1f, 0.42f), new Vector2(16f, 12f), new Vector2(-16f, 0f));

        for (int i = 0; i < 5; i++)
        {
            int index = i;
            float x = (i - 1) * 420f;   // re-centred for the card count in ShowLevelUp
            var button = SovietUI.Card($"Choice{i + 1}", dim.transform, () => Choose(index), out var cTitle, out var cBody, out var cStamp, out var cKey);
            UIFactory.Place((RectTransform)button.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(x - 190f, -170f), new Vector2(x + 190f, 150f));
            var cardImage = button.GetComponent<Image>();
            choiceImages.Add(cardImage);
            var outline = cardImage.gameObject.AddComponent<Outline>();
            outline.effectDistance = new Vector2(5f, -5f);
            outline.enabled = false;
            choiceOutlines.Add(outline);
            // The card sprite has a baked red header; a category-coloured plate covers it (under the title text).
            var head = UIFactory.Image("Header", button.transform, Cards.HeaderColor(CardCategory.Firepower));
            head.raycastTarget = false;
            UIFactory.Place(head.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(2f, -55f), new Vector2(-2f, -2f));
            head.transform.SetSiblingIndex(0);
            choiceHeaders.Add(head);
            // Category · tier line on a dark strip under the title (readable on every tint).
            var strip = SovietUI.Inset("TierStrip", button.transform);
            UIFactory.Place(strip.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(14f, -90f), new Vector2(-14f, -60f));
            var tier = SovietUI.Label("Tier", strip.transform, SovietUI.Size.Small, TextAnchor.MiddleCenter, false);
            UIFactory.Stretch(tier.rectTransform);
            choiceTiers.Add(tier);
            cBody.rectTransform.offsetMax = new Vector2(-22f, -98f);
            cBody.rectTransform.offsetMin = new Vector2(22f, 100f);
            // Long hand-written texts (super cards) shrink to fit the body area instead of overflowing.
            cBody.resizeTextForBestFit = true;
            cBody.resizeTextMinSize = SovietUI.Size.Hint;
            cBody.resizeTextMaxSize = cBody.fontSize;
            cBody.horizontalOverflow = HorizontalWrapMode.Wrap;
            cBody.verticalOverflow = VerticalWrapMode.Truncate;
            choiceButtons.Add(button.gameObject);
            choiceTitles.Add(cTitle);
            choiceTexts.Add(cBody);
            choiceStamps.Add(cStamp);
            UIFactory.PlaceCentered(cStamp.rectTransform, new Vector2(0.5f, 0f), new Vector2(20f, 52f), new Vector2(330f, 96f));   // two lines: count, then the numbers
            cStamp.resizeTextMinSize = SovietUI.Size.Hint;
            cKey.text = $"[{i + 1}]";
            cKey.fontSize = SovietUI.Size.Small;
        }
        // Auto-pick switches, one per category: a ticked category is taken on the spot from later offers (and from this one).
        for (int c = 0; c < 3; c++)
        {
            var category = (CardCategory)c;
            int bit = 1 << c;
            var b = SovietUI.Button("AutoPick" + c, dim.transform, () => { }, out var label, SovietUI.Size.Body);
            label.resizeTextMinSize = SovietUI.Size.Hint;
            void Set()
            {
                bool on = (GameSettings.CardAutoPickMask & bit) != 0;
                label.text = $"автовыбор · {Cards.CategoryName(category)}: {(on ? SovietUI.Rich.Hi("ВКЛ") : "выкл")}";
            }
            b.onClick.AddListener(() =>
            {
                GameSettings.CardAutoPickMask ^= bit;
                Set();
                if (options == null || !levelUpPanel.activeSelf) return;
                int pick = UpgradeSystem.AutoPickIndex(options, GameSettings.CardAutoPickMask);
                if (pick >= 0) Choose(pick);
            });
            Set();
            var img = b.GetComponent<Image>();
            if (img != null) img.color = Color.Lerp(Color.white, Cards.CategoryColor(category), 0.45f);
            UIFactory.PlaceCentered((RectTransform)b.transform, new Vector2(0.5f, 0.5f), new Vector2((c - 1) * 420f, -215f), new Vector2(380f, 48f));
        }
        SovietUI.Ants(dim.transform, 6);
        levelUpPanel.SetActive(false);
    }

    void BuildBaseHud(Transform root)
    {
        hqFill = SovietUI.Bar("HqBar", root, new Color(0.35f, 0.6f, 0.95f), out hqText, out _);
        UIFactory.Place(hqFill.parent.parent as RectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(-220f, -158f), new Vector2(220f, -128f));
        alertText = SovietUI.Label("BaseAlert", root, 38, TextAnchor.MiddleCenter);
        UIFactory.Place(alertText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(-500f, -215f), new Vector2(500f, -165f));
    }

    void BuildDefeatPanel(Transform root)
    {
        var dim = UIFactory.Image("DefeatPanel", root, new Color(0.10f, 0.02f, 0.01f, 0.88f));
        UIFactory.Stretch(dim.rectTransform);
        defeatPanel = dim.gameObject;
        var plate = SovietUI.LargePanel("Plate", dim.transform);
        UIFactory.PlaceCentered(plate.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1240f, 760f));
        var banner = SovietUI.RedPlate("Banner", plate.transform);
        UIFactory.PlaceCentered(banner.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 290f), new Vector2(980f, 120f));
        defeatTitle = SovietUI.Label("Title", banner.transform, 72, TextAnchor.MiddleCenter);
        defeatTitle.text = "БАЗА ПОТЕРЯНА";
        UIFactory.Stretch(defeatTitle.rectTransform);
        defeatText = SovietUI.Label("Text", plate.transform, 30, TextAnchor.MiddleCenter, false);
        UIFactory.Place(defeatText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-560f, -130f), new Vector2(560f, 210f));
        var button = SovietUI.Button("NewGame", plate.transform, () => game.RestartAfterDefeat(), out var label, 34);
        label.text = "Новая игра";
        UIFactory.PlaceCentered((RectTransform)button.transform, new Vector2(0.5f, 0.5f), new Vector2(0f, -215f), new Vector2(460f, 84f));
        var note = SovietUI.Label("Note", plate.transform, 20, TextAnchor.MiddleCenter, false, SovietUI.Muted);
        note.text = "Сохранение этой игры удалено";
        UIFactory.PlaceCentered(note.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -300f), new Vector2(800f, 40f));
        SovietUI.Ants(plate.transform, 6);
        defeatPanel.SetActive(false);
    }

    void BuildDeathPanel(Transform root)
    {
        var dim = UIFactory.Image("DeathPanel", root, new Color(0.10f, 0.02f, 0.01f, 0.8f));
        UIFactory.Stretch(dim.rectTransform);
        deathPanel = dim.gameObject;
        var plate = SovietUI.LargePanel("Plate", dim.transform);
        UIFactory.PlaceCentered(plate.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1240f, 800f));
        var banner = SovietUI.RedPlate("Banner", plate.transform);
        UIFactory.PlaceCentered(banner.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 320f), new Vector2(980f, 110f));
        deathTitle = SovietUI.Label("Title", banner.transform, 62, TextAnchor.MiddleCenter);
        deathTitle.text = "ГРУЗОВИК УНИЧТОЖЕН";
        UIFactory.Stretch(deathTitle.rectTransform);

        var back = SovietUI.Inset("TextBack", plate.transform);
        UIFactory.Place(back.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-520f, -170f), new Vector2(520f, 240f));
        deathText = SovietUI.Label("Text", plate.transform, 28, TextAnchor.MiddleCenter, false);
        UIFactory.Place(deathText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-500f, -165f), new Vector2(500f, 235f));

        var button = SovietUI.Button("NewTruck", plate.transform, () => game.RespawnTruck(), out var label, 34);
        label.text = "Новый грузовик  (Enter)";
        UIFactory.PlaceCentered((RectTransform)button.transform, new Vector2(0.5f, 0.5f), new Vector2(0f, -290f), new Vector2(520f, 84f));

        var cardsButton = SovietUI.Button("DeathCards", plate.transform, () => CardsPanel.Instance?.Show(deathCards, "КАРТОЧКИ СОХРАНЕНЫ", false), out deathCardsLabel, 28);
        UIFactory.PlaceCentered((RectTransform)cardsButton.transform, new Vector2(0.5f, 0.5f), new Vector2(0f, -208f), new Vector2(420f, 60f));
        var restart = SovietUI.Button("DeathNewGame", plate.transform, () => game.menu?.ConfirmNewGame(), out var restartLabel, 24);
        restartLabel.text = "Новая игра…";
        UIFactory.PlaceCentered((RectTransform)restart.transform, new Vector2(0.5f, 0.5f), new Vector2(0f, -362f), new Vector2(320f, 48f));
        SovietUI.Ants(plate.transform, 6);
        deathPanel.SetActive(false);
    }
}
