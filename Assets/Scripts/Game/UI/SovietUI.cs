using System;
using UnityEngine;
using UnityEngine.UI;

// Player-facing UI style: Soviet 1970s-80s industrial. Olive-drab scuffed metal plates, yellowed
// poster paper, stencil-ish headings, buttons smeared with ant droppings and ants crawling over
// the panels. Debug menus keep using plain UIFactory. Textures are procedural placeholders
// (SovietTextures); see Docs/Design/UI_STYLE.md.
public static class SovietUI
{
    public static readonly Color Cream = new Color(0.93f, 0.88f, 0.70f);
    public static readonly Color Ink = new Color(0.13f, 0.10f, 0.07f);
    public static readonly Color StampRed = new Color(0.62f, 0.09f, 0.06f);
    public static readonly Color Dim = new Color(0.04f, 0.05f, 0.03f, 0.74f);

    public static readonly Color Amber = new Color(0.91f, 0.69f, 0.29f);
    public static readonly Color Danger = new Color(0.78f, 0.25f, 0.18f);
    public static readonly Color Good = new Color(0.62f, 0.82f, 0.42f);
    public static readonly Color Muted = new Color(0.66f, 0.62f, 0.50f);

    // Dark translucent field behind text on metal (one alpha for every screen).
    public static readonly Color InsetColor = new Color(0.03f, 0.04f, 0.02f, 0.62f);

    // Type scale in canvas px at the 1920x1080 reference (UI size 1.0). Use only these steps for
    // fontSize, Button/Label sizes, best-fit min/max and <size=N> tags; UiAudit (F7) flags any other.
    // Rules: Docs/Design/UI_STYLE.md, "UI rules".
    public static class Size
    {
        public const int Hint = 16;   // key hints, footnotes, legend
        public const int Small = 18;  // secondary lines, list-row details, inline <size> notes
        public const int Body = 20;   // body text, descriptions, HUD info lines
        public const int Row = 24;    // list rows, buttons in lists, setting names
        public const int Sub = 28;    // sub-headings, menu buttons, card titles
        public const int Head = 34;   // panel headings (red banner)
        public const int Title = 40;  // screen titles
        public const int Big = 54;    // big numbers (timer, gauges, streak letter)
        public const int Hero = 72;   // game title, death/defeat headline
        public static readonly int[] Steps = { Hint, Small, Body, Row, Sub, Head, Title, Big, Hero };

        public static bool IsStep(int size) => System.Array.IndexOf(Steps, size) >= 0;

        public static int Nearest(int size)
        {
            int best = Steps[0];
            foreach (int s in Steps) if (Mathf.Abs(s - size) < Mathf.Abs(best - size)) best = s;
            return best;
        }
    }

    // A label in a fixed box: keeps its size when it fits, shrinks down to `min` (a Size step) when not.
    public static Text Fit(Text text, int min)
    {
        text.resizeTextForBestFit = true;
        text.resizeTextMaxSize = text.fontSize;
        text.resizeTextMinSize = Mathf.Min(min, text.fontSize);
        return text;
    }

    // Buttons of one group share one label size: the smallest best-fit result among them. Call once the
    // labels have their final text and rects (under an active canvas). It freezes the size: call it
    // again after changing the texts.
    public static void EqualizeLabels(System.Collections.Generic.IList<Text> labels)
    {
        Canvas.ForceUpdateCanvases();
        int min = int.MaxValue;
        foreach (var l in labels)
        {
            if (l == null) continue;
            int used = l.resizeTextForBestFit && l.cachedTextGenerator.fontSizeUsedForBestFit > 0
                ? Mathf.FloorToInt(l.cachedTextGenerator.fontSizeUsedForBestFit / Mathf.Max(1e-5f, l.pixelsPerUnit)) : l.fontSize;
            min = Mathf.Min(min, used);
        }
        if (min == int.MaxValue) return;
        foreach (var l in labels)
        {
            if (l == null) continue;
            l.resizeTextForBestFit = false;
            l.fontSize = min;
        }
    }

    public static string Hex(Color c) => ColorUtility.ToHtmlStringRGB(c);

    // Palette-bound rich text: use these instead of raw <color=#...> / <b> in player-facing strings.
    public static class Rich
    {
        public static string Hi(string s) => "<color=#" + Hex(Amber) + ">" + s + "</color>";
        public static string Bad(string s) => "<color=#" + Hex(Danger) + ">" + s + "</color>";
        public static string Ok(string s) => "<color=#" + Hex(Good) + ">" + s + "</color>";
        public static string Mute(string s) => "<color=#" + Hex(Muted) + ">" + s + "</color>";
        public static string Small(string s, int size = 20) => "<size=" + size + ">" + s + "</size>";
    }

