using UnityEngine;
using UnityEngine.UI;

// Small kill-streak block (own row each: word, counter, XP bonus, timer; bonus never shares a line with the counter) under the cargo bar: rank badge, word, counter, XP bonus and a shrinking timer.
// Built by GameUI, driven by Update(); pop/shake use unscaled time so they play at any game speed.
public class KillStreakHud
{
    static readonly Color[] RankColors =
    {
        SovietUI.Muted, SovietUI.Cream, SovietUI.Cream, SovietUI.Good, SovietUI.Amber,
        new Color(1f, 0.55f, 0.15f), new Color(1f, 0.35f, 0.15f), new Color(1f, 0.2f, 0.1f),
    };

    readonly GameObject root;
    readonly RectTransform badge;
    readonly Text letter, word, count, bonus;
    readonly RectTransform timerFill;
    readonly Image timerImage;
    readonly CanvasGroup group;
    KillStreak streak;
    float rankPop = 1f;     // 0..1 age of the rank-up animation (1 = finished)
    float killPop = 1f;
    float fade;
    bool wasActive;

    public KillStreakHud(Transform parent)
    {
        KillStreak.HudEnabled = GameSettings.KillStreakHud;
        root = new GameObject("KillStreak", typeof(RectTransform), typeof(CanvasGroup));
        root.transform.SetParent(parent, false);
        group = root.GetComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        group.interactable = false;
        var rt = (RectTransform)root.transform;
        UIFactory.Place(rt, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(20f, -334f), new Vector2(440f, -184f));

        var plate = SovietUI.RedPlate("Badge", root.transform);
        plate.raycastTarget = false;
        badge = plate.rectTransform;
        UIFactory.Place(badge, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, -52f), new Vector2(104f, 52f));
        badge.pivot = new Vector2(0.5f, 0.5f);
        letter = SovietUI.Label("Letter", badge, 66, TextAnchor.MiddleCenter);
        UIFactory.Stretch(letter.rectTransform);
        letter.horizontalOverflow = HorizontalWrapMode.Overflow;

        word = SovietUI.Label("Word", root.transform, 30, TextAnchor.MiddleLeft);
        UIFactory.Place(word.rectTransform, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(116f, 29f), new Vector2(0f, 75f));
        word.horizontalOverflow = HorizontalWrapMode.Overflow;

        count = SovietUI.Label("Count", root.transform, 26, TextAnchor.MiddleLeft, false);
        UIFactory.Place(count.rectTransform, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(116f, 0f), new Vector2(0f, 32f));
        count.horizontalOverflow = HorizontalWrapMode.Overflow;

        bonus = SovietUI.Label("Bonus", root.transform, 26, TextAnchor.MiddleLeft, false);
        UIFactory.Place(bonus.rectTransform, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(116f, -32f), new Vector2(0f, 0f));
        bonus.horizontalOverflow = HorizontalWrapMode.Overflow;

        timerFill = SovietUI.Bar("Timer", root.transform, SovietUI.Amber, out var barLabel, out timerImage);
        barLabel.gameObject.SetActive(false);
        UIFactory.Place(timerFill.parent.parent as RectTransform, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(116f, -62f), new Vector2(0f, -40f));
        root.SetActive(false);
    }

    public void Bind(KillStreak s)
    {
        if (streak == s) return;
        if (streak != null) { streak.RankChanged -= OnRank; streak.Killed -= OnKill; }
        streak = s;
        streak.RankChanged += OnRank;
        streak.Killed += OnKill;
    }

    int lastRank;

    void OnRank(int rank)
    {
        bool up = rank > lastRank;
        lastRank = rank;
        if (rank > 0 && up) { rankPop = 0f; Sfx.Play2D(Sfx.Id.LevelUp, 0.5f, 1.25f + 0.05f * rank); }
    }

    void OnKill(int n) => killPop = 0f;

    int shownCount = -1;
    float shownMul = -1f;

    public void Update()
    {
        if (streak == null) return;
        float dt = Time.unscaledDeltaTime;
        bool active = KillStreak.HudEnabled && streak.Count >= 2;
        fade = Mathf.MoveTowards(fade, active ? 1f : 0f, dt * (active ? 8f : 2.5f));
        if (fade <= 0f) { if (root.activeSelf) root.SetActive(false); return; }
        if (!root.activeSelf) root.SetActive(true);
        group.alpha = fade;
        // While fading out after the streak ended, keep the last values readable.
        if (active)
        {
            int r = streak.Rank;
            var c = RankColors[r];
            letter.text = r > 0 ? streak.Letter : "–";
            letter.color = r > 0 ? Color.white : SovietUI.Muted;
            word.text = r > 0 ? streak.Word : "Серия";
            word.color = c;
            if (streak.Count != shownCount || streak.XpMultiplier != shownMul)
            {
                shownCount = streak.Count; shownMul = streak.XpMultiplier;
                count.text = $"Убито подряд: {streak.Count}";
                bonus.text = streak.XpMultiplier > 1f ? $"x{streak.XpMultiplier:0.##} опыта" : "";
            }
            bonus.color = SovietUI.Good;
            timerFill.anchorMax = new Vector2(streak.Fraction, 1f);
            timerImage.color = Color.Lerp(SovietUI.Danger, c, streak.Fraction);
        }

        rankPop = Mathf.Min(1f, rankPop + dt / 0.45f);
        killPop = Mathf.Min(1f, killPop + dt / 0.18f);
        float big = 1f + 0.9f * Mathf.Pow(1f - rankPop, 2f);
        float shake = (1f - rankPop) * 9f;
        badge.localScale = Vector3.one * big;
        badge.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(Time.unscaledTime * 70f) * shake);
        badge.anchoredPosition = new Vector2(52f, 0f) + (shake > 0.01f ? Random.insideUnitCircle * shake * 0.6f : Vector2.zero);
        count.rectTransform.localScale = Vector3.one * (1f + 0.25f * (1f - killPop));
    }
}
