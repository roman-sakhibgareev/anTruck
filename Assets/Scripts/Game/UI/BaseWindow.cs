using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// The "База" window of the garage (Docs/Design/BASE_REWORK.md): six tabs of big cards, each card shows the state,
// what the next step gives and one large button with the price. Everything is bought through WorldActions.
// Content is rebuilt only when something it shows changes (see Signature), so scrolling and presses stay calm.
public class BaseWindow
{
    const float ButtonW = 380f, ButtonH = 72f;
    static readonly string[] TabNames = { "Ремонт", "Башни", "Стены", "Свет", "Окраска", "Мины", "Штаб", "Заставы", "Задания" };

    readonly GameManager game;
    readonly BaseController baseController;
    readonly GameObject root;
    readonly Text header, hint;
    readonly Button[] tabButtons = new Button[TabNames.Length];
    readonly Text[] tabLabels = new Text[TabNames.Length];
    readonly RectTransform content;
    RectTransform sticky, viewRect;       // sticky strip above the scrolling list (Towers tab: picker + summary)
    bool useSticky;
    const float StickyH = 250f, ViewTop = 204f;
    readonly ScrollRect scroll;

    int tab, tower, lastSignature = int.MinValue;
    bool dirty = true;
    int lastTab = -1;

    // Preview bar (see BasePreview): shown instead of the window while an unbought upgrade is on display.
    readonly GarageView garageView;
    readonly CanvasGroup panelGroup;
    readonly GameObject bar;
    readonly Text barTitle;
    readonly Transform viewRow;
    BasePreview preview;
    Func<bool> previewCan, previewBuy;
    int previewPrice, previewView;
    Button previewBuyButton;
    Text previewBuyLabel;

    public GameObject Root => root;
    public bool IsOpen => root.activeSelf;
    public bool Previewing => bar.activeSelf;
    public int CurrentTab => tab;
    public int CurrentTower => tower;
    public BaseView View;

    // A spot of the base view was clicked: show that tab (and tower).
    public void SelectPlace(int newTab, int newTower)
    {
        if (bar.activeSelf) EndPreview();
        tab = Mathf.Clamp(newTab, 0, TabNames.Length - 1);
        if (newTower >= 0) tower = newTower;
        dirty = true;
    }

    BaseDefense Defense => baseController.defense;
    int Storage => baseController.Storage;
    int PlayerId => game.LocalPlayer != null ? game.LocalPlayer.id : -1;

    public BaseWindow(Transform canvas, GameManager game, BaseController baseController, GarageView garageView, Action close)
    {
        this.game = game;
        this.baseController = baseController;
        this.garageView = garageView;
        var panel = SovietUI.LargePanel("Base", canvas);
        panelGroup = panel.gameObject.AddComponent<CanvasGroup>();
        // Side panel: the base stays visible on the left (BaseView).
        UIFactory.Place(panel.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-1010f, 16f), new Vector2(-16f, -16f));
        root = panel.gameObject;

