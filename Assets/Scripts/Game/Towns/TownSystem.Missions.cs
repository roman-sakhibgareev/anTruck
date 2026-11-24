using System.Collections.Generic;
using UnityEngine;

// Phase 7: the HQ missions board (base window, tab "Задания"). Up to three contracts at a time, made from what
// the POIs are doing now: clear an infested POI, recover a rocket cache, hold an outpost, rescue
// survivors. Accept up to two HQ contracts; automatic rescues do not consume those slots.
// An accepted contract pays bio + XP when done, wherever the truck is.
public partial class TownSystem
{
    const int MaxOffers = 3;
    const int MaxAccepted = 2;
    const float OfferLife = 2400f;          // two game days
    const float AcceptExtra = 1200f;
    const float MissionsRefresh = 900f;
    readonly Dictionary<int, Raid> defenseWaves = new Dictionary<int, Raid>();
    readonly Dictionary<int, float> defenseRetryAt = new Dictionary<int, float>();


    readonly List<TownMissionSave> missions = new List<TownMissionSave>();
    float missionsRefreshAt;
    int missionsVersion;

    public IReadOnlyList<TownMissionSave> Missions => missions;
    public int MissionsVersion => missionsVersion;
    public int AcceptedCount { get { int n = 0; foreach (var m in missions) if (m.accepted && m.kind != (int)TownMissionKind.Rescue) n++; return n; } }

