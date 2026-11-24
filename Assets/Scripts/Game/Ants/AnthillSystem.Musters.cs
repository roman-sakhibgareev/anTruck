using System.Collections.Generic;
using System.Text;
using UnityEngine;

// Adaptive pooled raids (Docs/Design/ADAPTIVE_RAIDS.md).
// Hills that are ready to raid do not send their own raid: they put their ants into a shared
// muster near them. The muster has a target size (per hill, grows x raidGrowth after every failed
// raid until raidMaxSize), several hills pool into it. When it is full (or after the gather time)
// the pooled raid is split into 2-4 sub-raids that walk to staging points spread around the base
// (siegeRadius + margin out), wait for each other, then storm together (state Siege from every side).
// Giants never raid alone: giant / abomination hives stay home until an ordinary muster sets off, then a few of
// their giants join it as leaders (JoinGiantLeaders): giantWaveBase per hill, +1 per 2-4 failed waves, at most
// one giant per giantLeadEvery ants of the wave.

public class RaidMuster
{
    public Vector3 anchor;             // where it formed (the first hill)
    public float target;               // total ants it wants
    public int phase;                  // 0 gather at the hills, 1 stage around the base, 2 out (stormed / roaming)
    public float created, stageStart, firstArrive, outStart;
    public int launched;               // ants at the moment of the assault
    public int lastPop;
    public bool breached;              // somebody got inside the walls
    public int sectors;
    public int radarWarned;           // BaseRadar alert sent: 1 gathering seen (tier 2), 2 on the move
    public readonly List<Raid> members = new List<Raid>();
    public readonly List<Anthill> contributors = new List<Anthill>();
}

public partial class AnthillSystem
{
    readonly List<RaidMuster> musters = new List<RaidMuster>();
    public IReadOnlyList<RaidMuster> Musters => musters;
    public int MusterSuccesses { get; private set; }
    public int MusterFailures { get; private set; }

    void ResetMusters()
    {
        musters.Clear();
        MusterSuccesses = MusterFailures = 0;
    }

    static bool IsGiantHill(Anthill h) => h.giants || h.abomination;

    // An ordinary roaming raid of a hill that is in no muster (and is not chasing, retreating or a hunter).
    bool IsOrphanRaid(Raid r) =>
        !settings.legacyRaids && r.muster == null && r.sourceId != 0 && r.destination == null && !r.hunter && !r.giants && !r.allGiants
        && !r.aggro && r.state == RaidState.Roam && r.tactic != AntTactic.Retreat;

    public static int Committed(RaidMuster m)
    {
        int n = 0;
        for (int i = 0; i < m.members.Count; i++) n += m.members[i].Population + BossSystem.RaidWeight(m.members[i]);
        return n;
    }

