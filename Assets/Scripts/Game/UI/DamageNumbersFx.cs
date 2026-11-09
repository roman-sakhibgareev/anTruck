using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Floating damage numbers over hit ants and hills (Docs/Design/DAMAGE_NUMBERS.md).
// Self-installing; callers use the static API. Labels are pooled screen-space Text projected from a world point.
public class DamageNumbersFx : MonoBehaviour
{
    public enum Kind { Normal, Poison, Fire, Explosion, Electric }

    public static bool Enabled = true;

    // Context set by the code that deals the damage (like AntManager.ExplosiveDamage); read by the damage hooks.
    public static Kind Context = Kind.Normal;
    public static bool CritContext;

    const float Life = 0.9f;
    const float MergeWindow = 0.15f;
    const float Rise = 1.3f;
    const int MaxLive = 60;

    static DamageNumbersFx instance;

    class Entry
    {
        public Text text;
        public int key;
        public Vector3 world;
        public float amount;
        public Kind kind;
        public bool crit;
        public float age;
        public Vector2 offset;   // screen offset by kind, so poison / fire / electric numbers don't hide under the white hit number
    }

    readonly List<Entry> live = new List<Entry>();
    readonly Stack<Text> pool = new Stack<Text>();
    Transform canvas;
    RectTransform canvasRect;
    Camera cam;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if (instance != null) return;
        var go = new GameObject("DamageNumbers");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<DamageNumbersFx>();
        Enabled = GameSettings.DamageNumbers;
    }

    public static void Show(int targetId, Vector3 world, float amount, Kind kind, bool crit)
    {
        if (instance != null && Enabled && amount > 0f) instance.Add(targetId, world, amount, kind, crit);
    }

    static Color ColorOf(Kind kind, bool crit)
    {
        if (crit) return new Color(1f, 0.12f, 0.08f);
        switch (kind)
        {
            case Kind.Poison: return new Color(0.55f, 1f, 0.2f);
            case Kind.Fire: return new Color(1f, 0.55f, 0.1f);
            case Kind.Electric: return new Color(0.45f, 0.8f, 1f);
            case Kind.Explosion: return new Color(1f, 0.9f, 0.2f);
            default: return new Color(0.96f, 0.94f, 0.88f);
        }
    }

    // Poison to the right, fire to the left, electric lower right; crits float above (screen units).
    static Vector2 OffsetOf(Kind kind, bool crit)
    {
        Vector2 o = Vector2.zero;
        switch (kind)
        {
            case Kind.Poison: o = new Vector2(46f, 0f); break;
            case Kind.Fire: o = new Vector2(-46f, 0f); break;
            case Kind.Electric: o = new Vector2(40f, -26f); break;
        }
        if (crit) o.y += 52f;
        return o;
    }

    void Add(int targetId, Vector3 world, float amount, Kind kind, bool crit)
    {
        int key = targetId * 16 + (int)kind + (crit ? 4 : 0);
        for (int i = live.Count - 1; i >= 0; i--)
        {
            var e = live[i];
            if (e.key == key && e.age < MergeWindow)
            {
                e.amount += amount;
                e.world = world;
                e.text.text = Format(e.amount);
                return;
            }
        }
        if (live.Count >= MaxLive) Remove(0);
        if (canvas == null) BuildCanvas();
        var text = pool.Count > 0 ? pool.Pop() : NewLabel();
        text.gameObject.SetActive(true);
        text.fontSize = crit ? 52 : 30;
        text.color = ColorOf(kind, crit);
        text.text = Format(amount);
        text.rectTransform.sizeDelta = new Vector2(240f, 80f);
        live.Add(new Entry { text = text, key = key, world = world + Random.insideUnitSphere * 0.25f, amount = amount, kind = kind, crit = crit, offset = OffsetOf(kind, crit) });
    }

    // Dark outline: green poison numbers vanished against the grass without it.
    static Font numberFont;

    Text NewLabel()
    {
        var t = SovietUI.Label("N", canvas, 30, TextAnchor.MiddleCenter);
        if (numberFont == null) numberFont = Font.CreateDynamicFontFromOSFont(new[] { "Segoe UI", "Arial", "Verdana" }, 32);   // plain sans instead of the Soviet head font
        if (numberFont != null) t.font = numberFont;
        var o = t.gameObject.AddComponent<Outline>();
        o.effectColor = new Color(0f, 0f, 0f, 0.95f);
        o.effectDistance = new Vector2(2f, -2f);
        return t;
    }

    static string Format(float v) => Mathf.Max(1, Mathf.RoundToInt(v)).ToString();

    void BuildCanvas()
    {
        canvas = UIFactory.Canvas("DamageNumbersCanvas", transform, 40);
        canvasRect = (RectTransform)canvas;
    }

    void Remove(int i)
    {
        var e = live[i];
        e.text.gameObject.SetActive(false);
        pool.Push(e.text);
        live.RemoveAt(i);
    }

    void Update()
    {
        if (live.Count == 0) return;
        if (!Enabled) { while (live.Count > 0) Remove(live.Count - 1); return; }
        if (cam == null) cam = Camera.main;
        float dt = Time.unscaledDeltaTime;
        for (int i = live.Count - 1; i >= 0; i--)
        {
            var e = live[i];
            e.age += dt;
            if (e.age >= Life || cam == null) { Remove(i); continue; }
            e.world.y += Rise * dt;
            Vector3 screen = cam.WorldToScreenPoint(e.world);
            if (screen.z <= 0f) { e.text.enabled = false; continue; }
            e.text.enabled = true;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screen, null, out Vector2 local);
            e.text.rectTransform.anchoredPosition = local + e.offset;
            float t = e.age / Life;
            var c = e.text.color;
            c.a = t < 0.6f ? 1f : 1f - (t - 0.6f) / 0.4f;
            e.text.color = c;
            float pop = e.crit ? 1f + 0.5f * Mathf.Max(0f, 1f - e.age / 0.2f) : 1f;
            e.text.rectTransform.localScale = Vector3.one * pop;
        }
    }
}
