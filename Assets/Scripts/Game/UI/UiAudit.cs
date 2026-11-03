using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.UI;

// Dev tool (F7, or F1 > Интерфейс): checks every visible player-UI Text on screen against the UI rules
// in Docs/Design/UI_STYLE.md and lists what breaks them. Measures the real glyph quads the Text
// generated (incl. best fit, <size> tags and the TextNudge lift), not the strings.
// Report: log + persistentDataPath/ui_audit.txt; offenders get numbered red boxes for a few seconds.
public static class UiAudit
{
    const float Tol = 2f;            // canvas px of slack before a spill counts (top/bottom)
    const float TolX = 4f;           // left/right: bold Courier glyphs overhang their advance by 2-3 px
    const float MinScreenPx = 12f;   // smaller than this on the actual screen is unreadable
    static readonly Regex SizeTag = new Regex(@"<size=(\d+)>");

    public static string LastReport { get; private set; } = "";
    public static string ReportPath => System.IO.Path.Combine(Application.persistentDataPath, "ui_audit.txt");

    struct Issue { public Text text; public string kind, detail; public Rect screen; }

    // Checks what is on screen now at the current UI size. Returns the number of issues.
    public static int Run(bool highlight = true)
    {
        var issues = new List<Issue>();
        var sb = new StringBuilder();
        Header(sb, GameSettings.UiScale);
        int n = Check(issues, sb);
        Finish(sb, issues, highlight);
        return n;
    }

    // Same screen at UI size 0.6, 0.8 and 1.2, then back to the player's setting.
    public static int RunAllScales()
    {
        var sb = new StringBuilder();
        float[] scales = { GameSettings.MinUiScale, 0.8f, GameSettings.MaxUiScale };
        int total = 0;
        try
        {
            foreach (float s in scales)
            {
                UIFactory.ApplyUiScale(s);
                Header(sb, s);
                total += Check(new List<Issue>(), sb);
                sb.AppendLine();
            }
        }
        finally { UIFactory.ApplyUiScale(); }
        var issues = new List<Issue>();
        Check(issues, new StringBuilder()); // boxes show the player's own scale
        Finish(sb, issues, true);
        return total;
    }

    static void Header(StringBuilder sb, float scale)
    {
        sb.Append("UI audit  ").Append(Screen.width).Append('x').Append(Screen.height)
          .Append("  UI size ").Append(scale.ToString("0.0")).Append("  canvases:");
        foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            if (c.isRootCanvas && c.isActiveAndEnabled && UIFactory.IsPlayerCanvas(c)) sb.Append(' ').Append(c.name);
        sb.AppendLine();
    }

