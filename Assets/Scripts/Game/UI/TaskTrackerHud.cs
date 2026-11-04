using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

// HUD tracker of the active tasks (accepted HQ missions and a live survivor signal): title, distance and
// direction, time left. Left side, under the opening quest board (all quests live on the left). A task is hidden from here with its button in
// the journal (L). Built by GameUI; text refreshed at 4 Hz.
public class TaskTrackerHud
{
    readonly GameObject root;
    readonly Text text;
    readonly List<TownSystem.TaskLine> lines = new List<TownSystem.TaskLine>();
    readonly StringBuilder sb = new StringBuilder();
    float timer;

    public TaskTrackerHud(Transform parent)
    {
        root = new GameObject("TaskTracker", typeof(RectTransform));
        root.transform.SetParent(parent, false);
        UIFactory.Place((RectTransform)root.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(38f, -800f), new Vector2(520f, -570f));
        text = SovietUI.Label("Tasks", root.transform, SovietUI.Size.Body, TextAnchor.UpperLeft, false, null, true);
        text.supportRichText = true;
        text.raycastTarget = false;
        UIFactory.Stretch(text.rectTransform);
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
        sb.Clear();
        foreach (var t in lines)
        {
            if (t.hidden) continue;
            string timeTail = t.timeLeft < 0f ? "" : $" · {Mathf.Max(0, Mathf.CeilToInt(t.timeLeft / 60f))} мин";
            sb.Append(SovietUI.Rich.Hi(t.title)).Append('\n')
              .Append(SovietUI.Rich.Mute(SovietUI.Rich.Small(t.detail + timeTail, SovietUI.Size.Small))).Append("\n\n");
        }
        bool any = sb.Length > 0;
        if (any) text.text = sb.ToString().TrimEnd();
        if (root.activeSelf != any) root.SetActive(any);
    }
}
