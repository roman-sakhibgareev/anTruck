using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// HUD tracker of the active tasks (accepted HQ missions, a live survivor signal, the find-the-truck quest). Styled like
// the opening quest board (StartQuestHud): amber heading font title, muted body-font detail line. Left side, under that
// board (all quests live on the left). A task is hidden from here with its button in the journal (L). Built by GameUI;
// text refreshed at 4 Hz.
public class TaskTrackerHud
{
    const int Slots = 4;
    const float SlotHeight = 80f;

    readonly GameObject root;
    readonly Text[] titles = new Text[Slots], details = new Text[Slots];
    readonly List<TownSystem.TaskLine> lines = new List<TownSystem.TaskLine>();
    float timer;

    public TaskTrackerHud(Transform parent)
    {
        root = new GameObject("TaskTracker", typeof(RectTransform));
        root.transform.SetParent(parent, false);
        UIFactory.Place((RectTransform)root.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(20f, -570f - Slots * SlotHeight), new Vector2(540f, -570f));
        for (int i = 0; i < Slots; i++)
        {
            float top = -i * SlotHeight;
            var title = SovietUI.Label("Title" + i, root.transform, 28, TextAnchor.MiddleLeft, true, SovietUI.Amber);
            UIFactory.Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(18f, top - 42f), new Vector2(-10f, top - 8f));
            title.horizontalOverflow = HorizontalWrapMode.Overflow;
            title.raycastTarget = false;
            var detail = SovietUI.Label("Detail" + i, root.transform, 18, TextAnchor.UpperLeft, false, SovietUI.Muted, false);
            UIFactory.Place(detail.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(18f, top - 76f), new Vector2(-12f, top - 42f));
            detail.raycastTarget = false;
            titles[i] = title; details[i] = detail;
        }
        root.SetActive(false);
    }

    public void Update(Vector3 truckPos)
    {
        timer -= Time.unscaledDeltaTime;
        if (timer > 0f) return;
        timer = 0.25f;
        var towns = TownSystem.Instance;
        if (towns == null) { root.SetActive(false); return; }
        towns.ActiveTasks(lines, truckPos);
        int n = 0;
        foreach (var t in lines)
        {
            if (t.hidden || n >= Slots) continue;
            string timeTail = t.timeLeft < 0f ? "" : $" · {Mathf.Max(0, Mathf.CeilToInt(t.timeLeft / 60f))} мин";
            titles[n].text = "ЗАДАНИЕ: " + t.title.ToUpperInvariant();
            details[n].text = t.detail + timeTail;
            n++;
        }
        for (int i = 0; i < Slots; i++)
        {
            titles[i].gameObject.SetActive(i < n);
            details[i].gameObject.SetActive(i < n);
        }
        if (root.activeSelf != (n > 0)) root.SetActive(n > 0);
    }
}
