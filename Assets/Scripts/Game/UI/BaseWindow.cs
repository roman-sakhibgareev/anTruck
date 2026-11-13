using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// The "База" window of the garage (Docs/Design/BASE_UPGRADES_UI.md): five groups (Обзор / Оборона / Службы / Штаб /
// Посёлки), each with one to three pages of cards. A card = icon plate, title + state badge, two short lines, a tier
// pips / fill bar and the buy buttons (price always inside the button). The long description of the hovered or clicked
// card is shown in the strip at the bottom. Everything is bought through WorldActions (unchanged).
// Content is rebuilt only when something it shows changes (see Signature), so scrolling and presses stay calm.
// Partials: BaseWindow.Cards.cs (card widgets), BaseWindow.Pages.cs (page content), BaseIcons.cs (glyphs).
public partial class BaseWindow
{
    // Pages keep the old tab numbers (BaseView spots address them); 9 is the new overview.
    const int PageOverview = 9;
    static readonly string[] PageNames = { "Ремонт", "Башни", "Стены", "Свет", "Окраска", "Мины", "Штаб", "Заставы", "Задания", "Обзор" };
    static readonly string[] GroupNames = { "Обзор", "Оборона", "Службы", "Штаб", "Посёлки" };
    static readonly int[][] GroupPages = { new[] { 9 }, new[] { 1, 2, 5 }, new[] { 0, 3, 4 }, new[] { 6 }, new[] { 7, 8 } };

    const float GroupTop = 84f, GroupBottom = 136f, PageTop = 142f, PageBottom = 188f;
    const float DetailH = 112f, BottomGap = 22f;
    const float StickyH = 200f;

    readonly GameManager game;
    readonly BaseController baseController;
    readonly GameObject root;
    readonly Text header, detailLabel;
    readonly Button[] groupButtons = new Button[GroupNames.Length];
    readonly Text[] groupLabels = new Text[GroupNames.Length];
    readonly Button[] pageButtons = new Button[3];
    readonly Text[] pageLabels = new Text[3];
    readonly GameObject pageRow;
    readonly RectTransform content;
    readonly RectTransform scrollBar;
    RectTransform sticky, viewRect;       // sticky strip above the scrolling list (Towers page: picker + summary)
    bool useSticky;
    int warheadGen;                       // Command page rockets list: 0 = Mk1, 1 = Mk2
    readonly ScrollRect scroll;

    int tab = PageOverview, tower, lastSignature = int.MinValue;
    bool dirty = true;
    int lastTab = -1;
    string hintText = "", selKey, selDetail;
    Action closeAction;
    public Action LeaveForMap;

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

    // A spot of the base view was clicked: show that page (and tower).
    public void SelectPlace(int newTab, int newTower)
    {
        if (bar.activeSelf) EndPreview();
        tab = Mathf.Clamp(newTab, 0, PageNames.Length - 1);
        if (newTower >= 0) tower = newTower;
        selKey = null;
        dirty = true;
    }

    static int GroupOf(int page)
    {
        for (int g = 0; g < GroupPages.Length; g++)
            foreach (int p in GroupPages[g]) if (p == page) return g;
        return 0;
    }

    BaseDefense Defense => baseController.defense;
    int Storage => baseController.Storage;
    int PlayerId => game.LocalPlayer != null ? game.LocalPlayer.id : -1;

    public BaseWindow(Transform canvas, GameManager game, BaseController baseController, GarageView garageView, Action close)
    {
        this.game = game;
        closeAction = close;
        this.baseController = baseController;
        this.garageView = garageView;
        var panel = SovietUI.LargePanel("Base", canvas);
        panelGroup = panel.gameObject.AddComponent<CanvasGroup>();
        // Side panel: the base stays visible on the left (BaseView).
        UIFactory.Place(panel.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-1010f, 16f), new Vector2(-16f, -16f));
        root = panel.gameObject;