    static Font headFont, bodyFont;

    // Impact for posters and plates, Courier New for typed text; both have Cyrillic. Windows
    // only: elsewhere (or if missing) the built-in font is used and the layout still works.
    public static Font HeadFont => headFont != null ? headFont : headFont = Pick("Impact", "Arial Black", "Bahnschrift");
    public static Font BodyFont => bodyFont != null ? bodyFont : bodyFont = Pick("Courier New", "Consolas", "Lucida Console");

    static Font Pick(params string[] names)
    {
        string[] installed = Font.GetOSInstalledFontNames();
        foreach (string wanted in names)
            foreach (string have in installed)
                if (string.Equals(have, wanted, StringComparison.OrdinalIgnoreCase))
                    return Font.CreateDynamicFontFromOSFont(have, 32);
        return UIFactory.Font;
    }

    // ---------- sprites ----------

    public static Sprite PanelSprite => SovietTextures.Metal("panel", 160, 160, 11, new Color(0.20f, 0.23f, 0.15f), new Color(0.31f, 0.34f, 0.22f), 26, true, 1f, 0);
    public static Sprite SidePanelSprite => SovietTextures.Metal("sidepanel", 384, 512, 19, new Color(0.20f, 0.23f, 0.15f), new Color(0.31f, 0.34f, 0.22f), 30, true, 0.6f, 0);
    public static Sprite RedPlateSprite => SovietTextures.Metal("redplate", 160, 72, 23, new Color(0.45f, 0.08f, 0.06f), new Color(0.62f, 0.13f, 0.09f), 18, true, 0.2f, 0);
    public static Sprite SlabSprite => SovietTextures.Metal("slab", 120, 72, 37, new Color(0.16f, 0.17f, 0.15f), new Color(0.26f, 0.27f, 0.23f), 16, true, 0.8f, 0);

    // Button plates come in a few worn variants; the name picks one so a button always looks the same.
    static Sprite PlateSprite(int variant)
    {
        variant = Mathf.Abs(variant) % 3;
        var lo = new Color(0.34f, 0.31f, 0.20f);
        var hi = new Color(0.50f, 0.46f, 0.30f);
        return SovietTextures.Metal("plate" + variant, 128, 64, 50 + variant * 17, lo, hi, 16, true, 0.9f + variant * 0.2f, variant == 2 ? 2 : variant);
    }

    public static Sprite CardSprite => SovietTextures.Paper("card", 192, 224, 71, 56);

    // ---------- building blocks ----------

    static Image Sliced(string name, Transform parent, Sprite sprite, Color tint)
    {
        var image = UIFactory.Image(name, parent, tint);
        image.sprite = sprite;
        image.type = Image.Type.Sliced;
        return image;
    }

    public static Image Panel(string name, Transform parent) => Sliced(name, parent, PanelSprite, Color.white);
    public static Image SidePanel(string name, Transform parent) => Sliced(name, parent, SidePanelSprite, Color.white);
    public static Image DashPlate(string name, Transform parent) => Sliced(name, parent, SovietTextures.Metal("dashplate", 504, 268, 29, new Color(0.19f, 0.22f, 0.15f), new Color(0.29f, 0.32f, 0.21f), 22, true, 0.5f, 0), Color.white);
    public static Image LargePanel(string name, Transform parent) => Sliced(name, parent, SovietTextures.Metal("largepanel", 512, 384, 31, new Color(0.20f, 0.23f, 0.15f), new Color(0.31f, 0.34f, 0.22f), 30, true, 0.6f, 0), Color.white);
    public static Image RedPlate(string name, Transform parent) => Sliced(name, parent, RedPlateSprite, Color.white);
    public static Image Slab(string name, Transform parent) => Sliced(name, parent, SlabSprite, Color.white);

    public static Text Label(string name, Transform parent, int size, TextAnchor anchor, bool head = true, Color? color = null, bool shadow = true)
    {
        var text = UIFactory.Text(name, parent, size, anchor);
        UnityEngine.Object.Destroy(text.GetComponent<Outline>());
        text.font = head ? HeadFont : BodyFont;
        text.fontStyle = head ? FontStyle.Normal : FontStyle.Bold; // Impact is already heavy; Courier needs weight to read
        text.verticalOverflow = VerticalWrapMode.Overflow; // Truncate hid the 2nd line of labels with <size> tags
        text.color = color ?? Cream;
        var nudge = text.gameObject.AddComponent<TextNudge>(); // before Shadow so the shadow follows
        nudge.lift = head ? 0.11f : 0.07f;
        if (shadow)
        {
            var s = text.gameObject.AddComponent<Shadow>();
            s.effectColor = new Color(0f, 0f, 0f, 0.7f);
            s.effectDistance = new Vector2(2f, -2f);
        }
        return text;
    }