    void BeginMissions(TownSave saved)
    {
        missions.Clear();
        defenseWaves.Clear();
        defenseRetryAt.Clear();

        if (saved != null && saved.missions != null)
            foreach (var m in saved.missions) if (m != null && m.site >= 0 && m.site < sites.Count) missions.Add(m);
        missionsRefreshAt = saved != null ? saved.missionsRefreshAt : 0f;
        journal.Clear();
        if (saved != null && saved.journal != null)
            foreach (var j in saved.journal) if (j != null) journal.Add(j);
        foreach (var m in missions)
            if (m.kind == (int)TownMissionKind.Raze && m.accepted) LogJournal(m, 1);
        missions.RemoveAll(m => m.kind == (int)TownMissionKind.Raze);
        foreach (var m in missions)
            if (m.kind == (int)TownMissionKind.Recover)
            {
                if (string.IsNullOrEmpty(m.blueprintId))
                    m.blueprintId = FirstBlueprint(sites[m.site]);
                if (m.blueprintId != null && blueprintSites.TryGetValue(m.blueprintId, out var target))
                    m.site = target.index;
            }
        // Drop orphaned rescue tasks before reconstructing the task for the live signal.
        missions.RemoveAll(m => m.kind == (int)TownMissionKind.Rescue && !StillValid(m));
        // Older saves may have lost the offer to the generic stale-offer refresh.
        if (survivorSite >= 0) OnSignalStarted(sites[survivorSite]);
        // Signals are automatic rescue tasks, including offers restored from older saves.
        foreach (var m in missions)
            if (m.kind == (int)TownMissionKind.Rescue && (survivorSite == m.site || survivorsAboard > 0)) m.accepted = true;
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
        foreach (var st in sites) if (st.poi.kind != PoiKind.Village) SyncRecorderWreck(st);
        for (int i = missions.Count - 1; i >= 0; i--)
        {
            var m = missions[i];
            var st = sites[m.site];
            if (m.accepted && Now <= m.expiresAt && !(m.kind == (int)TownMissionKind.Clear && st.Razed))
            {
                switch ((TownMissionKind)m.kind)
                {
                    case TownMissionKind.Clear: m.done = st.hills == 0 && st.Owner == TownOwner.Cleared; break;
                    case TownMissionKind.Recover: m.done = m.blueprintId != null && unlockedWeapons.Contains(m.blueprintId); break;
                    case TownMissionKind.Hold: m.done = TickDefense(st); break;
                    case TownMissionKind.Recorder:
                        m.done = m.progress == 1 && AtMissionBase();
                        if (m.done) st.s.recorderDelivered = true;
                        break;
                    case TownMissionKind.Survey:
                        TickSurvey(m, st);
                        m.done = m.progress == 2 && AtMissionBase();
                        if (m.done) st.s.surveyDelivered = true;
                        break;
                }
                if (m.done) { Complete(m); missions.RemoveAt(i); changed = true; continue; }
            }
            if (Now > m.expiresAt || MissionObjectiveLost(m, st) || (m.kind == (int)TownMissionKind.Clear && st.Razed) || ((!m.accepted || m.kind == (int)TownMissionKind.Rescue) && !StillValid(m)))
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
                changed |= missions.RemoveAll(m => !m.accepted && m.kind != (int)TownMissionKind.Rescue
                    && Now - (m.expiresAt - OfferLife) > MissionsRefresh) > 0;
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
            case TownMissionKind.Clear: return st.Owner == TownOwner.Infested && !st.Razed;
            case TownMissionKind.Recover: return st.caches.Exists(cache => cache.id == m.blueprintId);
            case TownMissionKind.Hold: return st.Owner == TownOwner.Outpost && !st.Razed;
            case TownMissionKind.Recorder: return st.Razed && !st.s.recorderDelivered && HasRuinStops(st, 1);
            case TownMissionKind.Survey: return st.Razed && !st.s.surveyDelivered && HasRuinStops(st, 2);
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
            if (st.caches.Count > 0) candidates.Add(NewMission(TownMissionKind.Recover, st, 0.7f));
            if (st.poi.kind == PoiKind.Village) continue;
            if (st.Owner == TownOwner.Infested && !st.Razed)
                candidates.Add(NewMission(TownMissionKind.Clear, st, 1f));
            if (st.Razed && !st.s.recorderDelivered && HasRuinStops(st, 1)) candidates.Add(NewMission(TownMissionKind.Recorder, st, 0.7f));
            if (st.Razed && !st.s.surveyDelivered && HasRuinStops(st, 2)) candidates.Add(NewMission(TownMissionKind.Survey, st, 0.7f));
            // Only for a standing outpost (the player built it first).
            if (st.Owner == TownOwner.Outpost && !st.Razed) candidates.Add(NewMission(TownMissionKind.Hold, st, 0.9f));
        }
        while (open < MaxOffers && candidates.Count > 0)
        {
            candidates.RemoveAll(c => missions.Exists(m => m.site == c.site && m.kind != (int)TownMissionKind.Rescue));
            if (candidates.Count == 0) break;
            bool newKind = candidates.Exists(c => !missions.Exists(m => !m.accepted && m.kind == c.kind));
            // Prefer sites near the base: weight 1 / (1 + d/400)^3, so a 700 m site is ~30x likelier than a 3000 m one (far ones still come up now and then).
            float total = 0f;
            var w = new float[candidates.Count];
            for (int k = 0; k < w.Length; k++)
            {
                if (newKind && missions.Exists(m => !m.accepted && m.kind == candidates[k].kind)) continue;
                Vector3 baseCenter = game.anthills != null ? game.anthills.BaseCenter : Vector3.zero;
                float d = Flat(sites[candidates[k].site].center - baseCenter);
                float f = 1f + d / 400f;
                total += w[k] = 1f / (f * f * f);
            }
            float roll = Random.value * total;
            int i = 0;
            while (i < w.Length - 1 && (w[i] == 0f || (roll -= w[i]) > 0f)) i++;
            var c = candidates[i];
            candidates.RemoveAt(i);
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
            blueprintId = kind == TownMissionKind.Recover ? FirstBlueprint(st) : null,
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
        if (Now > m.expiresAt || !StillValid(m)) return false;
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
            case TownMissionKind.Clear: return $"Отбить поселение: {name}";
            case TownMissionKind.Raze: return $"Договор на снос отозван: {name}";
            case TownMissionKind.Recover: return $"Забрать тайник: {name}";
            case TownMissionKind.Hold: return $"Отбить налёт: {name}";
            case TownMissionKind.Recorder: return $"Чёрный ящик: {name}";
            case TownMissionKind.Survey: return $"Разведка руин: {name}";
            default: return $"Спасти выживших: {name}";
        }
    }

    public string MissionText(TownMissionSave m)
    {
        switch ((TownMissionKind)m.kind)
        {
            case TownMissionKind.Clear: return "Уничтожьте все муравейники, пока поселение не превратилось в руины";
            case TownMissionKind.Raze: return "Разрушьте большую часть зданий (руины не дают трофеев)";
            case TownMissionKind.Recover:
                return m.blueprintId != null && blueprintCaches.TryGetValue(m.blueprintId, out var cache)
                    ? $"Разбейте ящик {cache.clue}. Заберите чертежи (E)"
                    : "Разбейте деревянный ящик и заберите содержимое (E)";
            case TownMissionKind.Hold: return defenseWaves.ContainsKey(m.site) ? "Отбейте налёт в радиусе 100 м от заставы" : "Подъедьте к заставе (100 м) и дождитесь налёта";
            case TownMissionKind.Recorder: return m.progress == 0 ? "Подберите самописец (E)" : "Доставьте самописец в штаб";
            case TownMissionKind.Survey: return m.progress < 2 ? $"Остановитесь на 5 с у точки {m.progress + 1}/2" : "Доставьте отчёт в штаб";
            default: return roadsideRescue ? "Остановитесь у красного сигнала на обочине на 25 с, затем отвезите путников на базу" : "Остановитесь у здания с красным маяком на 25 с, затем довезите выживших на базу";
        }
    }