        header = SovietUI.Label("Header", panel.transform, SovietUI.Size.Head, TextAnchor.MiddleLeft);
        SovietUI.Fit(header, SovietUI.Size.Row);
        UIFactory.Place(header.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(30f, -76f), new Vector2(-250f, -10f));
        var closeButton = SovietUI.FlatButton("Close", panel.transform, close, out var closeLabel, SovietUI.Size.Row);
        closeLabel.text = "К грузовику";
        SovietUI.Fit(closeLabel, SovietUI.Size.Body);
        UIFactory.Place((RectTransform)closeButton.transform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-240f, -78f), new Vector2(-24f, -10f));

        // Group bar (top level) and page bar (second level, only for groups with several pages).
        var groupBar = TabRow("Groups", panel.transform, GroupTop, GroupBottom);
        for (int i = 0; i < GroupNames.Length; i++)
        {
            int index = i;
            groupButtons[i] = SovietUI.FlatButton("Group" + i, groupBar, () => SelectTab(GroupPages[index][0]), out groupLabels[i], SovietUI.Size.Row);
            groupLabels[i].text = GroupNames[i];
        }
        foreach (var l in groupLabels) SovietUI.Fit(l, SovietUI.Size.Body);
        var pageBar = TabRow("Pages", panel.transform, PageTop, PageBottom);
        pageRow = pageBar.gameObject;
        for (int i = 0; i < pageButtons.Length; i++)
        {
            pageButtons[i] = SovietUI.FlatButton("Page" + i, pageBar, () => { }, out pageLabels[i], SovietUI.Size.Body);
            SovietUI.Fit(pageLabels[i], SovietUI.Size.Small);
        }

        // Detail strip at the bottom: long text of the hovered / selected card, or the page hint.
        var detailBox = SovietUI.Inset("Detail", panel.transform);
        UIFactory.Place(detailBox.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(24f, BottomGap), new Vector2(-24f, BottomGap + DetailH));
        detailLabel = SovietUI.Body("DetailText", detailBox.transform, SovietUI.Size.Body, TextAnchor.UpperLeft);
        detailLabel.horizontalOverflow = HorizontalWrapMode.Wrap;
        SovietUI.Fit(detailLabel, SovietUI.Size.Small);
        UIFactory.Place(detailLabel.rectTransform, Vector2.zero, Vector2.one, new Vector2(12f, 6f), new Vector2(-12f, -6f));

        // Scrolling list of cards.
        var viewGo = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D));
        var view = (RectTransform)viewGo.transform;
        view.SetParent(panel.transform, false);
        UIFactory.Place(view, Vector2.zero, Vector2.one, new Vector2(24f, ListBottom), new Vector2(-50f, -196f));   // right gap holds the scrollbar
        viewRect = view;
        var stickyGo = new GameObject("Sticky", typeof(RectTransform));
        sticky = (RectTransform)stickyGo.transform;
        sticky.SetParent(panel.transform, false);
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
        scrollBar = barImg.rectTransform;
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
        LayoutList(PageBottom + 8f);

        // Preview bar at the bottom of the screen: title, camera views, buy, back.
        var barPanel = SovietUI.LargePanel("BasePreviewBar", canvas);
        bar = barPanel.gameObject;
        UIFactory.Place(barPanel.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(-760f, 18f), new Vector2(760f, 188f));
        barTitle = SovietUI.Label("Title", bar.transform, SovietUI.Size.Sub, TextAnchor.MiddleLeft);
        UIFactory.Place(barTitle.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(24f, -58f), new Vector2(-24f, -8f));
        var viewsGo = new GameObject("Views", typeof(RectTransform));
        viewsGo.transform.SetParent(bar.transform, false);
        UIFactory.Place((RectTransform)viewsGo.transform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(24f, 16f), new Vector2(-24f, 100f));
        viewRow = viewsGo.transform;
        var viewsLayout = viewsGo.AddComponent<HorizontalLayoutGroup>();
        viewsLayout.spacing = 8f;
        viewsLayout.childControlWidth = viewsLayout.childControlHeight = true;
        viewsLayout.childForceExpandWidth = viewsLayout.childForceExpandHeight = true;
        var tip = SovietUI.Body("Tip", bar.transform, SovietUI.Size.Body, TextAnchor.MiddleLeft, SovietUI.Muted);
        tip.text = "Мышь с зажатой кнопкой — вращать камеру, колесо — приблизить";
        UIFactory.Place(tip.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(24f, 102f), new Vector2(-24f, 128f));
        bar.SetActive(false);
    }

    const float ListBottom = BottomGap + DetailH + 8f;

    static RectTransform TabRow(string name, Transform parent, float top, float bottom)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        UIFactory.Place((RectTransform)go.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(24f, -bottom), new Vector2(-24f, -top));
        var row = go.AddComponent<HorizontalLayoutGroup>();
        row.spacing = 8f;
        row.childControlWidth = row.childControlHeight = true;
        row.childForceExpandWidth = row.childForceExpandHeight = true;
        return (RectTransform)go.transform;
    }

    // Places the list (and the sticky strip above it) under `top` screen-px from the panel top.
    void LayoutList(float top)
    {
        float listTop = top + (useSticky ? StickyH : 0f);
        viewRect.offsetMin = new Vector2(24f, ListBottom);
        viewRect.offsetMax = new Vector2(-50f, -listTop);
        UIFactory.Place(sticky, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(30f, -top - StickyH), new Vector2(-56f, -top));
        UIFactory.Place(scrollBar, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-42f, ListBottom), new Vector2(-28f, -listTop));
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
            var b = SovietUI.FlatButton("View" + i, viewRow, () => SelectView(index), out var label, SovietUI.Size.Body);
            label.text = preview.Views[i].name;
        }
        AddBuyButtons();
    }

    // Buy and back buttons live at the end of the same row.
    void AddBuyButtons()
    {
        var buy = SovietUI.FlatButton("PreviewBuy", viewRow, BuyPreview, out var buyLabel, SovietUI.Size.Body);
        var back = SovietUI.FlatButton("PreviewBack", viewRow, EndPreview, out var backLabel, SovietUI.Size.Body);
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
        selKey = null;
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
            if (d.Cameras != null) h = h * 31 + d.Cameras.Tier;
            h = h * 31 + (GigaMagnet.Built ? 1 : 0) + (GigaMagnet.Pulling ? 2 : 0) + (GigaMagnet.Ready ? 4 : 0);
            if (GigaMagnet.Built && (tab == 6 || tab == PageOverview)) h = h * 31 + Mathf.CeilToInt(GigaMagnet.Cooldown);
            if (d.Command != null) h = h * 31 + (d.Command.Built ? 1 : 0) + (d.Command.FieldUplink ? 16 : 0) + d.Command.Warheads * 2 + (int)d.Command.Selected * 97 + d.Command.Stock(WarheadKind.Iskander) * 13 + d.Command.Stock(WarheadKind.Cluster) * 29 + Mathf.CeilToInt(d.Command.CooldownOf(WarheadKind.Nuke)) * 8 + Mathf.CeilToInt(d.Command.CooldownOf(WarheadKind.Iskander)) * 3 + Mathf.CeilToInt(d.Command.CooldownOf(WarheadKind.Cluster)) * 5 + (d.Command.Flying ? 4 : 0);
            foreach (StructureKind k in new[] { StructureKind.Wall, StructureKind.Gate, StructureKind.Tower, StructureKind.Garage })
            {
                h = h * 31 + d.TotalHealth(k, out _);
                h = h * 31 + d.RebuildCost(k, out int destroyed) + destroyed;
            }
            if (d.Towers != null)
                foreach (var t in d.Towers.Towers)
                    h = h * 31 + (t.WeaponId != null ? t.WeaponId.GetHashCode() : 0) + (int)t.ammo * 7 + t.ammoOwned * 13 + (t.structure != null && t.structure.destroyed ? 1 : 0);
            var towns = TownSystem.Instance;
            if (towns != null && (tab >= 7 && tab <= 8 || tab == PageOverview))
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
        foreach (var parent in new Transform[] { content, sticky })
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                var child = parent.GetChild(i).gameObject;
                child.SetActive(false);
                UnityEngine.Object.Destroy(child);
            }
        useSticky = false;
        stickyUsed = false;
        sticky.gameObject.SetActive(false);
        selDetail = null;
        hintText = "";
        buyLabels.Clear();
        pairLabels.Clear();
        lookLabels.Clear();

        // Header: storage and the overall defence level.
        Progress(d, out int defCur, out int defMax, out _, out _);
        int defPct = defMax > 0 ? Mathf.RoundToInt(100f * defCur / defMax) : 0;
        header.text = $"БАЗА     Склад: {SovietUI.Rich.Hi(Storage.ToString())} био     Оборона: {SovietUI.Rich.Hi(defPct + "%")}";

        // Group and page tabs.
        int group = GroupOf(tab);
        for (int i = 0; i < groupButtons.Length; i++)
        {
            bool on = i == group;
            groupLabels[i].color = on ? SovietUI.Amber : SovietUI.Cream;
            groupButtons[i].image.color = on ? Color.white : new Color(0.62f, 0.62f, 0.62f, 1f);
        }
        var pages = GroupPages[group];
        bool showPages = pages.Length > 1;
        pageRow.SetActive(showPages);
        for (int i = 0; i < pageButtons.Length; i++)
        {
            bool has = i < pages.Length && showPages;
            pageButtons[i].gameObject.SetActive(has);
            if (!has) continue;
            int page = pages[i];
            pageButtons[i].onClick.RemoveAllListeners();
            pageButtons[i].onClick.AddListener(() => SelectTab(page));
            pageLabels[i].text = PageNames[page];
            bool on = page == tab;
            pageLabels[i].color = on ? SovietUI.Amber : SovietUI.Cream;
            pageButtons[i].image.color = on ? Color.white : new Color(0.62f, 0.62f, 0.62f, 1f);
        }
        float top = (showPages ? PageBottom : GroupBottom) + 8f;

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
            case 8: MissionsTab(); break;
            default: OverviewTab(d); break;
        }
        sticky.gameObject.SetActive(stickyUsed);
        useSticky = stickyUsed;
        LayoutList(top);
        content.anchoredPosition = new Vector2(0f, keep);
        ShowDetail(selDetail ?? hintText);
        Canvas.ForceUpdateCanvases();
        SovietUI.EqualizeLabels(buyLabels);
        SovietUI.EqualizeLabels(pairLabels);
        SovietUI.EqualizeLabels(lookLabels);
    }

    void ShowDetail(string text) => detailLabel.text = text ?? "";
}
