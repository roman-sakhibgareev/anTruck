using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Card widgets of the base window: icon plate, title + state badge, lines, tier pips / fill bar, buy buttons.
public partial class BaseWindow
{
    // State of an upgrade card; drives the badge and the icon plate colour.
    enum Badge { Available, Poor, Owned, Locked, Info }

    const float BarH = 12f;   // every progress bar (tier pips, fill bars) in the window
    const float CardH = 124f, ButtonH = 72f, PairH = 50f, BuyW = 300f, LookW = 130f;

    bool stickyUsed;
    readonly HashSet<string> seenGroupInit = new HashSet<string>();
    readonly HashSet<string> expanded = new HashSet<string>();   // open weapon groups of the towers page
    Transform curCol;
    readonly List<Text> buyLabels = new List<Text>(), pairLabels = new List<Text>(), lookLabels = new List<Text>();

    static Color PlateColor(Badge b)
    {
        switch (b)
        {
            case Badge.Owned: return new Color(0.22f, 0.34f, 0.16f);
            case Badge.Available: return new Color(0.42f, 0.31f, 0.10f);
            case Badge.Poor: return new Color(0.30f, 0.25f, 0.12f);
            case Badge.Locked: return new Color(0.36f, 0.12f, 0.09f);
            default: return new Color(0.15f, 0.17f, 0.12f);
        }
    }

    // Available when it can be bought now, Poor when the storage falls short.
    Badge Afford(int price) => Storage >= price ? Badge.Available : Badge.Poor;

    string Pr(int price) => (Storage >= price ? SovietUI.Rich.Hi(price.ToString()) : SovietUI.Rich.Bad(price.ToString())) + " био";

    static string D(string title, string body) => SovietUI.Rich.Hi(title) + "\n" + body;

    // One card; the caller then adds Line / Pips / Fill (text column) and Look / Buy / Pair (buttons).
    Transform Card(BaseIcon icon, string title, Badge badge, string badgeText, string detail, float height = CardH, Color[] swatches = null)
    {
        var image = SovietUI.Inset("Card", useSticky ? sticky : content);
        image.raycastTarget = true;
        var row = image.gameObject.AddComponent<HorizontalLayoutGroup>();
        row.padding = new RectOffset(12, 12, 8, 8);
        row.spacing = 12f;
        row.childAlignment = TextAnchor.MiddleLeft;
        row.childControlWidth = row.childControlHeight = true;
        row.childForceExpandWidth = false;
        row.childForceExpandHeight = false;
        Fit(image.gameObject, 0f, height, 0f);
        var hover = image.gameObject.AddComponent<BaseHover>();
        hover.bg = image;   // tinted on hover only when a page sets hover.click (navigation cards)
        hover.enter = () => ShowDetail(detail);
        hover.exit = () => ShowDetail(selDetail ?? hintText);

        // Icon on a plate tinted by state.
        var plate = UIFactory.Image("IconPlate", image.transform, PlateColor(badge));
        plate.raycastTarget = false;
        Fit(plate.gameObject, 76f, 76f, 0f);
        if (swatches != null)
        {
            // Palette plate (paint): the real colours as vertical stripes instead of a glyph.
            for (int i = 0; i < swatches.Length; i++)
            {
                var stripe = UIFactory.Image("Swatch", plate.transform, swatches[i]);
                stripe.raycastTarget = false;
                float u0 = (float)i / swatches.Length, u1 = (float)(i + 1) / swatches.Length;
                UIFactory.Place(stripe.rectTransform, new Vector2(u0, 0f), new Vector2(u1, 1f), new Vector2(i == 0 ? 6f : 0f, 6f), new Vector2(i == swatches.Length - 1 ? -6f : 0f, -6f));
            }
        }
        else
        {
            var glyph = UIFactory.Image("Icon", plate.transform, badge == Badge.Locked ? SovietUI.Muted : SovietUI.Cream);
            glyph.sprite = BaseIcons.Get(icon);
            glyph.raycastTarget = false;
            UIFactory.Place(glyph.rectTransform, Vector2.zero, Vector2.one, new Vector2(8f, 8f), new Vector2(-8f, -8f));
        }

        // Text column: title row (name + badge), then the lines the caller adds.
        var col = new GameObject("Column", typeof(RectTransform));
        col.transform.SetParent(image.transform, false);
        var v = col.AddComponent<VerticalLayoutGroup>();
        v.spacing = 4f;
        v.childAlignment = TextAnchor.MiddleLeft;
        v.childControlWidth = v.childControlHeight = true;
        v.childForceExpandWidth = true;
        v.childForceExpandHeight = false;
        Fit(col, 0f, 0f, 1f);
        curCol = col.transform;

        var titleRow = new GameObject("TitleRow", typeof(RectTransform));
        titleRow.transform.SetParent(col.transform, false);
        var h = titleRow.AddComponent<HorizontalLayoutGroup>();
        h.spacing = 8f;
        h.childAlignment = TextAnchor.MiddleLeft;
        h.childControlWidth = h.childControlHeight = true;
        h.childForceExpandWidth = false;
        h.childForceExpandHeight = false;
        Fit(titleRow, 0f, 34f, 0f);
        var name = SovietUI.Label("Title", titleRow.transform, SovietUI.Size.Sub, TextAnchor.MiddleLeft, true, badge == Badge.Locked ? SovietUI.Muted : SovietUI.Cream);
        name.text = title;
        name.horizontalOverflow = HorizontalWrapMode.Wrap;   // never Overflow: long names ran under the badge
        name.verticalOverflow = VerticalWrapMode.Truncate;
        SovietUI.Fit(name, SovietUI.Size.Row);
        name.resizeTextMinSize = Mathf.Min(name.resizeTextMinSize, SovietUI.Size.Small);
        Fit(name.gameObject, 0f, 34f, 1f);
        if (!string.IsNullOrEmpty(badgeText))
        {
            Color bg = badge == Badge.Available ? SovietUI.Amber : badge == Badge.Owned ? new Color(0.30f, 0.46f, 0.22f) : badge == Badge.Locked ? new Color(0.50f, 0.14f, 0.10f) : badge == Badge.Poor ? new Color(0.42f, 0.38f, 0.26f) : new Color(0.26f, 0.28f, 0.22f);
            var plateB = UIFactory.Image("Badge", titleRow.transform, bg);
            plateB.raycastTarget = false;
            Fit(plateB.gameObject, Mathf.Max(160f, 13f * badgeText.Length + 28f), 26f, 0f);   // one line: width follows the text
            var t = SovietUI.Body("BadgeText", plateB.transform, SovietUI.Size.Small, TextAnchor.MiddleCenter, badge == Badge.Available ? SovietUI.Ink : SovietUI.Cream);
            t.text = badgeText;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            SovietUI.Fit(t, SovietUI.Size.Hint);
            UIFactory.Stretch(t.rectTransform);
        }
        return image.transform;
    }

