using System.Collections.Generic;
using UnityEngine;

// Journal and HUD tracker data (the tracker is TaskTrackerHud, the journal screen JournalPanel, key L):
// accepted missions (including automatic rescue tasks) are active; finished and failed accepted missions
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

    // Active tasks: accepted HQ contracts and automatically accepted survivor signals.
    public void ActiveTasks(List<TaskLine> list, Vector3 from)
    {
        list.Clear();
        if (!begun) return;
        for (int i = 0; i < missions.Count; i++)
        {
            var m = missions[i];
            if (!m.accepted) continue;
            MissionPoint(i, out Vector3 to);
            string where = survivorsAboard > 0 && m.kind == (int)TownMissionKind.Rescue
                ? $"НА БОРТУ ВЫЖИВШИХ: {survivorsAboard} · довезите на базу"
                : LocationText(from, to);
            if (m.kind == (int)TownMissionKind.Rescue && survivorsAboard == 0)
                where += roadsideRescue ? " · к красному сигналу на обочине, остановитесь на 25 с" : " · к красному маяку у здания, остановитесь на 25 с";
            string detail = m.kind == (int)TownMissionKind.Rescue ? where : where + " · " + MissionText(m);
            list.Add(new TaskLine { mission = i, title = MissionTitle(m), detail = detail, hidden = m.hidden && !(survivorsAboard > 0 && m.kind == (int)TownMissionKind.Rescue), timeLeft = MissionTimeLeft(m) });
        }
    }

    // World point of a mission's site (for "show on map").
    public bool MissionPoint(int mission, out Vector3 point)
    {
        point = Vector3.zero;
        if (mission < 0 || mission >= missions.Count || missions[mission].site < 0 || missions[mission].site >= sites.Count) return false;
        var m = missions[mission];
        point = m.kind == (int)TownMissionKind.Rescue
            ? survivorsAboard > 0 ? (game.anthills != null ? game.anthills.BaseCenter : Vector3.zero)
                : survivorSite == m.site ? flarePos : sites[m.site].center
             : ObjectivePoint(m);
        return true;
    }

    public static string LocationText(Vector3 from, Vector3 to)
    {
        Vector3 delta = to - from;
        return $"{Mathf.RoundToInt(Flat(delta))} м {Compass[Mathf.RoundToInt((Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg + 360f) % 360f / 45f) % 8]}";
    }

    public void ToggleTaskHidden(int mission)
    {
        if (mission < 0 || mission >= missions.Count) return;
        missions[mission].hidden = !missions[mission].hidden;
        missionsVersion++;
    }
}