        header = SovietUI.Label("Header", panel.transform, 36, TextAnchor.MiddleLeft);
        UIFactory.Place(header.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(30f, -76f), new Vector2(-250f, -10f));
        var closeButton = SovietUI.FlatButton("Close", panel.transform, close, out var closeLabel, 26);
        closeLabel.text = "К грузовику";
        UIFactory.Place((RectTransform)closeButton.transform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-240f, -78f), new Vector2(-24f, -10f));

        // Segmented tab bar.
        var tabBar = new GameObject("Tabs", typeof(RectTransform));
        tabBar.transform.SetParent(panel.transform, false);
        UIFactory.Place((RectTransform)tabBar.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(24f, -156f), new Vector2(-24f, -88f));
        var row = tabBar.AddComponent<HorizontalLayoutGroup>();
        row.spacing = 8f;
        row.childControlWidth = row.childControlHeight = true;
        row.childForceExpandWidth = row.childForceExpandHeight = true;
        for (int i = 0; i < TabNames.Length; i++)
        {
            int index = i;
            tabButtons[i] = SovietUI.FlatButton("Tab" + i, tabBar.transform, () => SelectTab(index), out tabLabels[i], 22);
            tabLabels[i].text = TabNames[i];
        }

        hint = SovietUI.Body("Hint", panel.transform, 22, TextAnchor.MiddleLeft, SovietUI.Muted);
        UIFactory.Place(hint.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(34f, -200f), new Vector2(-34f, -160f));

        // Scrolling list of cards.
        var viewGo = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D));
        var view = (RectTransform)viewGo.transform;
        view.SetParent(panel.transform, false);
        UIFactory.Place(view, Vector2.zero, Vector2.one, new Vector2(24f, 22f), new Vector2(-50f, -ViewTop));   // right gap holds the scrollbar
        viewRect = view;
        var stickyGo = new GameObject("Sticky", typeof(RectTransform));
        sticky = (RectTransform)stickyGo.transform;
        sticky.SetParent(panel.transform, false);
        UIFactory.Place(sticky, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(30f, -ViewTop - StickyH), new Vector2(-56f, -ViewTop));
        var stickyList = stickyGo.AddComponent<VerticalLayoutGroup>();
        stickyList.spacing = 10f;
        stickyList.padding = new RectOffset(6, 6, 4, 0);
        stickyList.childControlWidth = stickyList.childControlHeight = true;
        stickyList.childForceExpandWidth = true;
        stickyList.childForceExpandHeight = false;
        stickyGo.SetActive(false);
        var catcher = viewGo.AddComponent<Image>();
        catcher.color = new Color(0f, 0f, 0f, 0f);
        var contentGo = new GameObject("Content", typeof(RectTransform));
        content = (RectTransform)contentGo.transform;
        content.SetParent(view, false);
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = new Vector2(1f, 1f);
        content.pivot = new Vector2(0.5f, 1f);
        content.sizeDelta = Vector2.zero;       // a fresh RectTransform is 100 x 100: stretched, that would widen the content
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

        // Visible scrollbar (groove + amber handle) right of the list; hidden while everything fits.
        var barImg = UIFactory.Image("ScrollBar", panel.transform, new Color(0f, 0f, 0f, 0.6f));
        UIFactory.Place(barImg.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-42f, 22f), new Vector2(-28f, -ViewTop));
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

        // Preview bar at the bottom of the screen: title, camera views, buy, back.
        var barPanel = SovietUI.LargePanel("BasePreviewBar", canvas);
        bar = barPanel.gameObject;
        UIFactory.Place(barPanel.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(-760f, 18f), new Vector2(760f, 188f));
        barTitle = SovietUI.Label("Title", bar.transform, 30, TextAnchor.MiddleLeft);
        UIFactory.Place(barTitle.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(24f, -58f), new Vector2(-24f, -8f));
        var viewsGo = new GameObject("Views", typeof(RectTransform));
        viewsGo.transform.SetParent(bar.transform, false);
        UIFactory.Place((RectTransform)viewsGo.transform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(24f, 16f), new Vector2(-24f, 100f));
        viewRow = viewsGo.transform;
        var viewsLayout = viewsGo.AddComponent<HorizontalLayoutGroup>();
        viewsLayout.spacing = 8f;
        viewsLayout.childControlWidth = viewsLayout.childControlHeight = true;
        viewsLayout.childForceExpandWidth = viewsLayout.childForceExpandHeight = true;
        var tip = SovietUI.Body("Tip", bar.transform, 20, TextAnchor.MiddleLeft, SovietUI.Muted);
        tip.text = "Мышь с зажатой кнопкой — вращать камеру, колесо — приблизить";
        UIFactory.Place(tip.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(24f, 102f), new Vector2(-24f, 128f));
        bar.SetActive(false);
    }

    public void Open()
    {
        root.SetActive(true);
        dirty = true;
        if (View != null) View.Show();
        Refresh();
    }

    public void Close()
    {
        EndPreview();
        root.SetActive(false);
        if (View != null) View.Hide();
    }

    // ---------- Preview ----------

    // Shows an upgrade without buying it: 'apply' puts it on the base, the bar offers camera views, buy and back.
    void Look(Transform card, BasePreview.Kind kind, int towerIndex, string title, int price, Func<bool> can, Func<bool> buy, Action apply)
    {
        var button = SovietUI.FlatButton("Look", card, () => BeginPreview(kind, towerIndex, title, price, can, buy, apply), out var label, 23);
        label.text = "Смотреть";
        Fit(button.gameObject, 170f, ButtonH, 0f);
    }

    void BeginPreview(BasePreview.Kind kind, int towerIndex, string title, int price, Func<bool> can, Func<bool> buy, Action apply)
    {
        var d = Defense;
        if (d == null) return;
        if (preview == null) preview = new BasePreview(d);
        preview.Show(kind, towerIndex, apply);
        previewCan = can;
        previewBuy = buy;
        previewPrice = price;
        barTitle.text = "ПРОСМОТР   " + title;
        panelGroup.alpha = 0f;
        panelGroup.blocksRaycasts = false;
        panelGroup.interactable = false;
        bar.SetActive(true);
        garageView.SetHidden(true);
        BuildViewButtons();
        SelectView(0);
        UpdateBar();
    }

    void BuildViewButtons()
    {
        for (int i = viewRow.childCount - 1; i >= 0; i--)
        {
            var child = viewRow.GetChild(i).gameObject;
            child.SetActive(false);
            UnityEngine.Object.Destroy(child);
        }
        for (int i = 0; i < preview.Views.Count; i++)
        {
            int index = i;
            var b = SovietUI.FlatButton("View" + i, viewRow, () => SelectView(index), out var label, 22);
            label.text = preview.Views[i].name;
        }
        AddBuyButtons();
    }

    // Buy and back buttons live at the end of the same row.
    void AddBuyButtons()
    {
        var buy = SovietUI.FlatButton("PreviewBuy", viewRow, BuyPreview, out var buyLabel, 22);
        var back = SovietUI.FlatButton("PreviewBack", viewRow, EndPreview, out var backLabel, 22);
        backLabel.text = "Назад";
        Fit(buy.gameObject, 260f, 0f, 0f);
        Fit(back.gameObject, 150f, 0f, 0f);
        previewBuyButton = buy;
        previewBuyLabel = buyLabel;
    }



    void SelectView(int index)
    {
        if (preview == null || preview.Views.Count == 0) return;
        previewView = Mathf.Clamp(index, 0, preview.Views.Count - 1);
        var v = preview.Views[previewView];
        var follow = garageView != null ? garageView.cameraFollow : null;
        if (follow != null) follow.FocusGarage(v.focus, v.yaw, v.pitch, v.dist);
        int k = 0;
        for (int i = 0; i < viewRow.childCount; i++)
        {
            var b = viewRow.GetChild(i).GetComponent<Button>();
            if (b == null || !b.name.StartsWith("View")) continue;
            b.image.color = k == previewView ? Color.white : new Color(0.62f, 0.62f, 0.62f, 1f);
            k++;
        }
    }

    void UpdateBar()
    {
        if (previewBuyButton == null) return;
        previewBuyLabel.text = $"Купить\n{previewPrice} био";
        previewBuyButton.interactable = previewCan != null && previewCan() && Storage >= previewPrice;
    }

    void BuyPreview()
    {
        var buy = previewBuy;
        EndPreview();                       // the base goes back first: purchases step from the committed state
        if (buy != null && buy()) dirty = true;
    }

    public void EndPreview()
    {
        if (!bar.activeSelf) return;
        if (preview != null) preview.End();
        bar.SetActive(false);
        panelGroup.alpha = 1f;
        panelGroup.blocksRaycasts = true;
        panelGroup.interactable = true;
        garageView.SetHidden(root.activeSelf);      // the base view keeps the garage UI hidden
        var follow = garageView.cameraFollow;
        if (follow != null) follow.ClearGarageFocus();
        if (root.activeSelf && View != null) View.Overview();
        dirty = true;
    }

    void SelectTab(int index)
    {
        tab = index;
        dirty = true;
    }

    // ---------- Frame ----------

    // Called every frame while the window is open: rebuilds the cards when a number they show changed.
    public void Refresh()
    {
        var defense = Defense;
        if (defense == null || !root.activeSelf) return;
        if (View != null) View.Sync();
        if (bar.activeSelf) { UpdateBar(); return; }
        int signature = Signature(defense);
        if (!dirty && signature == lastSignature) return;
        dirty = false;
        lastSignature = signature;
        Rebuild(defense);
    }

    int Signature(BaseDefense d)
    {
        unchecked
        {
            int h = Storage;
            h = h * 31 + tab;
            h = h * 31 + tower;
            h = h * 31 + d.WallTier;
            h = h * 31 + d.GarageTier;
            h = h * 31 + d.WallLayers;
            h = h * 31 + d.ThornTier;
            h = h * 31 + d.LampTier;
            h = h * 31 + d.Paint;
            h = h * 31 + (d.Mines != null ? d.Mines.Alive * 2 + (d.Mines.Laid ? 1 : 0) : 0);
            if (d.Radar != null) h = h * 31 + d.Radar.Tier;
            if (d.Command != null) h = h * 31 + (d.Command.Built ? 1 : 0) + d.Command.Warheads * 2 + (int)d.Command.Selected * 97 + d.Command.Stock(WarheadKind.Iskander) * 13 + d.Command.Stock(WarheadKind.Cluster) * 29 + Mathf.CeilToInt(d.Command.CooldownOf(WarheadKind.Nuke)) * 8 + Mathf.CeilToInt(d.Command.CooldownOf(WarheadKind.Iskander)) * 3 + Mathf.CeilToInt(d.Command.CooldownOf(WarheadKind.Cluster)) * 5 + (d.Command.Flying ? 4 : 0);
            foreach (StructureKind k in new[] { StructureKind.Wall, StructureKind.Gate, StructureKind.Tower, StructureKind.Garage })
            {
                h = h * 31 + d.TotalHealth(k, out _);
                h = h * 31 + d.RebuildCost(k, out int destroyed) + destroyed;
            }
            if (d.Towers != null)
                foreach (var t in d.Towers.Towers)
                    h = h * 31 + (t.WeaponId != null ? t.WeaponId.GetHashCode() : 0) + (int)t.ammo * 7 + t.ammoOwned * 13 + (t.structure != null && t.structure.destroyed ? 1 : 0);
            var towns = TownSystem.Instance;
            if (towns != null && tab >= 7)
            {
                h = h * 31 + towns.MissionsVersion;
                h = h * 31 + Mathf.FloorToInt(game.GameTime / 10f);
                foreach (var st in towns.Sites) h = h * 31 + st.s.owner * 3 + st.s.outpostTier + Mathf.CeilToInt(st.s.outpostHp / 100f) * 7;
            }
            return h;
        }
    }

    void Rebuild(BaseDefense d)
    {
        float keep = lastTab == tab ? content.anchoredPosition.y : 0f;
        lastTab = tab;
        for (int i = content.childCount - 1; i >= 0; i--)
        {
            var child = content.GetChild(i).gameObject;
            child.SetActive(false);
            UnityEngine.Object.Destroy(child);
        }
        for (int i = sticky.childCount - 1; i >= 0; i--)
        {
            var child = sticky.GetChild(i).gameObject;
            child.SetActive(false);
            UnityEngine.Object.Destroy(child);
        }
        useSticky = false;
        sticky.gameObject.SetActive(false);
        viewRect.offsetMax = new Vector2(-24f, -ViewTop);
        header.text = $"БАЗА     Склад: {SovietUI.Rich.Hi(Storage.ToString())} био";
        for (int i = 0; i < tabButtons.Length; i++)
        {
            bool on = i == tab;
            tabLabels[i].color = on ? SovietUI.Amber : SovietUI.Cream;
            tabButtons[i].image.color = on ? Color.white : new Color(0.62f, 0.62f, 0.62f, 1f);
        }
        switch (tab)
        {
            case 0: RepairTab(d); break;
            case 1: TowersTab(d); break;
            case 2: WallsTab(d); break;
            case 3: LampsTab(d); break;
            case 4: PaintTab(d); break;
            case 5: MinesTab(d); break;
            case 6: CommandTab(d); break;
            case 7: OutpostsTab(); break;
            default: MissionsTab(); break;
        }
        content.anchoredPosition = new Vector2(0f, keep);
    }

    // ---------- Tabs ----------

    static string KindName(StructureKind kind)
    {
        switch (kind)
        {
            case StructureKind.Wall: return "Стены";
            case StructureKind.Gate: return "Ворота";
            case StructureKind.Tower: return "Башни";
            default: return "Гараж";
        }
    }

    void RepairTab(BaseDefense d)
    {
        hint.text = "Ремонт и восстановление — за биомассу со склада";
        foreach (StructureKind kind in new[] { StructureKind.Wall, StructureKind.Gate, StructureKind.Tower, StructureKind.Garage })
        {
            int hp = d.TotalHealth(kind, out float max);
            int repairCost = d.RepairCost(kind, out float missing, out int damaged);
            int rebuildCost = d.RebuildCost(kind, out int destroyed);
            var card = Card(116f);
            Info(card, KindName(kind) + "\n" + SovietUI.Rich.Small($"прочность {hp} / {Mathf.RoundToInt(max)}" +
                (destroyed > 0 ? ", " + SovietUI.Rich.Bad($"разрушено: {destroyed}") : ""), 21));
            var k = kind;
            Buy(card, damaged > 0 ? $"Починить {Mathf.RoundToInt(missing)} HP\n{repairCost} био" : "Всё цело",
                damaged > 0 && Storage >= repairCost, () => WorldActions.TryRepairBase(PlayerId, k, false), 270f);
            Buy(card, destroyed > 0 ? $"Восстановить ({destroyed})\n{rebuildCost} био" : "Нечего строить",
                destroyed > 0 && Storage >= rebuildCost, () => WorldActions.TryRepairBase(PlayerId, k, true), 270f);
        }
    }

    void TowersTab(BaseDefense d)
    {
        var towers = d.Towers;
        if (towers == null || towers.Towers.Count == 0) { hint.text = "Башен нет"; return; }
        tower = Mathf.Clamp(tower, 0, towers.Towers.Count - 1);
        hint.text = "Орудие покупается для каждой башни отдельно, патроны — один вид на башню";

        // Tower picker and summary stay pinned above the scrolling list.
        useSticky = true;
        sticky.gameObject.SetActive(true);
        viewRect.offsetMax = new Vector2(-24f, -ViewTop - StickyH);
        // Tower picker: a row of big square buttons.
        var pick = Row(84f);
        for (int i = 0; i < towers.Towers.Count; i++)
        {
            int index = i;
            var t = towers.Towers[i];
            var b = SovietUI.FlatButton("Tower" + i, pick, () => { tower = index; dirty = true; }, out var label, 30);
            bool selected = i == tower;
            bool broken = t.structure != null && t.structure.destroyed;
            label.text = (i + 1).ToString();
            label.color = broken ? SovietUI.Danger : selected ? SovietUI.Amber : SovietUI.Cream;
            b.image.color = selected ? Color.white : new Color(0.6f, 0.6f, 0.6f, 1f);
            Fit(b.gameObject, 0f, 76f, 1f);
        }

        var tw = towers.Towers[tower];
        bool destroyedTower = tw.structure != null && tw.structure.destroyed;
        var summary = Card(150f);
        string ammoLine = $"Патроны: {SovietUI.Rich.Hi(AmmoInfo.Name(tw.ammo))}";
        Info(summary, $"Башня {tower + 1}" + (destroyedTower ? "  " + SovietUI.Rich.Bad("разрушена") : "") + "\n" +
            SovietUI.Rich.Small($"Орудие: {SovietUI.Rich.Hi(tw.WeaponName)}\nДальность {Mathf.RoundToInt(tw.Range)} м,  урон/с ≈ {Mathf.RoundToInt(tw.Dps)}\n{ammoLine}", 21));

        useSticky = false;
        Heading("Орудие");
        foreach (var part in towers.Weapons())
        {
            var w = part.weapon;
            bool installed = tw.part == part;
            int rest = 0;
            foreach (var other in towers.Towers) if (other.part != part && !(other.structure != null && other.structure.destroyed)) rest++;
            var card = Card(116f);
            int price = part.FullPrice;
            string lockWhy = TownSystem.LockReason(part);
            int barrels = 0;
            if (w.salvo && w.model != null)
                foreach (var tr in w.model.GetComponentsInChildren<Transform>(true)) if (tr.name.Contains("_Muzzle_")) barrels++;
            barrels = Mathf.Max(1, barrels);
            float shots = w.BaseStat(StatType.FireRate) * BaseUpgrades.TowerRateFactor * TownSystem.TowerRateMul;
            float perShot = w.BaseStat(StatType.Damage) * Mathf.Max(1, w.pellets) * barrels;
            string tier = part.upgradeOf != null ? "  " : "";
            Info(card, tier + part.displayName + "\n" + SovietUI.Rich.Small($"урон {SovietUI.Rich.Hi(perShot.ToString("0.#"))} x {shots:0.0}/с   дальность {Mathf.RoundToInt(Mathf.Max(BaseTowers.MinCoverRange, w.BaseStat(StatType.Range)))} м   цена {price} био" + (lockWhy != null ? "\n" + SovietUI.Rich.Bad(lockWhy) : ""), 21));
            string partId = part.id;
            bool canBuy = !installed && !destroyedTower && lockWhy == null;
            if (canBuy)
            {
                int ti = tower;
                var twc = tw;
                var partRef = part;
                Look(card, BasePreview.Kind.Tower, ti, $"Башня {ti + 1}: {part.displayName}", price, () => true,
                    () => WorldActions.TrySetTowerGun(PlayerId, ti, partId), () => towers.SetGun(twc, partRef));
            }
            Buy(card, installed ? "Установлено" : $"На башню {tower + 1}\n{price} био", canBuy && Storage >= price,
                () => WorldActions.TrySetTowerGun(PlayerId, tower, partId), 250f);
            var captured = part;
            Buy(card, rest == 0 ? "Везде" : $"На все ({rest})\n{rest * price} био", rest > 0 && lockWhy == null && Storage >= rest * price,
                () => SetAll(captured), 250f);
        }

        Heading("Патроны для башни " + (tower + 1));
        var ammoTypes = new List<AmmoType> { AmmoType.Standard };
        ammoTypes.AddRange(AmmoInfo.Special);
        foreach (var ammo in ammoTypes)
        {
            if (tw.def != null && !tw.def.Accepts(ammo)) continue;
            bool current = tw.ammo == ammo, owned = tw.Owns(ammo);
            int price = AmmoInfo.TowerPrice(ammo);
            var card = Card(104f);
            Info(card, AmmoInfo.Name(ammo) + "\n" + SovietUI.Rich.Small(SovietUI.Rich.Mute(AmmoInfo.Description(ammo)), 19));
            var a = ammo;
            string label = current ? "Заряжено" : owned ? "Зарядить" : $"Купить\n{price} био";
            Buy(card, label, !current && !destroyedTower && (owned || Storage >= price), () => WorldActions.TrySetTowerAmmo(PlayerId, tower, a), 250f);

            // Same ammo on every standing tower that takes it and does not have it loaded yet.
            int rest = 0, cost = 0;
            foreach (var other in towers.Towers)
            {
                if ((other.structure != null && other.structure.destroyed) || other.ammo == ammo || (other.def != null && !other.def.Accepts(ammo))) continue;
                rest++;
                if (!other.Owns(ammo)) cost += price;
            }
            Buy(card, rest == 0 ? "Везде" : $"На все ({rest})\n{cost} био", rest > 0 && Storage >= cost, () => SetAllAmmo(a), 250f);
        }
    }

    // One ammo kind on every standing tower, as far as the storage reaches.
    bool SetAllAmmo(AmmoType ammo)
    {
        var towers = Defense.Towers;
        bool any = false;
        for (int i = 0; i < towers.Towers.Count; i++)
        {
            var t = towers.Towers[i];
            if (t.ammo == ammo || (t.structure != null && t.structure.destroyed) || (t.def != null && !t.def.Accepts(ammo))) continue;
            if (!WorldActions.TrySetTowerAmmo(PlayerId, i, ammo)) break;
            any = true;
        }
        return any;
    }

    // One weapon on every standing tower that does not have it, as far as the storage reaches.
    bool SetAll(TruckPart part)
    {
        var towers = Defense.Towers;
        bool any = false;
        for (int i = 0; i < towers.Towers.Count; i++)
        {
            var t = towers.Towers[i];
            if (t.part == part || (t.structure != null && t.structure.destroyed)) continue;
            if (!WorldActions.TrySetTowerGun(PlayerId, i, part.id)) break;
            any = true;
        }
        return any;
    }

    void WallsTab(BaseDefense d)
    {
        hint.text = "Внешние кольца и шипы работают на всех стенах";
        int storage = Storage;

        // Tier of the perimeter wall.
        int wt = d.WallTier, wmax = d.MaxWallTier;
        bool maxed = wt >= wmax;
        var cur = d.WallTierDef(wt);
        string stats = $"Прочность сегмента {Mathf.RoundToInt(d.settings.segmentHealth * cur.healthMultiplier)}";
        if (!maxed) stats += " → " + SovietUI.Rich.Ok(Mathf.RoundToInt(d.settings.segmentHealth * d.WallTierDef(wt + 1).healthMultiplier).ToString());
        var tierCard = Card(128f);
        Info(tierCard, $"Стены Mk{wt} / Mk{wmax} — {BaseDefense.WallTierName(wt)}\n" + SovietUI.Rich.Small(stats, 21));
        int tierPrice = maxed ? 0 : d.WallTierDef(wt + 1).price;
        if (!maxed) Look(tierCard, BasePreview.Kind.Walls, -1, $"Стены Mk{wt + 1}", tierPrice, () => true, () => WorldActions.TryUpgradeWalls(PlayerId), () => d.SetWallTier(wt + 1));
        Buy(tierCard, maxed ? "Максимум" : $"Стены Mk{wt + 1}\n{tierPrice} био", !maxed && storage >= tierPrice, () => WorldActions.TryUpgradeWalls(PlayerId));

        // The garage itself.
        int gt = d.GarageTier;
        bool gMaxed = gt >= BaseDefense.MaxGarageTier;
        var garageCard = Card(128f);
        float gNow = d.Headquarters.maxHealth, gNext = gNow / (gt >= 2 ? d.settings.garageMk2HealthMultiplier : 1f) * d.settings.garageMk2HealthMultiplier;
        Info(garageCard, $"Ангар Mk{gt} / Mk{BaseDefense.MaxGarageTier}\n" + SovietUI.Rich.Small(
            $"Прочность {Mathf.RoundToInt(gNow)}" + (gMaxed ? "" : " → " + SovietUI.Rich.Ok(Mathf.RoundToInt(gNext).ToString()) + ", новые стены"), 21));
        int gPrice = gMaxed ? 0 : d.settings.garageMk2Price;
        if (!gMaxed) Look(garageCard, BasePreview.Kind.Garage, -1, "Ангар Mk2", gPrice, () => true, () => WorldActions.TryUpgradeGarage(PlayerId), () => d.SetGarageTier(gt + 1));
        Buy(garageCard, gMaxed ? "Максимум" : $"Ангар Mk{gt + 1}\n{gPrice} био", !gMaxed && storage >= gPrice, () => WorldActions.TryUpgradeGarage(PlayerId));

        // Extra rings.
        int layers = d.WallLayers;
        bool layersMaxed = layers >= BaseUpgrades.MaxLayers;
        var layerCard = Card(128f);
        Info(layerCard, $"Слои стен: {BaseUpgrades.LayerName(layers)}" + (layersMaxed ? "" : " → " + SovietUI.Rich.Ok(BaseUpgrades.LayerName(layers + 1))) + "\n" +
            SovietUI.Rich.Small("Дополнительное кольцо снаружи с проездом у ворот. Муравьям придётся прогрызать несколько стен.", 20));
        int layerPrice = layersMaxed ? 0 : BaseUpgrades.LayerPrice[layers];
        if (!layersMaxed) Look(layerCard, BasePreview.Kind.Walls, -1, $"Слои стен: {BaseUpgrades.LayerName(layers + 1)}", layerPrice, () => true, () => WorldActions.TryBuildWallLayer(PlayerId), () => d.SetWallLayers(layers + 1));
        Buy(layerCard, layersMaxed ? "Максимум" : $"Построить кольцо {layers + 1}\n{layerPrice} био", !layersMaxed && storage >= layerPrice, () => WorldActions.TryBuildWallLayer(PlayerId));

        // Spikes and barbed wire.
        int th = d.ThornTier;
        bool thMaxed = th >= BaseUpgrades.MaxThorns;
        var thornCard = Card(140f);
        Info(thornCard, $"Защита стен: {BaseUpgrades.ThornName(th)}" + (thMaxed ? "" : " → " + SovietUI.Rich.Ok(BaseUpgrades.ThornName(th + 1))) + "\n" +
            SovietUI.Rich.Small($"Шипы: {BaseUpgrades.SpikeDps:0} урона/с каждому муравью у стены. Проволока: ещё {BaseUpgrades.WireDps:0} урона/с и замедление.", 20));
        int thPrice = thMaxed ? 0 : BaseUpgrades.ThornPrice[th];
        if (!thMaxed) Look(thornCard, BasePreview.Kind.Walls, -1, $"Защита стен: {BaseUpgrades.ThornName(th + 1)}", thPrice, () => true, () => WorldActions.TryUpgradeThorns(PlayerId), () => d.SetThorns(th + 1));
        Buy(thornCard, thMaxed ? "Максимум" : $"{BaseUpgrades.ThornName(th + 1)}\n{thPrice} био", !thMaxed && storage >= thPrice, () => WorldActions.TryUpgradeThorns(PlayerId));
    }

    void LampsTab(BaseDefense d)
    {
        hint.text = "Светят ночью. Лампы стоят на земле вдоль стен и у ангара";
        for (int level = 1; level <= BaseUpgrades.MaxLamps; level++)
        {
            bool owned = d.LampTier >= level, ready = d.LampTier == level - 1;
            var card = Card(128f);
            var swatch = UIFactory.Image("Swatch", card, BaseUpgrades.LampColor(level));
            Fit(swatch.gameObject, 56f, 56f, 0f);
            Info(card, BaseUpgrades.LampName(level) + (owned ? "  " + SovietUI.Rich.Ok("установлено") : "") + "\n" + SovietUI.Rich.Small(
                level == 1 ? "Приглушённый тёплый свет, небольшой радиус." : "Яркий нейтральный белый свет, большой радиус.", 21));
            int price = BaseUpgrades.LampPrice[level - 1];
            string label = owned ? "Установлено" : !ready ? "Нужен уровень 1" : $"Установить\n{price} био";
            if (!owned)
            {
                int lvl = level;
                Look(card, BasePreview.Kind.Lamps, -1, "Свет: " + BaseUpgrades.LampName(lvl), price, () => ready, () => WorldActions.TryUpgradeLamps(PlayerId), () => d.SetLamps(lvl));
            }
            Buy(card, label, ready && Storage >= price, () => WorldActions.TryUpgradeLamps(PlayerId));
        }
    }

    void PaintTab(BaseDefense d)
    {
        hint.text = "Краска меняет цвет стен, башен, ворот и ангара";
        for (int i = 0; i < BaseUpgrades.PaintCount; i++)
        {
            var p = BaseUpgrades.Paints[i];
            bool current = d.Paint == i;
            var card = Card(116f);
            var sw = new GameObject("Swatches", typeof(RectTransform));
            sw.transform.SetParent(card, false);
            var swRow = sw.AddComponent<HorizontalLayoutGroup>();
            swRow.spacing = 4f;
            swRow.childControlWidth = swRow.childControlHeight = true;
            Fit(sw, 156f, 56f, 0f);
            foreach (var c in new[] { p.a, p.b, p.c }) Fit(UIFactory.Image("Dot", sw.transform, c).gameObject, 48f, 56f, 0f);
            Info(card, p.name + (current ? "  " + SovietUI.Rich.Ok("выбрано") : "") + "\n" + SovietUI.Rich.Small(SovietUI.Rich.Mute(p.note), 21));
            int index = i;
            if (!current) Look(card, BasePreview.Kind.Paint, -1, "Окраска: " + p.name, p.price, () => true, () => WorldActions.TrySetPaint(PlayerId, index), () => d.SetPaint(index));
            Buy(card, current ? "Выбрано" : p.price > 0 ? $"Покрасить\n{p.price} био" : "Вернуть заводскую", !current && Storage >= p.price, () => WorldActions.TrySetPaint(PlayerId, index));
        }
    }

    void MinesTab(BaseDefense d)
    {
        var mines = d.Mines;
        if (mines == null) { hint.text = "Минные поля недоступны"; return; }
        hint.text = "Мины срабатывают только на муравьёв. Грузовик безопасно проезжает";
        var card = Card(170f);
        string state = mines.Laid
            ? $"Мин в поле: {SovietUI.Rich.Hi(mines.Alive.ToString())} / {BaseUpgrades.MineCount}"
            : "Поле не заложено";
        Info(card, "Минное поле\n" + SovietUI.Rich.Small(state + $"\nУрон {BaseUpgrades.MineDamage:0}, радиус взрыва {BaseUpgrades.MineRadius:0} м\n" +
            SovietUI.Rich.Mute("Вокруг базы за внешними кольцами стен"), 21));
        string label;
        bool can;
        if (!mines.Laid) { label = $"Заложить поле\n{BaseUpgrades.MinefieldPrice} био"; can = Storage >= BaseUpgrades.MinefieldPrice; }
        else if (mines.Missing == 0) { label = "Все мины на месте"; can = false; }
        else { label = $"Восстановить ({mines.Missing})\n{mines.RearmCost} био"; can = Storage >= mines.RearmCost; }
        if (!mines.Laid || mines.Missing > 0)
            Look(card, BasePreview.Kind.Mines, -1, "Минное поле", mines.Laid ? mines.RearmCost : BaseUpgrades.MinefieldPrice, () => true,
                () => WorldActions.TryLayMines(PlayerId), () => mines.Preview(true));
        Buy(card, label, can, () => WorldActions.TryLayMines(PlayerId));
    }

    void CommandTab(BaseDefense d)
    {
        var cc = d.Command;
        if (cc == null) { hint.text = "Штаб недоступен"; return; }
        hint.text = "Радар показывает карту вокруг базы. Ракетный удар: цель не ближе " + WarheadInfo.MinRange(WarheadKind.Iskander).ToString("0") + "-" + WarheadInfo.MinRange(WarheadKind.Nuke).ToString("0") + " м от базы и грузовика (у каждой ракеты своё)";
        RadarCard(d);
        CamerasCard(d);
        MagnetCard();
        var card = Card(186f);
        Info(card, "Командный центр\n" + SovietUI.Rich.Small(cc.Built ? SovietUI.Rich.Ok("построен") + "\nРадар, антенна и ракетная шахта на территории базы" : "Не построен\n" + SovietUI.Rich.Mute("Нужен для запуска ракет"), 21));
        Buy(card, cc.Built ? "Построен" : $"Построить\n{BaseUpgrades.CommandCenterPrice} био", !cc.Built && Storage >= BaseUpgrades.CommandCenterPrice, () => WorldActions.TryBuildCommandCenter(PlayerId));
        if (!cc.Built) return;

        card = Card(170f);
        Info(card, "Узел полевой связи\n" + SovietUI.Rich.Small(cc.FieldUplink ? SovietUI.Rich.Ok("установлен") + "\nРакетные удары можно вызывать из любой точки карты (K)" : "Не установлен\n" + SovietUI.Rich.Mute("Без него пуск возможен только на базе"), 21));
        Buy(card, cc.FieldUplink ? "Установлен" : $"Установить\n{BaseUpgrades.FieldUplinkPrice} био", !cc.FieldUplink && Storage >= BaseUpgrades.FieldUplinkPrice, () => WorldActions.TryBuyFieldUplink(PlayerId));

        for (int i = 0; i < WarheadInfo.Count; i++)
        {
            var kind = (WarheadKind)i;
            int stock = cc.Stock(kind), max = WarheadInfo.MaxStock(kind), price = WarheadInfo.Price(kind);
            card = Card(170f);
            Info(card, WarheadInfo.Name(kind) + "\n" + SovietUI.Rich.Small($"В шахте: {SovietUI.Rich.Hi(stock.ToString())} / {max}\n{WarheadInfo.Blurb(kind)}\nРадиус {WarheadInfo.Radius(kind):0} м, перезарядка {WarheadInfo.Cooldown(kind) / 60f:0} мин, не ближе {WarheadInfo.MinRange(kind):0} м\n{(cc.CooldownOf(kind) > 0f ? "Осталось: " + CommandCenter.FormatTime(cc.CooldownOf(kind)) : "перезарядка не нужна")}", 21));
            Buy(card, stock >= max ? "Шахта полна" : $"Купить\n{price} био", stock < max && Storage >= price, () => WorldActions.TryBuyWarhead(PlayerId, kind), 170f);
            Buy(card, cc.Selected == kind ? "Выбрана" : "Выбрать", cc.Selected != kind, () => { cc.Selected = kind; return true; }, 150f);
        }

        card = Card(170f);
        string blocker = cc.LaunchBlocker();
        Info(card, "Пуск: " + WarheadInfo.Name(cc.Selected) + "\n" + SovietUI.Rich.Small((blocker == null ? SovietUI.Rich.Ok("готов к пуску") : blocker) + $"\nПерезарядка {WarheadInfo.Cooldown(cc.Selected) / 60f:0} мин. Клавиша K на базе (с узлом связи — везде)", 21));
        Buy(card, "Выбрать цель\nна карте", blocker == null, () =>
        {
            game.garage.Close();
            cc.RequestTargeting(game);
            return false;
        });

        if (cc.CooldownLeft <= 0f) return;
        var rushKind = cc.Selected;
        int rush = BaseUpgrades.RushPrice(rushKind, cc.CooldownLeft);
        card = Card(170f);
        Info(card, "Перезарядка: " + WarheadInfo.Name(rushKind) + "\n" + SovietUI.Rich.Small($"Осталось: {SovietUI.Rich.Hi(CommandCenter.FormatTime(cc.CooldownLeft))}\nСрочная подготовка ракеты за био: цена падает по мере перезарядки", 21));
        Buy(card, $"Ускорить\n{rush} био", Storage >= rush, () => WorldActions.TryRushCooldown(PlayerId, rushKind));
    }

    // Giga magnet (ROADMAP_2026_11 item 7): pulls every loose orb to the truck; reload in game time.
    void MagnetCard()
    {
        var card = Card(186f);
        string now = !GigaMagnet.Built ? "Не построен\n" + SovietUI.Rich.Mute("Притягивает к грузовику все шарики на карте (био и опыт)")
            : GigaMagnet.Pulling ? SovietUI.Rich.Ok("тянет шарики") + $"\nещё {Mathf.CeilToInt(GigaMagnet.PullLeft)} с"
            : GigaMagnet.Cooldown > 0f ? SovietUI.Rich.Ok("построен") + $"\nПерезарядка: {SovietUI.Rich.Hi(CommandCenter.FormatTime(GigaMagnet.Cooldown))}"
            : SovietUI.Rich.Ok("готов");
        Info(card, "Гига-магнит\n" + SovietUI.Rich.Small(now, 21));
        if (!GigaMagnet.Built) Buy(card, $"Построить\n{GigaMagnet.Price} био", Storage >= GigaMagnet.Price, () => WorldActions.TryBuildMagnet(PlayerId));
        else Buy(card, GigaMagnet.Ready ? "Включить" : GigaMagnet.Pulling ? "Работает" : "Перезарядка", GigaMagnet.Ready, () => WorldActions.TryFireMagnet(PlayerId));
    }

    // Base radar (MAP_INTEL.md): live map around the base and a sector sweep further out.
    void RadarCard(BaseDefense d)
    {
        var radar = d.Radar;
        if (radar == null) return;
        int t = radar.Tier;
        var card = Card(196f);
        string now = t <= 0 ? "Не построен" : SovietUI.Rich.Ok(BaseUpgrades.RadarName(t)) +
            $"\nВидно вживую: {BaseUpgrades.RadarLiveRadius(t):0} м, разведка до {BaseUpgrades.RadarScanRadius(t) / 1000f:0.#} км ({BaseUpgrades.RadarScanInterval(t):0} с на сектор)" +
            (t >= 2 ? "\nПредупреждает о налётах ещё на сборе\nОбзор всей карты (L) на 10 с, перезарядка 5 мин" :"\nПредупреждает о налётах при выдвижении");
        string next = t >= BaseUpgrades.MaxRadar ? "" : "\n" + SovietUI.Rich.Mute($"Далее: {BaseUpgrades.RadarName(t + 1)} — вживую {BaseUpgrades.RadarLiveRadius(t + 1):0} м, разведка до {BaseUpgrades.RadarScanRadius(t + 1) / 1000f:0.#} км{(t + 1 >= 2 ? ", налёты ещё на сборе" : ", предупреждение о налётах")}");
        Info(card, "Радар\n" + SovietUI.Rich.Small(now + next + "\n" + SovietUI.Rich.Mute("Вдали от радара и грузовика карта показывает то, что видели последним"), 21));
        bool max = t >= BaseUpgrades.MaxRadar;
        int price = max ? 0 : BaseUpgrades.RadarPrice[t];
        Buy(card, max ? "Лучший радар" : $"{(t == 0 ? "Построить" : "Улучшить")}\n{price} био", !max && Storage >= price, () => WorldActions.TryUpgradeRadar(PlayerId));
    }

    // Security cameras (BASE_CAMERAS.md): P switches the game camera to the base cameras.
    void CamerasCard(BaseDefense d)
    {
        var cams = d.Cameras;
        if (cams == null) return;
        int t = cams.Tier;
        var card = Card(176f);
        string now = t <= 0 ? "Не установлены" : SovietUI.Rich.Ok(BaseCameras.Name(t)) + $"\nКамер: {cams.Count}. P — смотреть с камер базы";
        string next = t >= BaseUpgrades.MaxCameras ? "" : "\n" + SovietUI.Rich.Mute(t == 0 ? "Далее: 4 камеры по углам стен" : "Далее: ещё 4 камеры — у ворот и на длинных сторонах");
        Info(card, "Камеры наблюдения\n" + SovietUI.Rich.Small(now + next, 21));
        bool max = t >= BaseUpgrades.MaxCameras;
        int price = max ? 0 : BaseUpgrades.CameraPrice[t];
        Buy(card, max ? "Все камеры" : $"{(t == 0 ? "Установить" : "Добавить")}\n{price} био", !max && Storage >= price, () => WorldActions.TryUpgradeCameras(PlayerId));
    }

    // ---------- POIs (TOWNS.md) ----------

    void OutpostsTab()
    {
        var towns = TownSystem.Instance;
        if (towns == null) { hint.text = "Нет объектов на карте"; return; }
        hint.text = "Строятся на месте: E у проходной очищенного объекта. Ремонт до 70%, заправка, патроны";
        int shown = 0;
        foreach (var st in towns.Sites)
        {
            if (st.Owner != TownOwner.Outpost) continue;
            shown++;
            var card = Card(150f);
            int hp = Mathf.RoundToInt(st.s.outpostHp / TownSystem.OutpostMaxHp(st) * 100f);
            Info(card, st.Name + "\n" + SovietUI.Rich.Small($"Прочность {hp}%, башен: {st.s.outpostTier}", 21));
            int site = st.index;
            Buy(card, st.s.outpostTier >= 2 ? "Две башни" : $"Вторая башня\n{TownSystem.UpgradeCost} био",
                st.s.outpostTier < 2 && Storage >= TownSystem.UpgradeCost, () => towns.TryUpgradeOutpost(site));
        }
        if (shown == 0)
        {
            var card = Card(120f);
            Info(card, "Застав нет\n" + SovietUI.Rich.Small(SovietUI.Rich.Mute($"Постройка {TownSystem.BuildCost(false)} био, восстановление {TownSystem.BuildCost(true)} био"), 21));
        }
        Heading("Выжившие на базе");
        foreach (TownPerk p in System.Enum.GetValues(typeof(TownPerk)))
        {
            var card = Card(96f);
            int n = towns.Perk(p);
            Info(card, TownSystem.PerkName(p) + (n > 0 ? $" ×{n}" : "") + "\n" + SovietUI.Rich.Small(n > 0 ? TownSystem.PerkText(p) : SovietUI.Rich.Mute(TownSystem.PerkText(p)), 19));
        }
    }

    void MissionsTab()
    {
        var towns = TownSystem.Instance;
        if (towns == null) { hint.text = "Нет заданий"; return; }
        hint.text = $"Принято {towns.AcceptedCount} из 2. Награда приходит сразу, где бы ни был грузовик";
        var list = towns.Missions;
        if (list.Count == 0)
        {
            var empty = Card(100f);
            Info(empty, "Заданий пока нет\n" + SovietUI.Rich.Small(SovietUI.Rich.Mute("Новые появляются со временем"), 20));
            return;
        }
        for (int i = 0; i < list.Count; i++)
        {
            var m = list[i];
            var card = Card(150f);
            int mins = Mathf.Max(0, Mathf.CeilToInt(towns.MissionTimeLeft(m) / 60f));
            Info(card, towns.MissionTitle(m) + "\n" + SovietUI.Rich.Small(towns.MissionText(m) + $"\n+{m.rewardBio} био, +{m.rewardXp} опыта · осталось {mins} мин", 20));
            int index = i;
            Buy(card, m.accepted ? "Принято" : "Принять", !m.accepted && towns.AcceptedCount < 2, () => towns.AcceptMission(index), 220f);
        }
    }

    // ---------- Building blocks ----------

    // A card is an inset with a horizontal layout: text first, buttons after it.
    Transform Card(float height)
    {
        var image = SovietUI.Inset("Card", useSticky ? sticky : content);
        var row = image.gameObject.AddComponent<HorizontalLayoutGroup>();
        row.padding = new RectOffset(18, 14, 10, 10);
        row.spacing = 12f;
        row.childAlignment = TextAnchor.MiddleLeft;
        row.childControlWidth = row.childControlHeight = true;
        row.childForceExpandWidth = false;
        row.childForceExpandHeight = false;
        Fit(image.gameObject, 0f, height, 0f);
        return image.transform;
    }

    Transform Row(float height)
    {
        var go = new GameObject("Row", typeof(RectTransform));
        go.transform.SetParent(useSticky ? sticky : content, false);
        var row = go.AddComponent<HorizontalLayoutGroup>();
        row.spacing = 8f;
        row.padding = new RectOffset(0, 0, 4, 4);
        row.childControlWidth = row.childControlHeight = true;
        row.childForceExpandWidth = row.childForceExpandHeight = true;
        Fit(go, 0f, height, 0f);
        return go.transform;
    }

    void Heading(string text)
    {
        var label = SovietUI.Label("Heading", content, 30, TextAnchor.LowerLeft, true, SovietUI.Amber);
        label.text = text;
        Fit(label.gameObject, 0f, 48f, 0f);
    }

    void Info(Transform card, string text)
    {
        var label = SovietUI.Body("Info", card, 26, TextAnchor.MiddleLeft);
        label.text = text;
        label.horizontalOverflow = HorizontalWrapMode.Wrap;
        Fit(label.gameObject, 0f, 0f, 1f);
    }

    // A large button at the end of a card. `act` runs the purchase; any success rebuilds the window.
    void Buy(Transform card, string text, bool enabled, Func<bool> act, float width = ButtonW)
    {
        var button = SovietUI.FlatButton("Action", card, () => { if (act()) dirty = true; }, out var label, 23);
        label.text = text;
        button.interactable = enabled;
        Fit(button.gameObject, width, ButtonH, 0f);
    }

    static void Fit(GameObject go, float preferredWidth, float preferredHeight, float flexibleWidth)
    {
        var e = go.GetComponent<LayoutElement>();
        if (e == null) e = go.AddComponent<LayoutElement>();
        if (preferredWidth > 0f) e.preferredWidth = preferredWidth;
        if (preferredHeight > 0f) { e.preferredHeight = preferredHeight; e.minHeight = preferredHeight; }
        e.flexibleWidth = flexibleWidth;
    }
}