    static int Check(List<Issue> issues, StringBuilder sb)
    {
        Canvas.ForceUpdateCanvases();
        int before = issues.Count;
        var fitGroups = new Dictionary<Transform, List<(Text t, int used)>>();

        foreach (var t in Object.FindObjectsByType<Text>(FindObjectsSortMode.None))
        {
            if (!t.isActiveAndEnabled || string.IsNullOrWhiteSpace(t.text)) continue;
            var canvas = t.canvas;
            if (canvas == null) continue;
            var root = canvas.rootCanvas;
            if (!UIFactory.IsPlayerCanvas(root) || root.name.StartsWith("DamageNumbers")) continue;
            if (t.color.a * t.canvasRenderer.GetInheritedAlpha() < 0.05f) continue;

            var rt = t.rectTransform;
            Rect rect = rt.rect;
            if (rect.width <= 0f || rect.height <= 0f) continue;

            // Own generator with the Text's current settings: the cached one is stale for a frame after
            // a UI-scale change.
            var gen = new TextGenerator();
            gen.Populate(t.text, t.GetGenerationSettings(rect.size));
            int used = t.resizeTextForBestFit && gen.fontSizeUsedForBestFit > 0
                ? Mathf.RoundToInt(gen.fontSizeUsedForBestFit / Mathf.Max(1e-5f, t.pixelsPerUnit)) : t.fontSize;
            if (!Ink(t, gen, used, out Rect ink)) continue;
            Rect screen = ToScreen(rt, ink, root);

            void Add(string kind, string detail) => issues.Add(new Issue { text = t, kind = kind, detail = detail, screen = screen });

            // 1. fonts
            if (t.font != SovietUI.HeadFont && t.font != SovietUI.BodyFont)
                Add("font", t.font != null ? t.font.name : "none");

            // 2. sizes on the scale
            int configured = t.resizeTextForBestFit ? t.resizeTextMaxSize : t.fontSize;
            if (!SovietUI.Size.IsStep(configured))
                Add("size", configured + " is not a step (nearest " + SovietUI.Size.Nearest(configured) + ")");
            if (t.resizeTextForBestFit && !SovietUI.Size.IsStep(t.resizeTextMinSize) && t.resizeTextMinSize < configured)
                Add("size", "best-fit min " + t.resizeTextMinSize + " is not a step");
            foreach (Match m in SizeTag.Matches(t.text))
                if (!SovietUI.Size.IsStep(int.Parse(m.Groups[1].Value)))
                    { Add("size", "<size=" + m.Groups[1].Value + "> tag is not a step"); break; }

            // 3. text spilling out of its own box
            string spill = Spill(ink, rect);
            if (spill != null) Add("overflow", spill);

            // 4. text sticking out of the plate/panel it sits on
            var holder = Holder(rt, root);
            if (holder != null)
            {
                Rect inHolder = Reframe(rt, ink, holder);
                string out2 = Spill(inHolder, holder.rect);
                if (out2 != null) Add("outside panel", out2 + " of '" + holder.name + "'");
            }

            // 5. centring (single line; ink includes descenders, so only big offsets count)
            if (gen.lineCount == 1 && spill == null)
            {
                var a = t.alignment;
                bool midV = a == TextAnchor.MiddleLeft || a == TextAnchor.MiddleCenter || a == TextAnchor.MiddleRight;
                bool midH = a == TextAnchor.UpperCenter || a == TextAnchor.MiddleCenter || a == TextAnchor.LowerCenter;
                float dy = ink.center.y - rect.center.y;
                float dx = ink.center.x - rect.center.x;
                if (midV && Mathf.Abs(dy) > Mathf.Max(3f, used * 0.12f))
                    Add("off-centre", "ink " + (dy > 0 ? "high" : "low") + " by " + Mathf.Abs(dy).ToString("0") + " px (size " + used + ")");
                if (midH && Mathf.Abs(dx) > 3f)
                    Add("off-centre", "ink " + (dx > 0 ? "right" : "left") + " by " + Mathf.Abs(dx).ToString("0") + " px");
            }

            // 6. readable on the actual screen
            float scale = root.scaleFactor * (rt.lossyScale.y / Mathf.Max(1e-5f, root.transform.lossyScale.y));
            float px = Smallest(t, used) * scale;
            if (px < MinScreenPx) Add("too small", px.ToString("0.0") + " screen px");

            // 7. best fit shrinking far below the intended size
            if (t.resizeTextForBestFit && used < configured * 0.75f)
                Add("shrunk", configured + " -> " + used + " to fit");

            // collect plate-button labels for the sibling check
            if (t.resizeTextForBestFit && t.transform.parent != null && t.transform.parent.GetComponent<SovietButton>() != null
                && t.transform.parent.parent != null)
            {
                var key = t.transform.parent.parent;
                if (!fitGroups.TryGetValue(key, out var list)) fitGroups[key] = list = new List<(Text, int)>();
                list.Add((t, used));
            }
        }

        // 8. buttons in one group with different label sizes
        foreach (var kv in fitGroups)
        {
            if (kv.Value.Count < 2) continue;
            int lo = int.MaxValue, hi = 0;
            foreach (var e in kv.Value) { lo = Mathf.Min(lo, e.used); hi = Mathf.Max(hi, e.used); }
            if (hi - lo > 2)
            {
                var first = kv.Value[0].t;
                issues.Add(new Issue { text = first, kind = "uneven buttons",
                    detail = kv.Value.Count + " buttons under '" + kv.Key.name + "' render at " + lo + ".." + hi + " (use SovietUI.EqualizeLabels)",
                    screen = ToScreen(first.rectTransform, first.rectTransform.rect, first.canvas.rootCanvas) });
            }
        }

        for (int i = before; i < issues.Count; i++)
        {
            var it = issues[i];
            sb.Append('#').Append(i - before + 1).Append("  ").Append(it.kind.PadRight(14)).Append(it.detail)
              .Append("\n     ").Append(Path(it.text.transform)).Append("  \"").Append(Snippet(it.text.text)).AppendLine("\"");
        }
        if (issues.Count == before) sb.AppendLine("no issues");
        return issues.Count - before;
    }

