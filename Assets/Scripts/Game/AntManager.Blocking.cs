using System.Collections.Generic;
using UnityEngine;

// Truck blocking: when several ants are chasing a truck, a share of them run round to an arc in
// front of it and stand in its way (slowing it through TruckEntity.ApplySlow). The planner works
// per truck a few times a second over the ants near it only; per ant per frame it costs one slot
// lookup for the few that block. Design: Docs/Design/ANT_BLOCKING.md.
public partial class AntManager
{
    [Header("Truck blocking (see AntManager.Blocking)")]
    public bool blockEnabled = true;
    [Tooltip("The nearest this-many chasers always charge; only the surplus beyond them may block.")]
    public int blockMinChargers = 10;
    [Tooltip("Share of the chasers that go and block (at least 1 once the pack is big enough).")]
    [Range(0f, 1f)] public float blockShare = 0.35f;
    public int blockMaxBlockers = 24;
    [Tooltip("Chasers further than this from the truck (m) do not take part.")]
    public float blockSearchRadius = 45f;
    [Tooltip("At most this many chasers are looked at per plan.")]
    public int blockMaxScan = 160;
    public float blockPlanInterval = 0.4f;
    [Tooltip("A blocker keeps its job at least this long (s).")]
    public float blockHold = 1.5f;
    [Tooltip("Blockers run this much faster than their normal run.")]
    public float blockSprint = 1.1f;
    [Tooltip("Each blocker standing in the truck's way takes this share off its engine / top speed...")]
    public float blockSlowPerAnt = 0.05f;
    [Tooltip("...down to this factor at most.")]
    public float blockFloor = 0.45f;
    [Tooltip("An ant only blocks if the truck is slower than this share of its sprint, or the ant is already ahead of it.")]
    public float blockCatchMargin = 0.85f;
    [Tooltip("A blocker that gets no closer than blockProgress m to its slot in blockGiveUp s quits and may not block for blockBan s.")]
    public float blockGiveUp = 3f;
    public float blockProgress = 1.5f;
    public float blockBan = 10f;
    [Tooltip("A sitting blocker keeps its job until it is this far (m) behind the truck's front line.")]
    public float blockBehindSlack = 12f;
    [Tooltip("The blocking arc follows the truck's heading at most this fast (deg/s), so a swerve does not swing it.")]
    public float blockArcTurnRate = 35f;
    [Header("Futile chase")]
    [Tooltip("A chaser further than 3 attack ranges that closes in by less than chaseProgress m/s for chaseGiveUp s gives up for chaseGiveUpPause s.")]
    public float chaseProgress = 0.3f;
    public float chaseGiveUp = 5f;
    public float chaseGiveUpPause = 12f;

    const int BlockRowSize = 11;
    const float BlockStepDeg = 13f;

    class BlockPlan
    {
        public float next;
        public int blockers;
        public int chasers;
        public int inWay;
    }

    readonly Dictionary<TruckEntity, BlockPlan> blockPlans = new Dictionary<TruckEntity, BlockPlan>();
    readonly List<Ant> blockCand = new List<Ant>(192);
    readonly List<Ant> blockFree = new List<Ant>(192);
    readonly List<float> blockDist = new List<float>(192);

    // For the F1 overlay.
    public string BlockReport()
    {
        int b = 0, c = 0, w = 0;
        foreach (var kv in blockPlans) { b += kv.Value.blockers; c += kv.Value.chasers; w += kv.Value.inWay; }
        return $"Blocking: {b} blockers ({w} in the way) of {c} chasers";
    }

    static bool CanBlock(Ant a)
    {
        AntRoleType r = a.role.type;
        return (r == AntRoleType.Worker || r == AntRoleType.Soldier || r == AntRoleType.Light) && !IsExploder(a)
            && a.alive && !a.Hidden && a.jumpPhase == 0 && !a.carrying;
    }

