using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// HUD panel of the opening quest (StartQuest): title, one line telling where the hill is, a checklist with
// counts, the reward. Under the kill-streak block at the top left; after completion it stays 8 s, then fades.
// Built by GameUI, driven by Update(); unscaled time so it behaves at any game speed.
public class StartQuestHud
{
    const float HoldAfterDone = 8f, FadeTime = 2f;

    // J shows / hides the panel; the choice lasts for the session (static, survives a new game).
    public static bool Visible = true;

    readonly GameObject root;
    readonly CanvasGroup group;
    readonly Text title, where, lines, reward;

    public StartQuestHud(Transform parent)
    {
        root = new GameObject("StartQuest", typeof(RectTransform), typeof(CanvasGroup));
        root.transform.SetParent(parent, false);
        group = root.GetComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        group.interactable = false;
        UIFactory.Place((RectTransform)root.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(20f, -556f), new Vector2(540f, -350f));

        var plate = SovietUI.Panel("Plate", root.transform);
        plate.raycastTarget = false;
        plate.color = new Color(1f, 1f, 1f, 0f);   // transparent board: only the text shows
        UIFactory.Stretch(plate.rectTransform);

        title = SovietUI.Label("Title", root.transform, 28, TextAnchor.MiddleLeft, true, SovietUI.Amber);
        UIFactory.Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(18f, -42f), new Vector2(-10f, -8f));
        title.horizontalOverflow = HorizontalWrapMode.Overflow;

        where = SovietUI.Label("Where", root.transform, 18, TextAnchor.UpperLeft, false, SovietUI.Muted, false);
        UIFactory.Place(where.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(18f, -92f), new Vector2(-12f, -44f));

        lines = SovietUI.Label("Lines", root.transform, 20, TextAnchor.UpperLeft, false, null, false);
        UIFactory.Place(lines.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(18f, 32f), new Vector2(-12f, -96f));
        lines.lineSpacing = 1.1f;

        reward = SovietUI.Label("Reward", root.transform, 17, TextAnchor.LowerLeft, false, SovietUI.Muted, false);
        UIFactory.Place(reward.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(18f, 8f), new Vector2(-12f, 34f));
        root.SetActive(false);
    }

    static string Line(int stage, bool done, string text)
    {
        string pay = $" +{StartQuest.StageXp} оп +{StartQuest.StageBio} био";
        return done ? SovietUI.Rich.Ok("[x] " + text) : "[ ] " + text + SovietUI.Rich.Mute(SovietUI.Rich.Small(pay, 15));
    }

    float textTimer;

    public void Update(AnthillSystem hills, Vector3 truckPos)
    {
        var kb = Keyboard.current;
        var gm = GameManager.Instance;
        if (kb != null && kb.jKey.wasPressedThisFrame && (gm == null || !gm.IsPaused)) Visible = !Visible;
        float alpha = 1f;
        bool show = StartQuest.Active && Visible;
        if (show && StartQuest.Completed)
        {
            // A quest finished in an earlier session (loaded save) has no completion time: hidden.
            float since = StartQuest.CompletedAt < 0f ? 1e9f : Time.unscaledTime - StartQuest.CompletedAt;
            alpha = Mathf.Clamp01(1f - (since - HoldAfterDone) / FadeTime);
            show = alpha > 0f;
        }
        if (!show) { if (root.activeSelf) root.SetActive(false); return; }
        if (!root.activeSelf) root.SetActive(true);
        group.alpha = alpha;

        // Texts at 4 Hz: the distance changes every frame and each rebuild allocates several strings.
        textTimer -= Time.unscaledDeltaTime;
        if (textTimer > 0f) return;
        textTimer = 0.25f;
        bool done = StartQuest.Completed;
        title.text = done ? "ЗАДАНИЕ ВЫПОЛНЕНО" : "ЗАДАНИЕ: РАСЧИСТИТЬ ПОДСТУПЫ";
        title.color = done ? SovietUI.Good : SovietUI.Amber;
        if (StartQuest.HillDone)
            where.text = "Гнездо уничтожено.";
        else
        {
            Vector3 target = StartQuest.TargetPosition;
            Vector3 basePos = hills != null ? hills.BaseCenter : Vector3.zero;
            float dx = target.x - truckPos.x, dz = target.z - truckPos.z;
            where.text = $"Разведка нашла гнездо к {StartQuest.DirectionFromBase(basePos, target)} от базы (отмечено на карте). До цели {Mathf.RoundToInt(Mathf.Sqrt(dx * dx + dz * dz))} м.";
        }
        lines.text =
            Line(0, StartQuest.HillDone, "Разрушить гнездо") + "\n" +
            Line(1, StartQuest.CaptureCount >= StartQuest.CaptureGoal, $"Отряды захвата {StartQuest.CaptureCount}/{StartQuest.CaptureGoal}") + "\n" +
            Line(2, StartQuest.GatherCount >= StartQuest.GatherGoal, $"Отряды сборщиков {StartQuest.GatherCount}/{StartQuest.GatherGoal}");
        reward.text = done ? "Все награды получены" : $"За три этапа: {StartQuest.FullXp} опыта, {StartQuest.FullBio} био";
    }
}
