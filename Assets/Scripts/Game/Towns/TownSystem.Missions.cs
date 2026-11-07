using System.Collections.Generic;
using UnityEngine;

// Phase 7: the HQ missions board (base window, tab "Задания"). Up to three contracts at a time, made from what
// the POIs are doing now: clear an infested POI, raze one, recover a rocket cache, hold an outpost, rescue
// survivors. Accept up to two; an accepted contract pays bio + XP when done, wherever the truck is.
public partial class TownSystem
{
    const int MaxOffers = 3;
    const int MaxAccepted = 2;
    const float OfferLife = 2400f;          // two game days
    const float AcceptExtra = 1200f;
    const float MissionsRefresh = 900f;
    const int HoldGoal = 600;               // s an outpost must stand

    readonly List<TownMissionSave> missions = new List<TownMissionSave>();
    float missionsRefreshAt;
    int missionsVersion;

    public IReadOnlyList<TownMissionSave> Missions => missions;
    public int MissionsVersion => missionsVersion;
    public int AcceptedCount { get { int n = 0; foreach (var m in missions) if (m.accepted) n++; return n; } }

    void BeginMissions(TownSave saved)
    {
        missions.Clear();
        if (saved != null && saved.missions != null)
            foreach (var m in saved.missions) if (m != null && m.site >= 0 && m.site < sites.Count) missions.Add(m);
        missionsRefreshAt = saved != null ? saved.missionsRefreshAt : 0f;
        journal.Clear();
        if (saved != null && saved.journal != null)
            foreach (var j in saved.journal) if (j != null) journal.Add(j);
        missionsVersion++;
    }

    void CaptureMissions(TownSave save)
    {
        save.missions = missions.ToArray();
        save.missionsRefreshAt = missionsRefreshAt;
        save.journal = journal.ToArray();
    }

    void TickMissions()
    {
        bool changed = false;
        for (int i = missions.Count - 1; i >= 0; i--)
        {
            var m = missions[i];
            var st = sites[m.site];
            if (m.accepted && !m.done)
            {
                switch ((TownMissionKind)m.kind)
                {
                    case TownMissionKind.Clear: m.done = st.Owner != TownOwner.Infested; break;
                    case TownMissionKind.Raze: m.done = st.Razed; break;
                    case TownMissionKind.Recover: m.done = st.s.cacheTaken; break;
                    case TownMissionKind.Hold:
                        if (st.Owner == TownOwner.Outpost) m.progress++;
                        m.done = m.progress >= HoldGoal;
                        break;
                }
                if (m.done) { Complete(m); missions.RemoveAt(i); changed = true; continue; }
            }
            if (Now > m.expiresAt || (!m.accepted && !StillValid(m)))
            {
                if (m.accepted) { Toast($"Задание провалено: {MissionTitle(m)}"); LogJournal(m, 1); }
                missions.RemoveAt(i);
                changed = true;
            }
        }
        if (Now >= missionsRefreshAt || missions.Count < MaxOffers)
        {
            if (Now >= missionsRefreshAt)
            {
                missionsRefreshAt = Now + MissionsRefresh;
                // stale offers make room for fresh ones
                missions.RemoveAll(m => !m.accepted && Now - (m.expiresAt - OfferLife) > MissionsRefresh);
            }
            changed |= FillOffers();
        }
        if (changed) missionsVersion++;
    }

    bool StillValid(TownMissionSave m)
    {
        var st = sites[m.site];
        switch ((TownMissionKind)m.kind)
        {
            case TownMissionKind.Clear:
            case TownMissionKind.Raze: return st.Owner == TownOwner.Infested;
            case TownMissionKind.Recover: return !st.s.cacheTaken;
            case TownMissionKind.Hold: return st.Owner == TownOwner.Outpost;
            case TownMissionKind.Rescue: return survivorSite == m.site || survivorsAboard > 0;   // stays (not accepted too) while the survivors ride to the base
        }
        return false;
    }

    bool FillOffers()
    {
        int open = 0;
        foreach (var m in missions) if (!m.accepted) open++;
        bool added = false;
        var candidates = new List<TownMissionSave>();
        foreach (var st in sites)
        {
            if (st.poi.kind == PoiKind.Village) continue;
            if (st.Owner == TownOwner.Infested)
            {
                candidates.Add(NewMission(TownMissionKind.Clear, st, 1f));
                if (st.ruinedShare < 0.3f) candidates.Add(NewMission(TownMissionKind.Raze, st, 0.8f));
            }
            if (st.cacheWeapon != null && !st.s.cacheTaken) candidates.Add(NewMission(TownMissionKind.Recover, st, 0.7f));
            // Only for a standing outpost (the player built it first).
            if (st.Owner == TownOwner.Outpost) candidates.Add(NewMission(TownMissionKind.Hold, st, 0.9f));
        }
        while (open < MaxOffers && candidates.Count > 0)
        {
            // Prefer sites near the base: weight 1 / (1 + d/400)^3, so a 700 m site is ~30x likelier than a 3000 m one (far ones still come up now and then).
            float total = 0f;
            var w = new float[candidates.Count];
            for (int k = 0; k < w.Length; k++)
            {
                float d = new Vector2(sites[candidates[k].site].center.x, sites[candidates[k].site].center.z).magnitude;
                float f = 1f + d / 400f;
                total += w[k] = 1f / (f * f * f);
            }
            float roll = Random.value * total;
            int i = 0;
            while (i < w.Length - 1 && (roll -= w[i]) > 0f) i++;
            var c = candidates[i];
            candidates.RemoveAt(i);
            if (missions.Exists(m => m.site == c.site && (m.kind == c.kind || m.kind == (int)TownMissionKind.Clear && c.kind == (int)TownMissionKind.Raze || m.kind == (int)TownMissionKind.Raze && c.kind == (int)TownMissionKind.Clear))) continue;
            missions.Add(c);
            open++;
            added = true;
        }
        return added;
    }