    // Called from Chase for every chasing ant: remembers whom it chases (the planner reads it).
    void NoteChase(Ant a, TruckEntity truck)
    {
        a.chaseTruck = truck;
        a.lastChase = Time.time;
    }

    // Chasers that stay far away and do not close in (the truck is faster) quit for a while.
    void CheckChaseProgress(Ant a, float dist, float reach)
    {
        if (NoGiveUp) return;
        float now = Time.time;
        if (dist <= reach * 3f || now - a.chaseSampleTime > 2.5f)
        {
            a.chaseSampleTime = now;
            a.chaseSampleDist = dist;
            a.futileTime = 0f;
            return;
        }
        float dt = now - a.chaseSampleTime;
        if (dt < 1f) return;
        a.futileTime = dist < a.chaseSampleDist - chaseProgress * dt ? 0f : a.futileTime + dt;
        a.chaseSampleTime = now;
        a.chaseSampleDist = dist;
        if (a.futileTime >= chaseGiveUp)
        {
            a.giveUpUntil = now + chaseGiveUpPause;
            a.futileTime = 0f;
            a.blockSlot = -1;
        }
    }

    // FPS stress mode (FpsStress.cs): ants never give up the chase and never form the blocking arc, they all close in on the truck.
    public static bool NoGiveUp;

    bool CanCatch(Ant a, TruckEntity truck, Vector3 f, Vector3 tp, float now)
    {
        if (NoGiveUp) return false;
        if (now < a.blockBanUntil || now < a.giveUpUntil) return false;
        Vector3 rel = Flat(a.position - tp);
        float along = Vector3.Dot(rel, f);
        // Only an ant that is already ahead of the truck (or beside it) runs to the arc; one behind or to the side keeps
        // charging (no turning round and running past the hull when the truck turns). A sitting blocker is given slack.
        if (along < (a.blockSlot >= 0 ? -blockBehindSlack : 0f)) return false;
        if (truck.Speed < a.role.RunSpeed * blockSprint * blockCatchMargin) return true;
        return along > 0f && rel.sqrMagnitude < 625f;
    }

    void UpdateBlocking()
    {
        if (!blockEnabled || DebugOptions.AntsIgnorePlayer)
        {
            if (blockPlans.Count > 0) ClearBlocking();
            return;
        }
        foreach (var truck in targets)
        {
            if (!blockPlans.TryGetValue(truck, out BlockPlan plan))
            {
                plan = new BlockPlan { next = Time.time + (truck.Id % 4) * 0.1f };
                blockPlans[truck] = plan;
            }
            if (Time.time < plan.next) continue;
            plan.next = Time.time + blockPlanInterval;
            PlanBlocking(truck, plan);
        }
    }

    void ClearBlocking()
    {
        for (int i = 0; i < alive.Count; i++) { alive[i].blockSlot = -1; alive[i].chaseTruck = null; }
        blockPlans.Clear();
        blockFwd.Clear();
    }

