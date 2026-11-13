using System.Collections.Generic;
using UnityEngine;

// Journal and HUD tracker data (the tracker is TaskTrackerHud, the journal screen JournalPanel, key L):
// accepted missions plus a live survivor signal are the active tasks; finished and failed accepted missions
// are kept as journal entries (saved with the towns).
public partial class TownSystem
{
    const int JournalMax = 40;
    readonly List<TownJournalSave> journal = new List<TownJournalSave>();

    public IReadOnlyList<TownJournalSave> Journal => journal;

    public struct TaskLine
    {
        public int mission;       // index in Missions
        public string title, detail;
        public bool hidden;       // not on the HUD
        public float timeLeft;    // s
    }

    void LogJournal(TownMissionSave m, int result)
    {
        journal.Add(new TownJournalSave { title = MissionTitle(m), result = result, rewardBio = m.rewardBio, rewardXp = m.rewardXp, at = Now });
        if (journal.Count > JournalMax) journal.RemoveAt(0);
    }

    static readonly string[] Compass = { "С", "СВ", "В", "ЮВ", "Ю", "ЮЗ", "З", "СЗ" };

    // Active tasks: accepted missions, and the survivor signal while it burns (even when not accepted).
    public void ActiveTasks(List<TaskLine> list, Vector3 from)
    {
        list.Clear();
        if (!begun) return;
        for (int i = 0; i < missions.Count; i++)
        {
            var m = missions[i];
            bool rescueLive = m.kind == (int)TownMissionKind.Rescue && (survivorSite == m.site || survivorsAboard > 0);
            if (!m.accepted && !rescueLive) continue;
            Vector3 to = sites[m.site].center;
            string where = survivorsAboard > 0 && m.kind == (int)TownMissionKind.Rescue
                ? $"НА БОРТУ ВЫЖИВШИХ: {survivorsAboard} · довезите на базу"
                : $"{Mathf.RoundToInt(Flat(to - from) / 10f) * 10} м {Compass[Mathf.RoundToInt((Mathf.Atan2(to.x - from.x, to.z - from.z) * Mathf.Rad2Deg + 360f) % 360f / 45f) % 8]}";
            string detail = where + (m.kind == (int)TownMissionKind.Hold && m.accepted ? $" · {m.progress / 60}/{HoldGoal / 60} мин" : "")
                + (m.accepted ? "" : " · не принято");
            list.Add(new TaskLine { mission = i, title = MissionTitle(m), detail = detail, hidden = m.hidden && !(survivorsAboard > 0 && m.kind == (int)TownMissionKind.Rescue), timeLeft = MissionTimeLeft(m) });
        }
    }

    // World point of a mission's site (for "show on map").
    public bool MissionPoint(int mission, out Vector3 point)
    {
        point = Vector3.zero;
        if (mission < 0 || mission >= missions.Count || missions[mission].site < 0 || missions[mission].site >= sites.Count) return false;
        point = sites[missions[mission].site].center;
        return true;
    }

    public void ToggleTaskHidden(int mission)
    {
        if (mission < 0 || mission >= missions.Count) return;
        missions[mission].hidden = !missions[mission].hidden;
        missionsVersion++;
    }
}