    // Called from TryLaunchRaid (the hill has at least one unit to spare). Returns true when the hill handled it.
    bool TryMusterRaid(Anthill h, int unitS, int unitW, RaidMuster reinforcement = null)
    {
        if (h.raidMuster != null && h.raidMuster.phase != 0) return true;
        float now = Time.time;
        float baseSize = Mathf.Max(settings.RaidBase, unitS + unitW);
        float cap = Mathf.Max(baseSize, settings.RaidMax);
        if (h.raidTarget <= 0f || (h.raidLastTime > 0f && now - h.raidLastTime > settings.RaidCalm)) h.raidTarget = baseSize;
        h.raidTarget = Mathf.Clamp(h.raidTarget, baseSize, cap);

        RaidMuster m = h.raidMuster ?? reinforcement;
        for (int i = 0; m == null && i < musters.Count; i++)
        {
            var c = musters[i];
            if (c.phase != 0 || FlatDistance(c.anchor, h.position) > settings.MusterRadius || Committed(c) >= c.target) continue;
            m = c;
            break;
        }
        if (m == null)
        {
            float target = h.raidTarget;
            // Standard / Very easy: a new wave only fits into what is left of the director's attack budget.
            if (Difficulty.Directed)
            {
                if (!Provoked) { Skip(10); return true; }               // nobody picked a fight yet: no waves gather
                float room = BudgetRoom;
                if (room < baseSize) { RecordBlockedRaid(Mathf.CeilToInt(baseSize)); Skip(11); return true; }
                target = Mathf.Min(DirectorWaveTarget(target), room);
            }
            m = new RaidMuster { anchor = h.position, target = target, created = now };
        }

        int need = Mathf.CeilToInt(m.target) - Committed(m);
        if (need <= 0) return true;
        if (Difficulty.Directed) need = Mathf.Min(need, Mathf.FloorToInt(BudgetRoom));
        int unit = Mathf.Max(1, unitS + unitW);
        int units = Mathf.CeilToInt(need / (float)unit);
        if (Difficulty.Directed) units = Mathf.Min(units, Mathf.FloorToInt(BudgetRoom / unit));
        if (unitS > 0) units = Mathf.Min(units, SpareSoldiers(h) / unitS);
        if (unitW > 0) units = Mathf.Min(units, h.Workers / unitW);
        if (units < 1) { Skip(12); return true; }                       // nothing to give (do not fall back to a lone raid)

        int soldiers = units * unitS, workers = units * unitW;
        var creature = BossSystem.Instance != null ? BossSystem.Instance.ReserveRaid(h, ref soldiers) : null;
        var r = CreateRaid(h.position + RandomOffset(h.radius + 10f), soldiers, workers, h.id);
        BossSystem.Instance?.JoinRaid(creature, r);
        h.counts[(int)AntRoleType.Soldier] -= soldiers;
        h.counts[(int)AntRoleType.Worker] -= workers;
        MoveExcess(h, r);
        if (soldiers > 0 && ShieldQuota(h) > 0 && Range(0f, 1f) < settings.raidShieldChance)
            r.shields = Mathf.Min(soldiers, rng.Next(1, Mathf.Max(1, settings.raidShieldMax) + 1));
        Skip(0);
        r.muster = m;
        dirAttackers += soldiers + workers + BossSystem.RaidWeight(r); // count this contribution before the next hill decides
        m.members.Add(r);
        if (!m.contributors.Contains(h)) m.contributors.Add(h);
        h.raidMuster = m;
        h.raidLastTime = now;
        if (!musters.Contains(m)) { musters.Add(m); SessionLog.Event("muster_start", "target", (int)m.target, "x", (int)h.position.x, "z", (int)h.position.z); }
        return true;
    }

    // Per-frame movement of a muster member (called from MoveRaid for roaming raids). True = handled.
    bool MusterMove(Raid r, float dt)
    {
        var m = r.muster;
        if (m.phase >= 2 || r.tactic == AntTactic.Retreat) return false;
        if (m.phase == 1 && !r.staged
            && MoveTowards(r, MusterWaypoint(r.position, r.stagePoint, BaseCenter), r.TravelSpeed * dt)
            && FlatDistance(r.position, r.stagePoint) <= 1f)
        {
            r.staged = true;
            if (m.firstArrive < 0f) m.firstArrive = Time.time;
        }
        return true;
    }

    // Approach on the current side, then follow short chords around the staging ring.
    // Walking directly to a far-side sector would cut through the base and its guns.
    static Vector3 MusterWaypoint(Vector3 position, Vector3 target, Vector3 centre)
    {
        float radius = FlatDistance(target, centre);
        float distance = FlatDistance(position, centre);
        if (radius < 1f || distance < 1f) return target;
        float bearing = BearingFrom(centre, position);
        float delta = Mathf.DeltaAngle(bearing * Mathf.Rad2Deg, BearingFrom(centre, target) * Mathf.Rad2Deg);
        if (Mathf.Abs(distance - radius) <= 2f)
        {
            if (Mathf.Abs(delta) <= 15f) return target;
            bearing += Mathf.Clamp(delta, -15f, 15f) * Mathf.Deg2Rad;
        }
        return centre + new Vector3(Mathf.Cos(bearing), 0f, Mathf.Sin(bearing)) * radius;
    }