    // Typed (Courier bold) label; replaces plain UIFactory.Text in player-facing screens.
    public static Text Body(string name, Transform parent, int size, TextAnchor anchor, Color? color = null) =>
        Label(name, parent, size, anchor, false, color);

    // Plate button for the garage screens: fewer, smaller droppings so list-row labels stay readable.
    public static UnityEngine.UI.Button FlatButton(string name, Transform parent, Action onClick, out Text label, int fontSize = 24) =>
        Button(name, parent, onClick, out label, fontSize, true, 1, 0.6f);

    // Dark translucent field inset into a plate (text on busy metal stays readable).
    public static Image Inset(string name, Transform parent)
    {
        var image = UIFactory.Image(name, parent, InsetColor);
        image.raycastTarget = false;
        return image;
    }

    public static Sprite MapFrameSprite => SovietTextures.Metal("mapframe", 128, 128, 41, new Color(0.16f, 0.18f, 0.12f), new Color(0.26f, 0.29f, 0.19f), 14, true, 0.6f, 0);

    // Plate button: pressed look, a few droppings near its edges (decided by the name) and
    // sometimes a chewed corner. Place it with UIFactory.Place / PlaceCentered afterwards.
    public static UnityEngine.UI.Button Button(string name, Transform parent, Action onClick, out Text label, int fontSize = 30, bool fit = true, int maxSmear = 3, float smearScale = 1f)
    {
        int hash = StableHash(name);
        var image = Sliced(name, parent, PlateSprite(hash), Color.white);
        var button = image.gameObject.AddComponent<UnityEngine.UI.Button>();
        var colors = button.colors;
        colors.normalColor = new Color(0.84f, 0.84f, 0.84f, 1f);
        colors.highlightedColor = Color.white;
        colors.pressedColor = new Color(0.6f, 0.6f, 0.6f, 1f);
        colors.selectedColor = new Color(0.84f, 0.84f, 0.84f, 1f);
        colors.disabledColor = new Color(0.45f, 0.45f, 0.45f, 0.75f);
        button.colors = colors;
        button.onClick.AddListener(() =>
        {
            Sfx.Play2D(Sfx.Id.Click);
            onClick();
        });

        label = Label("Label", image.transform, fontSize, TextAnchor.MiddleCenter);
        if (fit)
        {
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = Mathf.Max(12, fontSize / 2);
            label.resizeTextMaxSize = fontSize;
        }
        UIFactory.Place(label.rectTransform, Vector2.zero, Vector2.one, new Vector2(12f, 6f), new Vector2(-12f, -6f));
        Smear(image.transform, hash, new System.Random(hash).Next(0, maxSmear + 1), 32f * smearScale, 46f * smearScale);

        var feel = image.gameObject.AddComponent<SovietButton>();
        feel.label = label.rectTransform;
        return button;
    }

    // Droppings are anchored by fraction, so they sit on the edges at any button size.
    public static void Smear(Transform button, int hash, int count, float minSize = 32f, float maxSize = 46f)
    {
        var rng = new System.Random(hash + 1);
        for (int i = 0; i < count; i++)
        {
            var d = UIFactory.Image("Dropping", button, Color.white);
            d.sprite = SovietTextures.Dropping(rng.Next(4));
            d.raycastTarget = false;
            bool left = rng.Next(2) == 0;
            float u = left ? 0.02f + (float)rng.NextDouble() * 0.1f : 0.88f + (float)rng.NextDouble() * 0.1f;
            float v = 0.1f + (float)rng.NextDouble() * 0.8f;
            float size = minSize + (float)rng.NextDouble() * (maxSize - minSize);
            var rt = d.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(u, v);
            rt.sizeDelta = new Vector2(size, size);
            rt.localEulerAngles = new Vector3(0f, 0f, rng.Next(360));
        }
    }

    // Poster card for a level-up choice: red header (title), typed body text, red "level" stamp.
    public static UnityEngine.UI.Button Card(string name, Transform parent, Action onClick, out Text title, out Text body, out Text stamp, out Text key)
    {
        var image = Sliced(name, parent, CardSprite, Color.white);
        var button = image.gameObject.AddComponent<UnityEngine.UI.Button>();
        var colors = button.colors;
        colors.normalColor = new Color(0.9f, 0.9f, 0.9f, 1f);
        colors.highlightedColor = Color.white;
        colors.pressedColor = new Color(0.7f, 0.7f, 0.7f, 1f);
        colors.selectedColor = new Color(0.9f, 0.9f, 0.9f, 1f);
        button.colors = colors;
        button.onClick.AddListener(() =>
        {
            Sfx.Play2D(Sfx.Id.Click);
            onClick();
        });

        title = Label("Title", image.transform, 34, TextAnchor.MiddleCenter);
        title.resizeTextForBestFit = true;
        title.resizeTextMinSize = 18;
        title.resizeTextMaxSize = 34;
        UIFactory.Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(14f, -58f), new Vector2(-14f, -4f));