    public float MissionTimeLeft(TownMissionSave m) => m.expiresAt - Now;

    void AddMissionMarks(List<Mark> list, float pulse)
    {
        foreach (var m in missions)
            if (m.accepted)
                list.Add(new Mark { pos = m.kind == (int)TownMissionKind.Rescue ? (survivorsAboard > 0 ? (game.anthills != null ? game.anthills.BaseCenter : Vector3.zero) : flarePos) : ObjectivePoint(m), px = 40f, color = new Color(1f, 0.8f, 0.2f, 0.35f + 0.5f * pulse), icon = MapIcon.Ring, always = true });
    }

    // ---- hooks from the other phases ----
    void OnSiteCleared(Site st) { }
    void OnCacheTaken(string blueprintId)
    {
        int index = missions.FindIndex(m => m.kind == (int)TownMissionKind.Recover && m.blueprintId == blueprintId);
        if (index < 0) return;
        var mission = missions[index];
        if (mission.accepted && Now <= mission.expiresAt) Complete(mission);
        else if (mission.accepted) LogJournal(mission, 1);
        missions.RemoveAt(index);
        missionsVersion++;
    }
    void OnOutpostBuilt(Site st) { }
    void OnOutpostLost(Site st)
    {
        defenseWaves.Remove(st.index);
    }

    bool AtMissionBase() => Truck != null && Truck.IsAlive && game.baseController.IsInside(Truck.transform.position);

    bool MissionObjectiveLost(TownMissionSave m, Site st) =>
        m.accepted && (((m.kind == (int)TownMissionKind.Recorder || m.kind == (int)TownMissionKind.Survey) && !StillValid(m)) || (m.kind == (int)TownMissionKind.Recover && !StillValid(m)) || (m.kind == (int)TownMissionKind.Hold && (st.Razed || st.Owner != TownOwner.Outpost))
            || (m.kind == (int)TownMissionKind.Recorder && m.progress > 0 && (Truck == null || !Truck.IsAlive)));

    bool TickDefense(Site st)
    {
        if (st.Owner != TownOwner.Outpost || st.Razed) return false;
        bool near = Truck != null && Truck.IsAlive && Flat(Truck.transform.position - st.outpostSpot) <= 100f;
        if (defenseWaves.TryGetValue(st.index, out var raid))
        {
            if (!raid.removed && raid.Population > 0) return false;
            defenseWaves.Remove(st.index);
            missionsVersion++;
            return near && raid.Population <= 0;
        }
        if (!near || game.anthills == null || (defenseRetryAt.TryGetValue(st.index, out float at) && Now < at)) return false;
        defenseRetryAt[st.index] = Now + 15f;
        raid = game.anthills.LaunchRaidAt(st.outpostSpot, 2200f);
        if (raid == null) return false;
        outpostRaids.Add((raid, st));
        defenseWaves.Add(st.index, raid);
        missionsVersion++;
        return false;
    }

    bool TryDriveablePoint(Site st, Vector2 xz, out Vector3 point)
    {
        point = new Vector3(xz.x, PoiSystem.Height(xz), xz.y);
        foreach (var building in st.buildings)
        {
            if (building == null) continue;
            var offset = Quaternion.Inverse(building.transform.rotation) * (point - building.transform.position);
            if (Mathf.Abs(offset.x) < building.Spec.width * 0.5f + 5f &&
                Mathf.Abs(offset.z) < building.Spec.depth * 0.5f + 5f) return false;
        }
        if (st.pump != null && Flat(point - st.pump.transform.position) < 10f) return false;
        foreach (var direction in new[] { Vector2.right, Vector2.left, Vector2.up, Vector2.down })
            if (Mathf.Abs(PoiSystem.Height(xz + direction * 6f) - point.y) > 1.8f) return false;
        return true;
    }