    static void Finish(StringBuilder sb, List<Issue> issues, bool highlight)
    {
        LastReport = sb.ToString();
        Debug.Log(LastReport);
        try { System.IO.File.WriteAllText(ReportPath, LastReport); } catch (System.Exception) { }
        if (highlight) Marks.Show(issues);
    }

    // Glyph-quad bounds in the Text's local space, with the TextNudge lift applied.
    static bool Ink(Text t, TextGenerator gen, int used, out Rect ink)
    {
        ink = default;
        var verts = gen.verts;
        float k = 1f / Mathf.Max(1e-5f, t.pixelsPerUnit);
        float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
        for (int i = 0; i + 3 < verts.Count; i += 4)
        {
            Vector3 a = verts[i].position, c = verts[i + 2].position;
            if (Mathf.Abs(a.x - c.x) < 0.01f || Mathf.Abs(a.y - c.y) < 0.01f) continue; // spaces, stripped tags
            x0 = Mathf.Min(x0, Mathf.Min(a.x, c.x)); x1 = Mathf.Max(x1, Mathf.Max(a.x, c.x));
            y0 = Mathf.Min(y0, Mathf.Min(a.y, c.y)); y1 = Mathf.Max(y1, Mathf.Max(a.y, c.y));
        }
        if (x0 > x1) return false;
        var nudge = t.GetComponent<TextNudge>();
        float lift = nudge != null && nudge.enabled ? used * nudge.lift : 0f;
        ink = Rect.MinMaxRect(x0 * k, y0 * k + lift, x1 * k, y1 * k + lift);
        return true;
    }

    static int Smallest(Text t, int used)
    {
        int min = used;
        if (!t.resizeTextForBestFit)
            foreach (Match m in SizeTag.Matches(t.text)) min = Mathf.Min(min, int.Parse(m.Groups[1].Value));
        return min;
    }

    static string Spill(Rect ink, Rect box)
    {
        var parts = new List<string>();
        if (ink.yMin < box.yMin - Tol) parts.Add((box.yMin - ink.yMin).ToString("0") + " px below");
        if (ink.yMax > box.yMax + Tol) parts.Add((ink.yMax - box.yMax).ToString("0") + " px above");
        if (ink.xMin < box.xMin - TolX) parts.Add((box.xMin - ink.xMin).ToString("0") + " px left");
        if (ink.xMax > box.xMax + TolX) parts.Add((ink.xMax - box.xMax).ToString("0") + " px right");
        return parts.Count > 0 ? "spills " + string.Join(", ", parts) : null;
    }

    // Nearest ancestor that draws a background (a plate/panel/inset), unless the text sits in a scroll
    // mask (clipping there is intended) or the ancestor is a full-screen dimmer.
    static RectTransform Holder(RectTransform rt, Canvas root)
    {
        var rootRect = ((RectTransform)root.transform).rect;
        for (var p = rt.parent; p != null && p != root.transform; p = p.parent)
        {
            if (p.GetComponent<RectMask2D>() != null || p.GetComponent<Mask>() != null) return null;
            var img = p.GetComponent<Image>();
            if (img == null || !img.enabled || img.color.a < 0.05f) continue;
            var r = ((RectTransform)p).rect;
            if (r.width >= rootRect.width * 0.95f && r.height >= rootRect.height * 0.95f) return null;
            return (RectTransform)p;
        }
        return null;
    }

