using System.Collections.Generic;
using System.Text;
using UnityEngine;

// Adaptive pooled raids (Docs/Design/ADAPTIVE_RAIDS.md).
// Hills that are ready to raid do not send their own raid: they put their ants into a shared
// muster near them. The muster has a target size (per hill, grows x raidGrowth after every failed
// raid until raidMaxSize), several hills pool into it. When it is full (or after the gather time)
// the pooled raid is split into 2-4 sub-raids that walk to staging points spread around the base
// (siegeRadius + margin out), wait for each other, then storm together (state Siege from every side).
// Giant / abomination hives muster too, in their own giant-only waves counted in giants (giantWaveBase..Max, +1 per
// failure): one big group from one side, or 2-4 groups from all sides (chosen per wave).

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
    public bool giants;                // a wave of giants (counted in giants, pools only with other giant hills)
    public bool concentrated;          // giants: one big group at one side instead of 2-4 sectors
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
        giantGapUntil = -1f;
        MusterSuccesses = MusterFailures = 0;
    }

    float giantGapUntil = -1f;                            // no new giant wave before this (Time.time); not saved
    static bool IsGiantHill(Anthill h) => h.giants || h.abomination;

    int GiantMusterCount()
    {
        int n = 0;
        for (int i = 0; i < musters.Count; i++) if (musters[i].giants) n++;
        return n;
    }

    public static int Committed(RaidMuster m)
    {
        int n = 0;
        for (int i = 0; i < m.members.Count; i++) n += m.members[i].Population;
        return n;
    }

    // Called from TryLaunchRaid (the hill has at least one unit to spare). Returns true when the hill handled it.
    bool TryMusterRaid(Anthill h, int unitS, int unitW)
    {
        if (h.raidMuster != null) return true;            // already contributed to a muster that is still gathering
        float now = Time.time;
        bool gi = IsGiantHill(h);
        float baseSize = Mathf.Max(gi ? settings.GiantWaveBase : settings.RaidBase, unitS + unitW);
        float cap = Mathf.Max(baseSize, gi ? settings.GiantWaveMax : settings.RaidMax);
        if (h.raidTarget <= 0f || (h.raidLastTime > 0f && now - h.raidLastTime > settings.RaidCalm)) h.raidTarget = baseSize;
        h.raidTarget = Mathf.Clamp(h.raidTarget, baseSize, cap);

        RaidMuster m = null;
        for (int i = 0; i < musters.Count; i++)
        {
            var c = musters[i];
            if (c.phase != 0 || c.giants != gi || FlatDistance(c.anchor, h.position) > settings.MusterRadius || Committed(c) >= c.target) continue;
            m = c;
            break;
        }
        if (m == null)
        {
            float target = h.raidTarget;
            if (gi)
            {
                target = Mathf.Floor(target + 0.001f);
                // Giant waves: few at once, and a pause after each (giantWaveGap, Directed also obeys relax / budget).
                if (GiantMusterCount() >= (settings.maxGiantMusters > 0 ? settings.maxGiantMusters : int.MaxValue)) return true;
                if (now < giantGapUntil) return true;
            }
            // Standard / Very easy: a new wave only fits into what is left of the director's attack budget.
            else if (Difficulty.Directed)
            {
                if (!Provoked) return true;               // nobody picked a fight yet: no waves gather
                float room = BudgetRoom;
                if (room < baseSize) return true;
                target = Mathf.Min(DirectorWaveTarget(target), room);
            }
            m = new RaidMuster { anchor = h.position, target = target, created = now, giants = gi };
        }

        int need = Mathf.CeilToInt(m.target) - Committed(m);
        if (Difficulty.Directed) need = Mathf.Min(need, Mathf.FloorToInt(BudgetRoom));
        int unit = Mathf.Max(1, unitS + unitW);
        int units = Mathf.CeilToInt(need / (float)unit);
        if (unitS > 0) units = Mathf.Min(units, SpareSoldiers(h) / unitS);
        if (unitW > 0) units = Mathf.Min(units, h.Workers / unitW);
        if (units < 1) return true;                       // nothing to give (do not fall back to a lone raid)

        int soldiers = units * unitS, workers = units * unitW;
        var r = CreateRaid(h.position + RandomOffset(h.radius + 10f), soldiers, workers, h.id);
        h.counts[(int)AntRoleType.Soldier] -= soldiers;
        h.counts[(int)AntRoleType.Worker] -= workers;
        MoveExcess(h, r);
        if (soldiers > 0 && ShieldQuota(h) > 0 && Range(0f, 1f) < settings.raidShieldChance)
            r.shields = Mathf.Min(soldiers, rng.Next(1, Mathf.Max(1, settings.raidShieldMax) + 1));
        r.muster = m;
        m.members.Add(r);
        m.contributors.Add(h);
        h.raidMuster = m;
        h.raidLastTime = now;
        if (!musters.Contains(m)) musters.Add(m);
        return true;
    }

    // Per-frame movement of a muster member (called from MoveRaid for roaming raids). True = handled.
    bool MusterMove(Raid r, float dt)
    {
        var m = r.muster;
        if (m.phase >= 2 || r.tactic == AntTactic.Retreat) return false;
        if (m.phase == 1 && !r.staged && MoveTowards(r, r.stagePoint, r.TravelSpeed * dt))
        {
            r.staged = true;
            if (m.firstArrive < 0f) m.firstArrive = Time.time;
        }
        return true;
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
                int pop = Committed(m);
                float el = now - m.created;
                bool full = pop >= m.target;
                bool late = el >= settings.MusterGather && (pop >= settings.MusterFill * m.target || el >= settings.MusterGather * 3f);
                if (full || late) BeginStage(m, pop, now);
            }
            else if (m.phase == 1)
            {
                if (m.members.Count == 0) { EndMuster(m, -1, i); continue; }
                bool all = true;
                for (int j = 0; j < m.members.Count; j++) if (!m.members[j].staged) { all = false; break; }
                if (all || (m.firstArrive >= 0f && now - m.firstArrive >= settings.MusterStageWait) || now - m.stageStart >= settings.MusterStageMax)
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
            float baseSize = m.giants ? settings.GiantWaveBase : settings.RaidBase;
            float cap = Mathf.Max(baseSize, m.giants ? settings.GiantWaveMax : settings.RaidMax);
            float cur = Mathf.Max(h.raidTarget, m.target);
            // Giants come in single digits: raidTarget is fractional for them (+1/n per failure, n = 2-4, so one more
            // giant every 2-4 failed waves); the wave size is its floor.
            if (outcome < 0)
            {
                int lo = Mathf.Max(1, settings.giantStepFailsMin), hi = Mathf.Max(lo, settings.giantStepFailsMax);
                cur = Mathf.Min(cap, m.giants ? cur + 1f / rng.Next(lo, hi + 1) : cur * settings.RaidGrowth);
            }
            else if (outcome > 0) cur = Mathf.Max(baseSize, cur * settings.RaidDecay);
            h.raidTarget = cur;
            h.raidLastTime = now;
        }
        if (m.phase > 0)
        {
            // A wave that set off ends: the ants relax (Standard / Very easy). Giant waves keep their own pause and
            // must not feed the ordinary wave size (counted in giants, not ants).
            if (m.giants)
            {
                giantGapUntil = now + settings.giantWaveGap;
                SessionLog.Event("wave", "size", m.launched, "giants", 1, "outcome", outcome < 0 ? "failed" : outcome > 0 ? "won" : "other");
            }
            else DirectorWaveEnded(m.launched, outcome);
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
        for (int k = 0; k < m.contributors.Count; k++)
            if (m.contributors[k] != null && m.contributors[k].raidMuster == m) m.contributors[k].raidMuster = null;
        RaidsLaunched += m.members.Count;
        int K = Mathf.Clamp(total / settings.MusterPerGroup, 2, 4);
        if (m.giants)
        {
            // Either one big group that storms from one side, or (from 4 giants up) 2-4 smaller groups from all sides.
            m.concentrated = total < 4 || Range(0f, 1f) < 0.5f;
            K = m.concentrated ? 1 : Mathf.Clamp(total / 2, 2, 4);
        }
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
            load[best] += r.Population;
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
        to.giantKind = from.giantKind;
        to.enraged = from.enraged;
        to.shields = Mathf.Min(s, from.shields / 2);
        from.shields -= to.shields;
        to.muster = from.muster;
        to.state = from.state;
        MoveExcess(from, to);
        return to;
    }

    // All in place (or the wait ran out): judge the pooled strength against the towers, then storm together.
    void BeginAssault(RaidMuster m, float now)
    {
        m.phase = 2;
        m.outStart = now;
        m.launched = Committed(m);
        m.lastPop = m.launched;
        if (WeakForBase(m) && m.target < (m.giants ? settings.GiantWaveMax : settings.RaidMax) - 0.5f)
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
