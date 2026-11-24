using UnityEngine;
using UnityEngine.UI;

// Small cooldown indicator for the truck skills: one plate per bought skill at the bottom of the screen
// with its key, a dark radial sweep while it recharges and the seconds left (or the effect time while it
// runs). No tip text. Self-installing, built at runtime (no scene rebuild). Doc: Docs/Design/SKILLS.md.
public class SkillHud : MonoBehaviour
{
    class Cell
    {
        public GameObject root;
        public Image plate, sweep, icon;
        public Text key, name, seconds;
    }

    const float CellSize = 84f, Gap = 10f;

    readonly Cell[] cells = new Cell[SkillInfo.Count];
    GameObject root;
    Text rescueStatus;
    Sprite whiteSprite;
    GameManager game;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        if (FindAnyObjectByType<SkillHud>() != null) return;
        var go = new GameObject("SkillHud");
        go.AddComponent<SkillHud>();
        DontDestroyOnLoad(go);   // GameManager reloads the scene on load/new game; this bootstrap runs only once per launch
    }

    void Awake()
    {
        var canvas = UIFactory.Canvas("SkillHudCanvas", transform, 4);
        var rt = new GameObject("Root", typeof(RectTransform), typeof(CanvasGroup)).GetComponent<RectTransform>();
        rt.SetParent(canvas, false);
        UIFactory.Stretch(rt);
        rt.GetComponent<CanvasGroup>().blocksRaycasts = false;
        root = rt.gameObject;
        rescueStatus = SovietUI.Body("RescueStatus", rt, SovietUI.Size.Body, TextAnchor.MiddleCenter);
        rescueStatus.rectTransform.anchorMin = rescueStatus.rectTransform.anchorMax = new Vector2(0.5f, 0f);
        rescueStatus.rectTransform.sizeDelta = new Vector2(900f, 36f);
        rescueStatus.rectTransform.anchoredPosition = new Vector2(0f, 130f);
        rescueStatus.raycastTarget = false;
        SovietUI.Fit(rescueStatus, SovietUI.Size.Small);
        whiteSprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, Texture2D.whiteTexture.width, Texture2D.whiteTexture.height), new Vector2(0.5f, 0.5f));
        for (int i = 0; i < SkillInfo.Count; i++) cells[i] = BuildCell(rt, (SkillType)i);
        root.SetActive(false);
    }

    Cell BuildCell(Transform parent, SkillType type)
    {
        var c = new Cell();
        c.plate = SovietUI.Slab("Skill_" + type, parent);
        c.plate.raycastTarget = false;
        c.root = c.plate.gameObject;
        var rt = c.plate.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
        rt.pivot = new Vector2(0.5f, 0f);
        rt.sizeDelta = new Vector2(CellSize, CellSize);

        c.sweep = new GameObject("Sweep", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        c.sweep.transform.SetParent(rt, false);
        UIFactory.Place(c.sweep.rectTransform, Vector2.zero, Vector2.one, new Vector2(4f, 4f), new Vector2(-4f, -4f));
        c.sweep.sprite = whiteSprite;
        c.sweep.type = Image.Type.Filled;
        c.sweep.fillMethod = Image.FillMethod.Radial360;
        c.sweep.fillOrigin = (int)Image.Origin360.Top;
        c.sweep.fillClockwise = false;
        c.sweep.color = new Color(0f, 0f, 0f, 0.62f);
        c.sweep.raycastTarget = false;

        c.icon = new GameObject("Icon", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        c.icon.transform.SetParent(rt, false);
        UIFactory.Place(c.icon.rectTransform, Vector2.zero, Vector2.one, new Vector2(16f, 20f), new Vector2(-16f, -10f));
        c.icon.sprite = SkillIcons.Get(type);
        c.icon.color = SkillInfo.Color(type);
        c.icon.preserveAspect = true;
        c.icon.raycastTarget = false;
        c.icon.transform.SetSiblingIndex(0);   // under the cooldown sweep

        c.key = SovietUI.Label("Key", rt, 30, TextAnchor.UpperLeft);
        UIFactory.Place(c.key.rectTransform, Vector2.zero, Vector2.one, new Vector2(8f, 4f), new Vector2(-4f, -2f));
        c.key.text = SkillInfo.KeyName(type);
        c.key.color = SkillInfo.Color(type);
        c.key.raycastTarget = false;

        c.name = SovietUI.Label("Name", rt, 16, TextAnchor.LowerCenter, false);
        UIFactory.Place(c.name.rectTransform, Vector2.zero, Vector2.one, new Vector2(2f, 4f), new Vector2(-2f, -2f));
        c.name.text = SkillInfo.Short(type);
        c.name.raycastTarget = false;

        c.seconds = SovietUI.Label("Seconds", rt, 30, TextAnchor.MiddleCenter);
        UIFactory.Stretch(c.seconds.rectTransform);
        c.seconds.raycastTarget = false;
        return c;
    }

    void Update()
    {
        if (game == null) game = GameManager.Instance;
        var truck = game != null ? game.LocalTruck : null;
        var skills = truck != null ? truck.Skills : null;
        bool show = skills != null && game.IsStarted && skills.OwnedCount > 0 && !game.IsTruckDead && !(game.garage != null && game.garage.IsOpen);
        if (root.activeSelf != show) root.SetActive(show);
        if (!show) return;

        var rescue = skills.Rescue;
        rescueStatus.text = rescue != null && rescue.Active ? rescue.Status + (rescue.Remaining > 0f && !rescue.Attached ? $" — {Mathf.CeilToInt(rescue.Remaining)} с" : "") : "";

        // Only bought skills, centred as a row.
        int shown = skills.OwnedCount;
        float x = -(shown * CellSize + (shown - 1) * Gap) * 0.5f + CellSize * 0.5f;
        for (int i = 0; i < SkillInfo.Count; i++)
        {
            var t = (SkillType)i;
            var c = cells[i];
            bool owned = skills.Owns(t);
            if (c.root.activeSelf != owned) c.root.SetActive(owned);
            if (!owned) continue;
            // The procedural glyph texture can be unloaded (scene change / asset cleanup): rebuild it instead of a blank cell.
            // Sprite can be alive with its texture gone, so test the texture too; Get() rebuilds when needed.
            if (c.icon.sprite == null || c.icon.sprite.texture == null) c.icon.sprite = SkillIcons.Get(t);
            c.plate.rectTransform.anchoredPosition = new Vector2(x, 22f);
            x += CellSize + Gap;

            float cd = skills.Cooldown(t), total = Mathf.Max(0.01f, skills.CooldownTotal(t));
            float active = skills.ActiveLeft(t);
            if (active > 0f)
            {
                c.plate.color = Color.Lerp(Color.white, SkillInfo.Color(t), 0.8f);
                c.sweep.fillAmount = 1f - active / Mathf.Max(0.01f, skills.ActiveTotal(t));
                c.sweep.color = new Color(SkillInfo.Color(t).r, SkillInfo.Color(t).g, SkillInfo.Color(t).b, 0.3f);
                c.seconds.text = active.ToString("0.0");
                c.seconds.color = SovietUI.Amber;
            }
            else if (cd > 0f)
            {
                c.plate.color = new Color(0.65f, 0.65f, 0.65f, 1f);
                c.sweep.fillAmount = Mathf.Clamp01(cd / total);
                c.sweep.color = new Color(0f, 0f, 0f, 0.62f);
                c.seconds.text = cd >= 10f ? Mathf.CeilToInt(cd).ToString() : cd.ToString("0.0");
                c.seconds.color = SovietUI.Cream;
            }
            else
            {
                c.plate.color = Color.Lerp(Color.white, SovietUI.Good, 0.45f);
                c.sweep.fillAmount = 0f;
                c.seconds.text = "";
            }
        }
    }
}