    // A short descriptive line under the title (at most two lines at the card width).
    void Line(string text)
    {
        var label = SovietUI.Body("Line", curCol, SovietUI.Size.Body, TextAnchor.UpperLeft);
        label.text = text;
        label.horizontalOverflow = HorizontalWrapMode.Wrap;
        Fit(label.gameObject, 0f, 0f, 1f);
    }

    // Tier ladder: `max` segments, `cur` of them filled.
    void Pips(int cur, int max)
    {
        if (max <= 0) return;
        var go = new GameObject("Pips", typeof(RectTransform));
        go.transform.SetParent(curCol, false);
        var h = go.AddComponent<HorizontalLayoutGroup>();
        h.spacing = 4f;
        h.childControlWidth = h.childControlHeight = true;
        h.childForceExpandWidth = true;
        h.childForceExpandHeight = false;
        Fit(go, 0f, BarH, 1f);
        go.GetComponent<LayoutElement>().flexibleHeight = 0f;
        for (int i = 0; i < max; i++)
        {
            var pip = UIFactory.Image("Pip", go.transform, i < cur ? SovietUI.Amber : new Color(0f, 0f, 0f, 0.55f));
            pip.raycastTarget = false;
            Fit(pip.gameObject, 0f, BarH, 1f);
            pip.GetComponent<LayoutElement>().flexibleHeight = 0f;
        }
    }

    // Continuous bar (health, mines, stock).
    void Fill(float fraction, Color color)
    {
        var back = UIFactory.Image("Fill", curCol, new Color(0f, 0f, 0f, 0.55f));
        back.raycastTarget = false;
        Fit(back.gameObject, 0f, BarH, 1f);
        back.GetComponent<LayoutElement>().flexibleHeight = 0f;
        var f = UIFactory.Image("Bar", back.transform, color);
        f.raycastTarget = false;
        UIFactory.Place(f.rectTransform, Vector2.zero, new Vector2(Mathf.Clamp01(fraction), 1f), Vector2.zero, Vector2.zero);
    }

    void Look(Transform card, BasePreview.Kind kind, int towerIndex, string title, int price, Func<bool> can, Func<bool> buy, Action apply)
    {
        var button = SovietUI.FlatButton("Look", card, () => BeginPreview(kind, towerIndex, title, price, can, buy, apply), out var label, SovietUI.Size.Body);
        label.text = "Смотреть";
        SovietUI.Fit(label, SovietUI.Size.Small);
        lookLabels.Add(label);
        Fit(button.gameObject, LookW, ButtonH, 0f);
    }