        body = Label("Body", image.transform, 28, TextAnchor.MiddleCenter, false, Ink, false);
        body.fontStyle = FontStyle.Bold;
        UIFactory.Place(body.rectTransform, Vector2.zero, Vector2.one, new Vector2(22f, 70f), new Vector2(-22f, -80f));

        stamp = Label("Stamp", image.transform, 30, TextAnchor.MiddleCenter, true, StampRed, false);
        UIFactory.PlaceCentered(stamp.rectTransform, new Vector2(0.5f, 0f), new Vector2(20f, 40f), new Vector2(300f, 44f));
        stamp.resizeTextForBestFit = true;
        stamp.resizeTextMinSize = 18;
        stamp.resizeTextMaxSize = 30;
        stamp.rectTransform.localEulerAngles = new Vector3(0f, 0f, 5f);

        key = Label("Key", image.transform, 22, TextAnchor.MiddleLeft, false, Ink, false);
        UIFactory.PlaceCentered(key.rectTransform, new Vector2(0f, 0f), new Vector2(46f, 36f), new Vector2(70f, 30f));

        var feel = image.gameObject.AddComponent<SovietButton>();
        feel.label = body.rectTransform;
        feel.hoverScale = 1.05f;
        feel.pressDepth = 3f;
        return button;
    }

    public static Sprite BarFrameSprite => SovietTextures.Metal("barframe", 64, 32, 61, new Color(0.14f, 0.15f, 0.12f), new Color(0.24f, 0.25f, 0.2f), 6, false, 0.4f, 0);

    // HUD bar: riveted dark frame, recessed track, gradient fill and a label. Same hierarchy as
    // UIFactory.Bar (frame > Inner > Fill) so callers can keep using fill.parent.parent as the frame.
    public static RectTransform Bar(string name, Transform parent, Color fillColor, out Text label, out Image fill)
    {
        var bg = Sliced(name, parent, BarFrameSprite, Color.white);
        var inner = UIFactory.Image("Inner", bg.transform, new Color(0.04f, 0.04f, 0.03f, 0.9f));
        inner.raycastTarget = false;
        UIFactory.Place(inner.rectTransform, Vector2.zero, Vector2.one, new Vector2(5f, 5f), new Vector2(-5f, -5f));
        fill = UIFactory.Image("Fill", inner.transform, fillColor);
        fill.sprite = SovietTextures.BarFill();
        fill.raycastTarget = false;
        UIFactory.Place(fill.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        label = Label("Label", bg.transform, 20, TextAnchor.MiddleCenter);
        UIFactory.Stretch(label.rectTransform);
        return fill.rectTransform;
    }

    public static CrawlingAnts Ants(Transform panel, int count) => CrawlingAnts.Add((RectTransform)panel, count);

    static int StableHash(string s)
    {
        unchecked
        {
            int h = 17;
            foreach (char c in s) h = h * 31 + c;
            return h & 0x7fffffff;
        }
    }
}

// Impact and Courier New (OS fonts in legacy Text) sit low in their line box, so "centred" text looks
// pushed down. Lifts the glyph quads by a fraction of the font size; tune the factors in SovietUI.Label.
public class TextNudge : UnityEngine.UI.BaseMeshEffect
{
    public float lift = 0.1f;

    public override void ModifyMesh(UnityEngine.UI.VertexHelper vh)
    {
        if (!IsActive() || vh.currentVertCount == 0) return;
        var text = graphic as Text;
        if (text == null) return;
        // fontSizeUsedForBestFit is in screen pixels (font size x canvas scale), the mesh is in canvas units.
        float size = text.resizeTextForBestFit && text.cachedTextGenerator.fontSizeUsedForBestFit > 0
            ? text.cachedTextGenerator.fontSizeUsedForBestFit / Mathf.Max(1e-5f, text.pixelsPerUnit) : text.fontSize;
        float dy = size * lift;
        var v = new UIVertex();
        for (int i = 0; i < vh.currentVertCount; i++)
        {
            vh.PopulateUIVertex(ref v, i);
            v.position.y += dy;
            vh.SetUIVertex(v, i);
        }
    }
}
