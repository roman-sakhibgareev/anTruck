using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

// Changelog page (main menu): the next update first, then the latest released versions (Changelog.cs).
public class ChangelogScreen
{
    readonly GameObject root;
    readonly RectTransform content;
    readonly List<Text> blocks = new List<Text>();
    readonly ScrollRect scroll;

    public bool IsOpen => root != null && root.activeSelf;

    public ChangelogScreen(Transform canvas)
    {
        var bg = UIFactory.Image("ChangelogMenu", canvas, SovietUI.Dim);
        UIFactory.Stretch(bg.rectTransform);
        root = bg.gameObject;
        var plate = SovietUI.LargePanel("Plate", bg.transform);
        UIFactory.PlaceCentered(plate.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1160f, 900f));
        var banner = SovietUI.RedPlate("Banner", plate.transform);
        UIFactory.PlaceCentered(banner.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 390f), new Vector2(760f, 84f));
        var title = SovietUI.Label("Title", banner.transform, SovietUI.Size.Big, TextAnchor.MiddleCenter);
        title.text = "СПИСОК ИЗМЕНЕНИЙ";
        UIFactory.Stretch(title.rectTransform);
        var t = plate.transform;

        var back = SovietUI.Inset("Back", t);
        UIFactory.PlaceCentered(back.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 10f), new Vector2(1040f, 680f));
        var viewImg = UIFactory.Image("View", t, new Color(0f, 0f, 0f, 0f));
        viewImg.gameObject.AddComponent<RectMask2D>();
        var view = viewImg.rectTransform;
        UIFactory.PlaceCentered(view, new Vector2(0.5f, 0.5f), new Vector2(-8f, 10f), new Vector2(990f, 660f));
        // One Text per entry: a single Text over ~65k vertices (about 16k characters) draws nothing.
        var rows = new GameObject("Content", typeof(RectTransform)).GetComponent<RectTransform>();
        rows.SetParent(view, false);
        content = rows;
        rows.anchorMin = new Vector2(0f, 1f);
        rows.anchorMax = new Vector2(1f, 1f);
        rows.pivot = new Vector2(0.5f, 1f);
        rows.sizeDelta = Vector2.zero;
        rows.anchoredPosition = Vector2.zero;
        // Blocks are placed by hand (see Rebuild): auto layout left a blank gap above the text.
        scroll = viewImg.gameObject.AddComponent<ScrollRect>();
        scroll.viewport = view;
        scroll.content = rows;
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 40f;

        var bar = UIFactory.Image("Bar", t, new Color(0f, 0f, 0f, 0.6f));
        UIFactory.PlaceCentered(bar.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(512f, 10f), new Vector2(14f, 660f));
        var area = new GameObject("Area", typeof(RectTransform)).GetComponent<RectTransform>();
        area.SetParent(bar.transform, false);
        UIFactory.Stretch(area);
        var handle = UIFactory.Image("Handle", area, SovietUI.Amber);
        UIFactory.Stretch(handle.rectTransform);
        var sb = bar.gameObject.AddComponent<Scrollbar>();
        sb.handleRect = handle.rectTransform;
        sb.targetGraphic = handle;
        sb.direction = Scrollbar.Direction.BottomToTop;
        scroll.verticalScrollbar = sb;
        scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;

        var close = SovietUI.Button("Close", t, Hide, out var cLabel, SovietUI.Size.Sub, false);
        cLabel.text = "Назад";
        UIFactory.PlaceCentered((RectTransform)close.transform, new Vector2(0.5f, 0.5f), new Vector2(0f, -390f), new Vector2(420f, 70f));
        SovietUI.Ants(t, 6);
        root.SetActive(false);
    }

    public void Show()
    {
        Rebuild();
        scroll.verticalNormalizedPosition = 1f;
        root.SetActive(true);
    }

    public void Hide() { if (root != null) root.SetActive(false); }

    const float Width = 990f, Gap = 24f;

    void Rebuild()
    {
        foreach (var b in blocks) if (b != null) { b.gameObject.SetActive(false); Object.Destroy(b.gameObject); }
        blocks.Clear();
        float y = 0f;
        foreach (var e in Changelog.All)
        {
            if (e.lines.Length == 0) continue;   // empty "next" entry
            string head = e.version == null ? "Следующее обновление" : $"v{e.version}  —  {e.date}";
            // One Text per line: a Text (with its shadow copy) over ~65k vertices draws nothing, and "next" is long.
            y = AddBlock(SovietUI.Rich.Hi(head), y, 8f);
            foreach (var l in e.lines) y = AddBlock("  •  " + l, y, 6f);
            y += Gap - 6f;
        }
        if (blocks.Count == 0) y = AddBlock(SovietUI.Rich.Mute("Пока пусто."), y, Gap);
        content.sizeDelta = new Vector2(0f, y);
    }

    // Places one entry under the previous ones; returns the new bottom edge.
    float AddBlock(string text, float y, float gap)
    {
        var t = SovietUI.Body("Entry", content, SovietUI.Size.Body, TextAnchor.UpperLeft);
        t.supportRichText = true;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.text = text;
        float h = t.cachedTextGenerator.GetPreferredHeight(text, t.GetGenerationSettings(new Vector2(Width, 0f))) / t.pixelsPerUnit;
        var rt = t.rectTransform;
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.sizeDelta = new Vector2(0f, h);
        rt.anchoredPosition = new Vector2(0f, -y);
        blocks.Add(t);
        return y + h + gap;
    }
}