    void ReinforceMuster(RaidMuster m)
    {
        for (int i = 0; i < anthills.Count && Committed(m) < m.target; i++)
        {
            var h = anthills[i];
            if (h == null || h.removed || h.IsRuins || IsGiantHill(h)
                || (h.raidMuster != null && h.raidMuster != m)
                || FlatDistance(h.position, m.anchor) > settings.MusterReinforceRadius) continue;
            TryLaunchRaid(h, m);
        }
    }

    // Sim tick: gather / stage / assault bookkeeping and the outcome of every muster.
    void UpdateMusters(float t)
    {
        float now = Time.time;
        for (int i = musters.Count - 1; i >= 0; i--)
        {
            var m = musters[i];
            for (int j = m.members.Count - 1; j >= 0; j--)
            {
                var r = m.members[j];
                if (r.removed) { m.members.RemoveAt(j); continue; }
                if (r.tactic == AntTactic.Retreat || r.destination != null)
                {
                    r.muster = null;                      // broke off: an ordinary retreating raid now
                    m.members.RemoveAt(j);
                    continue;
                }
                if (r.insideBase) m.breached = true;
            }
            if (m.phase == 0)
            {
                if (m.members.Count == 0) { EndMuster(m, 0, i); continue; }
                ReinforceMuster(m);
                int pop = Committed(m);
                float el = now - m.created;
                bool full = pop >= m.target;
                // Keep the existing underfilled-launch/disband deadlines so interception remains useful.
                bool late = el >= settings.MusterGather && pop >= settings.MusterFill * m.target;
                bool patient = el >= settings.MusterGather * 3f && pop >= 0.5f * m.target;
                if (full || late || patient) BeginStage(m, pop, now);
                else if (el >= settings.MusterGather * 3f) DisbandMuster(m, i);
            }
            else if (m.phase == 1)
            {
                if (m.members.Count == 0) { EndMuster(m, -1, i); continue; }
                bool all = true;
                for (int j = 0; j < m.members.Count; j++) if (!m.members[j].staged) { all = false; break; }
                // A bounded synchronization wait after arrival, plus a separate travel failsafe.
                bool waited = m.firstArrive >= 0f && now - m.firstArrive >= settings.MusterStageWait;
                if (all || waited || now - m.stageStart >= settings.MusterStageMax)
                    BeginAssault(m, now);
            }
            else
            {
                m.lastPop = Committed(m);
                if (m.members.Count == 0) { EndMuster(m, m.breached ? 1 : -1, i); continue; }
                if (now - m.outStart >= settings.MusterOutMax)
                    EndMuster(m, m.breached ? 1 : m.lastPop >= m.launched * 0.5f ? 0 : -1, i);
            }
        }
    }

    // A muster that never filled up: everybody walks back into a hill, nothing attacks.
    void DisbandMuster(RaidMuster m, int index)
    {
        SessionLog.Event("muster_disband", "ants", Committed(m), "target", (int)m.target, "hills", m.contributors.Count);
        for (int j = 0; j < m.members.Count; j++)
        {
            var r = m.members[j];
            var refuge = Refuge(r.position);
            if (refuge != null) r.destination = refuge;
        }
        EndMuster(m, 0, index);
    }

