using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// F1: anthill/ant statistics plus clickable DebugOptions switches. The current game speed
// (F2 in GameManager) is always shown when it differs from x1.
// Available in every build, release included (friends' test builds use it).
public class DebugOverlay : MonoBehaviour
{
    public GameManager game;
    public AntManager ants;
    public AnthillSystem anthills;
    public AnthillSettings settings;
    public DebugOptions options;
    public PerfTest perf;

    GameObject panel;
    Text text;
    Text speedText;
    Text stressText;
    Text coordsText;
    bool showCoords;
    Text directorText;
    bool showDirector;
    RectTransform canvasRt;
    float reportLayoutWidth = -1f;
    float directorRefresh;
    bool visible;
    UpgradeType debugCard = UpgradeType.Damage;
    int debugTier = -1; // -1 = natural odds
    CardTier? DebugTier => debugTier < 0 ? (CardTier?)null : (CardTier)debugTier;
    int debugAffix;
    int debugDebris;
    int debugPoi; int debugSecret; int debugBoss;
    int debugPerk;
    int debugWeapon;
    int debugHidden;

    public bool IsVisible => visible;
    float fps;
    readonly StringBuilder sb = new StringBuilder();
    readonly List<(Text label, Func<string> caption)> buttons = new List<(Text, Func<string>)>();
    Font font;

