using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Boss bar (name, core HP with phase info, module chips, warning line) and the reward picker. Built in code on its own canvas.
public class BossHud : MonoBehaviour
{
    public static BossHud Instance { get; private set; }

    BossActor boss;
    Transform canvas;
    GameObject root, rewardRoot;
    Text nameLabel, warnLabel, phaseLabel, hpLabel;
    Image coreFill, coreGhost;
    readonly List<Image> chips = new List<Image>();
    readonly List<Text> chipLabels = new List<Text>();
    float ghost = 1f;
    BossDef rewardDef;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (Instance != null) return;
        var go = new GameObject("BossHud");
        go.AddComponent<BossHud>();
        DontDestroyOnLoad(go);   // GameManager reloads the scene on load/new game; this bootstrap runs only once per launch
    }

    void Awake()
    {
        Instance = this;
        Build();
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    // Load / new game reloads the scene: the old boss is gone, so drop the bar, the warning and any open reward picker.
    void OnSceneLoaded(UnityEngine.SceneManagement.Scene s, UnityEngine.SceneManagement.LoadSceneMode mode) => Clear();

    void Clear()
    {
        boss = null;
        if (root != null) root.SetActive(false);
        if (warnLabel != null) warnLabel.gameObject.SetActive(false);
        if (rewardRoot != null) Destroy(rewardRoot);
        rewardRoot = null;
    }

    void Build()
    {
        canvas = UIFactory.Canvas("BossHudCanvas", transform, 35);
        root = new GameObject("Bar", typeof(RectTransform));
        root.transform.SetParent(canvas, false);
        UIFactory.PlaceCentered((RectTransform)root.transform, new Vector2(0.5f, 1f), new Vector2(0f, -90f), new Vector2(900f, 130f));
        var panel = SovietUI.Panel("Panel", root.transform);
        UIFactory.Stretch(panel.rectTransform);
        nameLabel = SovietUI.Label("Name", root.transform, SovietUI.Size.Sub, TextAnchor.MiddleCenter);
        UIFactory.Place(nameLabel.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(20f, -42f), new Vector2(-20f, -6f));
        var back = UIFactory.Image("HpBack", root.transform, new Color(0f, 0f, 0f, 0.7f));
        UIFactory.Place(back.rectTransform, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(24f, -12f), new Vector2(-24f, 14f));
        coreGhost = UIFactory.Image("Ghost", back.transform, new Color(1f, 0.85f, 0.4f, 0.8f));
        coreFill = UIFactory.Image("Fill", back.transform, new Color(0.8f, 0.15f, 0.1f));
        foreach (var im in new[] { coreGhost, coreFill })
        {
            im.rectTransform.anchorMin = Vector2.zero; im.rectTransform.anchorMax = Vector2.one;
            im.rectTransform.offsetMin = im.rectTransform.offsetMax = Vector2.zero;
        }
        hpLabel = SovietUI.Body("Hp", back.transform, SovietUI.Size.Small, TextAnchor.MiddleCenter);
        UIFactory.Stretch(hpLabel.rectTransform);
        phaseLabel = SovietUI.Body("Phase", root.transform, SovietUI.Size.Body, TextAnchor.MiddleRight, SovietUI.Muted);
        UIFactory.Place(phaseLabel.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(20f, 4f), new Vector2(-24f, 28f));
        warnLabel = SovietUI.Label("Warn", canvas, SovietUI.Size.Title, TextAnchor.MiddleCenter, true, SovietUI.Amber);
        UIFactory.PlaceCentered(warnLabel.rectTransform, new Vector2(0.5f, 0.75f), Vector2.zero, new Vector2(1400f, 80f));
        root.SetActive(false);
        warnLabel.gameObject.SetActive(false);
    }

    const bool ShowPartChips = false;   // part HP chips hidden (parts still break in the world)

    void BuildChips()
    {
        foreach (var c in chips) if (c != null) Destroy(c.gameObject);
        chips.Clear(); chipLabels.Clear();
        if (boss == null || !ShowPartChips) return;
        int n = boss.modules.Count;
        for (int i = 0; i < n; i++)
        {
            var chip = UIFactory.Image("Chip" + i, root.transform, new Color(0.2f, 0.55f, 0.25f, 0.9f));
            float w = 840f / n;
            chip.rectTransform.anchorMin = chip.rectTransform.anchorMax = Vector2.zero;
            chip.rectTransform.pivot = Vector2.zero;
            chip.rectTransform.anchoredPosition = new Vector2(30f + i * w, 32f);
            chip.rectTransform.sizeDelta = new Vector2(w - 8f, 22f);
            var l = SovietUI.Body("L", chip.transform, SovietUI.Size.Hint, TextAnchor.MiddleCenter, Color.white);
            UIFactory.Stretch(l.rectTransform);
            l.supportRichText = true;   // broken parts are struck through with <s>
            chips.Add(chip); chipLabels.Add(l);
        }
    }

    public void Bind(BossActor b)
    {
        if (boss == b) return;
        boss = b;
        ghost = 1f;
        BuildChips();
    }

    void Update()
    {
        if (boss == null)
        {
            // The boss object was destroyed (despawn, load): never leave its bar on screen.
            if (root.activeSelf) root.SetActive(false);
            if (warnLabel.gameObject.activeSelf) warnLabel.gameObject.SetActive(false);
            return;
        }
        bool warn = Time.time < boss.WarningUntil && !string.IsNullOrEmpty(boss.CurrentWarning);
        if (warnLabel.gameObject.activeSelf != warn) warnLabel.gameObject.SetActive(warn);
        if (warn) warnLabel.text = boss.CurrentWarning;
        bool show = !boss.Dead && boss.puppet != null && boss.ShowHealthBar;
        if (root.activeSelf != show) root.SetActive(show);
        if (!show) return;
        float f = Mathf.Clamp01(boss.CoreHp / boss.CoreMax);
        coreFill.rectTransform.anchorMax = new Vector2(f, 1f);
        ghost = Mathf.MoveTowards(ghost, f, 0.12f * Time.deltaTime);
        coreGhost.rectTransform.anchorMax = new Vector2(Mathf.Max(ghost, f), 1f);
        coreFill.color = boss.Transitioning ? new Color(0.9f, 0.9f, 0.9f) : new Color(0.8f, 0.15f, 0.1f);
        nameLabel.text = boss.def.nameRu.ToUpper() + "  <size=18>" + boss.def.title + "</size>";
        hpLabel.text = Mathf.CeilToInt(boss.CoreHp) + " / " + Mathf.CeilToInt(boss.CoreMax);
        phaseLabel.text = "ФАЗА " + (boss.Phase + 1) + " / " + (boss.def.phaseAt.Length + 1) + (boss.Transitioning && !boss.WorldCreature ? "  НЕУЯЗВИМ" : "");
        for (int i = 0; i < chips.Count && i < boss.modules.Count; i++)
        {
            var m = boss.modules[i];
            float k = m.max > 0f ? m.hp / m.max : 0f;
            chips[i].color = m.broken ? new Color(0.3f, 0.12f, 0.1f, 0.8f) : Color.Lerp(new Color(0.7f, 0.5f, 0.1f), new Color(0.2f, 0.6f, 0.25f), k);
            chipLabels[i].text = m.broken ? "<s>" + m.def.label + "</s>" : m.def.label;
        }
    }

    // ---------- rewards ----------

    public void ShowRewards(BossDef def, List<BossOffer> offers)
    {
        rewardDef = def;
        if (rewardRoot != null) Destroy(rewardRoot);
        rewardRoot = UIFactory.Image("Rewards", canvas, SovietUI.Dim).gameObject;
        UIFactory.Stretch((RectTransform)rewardRoot.transform);
        var title = SovietUI.Label("Title", rewardRoot.transform, SovietUI.Size.Title, TextAnchor.MiddleCenter, true, SovietUI.Amber);
        title.text = def.nameRu.ToUpper() + " ПОВЕРЖЕН: ВЫБЕРИТЕ НАГРАДУ";
        UIFactory.PlaceCentered(title.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 250f), new Vector2(1500f, 70f));
        for (int i = 0; i < offers.Count; i++)
        {
            var offer = offers[i];
            var card = SovietUI.Panel("Card" + i, rewardRoot.transform);
            UIFactory.PlaceCentered(card.rectTransform, new Vector2(0.5f, 0.5f), new Vector2((i - (offers.Count - 1) * 0.5f) * 420f, 0f), new Vector2(380f, 380f));
            var head = SovietUI.Label("Head", card.transform, SovietUI.Size.Sub, TextAnchor.MiddleCenter, true, SovietUI.Amber);
            head.text = offer.title;
            UIFactory.Place(head.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(16f, -90f), new Vector2(-16f, -20f));
            var body = SovietUI.Body("Body", card.transform, SovietUI.Size.Body, TextAnchor.MiddleCenter);
            body.text = offer.desc;
            UIFactory.Place(body.rectTransform, Vector2.zero, Vector2.one, new Vector2(16f, 100f), new Vector2(-16f, -110f));
            var o = offer;
            var btn = SovietUI.FlatButton("Take", card.transform, () => Choose(o), out var lab, SovietUI.Size.Row);
            lab.text = "ВЗЯТЬ";
            UIFactory.Place((RectTransform)btn.transform, new Vector2(0.1f, 0f), new Vector2(0.9f, 0f), new Vector2(0f, 24f), new Vector2(0f, 84f));
        }
        UIFactory.EnsureEventSystem();
        GameManager.Instance.SetPause(PauseReason.LevelUp, true);
    }

    void Choose(BossOffer offer)
    {
        GameManager.Instance.SetPause(PauseReason.LevelUp, false);
        if (rewardRoot != null) Destroy(rewardRoot);
        rewardRoot = null;
        BossRewards.Apply(offer, rewardDef);
    }
}