    // outcome: 1 success, 0 neutral, -1 failure. Adapts the contributors' raid target size.
    void EndMuster(RaidMuster m, int outcome, int index)
    {
        for (int j = 0; j < m.members.Count; j++) m.members[j].muster = null;
        m.members.Clear();
        float now = Time.time;
        for (int k = 0; k < m.contributors.Count; k++)
        {
            var h = m.contributors[k];
            if (h == null || h.removed) continue;
            if (h.raidMuster == m) h.raidMuster = null;
            if (outcome == 0 && m.phase == 0) continue;   // never left: nothing to learn
            bool gh = IsGiantHill(h);
            float baseSize = gh ? settings.GiantWaveBase : settings.RaidBase;
            float cap = Mathf.Max(baseSize, gh ? settings.GiantWaveMax : settings.RaidMax);
            float cur = Mathf.Max(h.raidTarget, m.target);
            // Giants lead in single digits: their raidTarget is fractional (+1/n per failure, n = 2-4, so one more
            // giant every 2-4 failed waves); the number sent is its floor.
            if (outcome < 0)
            {
                int lo = Mathf.Max(1, settings.giantStepFailsMin), hi = Mathf.Max(lo, settings.giantStepFailsMax);
                cur = Mathf.Min(cap, gh ? cur + 1f / rng.Next(lo, hi + 1) : cur * settings.RaidGrowth);
            }
            else if (outcome > 0) cur = Mathf.Max(baseSize, cur * settings.RaidDecay);
            h.raidTarget = cur;
            h.raidLastTime = now;
        }
        if (m.phase > 0)
        {
            SessionLog.Event("muster_end", "launched", m.launched, "left", m.lastPop, "breached", m.breached ? 1 : 0, "outcome", outcome, "dur", (int)(now - m.outStart));
            DirectorWaveEnded(m.launched, outcome, m.lastPop, m.breached, now - m.outStart);   // a wave that set off ends: the ants relax (Standard / Very easy)
            if (outcome > 0) MusterSuccesses++;
            else if (outcome < 0) MusterFailures++;
        }
        musters.RemoveAt(index);
    }

    static float BearingFrom(Vector3 centre, Vector3 p) => Mathf.Atan2(p.z - centre.z, p.x - centre.x);

    static float AngleDiff(float a, float b) => Mathf.Abs(Mathf.DeltaAngle(a * Mathf.Rad2Deg, b * Mathf.Rad2Deg)) * Mathf.Deg2Rad;

    Vector3 StagePoint(float bearing)
    {
        float d = settings.siegeRadius + settings.musterStageMargin;
        Vector3 p = BaseCenter + new Vector3(Mathf.Cos(bearing), 0f, Mathf.Sin(bearing)) * d;
        p.x = Mathf.Clamp(p.x, mapMin.x, mapMax.x);
        p.z = Mathf.Clamp(p.z, mapMin.y, mapMax.y);
        p.y = ants.GroundHeight(p);
        return p;
    }

    // The gathered ants leave their hills: split into 2-4 sub-raids, one per bearing around the base.
    void BeginStage(RaidMuster m, int total, float now)
    {
        SessionLog.Event("muster_go", "ants", total, "target", (int)m.target, "hills", m.contributors.Count, "wait", (int)(now - m.created),
            "from", MusterSources(m), "d", (int)Vector3.Distance(m.anchor, BaseCenter));
        for (int k = 0; k < m.contributors.Count; k++)
            if (m.contributors[k] != null && m.contributors[k].raidMuster == m) m.contributors[k].raidMuster = null;
        RaidsLaunched += m.members.Count;
        int K = Mathf.Clamp(total / settings.MusterPerGroup, 2, 4);
        JoinGiantLeaders(m, total);
        m.sectors = K;
        Vector3 bc = BaseCenter;
        m.members.Sort((a, b) => b.Population.CompareTo(a.Population));
        float a0 = BearingFrom(bc, m.members[0].position);
        var bearings = new float[K];
        for (int s = 0; s < K; s++) bearings[s] = a0 + s * Mathf.PI * 2f / K + Range(-0.17f, 0.17f);
        var load = new int[K];
        var sec = new int[m.members.Count + K];
        int n = m.members.Count;
        for (int i = 0; i < n; i++)
        {
            var r = m.members[i];
            float rb = BearingFrom(bc, r.position);
            int best = 0;
            float bestScore = float.MaxValue;
            for (int s = 0; s < K; s++)
            {
                float score = load[s] + AngleDiff(rb, bearings[s]) / Mathf.PI * (total / (float)K);
                if (score < bestScore) { bestScore = score; best = s; }
            }
            sec[i] = best;
            load[best] += r.Population + BossSystem.RaidWeight(r);
        }
        // A bearing nobody took: the biggest sub-raid sends half of its ants there.
        for (int s = 0; s < K; s++)
        {
            if (load[s] > 0) continue;
            int donor = -1, donorPop = 3;
            for (int i = 0; i < m.members.Count; i++)
                if (m.members[i].Population > donorPop) { donorPop = m.members[i].Population; donor = i; }
            if (donor < 0) continue;
            var piece = SplitRaid(m.members[donor]);
            if (piece == null) continue;
            m.members.Add(piece);
            sec[m.members.Count - 1] = s;
            load[sec[donor]] -= piece.Population;
            load[s] += piece.Population;
        }
        for (int i = 0; i < m.members.Count; i++)
        {
            var r = m.members[i];
            r.stagePoint = StagePoint(bearings[sec[i]]);
            r.staged = false;
        }
        m.phase = 1;
        m.stageStart = now;
        m.firstArrive = -1f;
    }