    void Awake()
    {
        var canvasGo = new GameObject("DebugCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasGo.transform.SetParent(transform, false);
        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 50; // above HUD, skills bar, cards and menus
        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 1f; // canvas is always 1080 tall, so ultrawide never pushes the grid off screen
        canvasRt = (RectTransform)canvasGo.transform;

        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        panel = new GameObject("DebugPanel", typeof(RectTransform), typeof(Image));
        panel.transform.SetParent(canvasGo.transform, false);
        var panelRt = (RectTransform)panel.transform;
        panelRt.anchorMin = Vector2.zero;
        panelRt.anchorMax = Vector2.one;
        panelRt.offsetMin = panelRt.offsetMax = Vector2.zero;
        panel.GetComponent<Image>().color = new Color(0.02f, 0.03f, 0.05f, 0.85f); // hides the HUD behind the panel
        // Report text: right of the button grid on wide screens, under it on narrow ones (LayoutReport).
        text = NewText(panel.transform, font, 18, TextAnchor.UpperLeft, Vector2.zero, Vector2.zero);
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Truncate;
        text.resizeTextForBestFit = true;
        text.resizeTextMinSize = 10;
        text.resizeTextMaxSize = 18;
        BuildButtons();
        speedText = NewText(canvasGo.transform, font, 30, TextAnchor.UpperCenter, Vector2.zero, Vector2.zero, true);
        speedText.color = new Color(1f, 0.85f, 0.3f);
        var speedRt = speedText.rectTransform;
        speedRt.anchorMin = speedRt.anchorMax = new Vector2(0.5f, 1f);
        speedRt.offsetMin = new Vector2(-200f, -160f);
        speedRt.offsetMax = new Vector2(200f, -115f);
        stressText = NewText(canvasGo.transform, font, 26, TextAnchor.UpperLeft, Vector2.zero, Vector2.zero, true);
        stressText.color = new Color(1f, 0.45f, 0.3f);
        var stressRt = stressText.rectTransform;
        stressRt.anchorMin = stressRt.anchorMax = new Vector2(0f, 1f);
        stressRt.offsetMin = new Vector2(20f, -180f);
        stressRt.offsetMax = new Vector2(520f, -60f);
        // F5: truck world coordinates (for reporting map bugs like invisible colliders).
        coordsText = NewText(canvasGo.transform, font, 24, TextAnchor.UpperCenter, Vector2.zero, Vector2.zero, true);
        coordsText.color = new Color(0.6f, 1f, 0.6f);
        var coordsRt = coordsText.rectTransform;
        coordsRt.anchorMin = coordsRt.anchorMax = new Vector2(0.5f, 1f);
        coordsRt.offsetMin = new Vector2(-300f, -200f);
        coordsRt.offsetMax = new Vector2(300f, -160f);
        // F6: Ant Director readout (dev builds), top middle, off by default, hidden while the F1 panel shows the same lines.
        directorText = NewText(canvasGo.transform, font, 17, TextAnchor.UpperCenter, Vector2.zero, Vector2.zero, true);
        directorText.color = new Color(0.75f, 0.9f, 1f);
        var dirRt = directorText.rectTransform;
        dirRt.anchorMin = dirRt.anchorMax = new Vector2(0.5f, 1f);
        dirRt.offsetMin = new Vector2(-700f, -270f);
        dirRt.offsetMax = new Vector2(700f, -205f);
        panel.SetActive(false);
    }

    // Buttons are filed into tabs: call Group("name") and every Add* after it goes under that tab.
    // To add an option, put one line under the right Group(...) (or start a new one).
    void BuildButtons()
    {
        if (options == null) return;
        DebugPresets.Init(options, settings);

        Group("Настройки");
        AddToggle(() => DebugOptions.MuteAll, v => DebugOptions.MuteAll = v, "Без звука");
        AddToggle(() => options.noLevelUps, v => options.noLevelUps = v, "Без повышения уровня");
        AddToggle(() => options.antsIgnorePlayer, v => options.antsIgnorePlayer = v, "Муравьи игнорируют грузовик");
        AddToggle(() => options.turretIgnoresAnts, v => options.turretIgnoresAnts = v, "Пушка не бьёт муравьёв");
        AddToggle(() => options.freezeTruck, v => options.freezeTruck = v, "Заморозить грузовик");
        AddToggle(() => options.invulnerable, v => options.invulnerable = v, "Бессмертие");
        AddToggle(() => options.baseInvincible, v => options.baseInvincible = v, "База неуязвима");
        AddToggle(() => options.antsIgnoreBase, v => options.antsIgnoreBase = v, "Муравьи не штурмуют базу");
        AddToggle(() => options.showWeaponDebug, v => options.showWeaponDebug = v, "Показать наводку");
        AddToggle(() => options.showEvolution, v => options.showEvolution = v, "Требования эволюции");
        AddToggle(() => options.antsAsCubes, v => options.antsAsCubes = v, "Муравьи кубами");
        AddToggle(() => options.towersHoldFire, v => options.towersHoldFire = v, "Башни не стреляют");
        AddToggle(() => options.infiniteFuel, v => options.infiniteFuel = v, "Бесконечное топливо");
        AddToggle(() => options.revealMap, v => options.revealMap = v, "Открыть всю карту");
        AddToggle(() => options.showIntents, v => options.showIntents = v, "Намерения групп");
        AddToggle(() => settings.healEnabled, v => settings.healEnabled = v, "Муравьи лечатся в холме");
        AddToggle(() => NightMods.Enabled, v => NightMods.Enabled = v, "Ночное поведение муравьёв");
        AddToggle(() => Blood.Enabled, v => Blood.Enabled = v, "Кровь");
        AddToggle(() => GameSettings.DamageNumbers, v => GameSettings.DamageNumbers = v, "Цифры урона");
        AddToggle(() => GameSettings.GfxEnhanced, v => GameSettings.GfxEnhanced = v, "Улучшенная графика");
        AddStepper(() => $"Тени: {GameSettings.ShadowQuality}", () => GameSettings.ShadowQuality--, () => GameSettings.ShadowQuality++);
        AddStepper(() => $"Сглаж.: {GameSettings.AntiAliasing}", () => GameSettings.AntiAliasing--, () => GameSettings.AntiAliasing++);
        AddToggle(() => GameSettings.UpscalerStp, v => GameSettings.UpscalerStp = v, "STP апскейлер");
        AddToggle(() => GameSettings.Ssao, v => GameSettings.Ssao = v, "SSAO");
        AddStepper(() => $"Колонн x{AnthillSystem.ForageSplit:0.#}", () => AnthillSystem.ForageSplit = Mathf.Max(1f, AnthillSystem.ForageSplit - 0.5f), () => AnthillSystem.ForageSplit = Mathf.Min(12f, AnthillSystem.ForageSplit + 0.5f));
        AddStepper(() => $"Видимость {settings.materializeRadius:0} м", () => settings.materializeRadius = Mathf.Max(80f, settings.materializeRadius - 40f), () => settings.materializeRadius = Mathf.Min(600f, settings.materializeRadius + 40f));
        AddStepper(() => $"Макс. ант: {settings.maxMaterializedAnts}", () => settings.maxMaterializedAnts = Mathf.Max(100, settings.maxMaterializedAnts - 100), () => settings.maxMaterializedAnts += 100);
        AddStepper(() => $"Эвол: {(Evolution.forcedTier >= 0 ? "фикс " : "")}{Evolution.Name(Evolution.Tier)}", () => Evolution.forcedTier = Mathf.Max(-1, Evolution.forcedTier - 1), () => Evolution.forcedTier = Mathf.Min(Evolution.MaxTier, Evolution.forcedTier + 1));
        AddStepper(() => $"Убийств: {Evolution.Kills}", () => Evolution.Kills -= 50, () => Evolution.Kills += 50);
        AddStepper(() => $"Крови: x{Blood.Amount:0.#}", () => Blood.Amount = Mathf.Max(0.25f, Blood.Amount - 0.25f), () => Blood.Amount = Mathf.Min(4f, Blood.Amount + 0.25f));
        AddStepper(() => $"Брызги: x{Blood.SizeScale:0.##}", () => Blood.SizeScale = Mathf.Max(0.25f, Blood.SizeScale - 0.25f), () => Blood.SizeScale = Mathf.Min(4f, Blood.SizeScale + 0.25f));
        AddStepper(() => $"Пятен: {Blood.DecalCount} / {Blood.MaxDecals}", () => Blood.MaxDecals = Blood.MaxDecals / 2, () => Blood.MaxDecals = Mathf.Max(1000, Blood.MaxDecals * 2));
        AddButton(() => "Смыть кровь", Blood.Clear);
        AddButton(() => CommandCenter.Instance != null && CommandCenter.Instance.Built ? $"Штаб: боеголовки {CommandCenter.Instance.Warheads}, перезарядка {CommandCenter.Instance.CooldownOf(WarheadKind.Nuke):0}/{CommandCenter.Instance.CooldownOf(WarheadKind.Iskander):0}/{CommandCenter.Instance.CooldownOf(WarheadKind.Cluster):0} с (выдать)" : "Штаб: построить и выдать", CommandCenter.DebugGrant);
        AddButton(() => "Штаб: ядерный удар на 400 м впереди (6 с)", () => CommandCenter.DebugStrikeAhead(WarheadKind.Nuke));
        AddButton(() => "Штаб: Искандер на 400 м впереди (6 с)", () => CommandCenter.DebugStrikeAhead(WarheadKind.Iskander));
        AddButton(() => "Штаб: кассетная на 400 м впереди (6 с)", () => CommandCenter.DebugStrikeAhead(WarheadKind.Cluster));
        AddButton(() => "Штаб: ядерная Mk2 на 400 м впереди (6 с)", () => CommandCenter.DebugStrikeAhead(WarheadKind.NukeMk2));
        AddButton(() => "Штаб: Искандер Mk2 на 400 м впереди (6 с)", () => CommandCenter.DebugStrikeAhead(WarheadKind.IskanderMk2));
        AddButton(() => "Штаб: кассетная Mk2 на 400 м впереди (8 с)", () => CommandCenter.DebugStrikeAhead(WarheadKind.ClusterMk2));
        AddButton(() => "Штаб: сбросить перезарядку", CommandCenter.DebugResetCooldown);
        AddButton(() => BaseCameras.Instance != null ? $"Камеры: ур. {BaseCameras.Instance.Tier} (след.)" : "Камеры: нет базы", BaseCameras.DebugCycle);
        AddButton(() => BaseRadar.Instance != null ? $"Радар: ур. {BaseRadar.Instance.Tier} (след.)" : "Радар: нет базы", BaseRadar.DebugCycle);
        AddToggle(() => BiomassSystem.MergeEnabled, v => BiomassSystem.MergeEnabled = v, "Слияние сфер");
        AddButton(() => { var b = GameManager.Instance?.biomass; return b == null ? "Сфер: -" : $"Сфер: {b.ActiveCount} (слито {b.MergedCount}); +300 тест"; }, () => GameManager.Instance?.biomass?.DebugStress(GameManager.Instance.LocalTruck, 300));
        AddStepper(() => $"Громкость: {Sfx.MasterVolume * 100f:0}%", () => Sfx.MasterVolume = Mathf.Max(0f, Sfx.MasterVolume - 0.1f), () => Sfx.MasterVolume = Mathf.Min(1.5f, Sfx.MasterVolume + 0.1f));
        AddButton(() => "Сбросить отладку", () => { DebugPresets.ResetToDefaults(); Toast("Отладка: настройки сброшены"); });
        for (int i = 1; i <= DebugPresets.SlotCount; i++)
        {
            int slot = i;
            AddButton(() => $"Слот {slot}: сохранить" + (DebugPresets.HasSlot(slot) ? " (занят)" : ""), () => { DebugPresets.Save(slot); Toast($"Отладка: сохранено в слот {slot}"); });
            AddButton(() => $"Слот {slot}: загрузить" + (DebugPresets.HasSlot(slot) ? "" : " (пусто)"), () => Toast(DebugPresets.Load(slot) ? $"Отладка: загружен слот {slot}" : $"Слот {slot} пуст"));
        }
        AddButton(() => "Сохранить игру сейчас", options.SaveNow);
        AddButton(() => "Загрузить сохранение", options.LoadNow);

        Group("Грузовик");
        AddButton(() => "Топливо: 10%", () => options.SetFuel(0.1f));
        AddButton(() => "Топливо: пусто", () => options.SetFuel(0f));
        AddButton(() => "Топливо: полный бак", () => options.SetFuel(1f));
        AddButton(() => "Патроны: все типы в ленты", () => options.GiveAmmoBelts());
        AddButton(() => "Колёса: гусеницы", () => options.GiveWheels("wheels_tracks"));
        AddButton(() => "Колёса: базовые", () => options.GiveWheels("wheels_basic"));
        AddButton(() => "Оружие: Максим x2", () => options.GiveWeapon("weapon_maxim"));
        AddButton(() => "Оружие: ДШК", () => options.GiveWeapon("weapon_dshk"));
        AddButton(() => "Оружие: Помпа", () => options.GiveWeapon("weapon_pump12"));
        AddButton(() => "Оружие: SPAS-12", () => options.GiveWeapon("weapon_spas12"));
        AddStepper(() => "Любое оружие: " + options.WeaponName(debugWeapon), () => debugWeapon = options.StepWeapon(debugWeapon, -1), () => debugWeapon = options.StepWeapon(debugWeapon, 1));
        AddButton(() => "Поставить это оружие (на крепление 0)", () => options.GiveWeaponIndex(debugWeapon));
        AddButton(() => "+ Болванка грузовика", () => options.SpawnDummyTruck());
        AddButton(() => "+ Болванка-муравей (бессмертный)", () => options.SpawnDummyAnt());
        AddButton(() => "Убрать болванки", options.RemoveDummyTrucks);
        AddButton(() => "Склад +100 / кузов +10", () => { options.AddStorage(100); options.AddCargo(10); });
        AddButton(() => "Склад +5000", () => options.AddStorage(5000));
        AddButton(() => "Склад −100 / кузов −10", () => { options.AddStorage(-100); options.AddCargo(-10); });
        AddButton(() => "+1 уровень (выбор карточки)", () => options.AddLevels(1));
        AddButton(() => "+5 уровней", () => options.AddLevels(5));
        int cardKinds =System.Enum.GetValues(typeof(UpgradeType)).Length;
        AddStepper(() => debugTier < 0 ? "Тир карточки: как выпадет" : $"Тир карточки: {Cards.TierName((CardTier)debugTier)}",
            () => debugTier = debugTier < 0 ? Cards.TierCount - 1 : debugTier - 1, () => debugTier = debugTier >= Cards.TierCount - 1 ? -1 : debugTier + 1);
        AddButton(() => "Все карточки +1", () => options.AddCards(null, 1, DebugTier));
        AddStepper(() => $"Карточка: {UpgradeSystem.Title(debugCard)}",
            () => debugCard = (UpgradeType)(((int)debugCard + cardKinds - 1) % cardKinds), () => debugCard = (UpgradeType)(((int)debugCard + 1) % cardKinds));
        AddButton(() => $"{UpgradeSystem.Title(debugCard)} +1", () => options.AddCards(debugCard, 1, DebugTier));
        AddButton(() => "Сбросить карточки", options.ResetCards);
        AddButton(() => "Умения: все + сброс перезарядки", options.GiveSkills);
        AddButton(() => "Умение: шипы (Z)", () => options.UseSkill(SkillType.Caltrops));
        AddButton(() => "Умение: ледяная волна (V)", () => options.UseSkill(SkillType.FrostNova));
        AddButton(() => "Умение: гром (G)", () => options.UseSkill(SkillType.Thunder));
        AddButton(() => "Умение: нитро (B)", () => options.UseSkill(SkillType.Nitro));
        AddButton(() => "Умение: огненная волна (N)", () => options.UseSkill(SkillType.FireNova));
        AddButton(() => "→ на базу", options.TeleportToBase);
        AddButton(() => "→ в ангар + гараж", options.OpenGarage);
        AddButton(() => "→ полигон (плоская сетка)", () => TestPolygon.TeleportTruck(options));
        AddButton(() => FpsStress.Active ? "■ полигон: нагрузка (FPS) — СТОП" : "→ полигон: нагрузка (FPS) — каждые 5 с 6x10 лёгких солдат", () => FpsStress.Toggle(options));
        AddStepper(() => options.HiddenTruckLabel(debugHidden),
            () => debugHidden = (debugHidden + 6) % 7, () => debugHidden = (debugHidden + 1) % 7);
        AddButton(() => "→ к скрытому грузовику", () => options.TeleportToHiddenTruck(debugHidden));
        AddButton(() => "Скрытые грузовики → лог", options.LogHiddenTrucks);
        AddButton(() => "Открыть все грузовики", () => { options.UnlockAllTrucks(); Toast("Отладка: все грузовики открыты"); });
        AddButton(() => "Убить грузовик", options.KillTruck);

        Group("Обломки и руины");
        AddStepper(() => $"Тип: {DebugOptions.DebrisKinds[debugDebris]}",
            () => debugDebris = (debugDebris + DebugOptions.DebrisKinds.Length - 1) % DebugOptions.DebrisKinds.Length, () => debugDebris = (debugDebris + 1) % DebugOptions.DebrisKinds.Length);
        AddButton(() => "Обломки (+руина) в 14 м впереди", () => options.SpawnDebrisAhead(debugDebris));
        AddButton(() => "Сломать ближайший реальный объект этого типа", () => options.BreakNearestProp(debugDebris));
        AddButton(() => "Сломать ближайший объект (любой)", () => options.BreakNearestProp(-1));
        AddButton(() => "Вернуть все объекты, убрать руины", options.RestoreAllProps);
        AddButton(() => $"Остов моего грузовика в 14 м впереди (всего {TruckWreck.All.Count})", options.SpawnWreckAhead);
        AddButton(() => "Убрать все остовы", options.RemoveAllWrecks);

        Group("Объекты карты (POI)");
        AddStepper(() => options.PoiLabel(debugPoi),
            () => debugPoi = Mathf.Max(0, debugPoi - 1), () => debugPoi = Mathf.Min(Mathf.Max(0, PoiSystem.Sites.Length - 1), debugPoi + 1));
        AddButton(() => "→ к этому POI", () => options.TeleportToPoi(debugPoi));
        AddButton(() => "Ближайшее здание POI: -25% прочности", options.DamageNearestPoi);
        AddButton(() => "Починить все здания POI", options.RestorePois);
        Group("Секретные объекты");
        AddStepper(() => options.SecretLabel(debugSecret),
            () => debugSecret = Mathf.Max(0, debugSecret - 1), () => debugSecret = Mathf.Min(Mathf.Max(0, SecretSites.All.Count - 1), debugSecret + 1));
        AddButton(() => "→ к этому объекту", () => options.TeleportToSecret(debugSecret));
        AddButton(() => "Вскрыть одно яйцо", () => options.PopSecretEggs(debugSecret, false));
        AddButton(() => "Вскрыть все яйца", () => options.PopSecretEggs(debugSecret, true));
        AddButton(() => "Вернуть все яйца", options.RestoreSecretSites);
        AddButton(() => "Сесть в БМП-2 (здесь)", () => options.BoardSecret("BMP2"));
        AddButton(() => "Сесть в Киллдозер (здесь)", () => options.BoardSecret("Killdozer"));
        // POI gameplay (TownSystem, TOWNS.md).
        AddButton(() => TownSystem.Instance != null ? TownSystem.Instance.DebugLabel(debugPoi) : "Города: нет", () => { });
        AddButton(() => "Убить муравьёв и холмы этого POI", () => TownSystem.Instance?.DebugClearAnts(debugPoi));
        AddButton(() => "Владелец: ничей", () => TownSystem.Instance?.DebugSetOwner(debugPoi, TownOwner.Neutral));
        AddButton(() => "Построить заставу бесплатно", () => TownSystem.Instance?.DebugBuildOutpost(debugPoi));
        AddButton(() => "Застава: рейд сейчас", () => TownSystem.Instance?.DebugRaidOutpost(debugPoi));
        AddButton(() => "Застава: потерять", () => TownSystem.Instance?.DebugLoseOutpost(debugPoi));
        AddButton(() => "Сигнал выживших сейчас", () => TownSystem.Instance?.DebugSignalNow());
        AddStepper(() => $"Перк: {TownSystem.PerkName((TownPerk)debugPerk)}", () => debugPerk = (debugPerk + 3) % 4, () => debugPerk = (debugPerk + 1) % 4);
        AddButton(() => "+1 выживший с этим перком", () => TownSystem.Instance?.DebugGrantPerk((TownPerk)debugPerk));
        AddButton(() => "Убрать всех выживших", () => TownSystem.Instance?.DebugClearPerks());
        AddButton(() => "Открыть все ракетные тайники", () => TownSystem.Instance?.DebugUnlockAllWeapons());

        Group("Боссы");
        AddStepper(() => $"Босс {debugBoss + 1}: {BossDefs.All[debugBoss].nameRu}",
            () => debugBoss = Mathf.Max(0, debugBoss - 1), () => debugBoss = Mathf.Min(BossDefs.Count - 1, debugBoss + 1));
        AddButton(() => "Призвать босса (120 м впереди)", () => DebugOptions.SpawnBoss(debugBoss, 120f));
        AddButton(() => "Призвать босса (60 м впереди)", () => DebugOptions.SpawnBoss(debugBoss, 60f));
        AddButton(() => "Убить босса", DebugOptions.KillBoss);
        AddButton(() => "HP босса: 10%", () => DebugOptions.SetBossHp(0.1f));
        AddButton(() => "HP босса: 50%", () => DebugOptions.SetBossHp(0.5f));
        AddButton(() => "HP босса: 100%", () => DebugOptions.SetBossHp(1f));
        AddButton(() => "Убрать всех боссов", DebugOptions.ClearBosses);
        AddButton(() => "→ полигон (плоская сетка)", () => TestPolygon.TeleportTruck(options));
        Group("Муравьи");
        AddStepper(() => $"Аффикс: {Elites.Title(Elites.All[debugAffix])}", () => debugAffix = (debugAffix + Elites.All.Length - 1) % Elites.All.Length, () => debugAffix = (debugAffix + 1) % Elites.All.Length);
        AddButton(() => "+ элита с этим аффиксом", () => options.SpawnElite(1, Elites.All[debugAffix]));
        AddButton(() => "+ 3 случайных элиты", () => options.SpawnElite(3));
        AddButton(() => "+ элита со ВСЕМИ аффиксами", options.SpawnMaxElite);
        AddButton(() => "+ охотник впереди", () => options.SpawnHunterAhead());
        AddButton(() => "+ 6 муравьёв-взрывников (атакуют)", () => options.SpawnFeralAnts(AntRoleType.Exploder, 6, 45f));
        AddButton(() => "+ 3 листореза (воруют груз)", () => options.SpawnFeralAnts(AntRoleType.Leafcutter, 3, 45f));
        AddButton(() => "+ 3 землероя (ныряют)", () => options.SpawnFeralAnts(AntRoleType.Burrower, 3, 55f));
        AddButton(() => "+ 4 плевальщика (стреляют кислотой)", () => options.SpawnFeralAnts(AntRoleType.Spitter, 4, 40f));
        AddButton(() => "+ громила (атакует)", () => options.SpawnFeralAnts(AntRoleType.Giant, 1, 80f));
        AddButton(() => "+ титан (атакует)", () => options.SpawnFeralAnts(AntRoleType.GiantTitan, 1, 80f));
        AddButton(() => "+ ужас (атакует)", () => options.SpawnFeralAnts(AntRoleType.GiantHorror, 1, 80f));
        AddButton(() => "+ 5 прыгунов (атакуют)", () => options.SpawnFeralAnts(AntRoleType.Hopper, 5, 40f));
        AddButton(() => "+ 6 солдат (атакуют)", () => options.SpawnFeralAnts(AntRoleType.Soldier, 6, 30f));
        AddButton(() => "+ 12 лёгких солдат (атакуют)", () => options.SpawnFeralAnts(AntRoleType.Light, 12, 40f));
        AddButton(() => "Муравьям рядом: −2 лапы", () => options.MaimNearbyAnts(2));
        AddButton(() => "Муравьям рядом: −4 лапы (при смерти)", () => options.MaimNearbyAnts(4));
        AddButton(() => "Муравьям рядом: −левая средняя", () => options.MaimNearbyAnts("Leg_L2"));
        AddButton(() => "Муравьям рядом: −передние", () => options.MaimNearbyAnts("Leg_L1", "Leg_R1"));
        AddButton(() => "Муравьям рядом: −задние", () => options.MaimNearbyAnts("Leg_L3", "Leg_R3"));

        Group("Муравейники");
        AddToggle(() => showDirector, v => showDirector = v, "Директор на экране (F6)");
        AddButton(() => "Директор: спровоцировать", () => anthills?.DebugProvoke());
        AddButton(() => "Директор: передышка вкл/выкл", () => anthills?.DebugDirectorRelax(!anthills.Relaxing));
        AddButton(() => "→ к ближайшему муравейнику", options.TeleportToNearestAnthill);
        AddButton(() => "+ 6 муравейников ур.3", () => options.SpawnAnthillsAroundTruck());
        AddButton(() => "Заполнить муравейники", options.FillAnthills);
        AddButton(() => "Припасы +100 всем муравейникам", () => options.AddSupplies(100f));
        AddButton(() => "Королева родилась (ближайший)", options.ForceQueenBirth);
        AddButton(() => "Уровень +1 (ближайший)", options.LevelUpNearestAnthill);
        AddButton(() => "Муравейник до 20% HP (ближайший)", options.HurtNearestAnthill);
        AddButton(() => "Мерзость у ближайшего города", options.BuildHiveNearest);
        AddButton(() => "Эволюция ближайшего холма (+1 тир)", options.EvolveHillNearest);
        AddButton(() => "→ к мерзости", options.TeleportToHive);
        AddButton(() => "Насыпи вокруг ближайшего муравейника", () => options.BuildMounds(false));
        AddButton(() => "Насыпи вокруг ВСЕХ муравейников", () => options.BuildMounds(true));
        AddButton(() => "Кольцо осады: сузить на шаг", options.TightenRing);
        AddButton(() => "Ярость муравьёв +10%", () => options.AddAnger(0.1f));
        AddButton(() => "Ярость муравьёв +50%", () => options.AddAnger(0.5f));
        AddButton(() => "→ к ближайшей деревне", options.TeleportToVillage);
        AddButton(() => "Щитоносцы: стена 3 (ближайший холм)", () => options.ShieldWallNearest(3));
        AddButton(() => "Щитоносцы: пирамида 6 (ближайший холм)", () => options.ShieldWallNearest(6));
        AddButton(() => "Щитоносцы: пирамида 10 (ближайший холм)", () => options.ShieldWallNearest(10));
        AddButton(() => "Колонны за припасами сейчас", options.ForceForagers);
        AddButton(() => "+ Рейд впереди (10+4)", () => options.SpawnRaidAhead());
        AddButton(() => "+ Экспедиция впереди", () => options.SpawnExpeditionAhead());
        AddButton(() => "Штурм сейчас", options.SiegeNow);
        AddButton(() => "Пропустить льготный период", options.SkipGrace);

        Group("База");
        AddButton(() => "Повредить стены (−40%)", options.DamageWalls);
        AddButton(() => "Починить базу", options.RepairBase);
        AddButton(() => $"Башни: {(BaseDefense.Instance != null && BaseDefense.Instance.Towers != null && BaseDefense.Instance.Towers.Towers.Count > 0 ? BaseDefense.Instance.Towers.Towers[0].WeaponName : "-")} → след.", options.TowersLevelUp);
        AddButton(() => $"Стены: Mk{(BaseDefense.Instance != null ? BaseDefense.Instance.WallTier : 0)} → +1", options.WallsTierUp);

        Group("Баланс");
        AddSlider(() => $"Злость муравьёв x{Balance.Anger:0.00}", () => Balance.Anger, v => Balance.Anger = v, Balance.AngerMin, Balance.AngerMax);
        AddSlider(() => $"Цены x{Balance.Prices:0.00} (кроме 50-60 и патронов)", () => Balance.Prices, v => Balance.Prices = v, Balance.PricesMin, Balance.PricesMax);
        AddButton(() => "Баланс: сбросить на x1", () => { Balance.Reset(); Toast("Баланс: x1"); });

        Group("Мир");
        AddButton(() => "Время: 22:00 (ночь)", () => options.SetHour(22f));
        AddButton(() => "Время: 09:00 (день)", () => options.SetHour(9f));
        AddButton(() => perf != null && perf.Running ? "Замер идёт…" : "Замер производительности", () => { if (perf != null) perf.Begin(); });
        AddButton(() => perf != null && perf.Running ? "Замер идёт…" : "Замер пейзажа (трава)", () => { if (perf != null) perf.BeginScenery(); });

        Group("Интерфейс");
        AddButton(() => "Проверка UI через 3 с (F7)", () => StartCoroutine(AuditLater(false)));
        AddButton(() => "Проверка UI x0.6/0.8/1.2 через 3 с", () => StartCoroutine(AuditLater(true)));

        BuildTabs();
        SetTab(0);
    }

    // Delay lets you close F1 and open the screen to check (menus run at timeScale 0: realtime wait).
    System.Collections.IEnumerator AuditLater(bool allScales)
    {
        visible = false;
        panel.SetActive(false);
        Toast("Проверка UI через 3 с: откройте нужный экран");
        yield return new WaitForSecondsRealtime(3f);
        RunAudit(allScales);
    }

    void RunAudit(bool allScales)
    {
        int n = allScales ? UiAudit.RunAllScales() : UiAudit.Run();
        Toast(n == 0 ? "Проверка UI: замечаний нет" : $"Проверка UI: {n} замечаний (консоль, ui_audit.txt)");
    }

    void Toast(string message)
    {
        if (game != null && game.ui != null) game.ui.ShowToast(message);
    }

    // ---------- Tabs ----------

    readonly List<string> groupNames = new List<string>();
    readonly List<List<GameObject>> groupObjects = new List<List<GameObject>>();
    readonly List<int> groupCounts = new List<int>();
    readonly List<Image> tabImages = new List<Image>();
    int tab;

    const int CellsPerTab = 44; // 4 columns x 11 rows fit under the tab bar
    string groupBase;
    int groupPage;

    void Group(string title)
    {
        groupBase = title;
        groupPage = 1;
        NewGroup(title);
    }

    // Start a continuation tab when the current one is full.
    void EnsureRoom()
    {
        if (groupCounts[groupCounts.Count - 1] < CellsPerTab) return;
        groupPage++;
        NewGroup($"{groupBase} {groupPage}");
    }

    void NewGroup(string title)
    {
        groupNames.Add(title);
        groupObjects.Add(new List<GameObject>());
        groupCounts.Add(0);
    }

    void BuildTabs()
    {
        float width = 140f;
        for (int i = 0; i < groupNames.Count; i++)
        {
            int index = i;
            var go = new GameObject("DebugTab", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(panel.transform, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            // Up to 8 tabs per row (1168 px, the grid width); a second row sits right under the first.
            float left = 20f + (i % 8) * (width + 6f);
            float top = TabTop - (i / 8) * 42f;
            rt.offsetMin = new Vector2(left, top - 38f);
            rt.offsetMax = new Vector2(left + width, top);
            tabImages.Add(go.GetComponent<Image>());
            go.GetComponent<Button>().onClick.AddListener(() => SetTab(index));
            var label = NewText(go.transform, font, 20, TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero, true);
            label.rectTransform.anchorMin = Vector2.zero;
            label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.offsetMin = new Vector2(4f, 0f);
            label.rectTransform.offsetMax = new Vector2(-4f, 0f);
            FitInside(label, 20);
            label.text = groupNames[i];
        }
    }

    void SetTab(int index)
    {
        tab = Mathf.Clamp(index, 0, groupNames.Count - 1);
        for (int g = 0; g < groupObjects.Count; g++)
            foreach (var go in groupObjects[g]) go.SetActive(g == tab);
        for (int i = 0; i < tabImages.Count; i++)
            tabImages[i].color = i == tab ? new Color(0.75f, 0.55f, 0.15f, 0.95f) : new Color(0.15f, 0.18f, 0.24f, 0.9f);
    }

    // Layout (canvas is 1080 tall): two tab rows at the top, 11 grid rows to y -532, report beside or below.
    const float TabTop = -16f;
    const float GridTop = -104f;
    const float GridRight = 1180f;
    const float GridBottom = -532f;

    // Wide screens: report in the column right of the grid. Narrow: under the grid, full width.
    void LayoutReport()
    {
        float w = canvasRt.rect.width;
        if (Mathf.Approximately(w, reportLayoutWidth)) return;
        reportLayoutWidth = w;
        var rt = text.rectTransform;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        if (w - GridRight >= 560f)
        {
            rt.offsetMin = new Vector2(GridRight + 20f, 16f);
            rt.offsetMax = new Vector2(-20f, -16f);
        }
        else
        {
            rt.offsetMin = new Vector2(20f, 16f);
            rt.offsetMax = new Vector2(-20f, GridBottom - 12f);
        }
    }

    void AddToggle(Func<bool> get, Action<bool> set, string title)
    {
        AddButton(() => (get() ? "[x] " : "[  ] ") + title, () => set(!get()));
    }

    // A cell with a label and − / + buttons.
    void AddStepper(Func<string> caption, Action dec, Action inc)
    {
        EnsureRoom();
        int cell = groupCounts[groupCounts.Count - 1];
        float top = GridTop - (cell / 4) * 38f;
        float left = 20f + (cell % 4) * 290f;
        var label = AddButton(caption, () => { });
        // Narrow the label cell and put the two buttons on its right.
        var rt = (RectTransform)label.transform.parent;
        rt.offsetMax = new Vector2(left + 190f, top);
        foreach (var (text, action, x) in new[] { ("−", dec, 192f), ("+", inc, 237f) })
        {
            var go = new GameObject("DebugStep", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(panel.transform, false);
            groupObjects[groupObjects.Count - 1].Add(go);
            var r = (RectTransform)go.transform;
            r.anchorMin = r.anchorMax = new Vector2(0f, 1f);
            r.offsetMin = new Vector2(left + x, top - 34f);
            r.offsetMax = new Vector2(left + x + 43f, top);
            go.GetComponent<Image>().color = new Color(0.2f, 0.25f, 0.3f, 0.9f);
            var act = action;
            go.GetComponent<Button>().onClick.AddListener(() => act());
            var t = NewText(go.transform, font, 24, TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero);
            t.rectTransform.anchorMin = Vector2.zero;
            t.rectTransform.anchorMax = Vector2.one;
            t.rectTransform.offsetMin = t.rectTransform.offsetMax = Vector2.zero;
            t.text = text;
        }
    }

    // A label cell (click = back to x1) and a slider in the next cell of the same row; snaps to 0.05.
    void AddSlider(Func<string> caption, Func<float> get, Action<float> set, float min, float max)
    {
        EnsureRoom();
        if (groupCounts[groupCounts.Count - 1] % 4 == 3) AddButton(() => "", () => { });   // keep the pair on one row
        AddButton(caption, () => set(1f));
        int g = groupCounts.Count - 1;
        int cell = groupCounts[g]++;
        float top = GridTop - (cell / 4) * 38f;
        float left = 20f + (cell % 4) * 290f;

        var go = new GameObject("DebugSlider", typeof(RectTransform), typeof(Image), typeof(Slider));
        go.transform.SetParent(panel.transform, false);
        groupObjects[g].Add(go);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
        rt.offsetMin = new Vector2(left, top - 34f);
        rt.offsetMax = new Vector2(left + 280f, top);
        go.GetComponent<Image>().color = new Color(0.1f, 0.12f, 0.16f, 0.85f);

        RectTransform Child(string name, Transform parent, Vector2 aMin, Vector2 aMax, Vector2 oMin, Vector2 oMax, Color? color)
        {
            var c = new GameObject(name, typeof(RectTransform));
            c.transform.SetParent(parent, false);
            var r = (RectTransform)c.transform;
            r.anchorMin = aMin; r.anchorMax = aMax; r.offsetMin = oMin; r.offsetMax = oMax;
            if (color.HasValue) c.AddComponent<Image>().color = color.Value;
            return r;
        }
        Child("Track", go.transform, new Vector2(0f, 0.4f), new Vector2(1f, 0.6f), new Vector2(14f, 0f), new Vector2(-14f, 0f), new Color(0.25f, 0.28f, 0.34f, 1f));
        var fillArea = Child("Fill Area", go.transform, new Vector2(0f, 0.4f), new Vector2(1f, 0.6f), new Vector2(14f, 0f), new Vector2(-14f, 0f), null);
        var fill = Child("Fill", fillArea, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(0.75f, 0.55f, 0.15f, 0.95f));
        var handleArea = Child("Handle Area", go.transform, Vector2.zero, Vector2.one, new Vector2(14f, 0f), new Vector2(-14f, 0f), null);
        var handle = Child("Handle", handleArea, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(-8f, 4f), new Vector2(8f, -4f), new Color(0.9f, 0.9f, 0.85f, 1f));

        var slider = go.GetComponent<Slider>();
        slider.fillRect = fill;
        slider.handleRect = handle;
        slider.targetGraphic = handle.GetComponent<Image>();
        slider.direction = Slider.Direction.LeftToRight;
        slider.minValue = min;
        slider.maxValue = max;
        slider.SetValueWithoutNotify(get());
        slider.onValueChanged.AddListener(v => set(Mathf.Round(v * 20f) / 20f));
        sliders.Add((slider, get));
    }

    readonly List<(Slider slider, Func<float> get)> sliders = new List<(Slider, Func<float>)>();

    Text AddButton(Func<string> caption, Action onClick)
    {
        // Four columns per tab under the tab bar.
        EnsureRoom();
        int g = groupCounts.Count - 1;
        int cell = groupCounts[g]++;
        float top = GridTop - (cell / 4) * 38f;
        float left = 20f + (cell % 4) * 290f;
        var go = new GameObject("DebugButton", typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(panel.transform, false);
        groupObjects[g].Add(go);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
        rt.offsetMin = new Vector2(left, top - 34f);
        rt.offsetMax = new Vector2(left + 280f, top);
        go.GetComponent<Image>().color = new Color(0.1f, 0.12f, 0.16f, 0.85f);
        go.GetComponent<Button>().onClick.AddListener(() => onClick());
        var label = NewText(go.transform, font, 18, TextAnchor.MiddleLeft, Vector2.zero, Vector2.zero);
        FitInside(label, 18);
        var lrt = label.rectTransform;
        lrt.anchorMin = Vector2.zero;
        lrt.anchorMax = Vector2.one;
        lrt.offsetMin = new Vector2(10f, 0f);
        lrt.offsetMax = Vector2.zero;
        buttons.Add((label, caption));
        return label;
    }

    void Update()
    {
        var kb = Keyboard.current;
        if (kb != null && DevMode.Enabled && kb.f1Key.wasPressedThisFrame)
        {
            visible = !visible;
            panel.SetActive(visible);
        }

        float dt = Time.unscaledDeltaTime;
        if (dt > 0f) fps = Mathf.Lerp(fps, 1f / dt, 0.05f);

        float speed = game.TimeSpeed;
        speedText.text = speed != 1f ? $"СКОРОСТЬ x{speed:0}" : "";
        FpsStress.Update(options, Time.deltaTime);
        stressText.text = FpsStress.Active ? FpsStress.Label(ants.AliveCount, fps) : "";

        if (kb != null && DevMode.Enabled && !MinimapUI.BigMapOpen && kb.f7Key.wasPressedThisFrame) RunAudit(false);   // F7 on the big map = teleport (MinimapUI)
        if (kb != null && DevMode.Enabled && kb.f5Key.wasPressedThisFrame) showCoords = !showCoords;
        var truck = showCoords ? game.LocalTruck : null;
        if (truck != null)
        {
            Vector3 p = truck.transform.position;
            float heading = truck.transform.eulerAngles.y;
            coordsText.text = $"X {p.x:0.0}   Y {p.y:0.0}   Z {p.z:0.0}   курс {heading:0}°";
        }
        else coordsText.text = "";

        if (kb != null && DevMode.Enabled && kb.f6Key.wasPressedThisFrame) showDirector = !showDirector;
        bool dir = showDirector && !visible && DevMode.Enabled && anthills != null && anthills.Active && game.IsStarted;
        if (!dir) directorText.text = "";
        else if ((directorRefresh -= dt) <= 0f)
        {
            directorRefresh = 0.5f;
            directorText.text = anthills.DirectorReport();
        }

        if (!visible) return;
        LayoutReport();
        text.text = BuildReport();
        foreach (var (label, caption) in buttons) label.text = caption();
        foreach (var (slider, get) in sliders) slider.SetValueWithoutNotify(get());
    }

    string BuildReport()
    {
        sb.Clear();
        sb.Append("<b>ОТЛАДКА (F1)</b>   F2 — скорость времени\n");
        sb.Append($"FPS: {fps:0}\n");
        sb.Append($"Муравьёв на сцене: {ants.AliveCount} / {settings.maxMaterializedAnts}   (одичавших {ants.FeralCount}, трупов {ants.CorpseCount})\n");
        sb.Append(ants.BlockReport()).Append('\n');

        if (anthills != null && anthills.Active)
        {
            int l1 = 0, l2 = 0, l3 = 0;
            foreach (var h in anthills.Anthills)
            {
                if (h.level == 1) l1++;
                else if (h.level == 2) l2++;
                else l3++;
            }
            sb.Append($"Муравейников: {anthills.Anthills.Count} / {settings.maxAnthills}   (ур.1: {l1}, ур.2: {l2}, ур.3: {l3})\n");
            sb.Append($"Всего муравьёв (численность): {anthills.TotalPopulation}\n");
            int storming = 0, raidAnts = 0;
            foreach (var r in anthills.Raids)
            {
                if (r.Storming) storming++;
                raidAnts += r.Population;
            }
            sb.Append($"Рейдов: {anthills.Raids.Count} (штурмуют {storming}, муравьёв {raidAnts}, всего вышло {anthills.RaidsLaunched})   льготный период: {(anthills.GraceActive ? (Difficulty.Directed ? "до провокации" : $"{anthills.GraceLeft:0} с") : "закончился")}\n");
            sb.Append(anthills.MusterReport()).Append('\n');
            sb.Append(anthills.DirectorReport()).Append('\n');
            int building = 0;
            foreach (var e in anthills.Expeditions) if (e.Building) building++;
            int ready = 0;
            foreach (var h in anthills.Anthills) if (h.queenReady) ready++;
            int foragerAnts = 0, carriers = 0;
            foreach (var f in anthills.Foragers)
            {
                foragerAnts += f.Population;
                if (f.carrying) carriers++;
            }
            sb.Append($"Эволюция: {Evolution.Name(Evolution.Tier)} (next {Evolution.NextGoalText})   крови: {Blood.ParticleCount} брызг, {Blood.DecalCount} пятен\n");
            sb.Append($"Колонны за припасами: {anthills.Foragers.Count} ({foragerAnts} муравьёв, с грузом {carriers}), привезено {anthills.SuppliesDelivered}, королев готово {ready}\n");
            sb.Append($"Экспедиций королев: {anthills.Expeditions.Count - building} в пути, {building} строят\n");
            sb.Append($"Элит на карте: {ants.EliteCount}, охотников: {anthills.HunterCount}, луж кислоты: {AcidPools.Active}\n");
            sb.Append($"Построено муравейников: {anthills.AnthillsBuilt}   уничтожено: {anthills.AnthillsDestroyed}   экспансий сорвано: {anthills.ExpansionsCancelled}\n");
            int covered = 0, hives = 0, hiveSites = 0;
            float front = float.MaxValue;
            foreach (var c in anthills.Colonies)
            {
                if (c.shields >= settings.abominationShields) covered++;
                if (c.hive != null) hives++;
                if (c.hiveBuilding) hiveSites++;
                if (c.hills > 0) front = Mathf.Min(front, c.baseDistance);
            }
            sb.Append($"Городов: {anthills.Colonies.Count} (под {settings.abominationShields}+ щитами {covered}), линия фронта {(front < float.MaxValue ? $"{front:0} м" : "—")} от базы, мерзостей {hives} (строится {hiveSites})\n");
            sb.Append($"Мега-холмы по тирам: I {anthills.MegaCount(1)}/{settings.MegaMax(1)}, II {anthills.MegaCount(2)}/{settings.MegaMax(2)}, III {anthills.MegaCount(3)}/{settings.MegaMax(3)}; готовы к эволюции {anthills.MegaEligibleCount()} (тишина {settings.megaQuietSeconds:0} с, стадия {Evolution.Tier}), рейдов великанов {anthills.GiantRaidCount()}, ярость великанов {anthills.GiantAnger:0.00}\n");
            if (anthills.BandsOn)
            {
                sb.Append($"Кольца: ярость {anthills.Anger:0.00} (время {anthills.AngerTime:0.00}, убийства {anthills.AngerKills:0.00}) |");
                for (int b = 0; b < anthills.BandCount; b++)
                {
                    int bh = 0;
                    foreach (var h in anthills.Anthills) if (!h.IsRuins && !h.abomination && anthills.BandOf(h.position) == b) bh++;
                    sb.Append($" {anthills.BandName(b)} {anthills.BandRadius(b):0} м: {bh} {(anthills.BandAwake(b) ? "бодр." : "спит")} |");
                }
                sb.Append('\n');
            }

            Anthill nearest = null;
            float best = float.MaxValue;
            Vector3 p = game.LocalTruck.transform.position;
            foreach (var h in anthills.Anthills)
            {
                float d = Vector3.Distance(p, h.position);
                if (d < best)
                {
                    best = d;
                    nearest = h;
                }
            }
            if (nearest != null)
            {
                var lv = settings.GetLevel(nearest.level);
                sb.Append($"\nБлижайший муравейник: {best:0} м, ур.{nearest.level} ({nearest.state}), HP {nearest.health:0}/{nearest.maxHealth:0}, королева {(nearest.hasQueen ? $"{nearest.queenHealth:0}/{nearest.queenMaxHealth:0} {(nearest.queenReturning ? "(идёт домой)" : nearest.queenOut ? "(снаружи)" : "(внутри)")}" : "мертва")}\n");
                sb.Append($"  рабочих {nearest.TotalWorkers}/{lv.workerCap} (дома {nearest.Workers}), солдат {nearest.TotalSoldiers}/{lv.soldierCap} (дома {nearest.Soldiers}, охрана {nearest.guardSoldiers}), на сцене {nearest.Materialized}, агр: {(nearest.aggro ? "да" : "нет")}\n");
                sb.Append(nearest.level < settings.MaxLevel
                    ? $"  уровень: {nearest.levelProgress:0}/{lv.levelUpSupplies:0} припасов\n"
                    : "  уровень: максимальный\n");
                sb.Append($"  королева: {(nearest.queenReady ? "ГОТОВА, ждёт свиту" : $"{nearest.queenProgress:0}/{anthills.QueenNeed(nearest):0}")}   привезено всего {nearest.totalSupplies:0}, еда {nearest.food:0}/{anthills.FoodCap(nearest):0}\n");
                if (options.showEvolution)
                {
                    sb.Append($"  глобальная эволюция: {Evolution.Name(Evolution.Tier)}, next {Evolution.NextGoalText}\n");
                    sb.Append(anthills.MegaRequirements(nearest));
                }
            }
        }
        AppendWeapons();
        sb.Append($"\nГрузовиков: {TruckEntity.All.Count}");
        return sb.ToString();
    }

    // Aim state of the local truck's weapons.
    void AppendWeapons()
    {
        var weapons = game.LocalTruck.Weapons;
        if (weapons == null) return;
        for (int m = 0; m < weapons.MountCount; m++)
        {
            var slot = weapons.GetSlot(m);
            if (slot.weapon == null || slot.controller == null) continue;
            var c = slot.controller;
            var r = slot.clearance;
            float min = r != null ? Mathf.Max(c.weapon.minElevation, r.MinElevationAt(c.Yaw)) : c.weapon.minElevation;
            sb.Append($"\n<b>Крепление {m}:</b> {slot.weapon.displayName}, тумба {slot.standHeight:0.00} м, ось {(r != null ? r.pivotHeight : 0f):0.00} м\n");
            sb.Append($"  поворот {c.Yaw:0}°, наклон {c.Elevation:0.#}° (допустимо {min:0.#}…{c.weapon.maxElevation:0}°), цель: {(c.HasTarget ? "есть" : "нет")}\n");
            if (r != null) sb.Append($"  мёртвая зона: спереди {r.deadZoneFront:0.0} / сбоку {r.deadZoneSide:0.0} / сзади {r.deadZoneRear:0.0} м\n");
            var ammo = game.LocalTruck.Ammo;
            if (ammo != null)
            {
                sb.Append("  лента:");
                for (int s = 0; s < AmmoInfo.BeltSlots; s++) sb.Append(s == ammo.NextSlot(m) ? " >" : " ").Append(AmmoInfo.Tag(ammo.Effective(m, s)));
                sb.Append('\n');
            }
        }
    }

    // Long captions shrink (down to 11) and wrap instead of spilling into the next cell.
    static void FitInside(Text t, int max)
    {
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Truncate;
        t.resizeTextForBestFit = true;
        t.resizeTextMinSize = 11;
        t.resizeTextMaxSize = max;
    }

    static Text NewText(Transform parent, Font font, int size, TextAnchor anchor, Vector2 min, Vector2 max, bool bold = false)
    {
        var go = new GameObject("Text", typeof(RectTransform), typeof(Text), typeof(Outline));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
        rt.offsetMin = min;
        rt.offsetMax = max;
        var t = go.GetComponent<Text>();
        t.font = font;
        t.fontSize = size;
        t.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
        t.alignment = anchor;
        t.color = Color.white;
        t.raycastTarget = false;
        t.supportRichText = true;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        go.GetComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.9f);
        return t;
    }
}