    bool HasRuinStops(Site st, int count)
    {
        if (st.ruinStops != null) return st.ruinStops.Length >= count;
        var plan = PoiPlanner.Plan(st.poi);
        var points = new List<Vector3>(2);
        Vector2 first = default;
        foreach (var entrance in plan.entrances) TryStop(entrance + entrance.normalized * 12f);
        for (int i = 0; i < 16 && points.Count < 2; i++)
        {
            float angle = i * Mathf.PI / 8f;
            Vector2 dir = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle));
            TryStop(new Vector2(dir.x * (plan.half.x + 20f), dir.y * (plan.half.y + 20f)));
        }
        st.ruinStops = points.ToArray();
        return points.Count >= count;

        void TryStop(Vector2 local)
        {
            if (points.Count >= 2 || (points.Count == 1 && Vector2.Dot(first.normalized, local.normalized) > -0.2f)) return;
            Vector2 world = plan.World(local);
            if (!TryDriveablePoint(st, world, out var point)) return;
            if (plan.fences.Exists(fence => PointToSegment(local, fence.a, fence.b) < 12f)) return;
            if (plan.props.Exists(prop => Vector2.Distance(local, prop.pos) < 10f)) return;
            if (!TryDriveablePoint(st, plan.World(local + local.normalized * 10f), out _)) return;
            if (points.Count == 0) first = local;
            points.Add(point);
        }
    }

    Vector3 RuinStop(Site st, int index) => HasRuinStops(st, index + 1) ? st.ruinStops[index] : st.center;

    void SyncRecorderWreck(Site st)
    {
        bool want = !st.s.recorderDelivered && st.Razed && HasRuinStops(st, 1);
        if (want && st.recorderWreck == null)
        {
            Vector3 stop = RuinStop(st, 0);
            Vector3 side = Vector3.Cross(Vector3.up, (stop - st.center).normalized) * 6f;
            Vector3 position = stop + side;
            position.y = PoiSystem.Height(new Vector2(position.x, position.z));
            st.recorderWreck = TownProps.RecorderWreck(transform, position);
        }
        else if (!want && st.recorderWreck != null)
        {
            Destroy(st.recorderWreck);
            st.recorderWreck = null;
        }
    }

    string RecorderHint(Vector3 p) => RecorderNear(p) != null
        ? SovietUI.Rich.Hi("E") + " — забрать самописец из разбитой машины"
        : null;

    Vector3 ObjectivePoint(TownMissionSave m)
    {
        var st = sites[m.site];
        switch ((TownMissionKind)m.kind)
        {
            case TownMissionKind.Hold: return st.outpostSpot;
            case TownMissionKind.Recorder:
            case TownMissionKind.Survey:
                if (m.progress >= (m.kind == (int)TownMissionKind.Recorder ? 1 : 2))
                    return game.anthills != null ? game.anthills.BaseCenter : Vector3.zero;
                return RuinStop(st, m.progress);
            default: return st.center;
        }
    }

    void TickSurvey(TownMissionSave m, Site st)
    {
        if (m.progress >= 2) return;
        bool stopped = Truck != null && Truck.IsAlive && Truck.Speed < 3f
            && Flat(Truck.transform.position - RuinStop(st, m.progress)) < 12f;
        m.stopSeconds = stopped ? m.stopSeconds + 1 : 0;
        if (m.stopSeconds < 5) return;

        m.stopSeconds = 0;
        m.progress++;
        missionsVersion++;
    }

    TownMissionSave RecorderNear(Vector3 p) => missions.Find(m => m.accepted && m.kind == (int)TownMissionKind.Recorder
        && m.progress == 0 && Now <= m.expiresAt && Flat(p - ObjectivePoint(m)) < 12f);

    bool TryRecorder(Vector3 p)
    {
        var mission = RecorderNear(p);
        if (mission == null) return false;
        mission.progress = 1;
        missionsVersion++;
        Toast("Самописец в кузове. Доставьте его в штаб");
        return true;
    }

    void OnSignalStarted(Site st)
    {
        // A stale task from another signal must not hide this event's survivors.
        missions.RemoveAll(m => m.kind == (int)TownMissionKind.Rescue && m.site != st.index);
        var existing = missions.Find(m => m.kind == (int)TownMissionKind.Rescue && m.site == st.index);
        if (existing != null)
        {
            existing.accepted = true;
            existing.expiresAt = survivorEndsAt;
            missionsVersion++;
            return;
        }
        var m = NewMission(TownMissionKind.Rescue, st, 1.2f);
        m.accepted = true;
        m.expiresAt = survivorEndsAt;
        missions.Add(m);
        missionsVersion++;
    }

    void OnSurvivorsBoarded()
    {
        foreach (var m in missions)
            if (m.kind == (int)TownMissionKind.Rescue) m.expiresAt = Now + 900f;
        missionsVersion++;
    }

    void OnSurvivorsDelivered()
    {
        for (int i = missions.Count - 1; i >= 0; i--)
        {
            var m = missions[i];
            if (m.kind != (int)TownMissionKind.Rescue) continue;
            if (m.accepted && Now <= m.expiresAt) Complete(m);
            missions.RemoveAt(i);
        }
        missionsVersion++;
    }
}