    // Giant / abomination hills near the muster send some giants along as leaders. They are added as members before
    // the sectors are assigned, so they walk to a staging point and storm with the rest (they are slow: laggards
    // storm straight from where they are when the assault starts).
    void JoinGiantLeaders(RaidMuster m, int total)
    {
        if (settings.legacyRaids) return;
        int cap = Mathf.Min(settings.GiantWaveMax, Mathf.Max(1, total / Mathf.Max(1, settings.GiantLeadEvery)));
        int sent = 0;
        float baseSize = settings.GiantWaveBase, hillCap = Mathf.Max(baseSize, settings.GiantWaveMax);
        var order = new List<Anthill>();
        for (int i = 0; i < anthills.Count; i++)
        {
            var h = anthills[i];
            if (h == null || h.removed || !IsGiantHill(h) || h.raidMuster != null || !MayRaid(h)) continue;
            if (FlatDistance(h.position, m.anchor) > settings.GiantJoinRadius) continue;
            order.Add(h);
        }
        order.Sort((a, b) => FlatDistance(a.position, m.anchor).CompareTo(FlatDistance(b.position, m.anchor)));
        for (int i = 0; i < order.Count && sent < cap; i++)
        {
            var h = order[i];
            h.raidTarget = Mathf.Clamp(h.raidTarget, baseSize, hillCap);
            int n = Mathf.Min(Mathf.FloorToInt(h.raidTarget + 0.001f), cap - sent, SpareSoldiers(h), settings.GiantKindWave(h.giantKind));
            if (n < 1) continue;
            var r = CreateRaid(h.position + RandomOffset(h.radius + 10f), n, 0, h.id);
            r.allGiants = true;      // the attackers are real giants; the hill keeps its ordinary guards (+ its share of giants)
            h.counts[(int)AntRoleType.Soldier] -= n;
            MoveExcess(h, r);
            r.muster = m;
            m.members.Add(r);
            m.contributors.Add(h);
            h.raidMuster = m;
            h.raidLastTime = Time.time;
            sent += n;
        }
    }

    // Half of a raid's ants (numbers and the materialized ones over the new numbers) go to a new raid.
    Raid SplitRaid(Raid from)
    {
        int s = from.counts[(int)AntRoleType.Soldier] / 2, w = from.counts[(int)AntRoleType.Worker] / 2;
        if (s + w <= 0) return null;
        var to = CreateRaid(from.position, s, w, from.sourceId);
        from.counts[(int)AntRoleType.Soldier] -= s;
        from.counts[(int)AntRoleType.Worker] -= w;
        to.tier = from.tier;
        to.giants = from.giants;
        to.allGiants = from.allGiants;
        to.giantKind = from.giantKind;
        to.enraged = from.enraged;
        to.shields = Mathf.Min(s, from.shields / 2);
        from.shields -= to.shields;
        to.muster = from.muster;
        to.state = from.state;
        MoveExcess(from, to);
        return to;
    }