    void PlanBlocking(TruckEntity truck, BlockPlan plan)
    {
        Vector3 tp = truck.transform.position;
        float now = Time.time;
        UpdateBlockForward(truck);
        float r = blockSearchRadius;
        float rSq = r * r;
        blockCand.Clear();
        int total = 0;
        int x0 = Cell(tp.x - r), x1 = Cell(tp.x + r), z0 = Cell(tp.z - r), z1 = Cell(tp.z + r);
        for (int x = x0; x <= x1; x++)
        for (int z = z0; z <= z1; z++)
        {
            if (!grid.TryGetValue(Key(x, z), out var list)) continue;
            for (int i = 0; i < list.Count; i++)
            {
                Ant a = list[i];
                // Stopped chasing (or dead / left): drop the job.
                if (a.blockSlot >= 0 && a.blockTruck == truck && (!a.alive || a.chaseTruck != truck || now - a.lastChase > 0.3f))
                    a.blockSlot = -1;
                if (a.chaseTruck != truck || now - a.lastChase > 0.3f || !CanBlock(a)) continue;
                Vector3 d = a.position - tp;
                if (d.x * d.x + d.z * d.z > rSq) continue;
                total++;
                if (blockCand.Count < blockMaxScan) blockCand.Add(a);
            }
        }
        plan.chasers = total;

        // Only the surplus beyond blockMinChargers blocks: a small pack just charges.
        int quota = Mathf.Clamp(Mathf.RoundToInt(total * blockShare), 0, blockMaxBlockers);
        quota = Mathf.Max(0, Mathf.Min(quota, Mathf.Min(blockCand.Count, total - blockMinChargers)));

        // The blockMinChargers non-blockers nearest to the truck always charge (never eligible).
        blockDist.Clear();
        for (int i = 0; i < blockCand.Count; i++)
        {
            Ant a = blockCand[i];
            if (a.blockSlot >= 0 && a.blockTruck == truck) continue;
            Vector3 d = Flat(a.position - tp);
            blockDist.Add(d.sqrMagnitude);
        }
        float chargerSq = float.MaxValue;
        if (blockDist.Count > blockMinChargers)
        {
            blockDist.Sort();
            chargerSq = blockDist[Mathf.Max(0, blockMinChargers - 1)];
        }

        // Keep sitting blockers (hold time, slot inside the quota), free the rest.
        Vector3 fwd = BlockForward(truck);
        uint used = 0;
        int kept = 0;
        blockFree.Clear();
        for (int i = 0; i < blockCand.Count; i++)
        {
            Ant a = blockCand[i];
            if (a.blockSlot >= 0 && a.blockTruck == truck)
            {
                // No progress towards the slot: quit and sit out of blocking for a while.
                float sd = Flat(BlockSlotPos(truck, a.blockSlot) - a.position).magnitude;
                if (sd < 0.8f || sd < a.blockBest - blockProgress) { a.blockBest = sd; a.blockBestTime = now; }
                else if (now - a.blockBestTime > blockGiveUp) a.blockBanUntil = now + blockBan;
                if (!CanCatch(a, truck, fwd, tp, now)) { a.blockSlot = -1; continue; }
                bool keep = a.blockSlot < quota && (used & (1u << a.blockSlot)) == 0;
                if (!keep && now < a.blockUntil && a.blockSlot < 32 && (used & (1u << a.blockSlot)) == 0 && kept < quota) keep = true;
                if (keep) { used |= 1u << a.blockSlot; kept++; continue; }
                a.blockSlot = -1;
            }
            if (Flat(a.position - tp).sqrMagnitude > chargerSq && CanCatch(a, truck, fwd, tp, now)) blockFree.Add(a);
        }

        // Fill the free slots with the nearest free chasers.
        for (int s = 0; s < quota && kept < quota && blockFree.Count > 0; s++)
        {
            if ((used & (1u << s)) != 0) continue;
            Vector3 sp = BlockSlotPos(truck, s);
            int best = -1;
            float bestSq = float.MaxValue;
            for (int i = 0; i < blockFree.Count; i++)
            {
                Vector3 d = Flat(blockFree[i].position - sp);
                float sq = d.sqrMagnitude;
                if (sq < bestSq) { bestSq = sq; best = i; }
            }
            Ant a = blockFree[best];
            blockFree[best] = blockFree[blockFree.Count - 1];
            blockFree.RemoveAt(blockFree.Count - 1);
            a.blockSlot = s;
            a.blockTruck = truck;
            a.blockUntil = now + blockHold;
            a.blockBest = Flat(sp - a.position).magnitude;
            a.blockBestTime = now;
            used |= 1u << s;
            kept++;
        }
        plan.blockers = kept;

        // How many of them actually stand in the truck's way.
        Vector3 f = BlockForward(truck);
        Vector3 right = new Vector3(f.z, 0f, -f.x);
        float halfW = truck.hullSize.x * 0.5f + 2.5f;
        int inWay = 0;
        for (int i = 0; i < blockCand.Count; i++)
        {
            Ant a = blockCand[i];
            if (a.blockSlot < 0 || a.blockTruck != truck) continue;
            Vector3 rel = Flat(a.position - tp);
            float along = Vector3.Dot(rel, f);
            if (along > 0f && along < 9f && Mathf.Abs(Vector3.Dot(rel, right)) < halfW) inWay++;
        }
        plan.inWay = inWay;
        if (inWay > 0)
            truck.ApplySlow(Mathf.Max(blockFloor, 1f - blockSlowPerAnt * inWay), blockPlanInterval * 1.5f);
    }