    TownMissionSave NewMission(TownMissionKind kind, Site st, float mul)
    {
        int level = Truck != null && Truck.Experience != null ? Truck.Experience.Level : 1;
        float k = mul * KindReward(st.poi.kind);
        return new TownMissionSave
        {
            kind = (int)kind,
            site = st.index,
            expiresAt = Now + OfferLife,
            rewardBio = Mathf.RoundToInt((120f + 5f * level) * k),
            rewardXp = Mathf.RoundToInt(10f * level * k),
        };
    }

    public bool AcceptMission(int i)
    {
        if (i < 0 || i >= missions.Count || missions[i].accepted || AcceptedCount >= MaxAccepted) return false;
        var m = missions[i];
        m.accepted = true;
        m.expiresAt = Mathf.Max(m.expiresAt, Now + AcceptExtra);
        FogOfWar.RevealDisc(sites[m.site].center, 220f);
        missionsVersion++;
        return true;
    }

    void Complete(TownMissionSave m)
    {
        game.baseController.Storage += m.rewardBio;
        if (Truck != null && Truck.Experience != null) Truck.Experience.Add(m.rewardXp);
        Sfx.Play2D(Sfx.Id.LevelUp, 0.8f);
        Toast($"Задание выполнено: {MissionTitle(m)}. +{m.rewardBio} био, +{m.rewardXp} опыта");
        LogJournal(m, 0);
    }

    public string MissionTitle(TownMissionSave m)
    {
        string name = m.site >= 0 && m.site < sites.Count ? sites[m.site].Name : "?";
        switch ((TownMissionKind)m.kind)
        {
            case TownMissionKind.Clear: return $"Очистить {name}";
            case TownMissionKind.Raze: return $"Сравнять с землёй {name}";
            case TownMissionKind.Recover: return $"Забрать тайник: {name}";
            case TownMissionKind.Hold: return $"Держать заставу: {name}";
            default: return $"Спасти выживших: {name}";
        }
    }

    public string MissionText(TownMissionSave m)
    {
        switch ((TownMissionKind)m.kind)
        {
            case TownMissionKind.Clear: return "Уничтожьте все муравейники в нём";
            case TownMissionKind.Raze: return "Разрушьте большую часть зданий (руины не дают трофеев)";
            case TownMissionKind.Recover: return "Разбейте здание с тайником и заберите ящик (E)";
            case TownMissionKind.Hold: return $"Застава должна простоять {HoldGoal / 60} мин" + (m.accepted ? $" ({m.progress / 60}/{HoldGoal / 60})" : "");
            default: return "Заберите выживших и довезите на базу";
        }
    }

    public float MissionTimeLeft(TownMissionSave m) => m.expiresAt - Now;

    void AddMissionMarks(List<Mark> list, float pulse)
    {
        foreach (var m in missions)
            if (m.accepted)
                list.Add(new Mark { pos = sites[m.site].center, px = 40f, color = new Color(1f, 0.8f, 0.2f, 0.35f + 0.5f * pulse), icon = MapIcon.Ring, always = true });
    }

    // ---- hooks from the other phases ----
    void OnSiteCleared(Site st) { }
    void OnCacheTaken(Site st) { }
    void OnOutpostBuilt(Site st) { }
    void OnOutpostLost(Site st)
    {
        foreach (var m in missions) if (m.site == st.index && m.kind == (int)TownMissionKind.Hold) m.progress = 0;
    }

    void OnSignalStarted(Site st)
    {
        if (missions.Exists(m => m.kind == (int)TownMissionKind.Rescue)) return;
        var m = NewMission(TownMissionKind.Rescue, st, 1.2f);
        m.expiresAt = survivorEndsAt + 900f;
        missions.Add(m);
        missionsVersion++;
    }

    void OnSurvivorsDelivered()
    {
        for (int i = missions.Count - 1; i >= 0; i--)
        {
            var m = missions[i];
            if (m.kind != (int)TownMissionKind.Rescue) continue;
            if (m.accepted) Complete(m);
            missions.RemoveAt(i);
        }
        missionsVersion++;
    }
}