    // Log text "x:z:ants;..." of where the muster's ants come from (members grouped by their source hill).
    string MusterSources(RaidMuster m)
    {
        var sb = new System.Text.StringBuilder();
        var seen = new List<int>();
        for (int i = 0; i < m.members.Count; i++)
        {
            int sid = m.members[i].sourceId;
            if (seen.Contains(sid)) continue;
            seen.Add(sid);
            int n = 0;
            for (int j = 0; j < m.members.Count; j++) if (m.members[j].sourceId == sid) n += m.members[j].Population;
            Anthill src = null;
            for (int k = 0; k < anthills.Count; k++) if (anthills[k].id == sid) { src = anthills[k]; break; }
            if (sb.Length > 0) sb.Append(';');
            if (src != null) sb.Append((int)src.position.x).Append(':').Append((int)src.position.z).Append(':').Append(n);
            else sb.Append("?:?:").Append(n);
        }
        return sb.ToString();
    }

    // All in place (or the wait ran out): judge the pooled strength against the towers, then storm together.
    void BeginAssault(RaidMuster m, float now)
    {
        m.phase = 2;
        m.outStart = now;
        m.launched = Committed(m);
        m.lastPop = m.launched;
        int ready = 0;
        for (int j = 0; j < m.members.Count; j++) if (m.members[j].staged) ready++;
        SessionLog.Event("muster_assault", "ants", m.launched, "sectors", m.sectors, "staged", (int)(now - m.stageStart),
            "ready", ready, "groups", m.members.Count, "target", (int)m.target,
            "why", ready == m.members.Count ? "ready" : m.firstArrive >= 0f && now - m.firstArrive >= settings.MusterStageWait ? "arrival-wait" : "travel-timeout");
        if (WeakForBase(m) && m.target < settings.RaidMax - 0.5f)
        {
            // Base judgment (ANT_BASE_JUDGMENT.md): the whole raid is too weak for the guns, it goes home.
            // Counts as a failure, so the next one is bigger. At the size cap it storms anyway.
            for (int j = 0; j < m.members.Count; j++) StartRetreat(m.members[j]);
            return;
        }
        if (GraceActive) return;                          // roams on (drifts to the base) until grace is over
        for (int j = 0; j < m.members.Count; j++)
        {
            var r = m.members[j];
            if (r.state == RaidState.Roam && r.destination == null) r.state = RaidState.Siege;
        }
    }

    bool WeakForBase(RaidMuster m)
    {
        var bd = Defense;
        if (bd == null || bd.HeadquartersLost || bd.Towers == null) return false;
        int live = 0;
        foreach (var tw in bd.Towers.Towers) if (!tw.structure.destroyed) live++;
        if (live == 0) return false;
        float strength = 0f;
        for (int j = 0; j < m.members.Count; j++) strength += Strength(m.members[j]);
        return strength < live * settings.baseJudgeStrengthPerTower;
    }

    // Debug overlay line.
    public string MusterReport()
    {
        var sb = new StringBuilder();
        sb.Append("Сборы рейдов: ").Append(musters.Count).Append(" (успех ").Append(MusterSuccesses).Append(", провал ").Append(MusterFailures).Append(')');
        for (int i = 0; i < musters.Count && i < 4; i++)
        {
            var m = musters[i];
            sb.Append("  [").Append(m.phase == 0 ? "сбор" : m.phase == 1 ? "выдвиж." : "штурм").Append(' ')
              .Append(m.phase == 2 ? m.lastPop : Committed(m)).Append('/').Append(Mathf.RoundToInt(m.target))
              .Append(" групп ").Append(m.members.Count).Append(']');
        }
        float max = 0f;
        for (int i = 0; i < anthills.Count; i++) if (anthills[i].raidTarget > max) max = anthills[i].raidTarget;
        sb.Append("  макс. цель рейда ").Append(Mathf.RoundToInt(max));
        return sb.ToString();
    }
}