    // "На карте": same column as Look; the action closes the window and pins the point on the big map.
    void MapButton(Transform card, bool enabled, Action act)
    {
        var button = SovietUI.FlatButton("Map", card, act, out var label, SovietUI.Size.Body);
        label.text = "На карте";
        SovietUI.Fit(label, SovietUI.Size.Small);
        button.interactable = enabled;
        lookLabels.Add(label);
        Fit(button.gameObject, LookW, ButtonH, 0f);
    }

    // Empty slot where Look would be, so cards with and without a preview button keep the same column widths.
    void LookGap(Transform card)
    {
        var go = new GameObject("LookGap", typeof(RectTransform));
        go.transform.SetParent(card, false);
        Fit(go, LookW, ButtonH, 0f);
    }

    // Collapsible group header (a full-width button): click toggles the group.
    bool GroupHeader(string key, string title, string note, int count)
    {
        bool open = expanded.Contains(key);
        var row = Row(52f);
        var b = SovietUI.FlatButton("Group_" + key, row, () => { if (!expanded.Remove(key)) expanded.Add(key); dirty = true; }, out var label, SovietUI.Size.Row);
        label.alignment = TextAnchor.MiddleLeft;
        label.text = (open ? "▼  " : "▶  ") + title + SovietUI.Rich.Mute($"   ({count})") + (string.IsNullOrEmpty(note) ? "" : "   " + note);
        SovietUI.Fit(label, SovietUI.Size.Small);
        return open;
    }

    // One big button at the end of a card (two lines: action, price). Any success rebuilds the window.
    void Buy(Transform card, string text, bool enabled, Func<bool> act, float width = BuyW)
    {
        var button = SovietUI.FlatButton("Action", card, () => { if (act()) dirty = true; }, out var label, SovietUI.Size.Row);
        label.text = text;
        SovietUI.Fit(label, SovietUI.Size.Small);
        button.interactable = enabled;
        buyLabels.Add(label);
        Fit(button.gameObject, width, ButtonH, 0f);
    }

    // Two stacked single-line buttons (main action above, "for all" / secondary below).
    void Pair(Transform card, string textA, bool enabledA, Func<bool> actA, string textB, bool enabledB, Func<bool> actB, float width = BuyW)
    {
        var go = new GameObject("Pair", typeof(RectTransform));
        go.transform.SetParent(card, false);
        var v = go.AddComponent<VerticalLayoutGroup>();
        v.spacing = 6f;
        v.childControlWidth = v.childControlHeight = true;
        v.childForceExpandWidth = true;
        v.childForceExpandHeight = false;
        Fit(go, width, PairH * 2f + 6f, 0f);
        PairButton(go.transform, textA, enabledA, actA);
        PairButton(go.transform, textB, enabledB, actB);
    }

    void PairButton(Transform parent, string text, bool enabled, Func<bool> act)
    {
        var button = SovietUI.FlatButton("Action", parent, () => { if (act()) dirty = true; }, out var label, SovietUI.Size.Body);
        label.text = text;
        SovietUI.Fit(label, SovietUI.Size.Small);
        button.interactable = enabled;
        pairLabels.Add(label);
        Fit(button.gameObject, 0f, PairH, 0f);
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
        var label = SovietUI.Label("Heading", content, SovietUI.Size.Sub, TextAnchor.LowerLeft, true, SovietUI.Amber);
        label.text = text;
        Fit(label.gameObject, 0f, 44f, 0f);
    }

    static void Fit(GameObject go, float preferredWidth, float preferredHeight, float flexibleWidth)
    {
        var e = go.GetComponent<LayoutElement>();
        if (e == null) e = go.AddComponent<LayoutElement>();
        if (preferredWidth > 0f) { e.preferredWidth = preferredWidth; e.minWidth = preferredWidth; }   // fixed columns: long text must not squeeze plates / buttons
        if (preferredHeight > 0f) { e.preferredHeight = preferredHeight; e.minHeight = preferredHeight; }
        e.flexibleWidth = flexibleWidth;
    }
}

// Hover / click on a card: shows its long description in the detail strip.
public class BaseHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
{
    public Action enter, exit, click;
    public Image bg;
    Color baseColor;
    public void OnPointerEnter(PointerEventData e)
    {
        if (click != null && bg != null) { baseColor = bg.color; bg.color = new Color(0.26f, 0.21f, 0.08f, 0.9f); }
        if (enter != null) enter();
    }
    public void OnPointerExit(PointerEventData e)
    {
        if (click != null && bg != null) bg.color = baseColor;
        if (exit != null) exit();
    }
    public void OnPointerClick(PointerEventData e) { if (click != null) click(); }
}
