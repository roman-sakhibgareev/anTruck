using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

// Helpers for building prototype uGUI from code.
public static class UIFactory
{
    static Font font;

    public static Font Font => font != null ? font : font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

    public static readonly Color PanelColor = new Color(0.16f, 0.18f, 0.22f, 1f);

    static readonly System.Collections.Generic.List<CanvasScaler> scalers = new System.Collections.Generic.List<CanvasScaler>();

    // Player UI canvases follow GameSettings.UiScale (bigger scale = smaller reference resolution);
    // debug canvases (debug = true) stay at the fixed 1920x1080 reference.
    public static Transform Canvas(string name, Transform parent, int sortingOrder, bool debug = false)
    {
        EnsureEventSystem();
        var go = new GameObject(name, typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        go.transform.SetParent(parent, false);
        var canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = sortingOrder;
        var scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        if (!debug)
        {
            scalers.Add(scaler);
            scaler.referenceResolution = new Vector2(1920f, 1080f) / GameSettings.UiScale;
        }
        return go.transform;
    }

    // For canvases built elsewhere (the minimap): follow the UI scale setting too.
    public static void RegisterScaler(CanvasScaler scaler)
    {
        scalers.Add(scaler);
        scaler.referenceResolution = new Vector2(1920f, 1080f) / GameSettings.UiScale;
    }

    // Re-applies the UI scale setting to every player canvas.
    public static void ApplyUiScale() => ApplyUiScale(GameSettings.UiScale);

    // Any scale, without touching the setting (UiAudit checks screens at 0.6 / 0.8 / 1.2 with it).
    // Toggling the scaler makes it re-apply now instead of on its next Update.
    public static void ApplyUiScale(float scale)
    {
        var reference = new Vector2(1920f, 1080f) / scale;
        scalers.RemoveAll(s => s == null);
        foreach (var s in scalers)
        {
            s.referenceResolution = reference;
            if (s.isActiveAndEnabled) { s.enabled = false; s.enabled = true; }
        }
    }

    // True for canvases that follow the UI scale setting (player UI); false for debug canvases.
    public static bool IsPlayerCanvas(Canvas canvas)
    {
        if (canvas == null) return false;
        var scaler = canvas.GetComponent<CanvasScaler>();
        return scaler != null && scalers.Contains(scaler);
    }

    public static Image Image(string name, Transform parent, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var image = go.GetComponent<Image>();
        image.color = color;
        return image;
    }

    public static Text Text(string name, Transform parent, int size, TextAnchor anchor)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Text), typeof(Outline));
        go.transform.SetParent(parent, false);
        var text = go.GetComponent<Text>();
        text.font = Font;
        text.fontSize = size;
        text.alignment = anchor;
        text.color = Color.white;
        text.supportRichText = true;
        text.raycastTarget = false;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        go.GetComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.8f);
        return text;
    }

    public static Button Button(string name, Transform parent, Action onClick, out Text label, int fontSize = 24)
    {
        var image = Image(name, parent, PanelColor);
        var button = image.gameObject.AddComponent<Button>();
        var colors = button.colors;
        colors.highlightedColor = new Color(1.5f, 1.5f, 1.5f, 1f);
        colors.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
        colors.disabledColor = new Color(0.5f, 0.5f, 0.5f, 0.6f);
        button.colors = colors;
        button.onClick.AddListener(() =>
        {
            Sfx.Play2D(Sfx.Id.Click);
            onClick();
        });

        label = Text("Label", image.transform, fontSize, TextAnchor.MiddleCenter);
        Place(label.rectTransform, Vector2.zero, Vector2.one, new Vector2(10f, 6f), new Vector2(-10f, -6f));
        return button;
    }

    // Background + fill; returns the fill rect (set anchorMax.x to the fraction).
    public static RectTransform Bar(string name, Transform parent, Color fillColor, out Text label, out Image fill)
    {
        var bg = Image(name, parent, new Color(0f, 0f, 0f, 0.6f));
        var inner = new GameObject("Inner", typeof(RectTransform)).GetComponent<RectTransform>();
        inner.SetParent(bg.transform, false);
        Place(inner, Vector2.zero, Vector2.one, new Vector2(3f, 3f), new Vector2(-3f, -3f));

        fill = Image("Fill", inner, fillColor);
        Place(fill.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

        label = Text("Label", bg.transform, 20, TextAnchor.MiddleCenter);
        Stretch(label.rectTransform);
        return fill.rectTransform;
    }

    public static void Place(RectTransform rt, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
    {
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.offsetMin = offsetMin;
        rt.offsetMax = offsetMax;
    }

    // Fixed-size rect centred on an anchor point.
    public static void PlaceCentered(RectTransform rt, Vector2 anchor, Vector2 position, Vector2 size)
    {
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = size;
        rt.anchoredPosition = position;
    }

    public static void Stretch(RectTransform rt) => Place(rt, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

    public static void EnsureEventSystem()
    {
        if (UnityEngine.Object.FindAnyObjectByType<EventSystem>() != null) return;
        var go = new GameObject("EventSystem", typeof(EventSystem));
        go.AddComponent<InputSystemUIInputModule>().AssignDefaultActions();
    }
}