    // Flat direction the truck is heading (hull forward when it is hardly moving).
    static Vector3 RawBlockForward(TruckEntity truck)
    {
        Vector3 v = Flat(truck.Velocity);
        if (v.sqrMagnitude < 4f) v = Flat(truck.transform.forward);
        return v.sqrMagnitude > 0.0001f ? v.normalized : Vector3.forward;
    }

    // Smoothed heading used for the arc (updated by the planner, turn-rate limited).
    readonly Dictionary<TruckEntity, Vector3> blockFwd = new Dictionary<TruckEntity, Vector3>();

    Vector3 BlockForward(TruckEntity truck)
    {
        return blockFwd.TryGetValue(truck, out Vector3 f) ? f : RawBlockForward(truck);
    }

    void UpdateBlockForward(TruckEntity truck)
    {
        Vector3 raw = RawBlockForward(truck);
        if (!blockFwd.TryGetValue(truck, out Vector3 old)) { blockFwd[truck] = raw; return; }
        Vector3 next = Vector3.RotateTowards(old, raw, blockArcTurnRate * Mathf.Deg2Rad * blockPlanInterval, 0f);
        next.y = 0f;
        blockFwd[truck] = next.sqrMagnitude > 1e-6f ? next.normalized : raw;
    }

    // Slot s of the arc in front of the truck: 0 straight ahead, then alternating right / left in
    // steps; a new row (further out) after BlockRowSize slots. The index alone fixes the angle, so
    // a changing quota never shuffles the others.
    Vector3 BlockSlotPos(TruckEntity truck, int s)
    {
        int row = s / BlockRowSize, k = s % BlockRowSize;
        float angle = ((k + 1) / 2) * BlockStepDeg * ((k & 1) == 1 ? 1f : -1f);
        float d = Mathf.Clamp(truck.Speed * 0.8f, 6f, 14f) + row * 1.6f;
        Vector3 dir = Quaternion.Euler(0f, angle, 0f) * BlockForward(truck);
        Vector3 p = truck.transform.position + dir * d;
        p.y = truck.transform.position.y;
        return p;
    }

    // Chase intent of a blocker: run a wide way round the hull to its slot, then hold it.
    bool BlockIntent(Ant a, TruckEntity truck, Vector3 closest, out Vector3 move)
    {
        move = Vector3.zero;
        if (a.blockSlot < 0 || a.blockTruck != truck) return false;
        // Interception only helps against a moving truck. At rest every ant closes to bite.
        if (truck.Speed < 1.5f)
        {
            a.blockSlot = -1;
            return false;
        }
        Vector3 to = Flat(BlockSlotPos(truck, a.blockSlot) - a.position);
        float d = to.magnitude;
        if (d < 0.8f) return true;             // in place: stand (bites if the hull is in reach)
        Vector3 dir = to / d;
        Vector3 away = Flat(a.position - closest);
        float hd = away.magnitude;
        const float Clear = 4f;
        if (hd < Clear && hd > 0.01f) dir = (dir + away / hd * (1f - hd / Clear) * 1.5f).normalized;
        move = dir * (a.role.RunSpeed * blockSprint);
        return true;
    }
}
