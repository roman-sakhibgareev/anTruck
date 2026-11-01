using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// The base upgrade screen seen from above, in the style of the truck garage (Docs/Design/BASE_REWORK.md): the camera
// hangs over the base, labelled spots sit on the towers, walls, gates, hangar, lamp row and minefield, and a click flies
// the camera there and opens that upgrade in the BaseWindow side panel (which keeps the preview / buy bar).
public class BaseView
{
    class Spot
    {
        public string name;
        public int tab, tower = -1;
        public System.Func<Vector3> point;
        public Button button;
        public Text label;
        public RectTransform rect;
        public bool visible;
        public Vector2 pos;
    }

    readonly List<Spot> placed = new List<Spot>();
    const float LabelW = 150f, LabelH = 36f, LabelGap = 4f;

    readonly BaseWindow window;
    readonly BaseController baseController;
    readonly RectTransform canvas, layer;
    readonly GarageView garageView;
    readonly List<Spot> spots = new List<Spot>();
    bool shown;
    int builtFor = -1;

    BaseDefense Defense => baseController.defense;
    CameraFollow Follow => garageView != null ? garageView.cameraFollow : null;

    public BaseView(Transform canvasRoot, BaseWindow window, BaseController baseController, GarageView garageView)
    {
        this.window = window;
        this.baseController = baseController;
        this.garageView = garageView;
        canvas = (RectTransform)canvasRoot;
        layer = new GameObject("BaseSpots", typeof(RectTransform)).GetComponent<RectTransform>();
        layer.SetParent(canvas, false);
        UIFactory.Stretch(layer);
        layer.SetAsFirstSibling();                      // under the window panel
        layer.gameObject.SetActive(false);
    }

    public void Show()
    {
        shown = true;
        layer.gameObject.SetActive(true);
        garageView.SetHidden(true);
        Overview();
    }

    public void Hide()
    {
        if (!shown) return;
        shown = false;
        layer.gameObject.SetActive(false);
        garageView.SetHidden(false);
        if (Follow != null) Follow.ClearGarageFocus();
    }

    // The whole base from above.
    public void Overview()
    {
        var d = Defense;
        if (d == null || Follow == null) return;
        float extent = Mathf.Max(d.FarHalfX, d.FarHalfZ);
        Follow.FocusGarage(d.Center + Vector3.up * 0.5f, 35f, 68f, extent * 2.4f);
    }

    Vector3 Local(float x, float y, float z) => Defense.transform.TransformPoint(new Vector3(x, y, z));

    static float Heading(Vector3 from, Vector3 to)
    {
        Vector3 v = to - from;
        return Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg;
    }

    void Build()
    {
        foreach (var s in spots) Object.Destroy(s.button.gameObject);
        spots.Clear();
        var d = Defense;
        builtFor = d.Towers != null ? d.Towers.Towers.Count : 0;
        var hangar = baseController.hangar;
        Vector3 hangarTop = hangar != null ? hangar.transform.position + Vector3.up * (hangar.outerSize.y + 2f) : d.Center + Vector3.up * 12f;
        Add("Ремонт", 0, -1, () => hangarTop);
        if (d.Towers != null)
            for (int i = 0; i < builtFor; i++)
            {
                int n = i;
                Add("Башня " + (i + 1), 1, i, () => d.Towers.Towers[n].structure.center + Vector3.up * 6f);
            }
        float oz = d.OuterHalfZ, ox = d.OuterHalfX;
        Add("Стены", 2, -1, () => Local(ox, 6f, 0f));
        Add("Ворота", 2, -1, () => Local(0f, 7f, oz));
        Add("Шипы", 2, -1, () => Local(-ox, 6f, 0f));
        Add("Свет", 3, -1, () => Local(d.InnerHalfX - 3f, 3f, -d.InnerHalfZ * 0.5f));
        Add("Окраска", 4, -1, () => Local(-ox, 6f, -oz * 0.5f));
        Add("Мины", 5, -1, () => Local(ox + d.RingOffset(BaseUpgrades.MaxLayers) + 20f, 1f, 0f));
    }

    void Add(string name, int tab, int tower, System.Func<Vector3> point)
    {
        var s = new Spot { name = name, tab = tab, tower = tower, point = point };
        s.button = SovietUI.Button("Spot_" + name, layer, () => Click(s), out s.label, 20, true, 1, 0.5f);
        s.label.text = name;
        s.rect = (RectTransform)s.button.transform;
        s.rect.anchorMin = s.rect.anchorMax = Vector2.zero;
        s.rect.pivot = new Vector2(0.5f, 0f);
        s.rect.sizeDelta = new Vector2(150f, 36f);
        spots.Add(s);
    }

    void Click(Spot s)
    {
        window.SelectPlace(s.tab, s.tower);
        var d = Defense;
        var follow = Follow;
        if (d == null || follow == null) return;
        Vector3 c = d.Center + Vector3.up * 0.5f;
        Vector3 f = s.point();
        float yaw = Heading(f, c);
        switch (s.tab)
        {
            case 0: follow.FocusGarage(c, 35f, 50f, 70f); break;
            case 1: follow.FocusGarage(f, yaw, 40f, 42f); break;
            case 5: follow.FocusGarage(f, yaw, 45f, 90f); break;
            default: follow.FocusGarage(f, yaw, 42f, 70f); break;
        }
    }

    // Every frame while the base window is open: projects the labels on the screen.
    public void Sync()
    {
        if (!shown) return;
        var d = Defense;
        if (d == null) return;
        bool show = !window.Previewing;
        if (layer.gameObject.activeSelf != show) layer.gameObject.SetActive(show);
        if (!show) return;
        if (builtFor != (d.Towers != null ? d.Towers.Towers.Count : 0) || spots.Count == 0) Build();
        var cam = Camera.main;
        placed.Clear();
        foreach (var s in spots)
        {
            bool selected = s.tab == window.CurrentTab && (s.tower < 0 || s.tower == window.CurrentTower);
            s.button.GetComponent<Image>().color = selected ? Color.white : new Color(0.7f, 0.7f, 0.7f, 1f);
            Vector3 screen = cam != null ? cam.WorldToScreenPoint(s.point()) : Vector3.back;
            Vector2 local = Vector2.zero;
            s.visible = screen.z > 0f && RectTransformUtility.ScreenPointToLocalPointInRectangle(canvas, screen, null, out local);
            if (s.visible) s.pos = local + canvas.rect.size * 0.5f;
            s.button.gameObject.SetActive(s.visible);
            if (s.visible) placed.Add(s);
        }
        // Labels whose anchors land close on screen (tower 5 next to the walls) would cover each other:
        // bottom-up, each label is lifted above any already placed label it overlaps.
        placed.Sort((a, b) => a.pos.y.CompareTo(b.pos.y));
        for (int i = 0; i < placed.Count; i++)
        {
            var s = placed[i];
            for (int pass = 0; pass < placed.Count; pass++)
            {
                bool moved = false;
                for (int j = 0; j < i; j++)
                {
                    var o = placed[j];
                    if (Mathf.Abs(s.pos.x - o.pos.x) < LabelW + LabelGap && Mathf.Abs(s.pos.y - o.pos.y) < LabelH + LabelGap)
                    {
                        s.pos.y = o.pos.y + LabelH + LabelGap;
                        moved = true;
                    }
                }
                if (!moved) break;
            }
            s.rect.anchoredPosition = s.pos;
        }
    }
}