    static Rect Reframe(RectTransform from, Rect r, RectTransform to)
    {
        Vector3 a = to.InverseTransformPoint(from.TransformPoint(new Vector3(r.xMin, r.yMin)));
        Vector3 b = to.InverseTransformPoint(from.TransformPoint(new Vector3(r.xMax, r.yMax)));
        return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
    }

    static Rect ToScreen(RectTransform rt, Rect r, Canvas root)
    {
        Camera cam = root.renderMode == RenderMode.ScreenSpaceOverlay ? null : root.worldCamera;
        Vector2 a = RectTransformUtility.WorldToScreenPoint(cam, rt.TransformPoint(new Vector3(r.xMin, r.yMin)));
        Vector2 b = RectTransformUtility.WorldToScreenPoint(cam, rt.TransformPoint(new Vector3(r.xMax, r.yMax)));
        return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
    }

    static string Path(Transform t)
    {
        var parts = new List<string>();
        for (; t != null; t = t.parent)
        {
            parts.Insert(0, t.name);
            if (t.GetComponent<Canvas>() != null && t.GetComponent<Canvas>().isRootCanvas) break;
        }
        return string.Join("/", parts);
    }

    static string Snippet(string s)
    {
        s = Regex.Replace(s, "<[^>]+>", "").Replace("\n", " | ");
        return s.Length > 50 ? s.Substring(0, 50) + "…" : s;
    }

    // Numbered red boxes over the offenders on a top debug canvas, gone after a few seconds.
    class Marks : MonoBehaviour
    {
        float life = 8f;
        static Marks current;

        public static void Show(List<Issue> issues)
        {
            if (current != null) Destroy(current.gameObject);
            if (issues.Count == 0) return;
            var go = new GameObject("UiAuditMarks", typeof(Canvas));
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 999;
            current = go.AddComponent<Marks>();
            var boxes = new Dictionary<Text, int>();
            for (int i = 0; i < issues.Count; i++)
            {
                if (boxes.ContainsKey(issues[i].text)) continue; // one box per Text, numbered by its first issue
                boxes[issues[i].text] = i;
                Box(go.transform, issues[i].screen, (i + 1).ToString());
            }
        }

        static void Box(Transform parent, Rect r, string number)
        {
            var c = new Color(1f, 0.1f, 0.1f, 0.9f);
            Edge(parent, new Rect(r.xMin - 2, r.yMin - 2, r.width + 4, 2), c);
            Edge(parent, new Rect(r.xMin - 2, r.yMax, r.width + 4, 2), c);
            Edge(parent, new Rect(r.xMin - 2, r.yMin, 2, r.height), c);
            Edge(parent, new Rect(r.xMax, r.yMin, 2, r.height), c);
            var label = UIFactory.Text("N", parent, 14, TextAnchor.LowerLeft);
            label.color = c;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            var lrt = label.rectTransform;
            lrt.anchorMin = lrt.anchorMax = lrt.pivot = Vector2.zero;
            lrt.anchoredPosition = new Vector2(r.xMin, r.yMax + 2);
            lrt.sizeDelta = new Vector2(40, 18);
        }

        static void Edge(Transform parent, Rect r, Color c)
        {
            var img = UIFactory.Image("E", parent, c);
            img.raycastTarget = false;
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = Vector2.zero;
            rt.anchoredPosition = r.position;
            rt.sizeDelta = r.size;
        }

        void Update()
        {
            if ((life -= Time.unscaledDeltaTime) <= 0f) Destroy(gameObject);
        }
    }
}
